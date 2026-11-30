using System.Data;
using System.Security.Cryptography;
using System.Text;
using Crecisol.Domain.Authorization;
using Crecisol.Domain.Tenancy;
using MySqlConnector;

namespace Crecisol.Infrastructure.Authorization;

/// <summary>
/// Internal transaction step, not registered in DI or HTTP. It compares
/// independently locked SQL metadata with the trusted caller's evidence.
/// The caller must resolve actual policy/verification/authority references,
/// authenticate the current session and consume bound MFA, then append audit
/// in this SAME transaction. Opaque references alone do not prove legality.
/// No privilege, data access, disposition, or transaction commit is issued.
/// </summary>
internal sealed class MySqlC06PrivacyReviewLedger(MySqlConnection connection, MySqlTransaction transaction)
{
    private void RequireTransaction()
    {
        // The review store uses latest-version range reads. Require InnoDB
        // next-key locking (not READ COMMITTED) to protect those ranges and
        // missing predecessors against concurrent version insertion.
        if(transaction.Connection!=connection||transaction.IsolationLevel!=IsolationLevel.Serializable)
            throw new InvalidOperationException("Serializable privacy review transaction required.");
    }

    internal async Task<bool> CanPrepareAsync(C06LockedPrivacyReviewEvidence evidence,CancellationToken ct)
    {
        RequireTransaction();
        return C06PrivacyAssessmentPolicy.CanPrepare(evidence)&&await MatchesCurrentAsync(evidence,ct);
    }

    internal async Task<C06PrivacyReviewEvent?> AppendAsync(C06LockedPrivacyReviewEvidence evidence,
        Guid verifiedSessionId,byte[] serverKey,CancellationToken ct)
    {
        RequireTransaction();
        if(evidence is null||verifiedSessionId==Guid.Empty||evidence.SessionId!=verifiedSessionId||
           serverKey is not {Length:>=32})return null;
        var decision=C06PrivacyAssessmentPolicy.Decide(evidence,Guid.NewGuid());
        if(decision is null||!await MatchesCurrentAsync(evidence,ct))return null;

        var intent=Digest(evidence,verifiedSessionId,serverKey);
        try
        {
            await using var command=Command("""
                INSERT INTO c06_privacy_review_event
                (tenant_id,request_id,revision,event_id,previous_revision,previous_event_id,
                 command_code,outcome_code,basis_id,basis_revision,policy_id,policy_revision,
                 authority_id,authority_revision,reviewer_account_id,reviewer_membership_id,
                 account_revision,membership_revision,recorded_at_utc,intent_hmac)
                VALUES(@t,@q,@revision,@event,@previousRevision,@previousEvent,@command,@outcome,
                    @basis,@basisRevision,@policy,@policyRevision,@authority,@authorityRevision,
                    @reviewer,@membership,@accountRevision,@membershipRevision,@now,@intent)
                """,("t",Key(decision.Scope.Tenant.Value)),("q",Key(decision.Scope.RequestId)),
                ("revision",decision.Revision),("event",Key(decision.EventId)),
                ("previousRevision",decision.Revision==1?DBNull.Value:(object)(decision.Revision-1)),
                ("previousEvent",NullableKey(decision.PreviousEventId)),
                ("command",(int)decision.Command),("outcome",(int)decision.Outcome),
                ("basis",Key(decision.BasisId)),("basisRevision",decision.BasisRevision),
                ("policy",Key(decision.PolicyId)),("policyRevision",decision.PolicyRevision),
                ("authority",Key(decision.AuthorityId)),("authorityRevision",decision.AuthorityRevision),
                ("reviewer",Key(decision.Reviewer.Value)),("membership",Key(decision.ReviewerMembershipId)),
                ("accountRevision",decision.AccountRevision),("membershipRevision",decision.MembershipRevision),
                ("now",decision.RecordedAtUtc.UtcDateTime),("intent",intent));
            if(await command.ExecuteNonQueryAsync(ct)!=1)
                throw new InvalidOperationException("Privacy review event was not appended.");
            if(await ReadLatestAsync(decision.Scope,ct)!=decision)
                throw new InvalidOperationException("Privacy review event did not preserve the exact decision.");
            return decision;
        }
        finally{CryptographicOperations.ZeroMemory(intent);}
    }

    private async Task<bool> MatchesCurrentAsync(C06LockedPrivacyReviewEvidence e,CancellationToken ct)
    {
        var scope=e.Intent.Scope;var q=e.Request;var p=e.Policy;var b=e.Basis;
        var tenant=Key(scope.Tenant.Value);var request=Key(scope.RequestId);
        // Lock exact request, latest policy range, latest basis range, current
        // reviewer(s), then latest event. A missing row is never an implicit
        // positive decision. Never select protected_detail or private content.
        if(!await MatchAsync("""
            SELECT (account_id=@subject AND right_code=@right AND category_code=@category
                AND identity_state='mfa-verified' AND submitted_at_utc=@submitted)
            FROM c06_privacy_request WHERE tenant_id=@t AND request_id=@q LIMIT 1 FOR SHARE
            """,ct,("t",tenant),("q",request),("subject",Key(scope.Subject.Value)),("right",scope.Right),
                ("category",scope.Category),("submitted",q.SubmittedAtUtc.UtcDateTime)))return false;
        if(!await MatchAsync("""
            SELECT (policy_id=@policy AND revision=@revision AND approval_ref=@approval
                 AND purpose_rule_ref=@purpose AND legal_basis_rule_ref=@legal AND retention_rule_ref=@retention
                 AND valid_from_utc=@from AND valid_until_utc=@until AND withdrawn_at_utc IS NULL
                 AND valid_from_utc<=@now AND valid_until_utc>UTC_TIMESTAMP(6))
            FROM c06_privacy_review_policy WHERE tenant_id=@t AND right_code=@right AND category_code=@category
            ORDER BY revision DESC LIMIT 1 FOR SHARE
            """,ct,("t",tenant),("right",scope.Right),("category",scope.Category),("policy",Key(p.PolicyId)),
                ("revision",p.Revision),("approval",Key(p.ApprovalEvidenceId)),("purpose",Key(p.PurposeRuleId)),
                ("legal",Key(p.LegalBasisRuleId)),("retention",Key(p.RetentionRuleId)),("from",p.FromUtc.UtcDateTime),
                ("until",p.UntilUtc.UtcDateTime),("now",e.NowUtc.UtcDateTime)))return false;
        if(!await MatchAsync("""
            SELECT (basis_id=@basis AND revision=@revision AND policy_id=@policy AND policy_revision=@policyRevision
                 AND (identity_ref<=>@identity) AND (purpose_ref<=>@purpose) AND (legal_ref<=>@legal)
                 AND (retention_ref<=>@retention) AND (hold_ref<=>@hold) AND verification_ref=@verification
                 AND applicability=@applicability AND retention_state=@retentionState
                 AND (retain_until_utc<=>@retainUntil) AND hold_state=@holdState AND evaluated_at_utc=@evaluated)
            FROM c06_privacy_review_basis WHERE tenant_id=@t AND request_id=@q
            ORDER BY revision DESC LIMIT 1 FOR SHARE
            """,ct,("t",tenant),("q",request),("basis",Key(b.BasisId)),("revision",b.Revision),
                ("policy",Key(b.PolicyId)),("policyRevision",b.PolicyRevision),("identity",NullableKey(b.IdentityEvidenceId)),
                ("purpose",NullableKey(b.PurposeEvidenceId)),("legal",NullableKey(b.LegalEvidenceId)),
                ("retention",NullableKey(b.RetentionEvidenceId)),("hold",NullableKey(b.HoldEvidenceId)),
                ("verification",Key(b.VerificationEvidenceId)),("applicability",(int)b.Applicability),
                ("retentionState",(int)b.Retention),("retainUntil",b.RetainUntilUtc is { } until?until.UtcDateTime:DBNull.Value),
                ("holdState",(int)b.Hold),("evaluated",b.EvaluatedAtUtc.UtcDateTime)))return false;

        // Consistent order for two reviewer locks; a deadlock is still a
        // failure and must roll back the caller, never retry a consumed proof.
        var authorities=e.PreviousReviewerAuthority is { } prior
            ?new[]{e.Authority,prior}.OrderBy(x=>x.Reviewer.Value).ToArray():new[]{e.Authority};
        foreach(var authority in authorities)
            if(!await MatchesAuthorityAsync(authority,e.NowUtc,ct))return false;
        return await ReadLatestAsync(scope,ct)==e.Previous;
    }

    private Task<bool> MatchesAuthorityAsync(C06PrivacyReviewerAuthority a,DateTimeOffset now,CancellationToken ct)=>
        MatchAsync("""
            SELECT (r.authority_id=@authority AND r.revision=@revision AND r.authority_ref=@reference
                 AND r.reviewer_membership_id=@membership AND r.account_revision=@accountRevision
                 AND r.membership_revision=@membershipRevision AND r.may_assess=@assess AND r.may_attest=@attest
                 AND r.valid_from_utc=@from AND r.valid_until_utc=@until AND r.revoked_at_utc IS NULL
                 AND r.valid_from_utc<=@now AND r.valid_until_utc>UTC_TIMESTAMP(6)
                 AND m.account_id=r.reviewer_account_id AND m.membership_state=1
                 AND m.approval_revision=r.membership_revision AND m.granted_at_utc<=@now
                 AND m.expires_at_utc>UTC_TIMESTAMP(6) AND ac.account_state=1
                 AND ac.security_revision=r.account_revision AND ac.mailbox_verified_at_utc IS NOT NULL)
            FROM c06_privacy_review_authority r
            JOIN c05_identity_membership m ON m.tenant_id=r.tenant_id AND m.membership_id=r.reviewer_membership_id
            JOIN c05_identity_account ac ON ac.account_id=r.reviewer_account_id
            WHERE r.tenant_id=@t AND r.request_id=@q AND r.reviewer_account_id=@reviewer
            ORDER BY r.revision DESC LIMIT 1 FOR SHARE
            """,ct,("t",Key(a.Scope.Tenant.Value)),("q",Key(a.Scope.RequestId)),("reviewer",Key(a.Reviewer.Value)),
            ("authority",Key(a.AuthorityId)),("revision",a.Revision),("reference",Key(a.AuthorityEvidenceId)),
            ("membership",Key(a.MembershipId)),("accountRevision",a.AccountRevision),
            ("membershipRevision",a.MembershipRevision),("assess",a.MayAssess),("attest",a.MayAttest),
            ("from",a.FromUtc.UtcDateTime),("until",a.UntilUtc.UtcDateTime),("now",now.UtcDateTime));

    internal async Task<C06PrivacyReviewEvent?> ReadLatestAsync(C06PrivacyReviewScope scope,CancellationToken ct)
    {
        RequireTransaction();
        await using var command=Command("""
            SELECT event_id,revision,previous_event_id,command_code,outcome_code,policy_id,policy_revision,
                   basis_id,basis_revision,reviewer_account_id,reviewer_membership_id,authority_id,authority_revision,
                   account_revision,membership_revision,recorded_at_utc
            FROM c06_privacy_review_event WHERE tenant_id=@t AND request_id=@q
            ORDER BY revision DESC LIMIT 1 FOR SHARE
            """,("t",Key(scope.Tenant.Value)),("q",Key(scope.RequestId)));
        await using var rows=await command.ExecuteReaderAsync(ct);
        if(!await rows.ReadAsync(ct))return null;
        return new(scope,Id(rows,0),rows.GetInt64(1),rows.IsDBNull(2)?Guid.Empty:Id(rows,2),
            (C06PrivacyReviewCommand)rows.GetInt32(3),(C06PrivacyReviewOutcome)rows.GetInt32(4),
            Id(rows,5),rows.GetInt64(6),Id(rows,7),rows.GetInt64(8),
            TenantActorId.From(Id(rows,9)),Id(rows,10),Id(rows,11),rows.GetInt64(12),
            rows.GetInt64(13),rows.GetInt64(14),new DateTimeOffset(DateTime.SpecifyKind(rows.GetDateTime(15),DateTimeKind.Utc)));
    }

    // Exact predecessor, not a second "latest" read or a browser assertion.
    internal async Task<C06PrivacyReviewEvent?> ReadExactAsync(C06PrivacyReviewScope scope,long revision,Guid eventId,CancellationToken ct)
    {
        RequireTransaction();
        if(revision<=0||eventId==Guid.Empty)return null;
        await using var command=Command("""
            SELECT event_id,revision,previous_event_id,command_code,outcome_code,policy_id,policy_revision,
                   basis_id,basis_revision,reviewer_account_id,reviewer_membership_id,authority_id,authority_revision,
                   account_revision,membership_revision,recorded_at_utc
            FROM c06_privacy_review_event WHERE tenant_id=@t AND request_id=@q AND revision=@rev AND event_id=@id
            LIMIT 1 FOR SHARE
            """,("t",Key(scope.Tenant.Value)),("q",Key(scope.RequestId)),("rev",revision),("id",Key(eventId)));
        await using var rows=await command.ExecuteReaderAsync(ct);
        if(!await rows.ReadAsync(ct))return null;
        return new(scope,Id(rows,0),rows.GetInt64(1),rows.IsDBNull(2)?Guid.Empty:Id(rows,2),
            (C06PrivacyReviewCommand)rows.GetInt32(3),(C06PrivacyReviewOutcome)rows.GetInt32(4),
            Id(rows,5),rows.GetInt64(6),Id(rows,7),rows.GetInt64(8),
            TenantActorId.From(Id(rows,9)),Id(rows,10),Id(rows,11),rows.GetInt64(12),
            rows.GetInt64(13),rows.GetInt64(14),new DateTimeOffset(DateTime.SpecifyKind(rows.GetDateTime(15),DateTimeKind.Utc)));
    }

    private async Task<bool> MatchAsync(string sql,CancellationToken ct,params (string,object)[] ps)
    {
        await using var command=Command(sql,ps);
        var value=await command.ExecuteScalarAsync(ct);
        return value is not null&&value is not DBNull&&Convert.ToInt32(value)==1;
    }

    private MySqlCommand Command(string sql,params (string,object)[] ps)
    {
        var command=new MySqlCommand(sql,connection,transaction);
        foreach(var (name,value) in ps)command.Parameters.AddWithValue("@"+name,value);
        return command;
    }

    private static byte[] Key(Guid id)=>id.ToByteArray(bigEndian:true);
    private static object NullableKey(Guid id)=>id==Guid.Empty?DBNull.Value:Key(id);
    private static Guid Id(MySqlDataReader rows,int index)=>new(rows.GetFieldValue<byte[]>(index),bigEndian:true);

    // Domain-separated integrity metadata, NOT cryptographic proof of MFA.
    // Immutable referenced versions and exact reviewer context bind the
    // complete intent; never include plaintext reasons, evidence or factors.
    internal static byte[] Digest(C06LockedPrivacyReviewEvidence e,Guid verifiedSessionId,byte[] serverKey)
    {
        using var stream=new MemoryStream();
        using var writer=new BinaryWriter(stream,Encoding.UTF8,leaveOpen:true);
        var i=e.Intent;var identity=e.Identity;
        writer.Write("CRECISOL/C06/privacy-review/intent/v1");
        writer.Write(Key(i.Scope.Tenant.Value));writer.Write(Key(i.Scope.Subject.Value));writer.Write(Key(i.Scope.RequestId));
        writer.Write(i.Scope.Right);writer.Write(i.Scope.Category);
        writer.Write(Key(identity.ActorId.Value));writer.Write(Key(identity.MembershipId));writer.Write(Key(verifiedSessionId));
        writer.Write(identity.SessionRevision);writer.Write(identity.AccountRevision);writer.Write(identity.MembershipRevision);
        writer.Write(identity.HostRevision);writer.Write(identity.TenantCatalogRevision);
        writer.Write((int)i.Command);writer.Write((int)i.Outcome);
        writer.Write(Key(i.PolicyId));writer.Write(i.PolicyRevision);writer.Write(Key(i.BasisId));writer.Write(i.BasisRevision);
        writer.Write(Key(i.AuthorityId));writer.Write(i.AuthorityRevision);
        writer.Write(Key(i.PreviousEventId));writer.Write(i.ExpectedRevision);
        writer.Flush();
        var data=stream.ToArray();
        try{return HMACSHA256.HashData(serverKey,data);}
        finally
        {
            CryptographicOperations.ZeroMemory(data);
            if(stream.TryGetBuffer(out var buffer))CryptographicOperations.ZeroMemory(buffer.AsSpan());
        }
    }
}

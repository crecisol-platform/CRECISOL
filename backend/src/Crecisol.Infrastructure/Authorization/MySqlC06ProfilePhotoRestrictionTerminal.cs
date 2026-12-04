using System.Data;
using System.Security.Cryptography;
using System.Text;
using Crecisol.Domain.Authorization;
using MySqlConnector;

namespace Crecisol.Infrastructure.Authorization;

/// <summary>
/// Internal transaction participant. The caller must resolve and authenticate
/// all live evidence, verify actual TOTP and consume its challenge in this
/// same Serializable transaction, then roll back every failure. No route,
/// privilege, transaction creation, commit, photo payload or legal closure.
/// An exact committed receipt still does not establish enforcement until
/// every optional treatment uses the same tenant/subject locking boundary.
/// </summary>
internal sealed class MySqlC06ProfilePhotoRestrictionTerminal(MySqlConnection connection,MySqlTransaction transaction)
{
    private static byte[] Key(Guid id)=>id.ToByteArray(bigEndian:true);
    private static bool Digest(ReadOnlySpan<byte> value)=>value.Length==32&&value.IndexOfAnyExcept((byte)0)>=0;
    private static bool Separate(ReadOnlySpan<byte> source,ReadOnlySpan<byte> intent)=>
        Digest(source)&&Digest(intent)&&!CryptographicOperations.FixedTimeEquals(source,intent);
    private static bool Scope(C06LockedPrivacyResolutionEvidence e)=>
        e.Intent.Scope.Right=="object"&&e.Intent.Scope.Category=="profile"&&
        e.Intent.Effect==C06PrivacyResolutionEffect.ProcessingRestriction&&
        e.Intent.Handler==C06ProfilePhotoRestrictionPolicy.Handler&&e.Target is not null;
    private static InvalidOperationException Denied()=>new("Exact photo restriction terminal denied.");
    private void RequireTransaction()
    {
        if(connection.State!=ConnectionState.Open||transaction.Connection!=connection||
           transaction.IsolationLevel!=IsolationLevel.Serializable)
            throw new InvalidOperationException("Serializable photo restriction terminal transaction required.");
    }
    private MySqlCommand Command(string sql,params (string Name,object Value)[] parameters)
    {
        var cmd=new MySqlCommand(sql,connection,transaction);
        foreach(var (name,value) in parameters)cmd.Parameters.AddWithValue("@"+name,value);
        return cmd;
    }

    internal async Task<byte[]?> PrepareIntentAsync(C06LockedPrivacyResolutionEvidence? evidence,long keyVersion,
        ReadOnlyMemory<byte> sourceKey,ReadOnlyMemory<byte> intentKey,CancellationToken ct)
    {
        RequireTransaction();
        if(evidence is null||evidence.Proof is not null||keyVersion<=0||!Separate(sourceKey.Span,intentKey.Span)||
           !C06PrivacyResolutionPolicy.CanPrepare(evidence)||!Scope(evidence))return null;
        var scope=evidence.Intent.Scope;
        var locked=await new MySqlC06ProfilePhotoRestrictionState(connection,transaction)
            .ReadLockedAsync(scope.Tenant,scope.Subject,evidence.NowUtc,ct);
        if(locked is null||locked.State.Revision!=0)return null;
        using var verified=await new MySqlC06ProfilePhotoRestrictionSources(connection,transaction)
            .ReadVerifiedAsync(evidence,locked,keyVersion,sourceKey,ct);
        return verified?.ConfirmationIntent(connection,transaction,intentKey.Span,sourceKey.Span,evidence,locked);
    }

    // SQL proof metadata is a second guard, not a TOTP verifier.
    private async Task<bool> HasConsumedProofAsync(C06LockedPrivacyResolutionEvidence e,
        ReadOnlyMemory<byte> challenge,ReadOnlyMemory<byte> intent,ReadOnlyMemory<byte> binding,
        Guid approval,long keyVersion,CancellationToken ct)
    {
        var i=e.Intent;var identity=e.Identity;
        await using var cmd=Command("""
            SELECT c.intent_hmac,c.binding_hmac
            FROM c06_privacy_notice_confirmation c
            JOIN c05_identity_session s ON s.tenant_id=c.tenant_id AND s.session_id=c.session_id
              AND s.account_id=c.resolver_account_id AND s.membership_id=c.resolver_membership_id
            JOIN c05_identity_mfa_factor f ON f.account_id=c.resolver_account_id AND f.factor_id=c.factor_id
            JOIN c06_privacy_resolution_plan p ON p.tenant_id=c.tenant_id AND p.request_id=c.request_id
              AND p.plan_id=c.plan_id AND p.revision=c.plan_revision
            JOIN c06_privacy_profile_photo_restriction_source ps ON ps.tenant_id=p.tenant_id AND ps.request_id=p.request_id
              AND ps.plan_revision=p.revision AND ps.plan_id=p.plan_id AND ps.recorded_at_utc<=c.issued_at_utc
              AND ps.restriction_approval_id=@approval AND ps.commitment_key_version=@keyVersion
            WHERE c.tenant_id=@t AND c.request_id=@q AND c.challenge_hmac=@h
              AND c.resolver_account_id=@actor AND c.resolver_membership_id=@member
              AND c.session_id=@session AND c.session_revision=@sr AND c.account_revision=@ar
              AND c.membership_revision=@mr AND c.plan_id=@plan AND c.plan_revision=@pr
              AND c.authority_id=@authority AND c.authority_revision=@aur
              AND c.recipient_id=@recipient AND c.recipient_revision=@rr
              AND c.attestation_id=@attestation AND c.attestation_revision=@atr
              AND c.expected_revision=@previousRev AND (c.previous_event_id <=> @previous)
              AND c.outcome_code=4 AND c.consumed_at_utc=@now AND c.accepted_step IS NOT NULL
              AND c.expires_at_utc>UTC_TIMESTAMP(6)
              AND s.session_revision=c.session_revision AND s.account_revision=c.account_revision
              AND s.membership_revision=c.membership_revision AND s.revoked_at_utc IS NULL
              AND s.expires_at_utc>UTC_TIMESTAMP(6)
              AND f.factor_state=1 AND f.factor_kind=1 AND f.factor_revision=c.factor_revision
              AND f.revoked_at_utc IS NULL AND f.last_accepted_step=c.accepted_step
              AND p.effect_code=5 AND p.handler_id=UNHEX('7F060011A00140008000000000000004')
              AND p.handler_revision=1 AND p.withdrawn_at_utc IS NULL AND p.valid_until_utc>UTC_TIMESTAMP(6)
              AND NOT EXISTS(SELECT 1 FROM c06_privacy_notice_event n
                WHERE n.tenant_id=c.tenant_id AND n.challenge_hmac=c.challenge_hmac)
            LIMIT 1 FOR SHARE
            """,("t",Key(i.Scope.Tenant.Value)),("q",Key(i.Scope.RequestId)),("h",challenge.ToArray()),
            ("actor",Key(identity.ActorId.Value)),("member",Key(identity.MembershipId)),("session",Key(e.SessionId)),
            ("sr",identity.SessionRevision),("ar",identity.AccountRevision),("mr",identity.MembershipRevision),
            ("plan",Key(i.Plan.Id)),("pr",i.Plan.Revision),("authority",Key(i.Authority.Id)),("aur",i.Authority.Revision),
            ("recipient",Key(i.Recipient.Id)),("rr",i.Recipient.Revision),("attestation",Key(i.Attestation.Id)),
            ("atr",i.Attestation.Revision),("previousRev",i.ExpectedResolutionRevision),
            ("previous",i.PreviousResolutionId==Guid.Empty?DBNull.Value:(object)Key(i.PreviousResolutionId)),
            ("now",e.NowUtc.UtcDateTime),("approval",Key(approval)),("keyVersion",keyVersion));
        await using var row=await cmd.ExecuteReaderAsync(ct);
        if(!await row.ReadAsync(ct))return false;
        var storedIntent=(byte[])row.GetValue(0);var storedBinding=(byte[])row.GetValue(1);
        try{return CryptographicOperations.FixedTimeEquals(storedIntent,intent.Span)&&
            CryptographicOperations.FixedTimeEquals(storedBinding,binding.Span)&&!await row.ReadAsync(ct);}
        finally{CryptographicOperations.ZeroMemory(storedIntent);CryptographicOperations.ZeroMemory(storedBinding);}
    }


    // Audit is closed and content-free. Bind its own generated IDs to the
    // exact proof and source context, without logging hashes or private text.
    private static byte[] AuditCommitment(ReadOnlySpan<byte> key,C06LockedPrivacyResolutionEvidence e,
        Guid auditId,Guid eventId,Guid executionId,Guid publicationId,ReadOnlySpan<byte> challenge,ReadOnlySpan<byte> intent,ReadOnlySpan<byte> binding)
    {
        using var stream=new MemoryStream(256);
        using var writer=new BinaryWriter(stream,Encoding.UTF8,leaveOpen:true);
        writer.Write("CRECISOL/C06/profile-photo-restriction/audit/v1"u8);writer.Write((byte)0);
        foreach(var id in new[]{e.Intent.Scope.Tenant.Value,e.Intent.Scope.Subject.Value,e.Intent.Scope.RequestId,
            e.Identity.ActorId.Value,e.Identity.MembershipId,e.SessionId,auditId,eventId,executionId,publicationId})
            writer.Write(Key(id));
        writer.Write(e.NowUtc.UtcTicks);writer.Write(challenge);writer.Write(intent);writer.Write(binding);writer.Flush();
        var data=stream.ToArray();
        try{return HMACSHA256.HashData(key,data);}
        finally{CryptographicOperations.ZeroMemory(data);if(stream.TryGetBuffer(out var buffer))CryptographicOperations.ZeroMemory(buffer.AsSpan());}
    }


    internal async Task<C06PrivacyResolutionEvent> StageAndPublishAsync(C06LockedPrivacyResolutionEvidence? evidence,
        ReadOnlyMemory<byte> challengeHmac,ReadOnlyMemory<byte> intentHmac,ReadOnlyMemory<byte> bindingHmac,
        long keyVersion,ReadOnlyMemory<byte> sourceKey,ReadOnlyMemory<byte> intentKey,ReadOnlyMemory<byte> auditKey,CancellationToken ct)
    {
        RequireTransaction();
        if(evidence is null||!C06PrivacyResolutionPolicy.CanExecute(evidence)||!Scope(evidence)||
           keyVersion<=0||!Separate(sourceKey.Span,intentKey.Span)||!Digest(auditKey.Span)||
           !Digest(challengeHmac.Span)||!Digest(intentHmac.Span)||!Digest(bindingHmac.Span)||
           CryptographicOperations.FixedTimeEquals(auditKey.Span,sourceKey.Span)||
           CryptographicOperations.FixedTimeEquals(auditKey.Span,intentKey.Span))throw Denied();
        var i=evidence.Intent;var scope=i.Scope;
        var state=new MySqlC06ProfilePhotoRestrictionState(connection,transaction);
        var before=await state.ReadLockedAsync(scope.Tenant,scope.Subject,evidence.NowUtc,ct)??throw Denied();
        if(before.State.Revision!=0)throw Denied();
        using var verified=await new MySqlC06ProfilePhotoRestrictionSources(connection,transaction)
            .ReadVerifiedAsync(evidence,before,keyVersion,sourceKey,ct)??throw Denied();
        var actual=verified.ConfirmationIntent(connection,transaction,intentKey.Span,sourceKey.Span,evidence,before);
        try
        {if(actual is null||!CryptographicOperations.FixedTimeEquals(actual,intentHmac.Span))throw Denied();}
        finally{if(actual is not null)CryptographicOperations.ZeroMemory(actual);}
        var approval=verified.Source.RestrictionApprovalEvidenceId;
        if(!await HasConsumedProofAsync(evidence,challengeHmac,intentHmac,bindingHmac,approval,keyVersion,ct))throw Denied();
        var mutation=C06ProfilePhotoRestrictionPolicy.PlanAfterMfa(evidence,verified.Source,before)??throw Denied();

        // No profile write. The locked unique tenant/subject key is the CAS
        // boundary; competing inserts fail and must roll back the MFA.
        var auditId=Guid.NewGuid();var eventId=Guid.NewGuid();var executionId=Guid.NewGuid();var publicationId=Guid.NewGuid();
        var tenant=Key(scope.Tenant.Value);var request=Key(scope.RequestId);var subject=Key(scope.Subject.Value);
        var now=evidence.NowUtc.UtcDateTime;
        var auditDigest=AuditCommitment(auditKey.Span,evidence,auditId,eventId,executionId,publicationId,
            challengeHmac.Span,intentHmac.Span,bindingHmac.Span);
        try
        {
            await using var auditRow=Command("""
                INSERT INTO c05_identity_audit
                (tenant_id,audit_id,actor_account_id,subject_account_id,action_code,outcome_code,context_hmac,created_at_utc)
                VALUES(@t,@audit,@actor,@subject,'privacy/profile-photo-restriction/effect',1,@context,@now)
                """,("t",tenant),("audit",Key(auditId)),("actor",Key(evidence.Identity.ActorId.Value)),
                ("subject",subject),("context",auditDigest),("now",now));
            if(await auditRow.ExecuteNonQueryAsync(ct)!=1)throw Denied();
        }
        finally{CryptographicOperations.ZeroMemory(auditDigest);}
        await using(var execution=Command("""
            INSERT INTO c06_privacy_profile_photo_restriction_execution
            (tenant_id,request_id,plan_revision,subject_account_id,restriction_approval_id,challenge_hmac,
             execution_id,publication_id,audit_id,restriction_revision,recorded_at_utc)
            VALUES(@t,@q,@pr,@subject,@approval,@h,@execution,@publication,@audit,1,@now)
            """,("t",tenant),("q",request),("pr",i.Plan.Revision),("subject",subject),("approval",Key(approval)),
            ("h",challengeHmac.ToArray()),("execution",Key(executionId)),("publication",Key(publicationId)),
            ("audit",Key(auditId)),("now",now)))
            if(await execution.ExecuteNonQueryAsync(ct)!=1)throw Denied();
        var revision=checked(i.ExpectedResolutionRevision+1);
        await using(var publication=Command("""
            INSERT INTO c06_privacy_notice_event
            (tenant_id,request_id,revision,event_id,previous_revision,previous_event_id,publication_id,
             subject_account_id,attestation_revision,status_code,challenge_hmac,recorded_at_utc,category_execution_id)
            VALUES(@t,@q,@rev,@event,@previousRev,@previous,@publication,@subject,@attestation,4,@h,@now,@execution)
            """,("t",tenant),("q",request),("rev",revision),("event",Key(eventId)),
            ("previousRev",revision==1?DBNull.Value:(object)i.ExpectedResolutionRevision),
            ("previous",i.PreviousResolutionId==Guid.Empty?DBNull.Value:(object)Key(i.PreviousResolutionId)),
            ("publication",Key(publicationId)),("subject",subject),("attestation",i.Attestation.Revision),
            ("h",challengeHmac.ToArray()),("now",now),("execution",Key(executionId))))
            if(await publication.ExecuteNonQueryAsync(ct)!=1)throw Denied();

        // Only the actual stored publication and state can produce a receipt.
        await using(var readback=Command("""
            SELECT n.event_id FROM c06_privacy_notice_event n
            JOIN c06_privacy_profile_photo_restriction_execution x ON x.tenant_id=n.tenant_id
              AND x.request_id=n.request_id AND x.subject_account_id=n.subject_account_id
              AND x.execution_id=n.category_execution_id AND x.publication_id=n.publication_id
              AND x.challenge_hmac=n.challenge_hmac
            WHERE n.tenant_id=@t AND n.request_id=@q AND n.revision=@rev AND n.event_id=@event
              AND n.publication_id=@publication AND n.category_execution_id=@execution
              AND n.subject_account_id=@subject AND n.status_code=4 AND n.recorded_at_utc=@now
              AND n.attestation_revision=@attestation AND n.challenge_hmac=@h
              AND x.audit_id=@audit AND x.plan_revision=@pr AND x.restriction_approval_id=@approval
              AND x.restriction_revision=1 AND x.recorded_at_utc=@now
            LIMIT 1 FOR SHARE
            """,("t",tenant),("q",request),("rev",revision),("event",Key(eventId)),
            ("publication",Key(publicationId)),("execution",Key(executionId)),("subject",subject),("now",now),
            ("attestation",i.Attestation.Revision),("h",challengeHmac.ToArray()),("audit",Key(auditId)),
            ("pr",i.Plan.Revision),("approval",Key(approval))))
        {
            var stored=await readback.ExecuteScalarAsync(ct);
            if(stored is not byte[] id||!id.AsSpan().SequenceEqual(Key(eventId)))throw Denied();
        }
        var after=await state.ReadLockedAsync(scope.Tenant,scope.Subject,evidence.NowUtc,ct);
        if(!C06ProfilePhotoRestrictionPolicy.MatchesApplied(evidence,verified.Source,before,mutation,after))throw Denied();
        return C06PrivacyResolutionPolicy.Decide(evidence with
        {Execution=new(i,publicationId,executionId,evidence.NowUtc,true,true,true)},eventId)??throw Denied();
    }
}

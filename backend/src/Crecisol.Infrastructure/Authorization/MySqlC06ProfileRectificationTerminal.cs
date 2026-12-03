using System.Data;
using System.Security.Cryptography;
using System.Text;
using Crecisol.Domain.Authorization;
using MySqlConnector;

namespace Crecisol.Infrastructure.Authorization;

/// <summary>
/// Closed terminal for a single exact profile rectification. The caller must
/// independently load live evidence, verify the real TOTP and consume its
/// challenge in this very same Serializable transaction. No HTTP, DI,
/// grants, quota bypass, new transaction or commit. Every denial throws:
/// the caller must roll back proof, CAS, audit, execution and publication.
/// SQL metadata alone does not authenticate a TOTP or legal disposition.
/// </summary>
internal sealed class MySqlC06ProfileRectificationTerminal(MySqlConnection connection,MySqlTransaction transaction,
    Func<byte[],string,byte[]> protect,Func<byte[],string,byte[]> unprotect)
{
    private static byte[] Key(Guid id)=>id.ToByteArray(bigEndian:true);
    private static bool Digest(ReadOnlySpan<byte> value)=>value.Length==32&&value.IndexOfAnyExcept((byte)0)>=0;
    private static InvalidOperationException Denied()=>new("Exact rectification terminal denied.");

    private MySqlCommand Command(string sql,params (string Name,object Value)[] parameters)
    {
        var cmd=new MySqlCommand(sql,connection,transaction);
        foreach(var (name,value) in parameters)cmd.Parameters.AddWithValue("@"+name,value);
        return cmd;
    }

    // Exact database receipt from the already consumed, version-bound
    // challenge. Independently reconstructed intent and factor bindings are
    // supplied by the trusted caller, never browser fields.
    // The caller already holds exclusive locks on session/factor/confirmation
    // and consumed the proof in this same transaction. A shared locking read
    // keeps joined read-only plan evidence stable without requiring UPDATE or
    // DELETE privileges on authority-owned tables (MySQL 8.4).
    private async Task<bool> HasConsumedProofAsync(C06LockedPrivacyResolutionEvidence e,
        ReadOnlyMemory<byte> challenge,ReadOnlyMemory<byte> intent,ReadOnlyMemory<byte> binding,CancellationToken ct)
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
              AND p.effect_code=3 AND p.withdrawn_at_utc IS NULL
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
            ("now",e.NowUtc.UtcDateTime));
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
        Guid auditId,Guid eventId,Guid executionId,Guid publicationId,ReadOnlySpan<byte> intent,ReadOnlySpan<byte> binding)
    {
        using var stream=new MemoryStream(256);
        using var writer=new BinaryWriter(stream,Encoding.UTF8,leaveOpen:true);
        writer.Write("CRECISOL/C06/profile-rectification/audit/v1"u8);writer.Write((byte)0);
        foreach(var id in new[]{e.Intent.Scope.Tenant.Value,e.Intent.Scope.Subject.Value,e.Intent.Scope.RequestId,
            e.Identity.ActorId.Value,e.Identity.MembershipId,e.SessionId,auditId,eventId,executionId,publicationId})
            writer.Write(Key(id));
        writer.Write(e.NowUtc.UtcTicks);writer.Write(intent);writer.Write(binding);writer.Flush();
        var data=stream.ToArray();
        try{return HMACSHA256.HashData(key,data);}
        finally{CryptographicOperations.ZeroMemory(data);if(stream.TryGetBuffer(out var buffer))CryptographicOperations.ZeroMemory(buffer.AsSpan());}
    }

    internal async Task<C06PrivacyResolutionEvent> StageAndPublishAsync(C06LockedPrivacyResolutionEvidence? evidence,
        ReadOnlyMemory<byte> challengeHmac,ReadOnlyMemory<byte> intentHmac,ReadOnlyMemory<byte> bindingHmac,
        long commitmentKeyVersion,ReadOnlyMemory<byte> commitmentKey,long replacementKeyVersion,
        ReadOnlyMemory<byte> replacementKey,ReadOnlyMemory<byte> intentKey,ReadOnlyMemory<byte> auditKey,CancellationToken ct)
    {
        if(connection.State!=ConnectionState.Open||transaction.Connection!=connection||
           transaction.IsolationLevel!=IsolationLevel.Serializable)
            throw new InvalidOperationException("Serializable rectification terminal transaction required.");
        if(evidence is null||!C06PrivacyResolutionPolicy.CanExecute(evidence)||evidence.Target is null||
           evidence.Intent.Effect!=C06PrivacyResolutionEffect.CategoryRectification||
           evidence.Intent.Handler!=C06ProfileRectificationPolicy.Handler||
           !C06ProfileRectificationPolicy.CanOverwriteWithoutPreservation(evidence.Basis,evidence.NowUtc)||
           !Digest(challengeHmac.Span)||!Digest(intentHmac.Span)||!Digest(bindingHmac.Span)||
           !Digest(commitmentKey.Span)||!Digest(replacementKey.Span)||!Digest(intentKey.Span)||!Digest(auditKey.Span)||
           commitmentKeyVersion<=0||replacementKeyVersion<=0||
           CryptographicOperations.FixedTimeEquals(auditKey.Span,commitmentKey.Span)||
           CryptographicOperations.FixedTimeEquals(auditKey.Span,replacementKey.Span)||
           CryptographicOperations.FixedTimeEquals(auditKey.Span,intentKey.Span)||
           CryptographicOperations.FixedTimeEquals(intentKey.Span,commitmentKey.Span)||
           CryptographicOperations.FixedTimeEquals(intentKey.Span,replacementKey.Span)||
           CryptographicOperations.FixedTimeEquals(commitmentKey.Span,replacementKey.Span))throw Denied();
        var i=evidence.Intent;var scope=i.Scope;
        if(!await new MySqlC06PrivacyResolutionSources(connection,transaction).MatchesCurrentAsync(scope,
            evidence.Plan,evidence.Authority,evidence.Recipient,evidence.Target,evidence.NowUtc,ct)||
           !await HasConsumedProofAsync(evidence,challengeHmac,intentHmac,bindingHmac,ct))throw Denied();
        var source=await new MySqlC06ProfileRectificationSources(connection,transaction)
            .ReadExactAsync(scope,evidence.Plan,evidence.Target,evidence.NowUtc,ct);
        if(source is null)throw Denied();
        if(!await new MySqlC06ProfileRectificationWriter(connection,transaction,protect,unprotect)
            .StageAfterMfaAsync(evidence,commitmentKeyVersion,commitmentKey,replacementKeyVersion,replacementKey,
                intentKey,intentHmac,ct))throw Denied();

        // The writer has independently decoded and re-read the exact applied
        // mutation. From this point any failure must rollback the prior CAS
        // and the real consumed MFA, not return a normal denied result.
        var auditId=Guid.NewGuid();var eventId=Guid.NewGuid();
        var executionId=Guid.NewGuid();var publicationId=Guid.NewGuid();
        var tenant=Key(scope.Tenant.Value);var request=Key(scope.RequestId);var subject=Key(scope.Subject.Value);
        var now=evidence.NowUtc.UtcDateTime;
        var auditDigest=AuditCommitment(auditKey.Span,evidence,auditId,eventId,executionId,publicationId,
            intentHmac.Span,bindingHmac.Span);
        try
        {
            await using var audit=Command("""
                INSERT INTO c05_identity_audit
                (tenant_id,audit_id,actor_account_id,subject_account_id,action_code,outcome_code,context_hmac,created_at_utc)
                VALUES(@t,@audit,@actor,@subject,'privacy/profile-rectification/effect',1,@context,@now)
                """,("t",tenant),("audit",Key(auditId)),("actor",Key(evidence.Identity.ActorId.Value)),
                ("subject",subject),("context",auditDigest),("now",now));
            if(await audit.ExecuteNonQueryAsync(ct)!=1)throw Denied();
        }
        finally{CryptographicOperations.ZeroMemory(auditDigest);}
        await using(var execution=Command("""
            INSERT INTO c06_privacy_profile_rectification_execution
            (tenant_id,request_id,plan_revision,subject_account_id,replacement_evidence_id,
             challenge_hmac,execution_id,publication_id,audit_id,after_cipher_sha256,recorded_at_utc)
            SELECT @t,@q,@pr,@subject,@replacement,@h,@execution,@publication,@audit,
              UNHEX(SHA2(pf.protected_profile,256)),@now
            FROM c05_identity_scoped_profile pf
            WHERE pf.tenant_id=@t AND pf.account_id=@subject AND pf.updated_at_utc=@now
            """,("t",tenant),("q",request),("pr",i.Plan.Revision),("subject",subject),
            ("replacement",Key(source.Binding.ReplacementEvidenceId)),("h",challengeHmac.ToArray()),
            ("execution",Key(executionId)),("publication",Key(publicationId)),("audit",Key(auditId)),("now",now)))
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
        // Independently read the stored event, proof, execution, audit and
        // actual current ciphertext version, using exact generated IDs.
        await using(var readback=Command("""
            SELECT n.event_id FROM c06_privacy_notice_event n
            JOIN c06_privacy_profile_rectification_execution x ON x.tenant_id=n.tenant_id
              AND x.request_id=n.request_id AND x.execution_id=n.category_execution_id
              AND x.publication_id=n.publication_id AND x.challenge_hmac=n.challenge_hmac
            JOIN c06_privacy_notice_confirmation c ON c.tenant_id=n.tenant_id
              AND c.challenge_hmac=n.challenge_hmac AND c.request_id=n.request_id
            JOIN c05_identity_audit au ON au.tenant_id=x.tenant_id AND au.audit_id=x.audit_id
              AND au.actor_account_id=c.resolver_account_id AND au.subject_account_id=n.subject_account_id
            JOIN c05_identity_scoped_profile pf ON pf.tenant_id=n.tenant_id AND pf.account_id=n.subject_account_id
            WHERE n.tenant_id=@t AND n.request_id=@q AND n.revision=@rev AND n.event_id=@event
              AND n.publication_id=@publication AND n.category_execution_id=@execution
              AND n.subject_account_id=@subject AND n.status_code=4 AND n.recorded_at_utc=@now
              AND n.attestation_revision=@attestation AND n.challenge_hmac=@h
              AND x.audit_id=@audit AND x.plan_revision=@pr AND x.subject_account_id=n.subject_account_id
              AND x.replacement_evidence_id=@replacement AND x.recorded_at_utc=@now
              AND c.consumed_at_utc=@now AND c.accepted_step IS NOT NULL AND c.plan_revision=x.plan_revision
              AND au.action_code='privacy/profile-rectification/effect' AND au.outcome_code=1 AND au.created_at_utc=@now
              AND pf.updated_at_utc=@now AND x.after_cipher_sha256=UNHEX(SHA2(pf.protected_profile,256))
            LIMIT 1 FOR SHARE
            """,("t",tenant),("q",request),("rev",revision),("event",Key(eventId)),
            ("publication",Key(publicationId)),("execution",Key(executionId)),("subject",subject),
            ("now",now),("attestation",i.Attestation.Revision),("h",challengeHmac.ToArray()),
            ("audit",Key(auditId)),("pr",i.Plan.Revision),("replacement",Key(source.Binding.ReplacementEvidenceId))))
        {
            var stored=await readback.ExecuteScalarAsync(ct);
            if(stored is not byte[] id||!id.AsSpan().SequenceEqual(Key(eventId)))throw Denied();
        }
        return C06PrivacyResolutionPolicy.Decide(evidence with
        {Execution=new(i,publicationId,executionId,evidence.NowUtc,true,true,true)},eventId)??throw Denied();
    }
}

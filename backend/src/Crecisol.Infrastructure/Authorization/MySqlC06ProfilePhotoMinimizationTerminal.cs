using System.Data;
using System.Security.Cryptography;
using System.Text;
using Crecisol.Domain.Authorization;
using MySqlConnector;

namespace Crecisol.Infrastructure.Authorization;

/// <summary>
/// Closed terminal for exact optional profile photo minimization. The caller must
/// independently load live evidence, verify the real TOTP and consume its
/// challenge in this very same Serializable transaction. No HTTP, DI,
/// grants, quota bypass, new transaction or commit. Every denial throws:
/// the caller must roll back proof, CAS, audit, execution and publication.
/// SQL metadata alone does not authenticate a TOTP or legal disposition.
/// </summary>
internal sealed class MySqlC06ProfilePhotoMinimizationTerminal(MySqlConnection connection,MySqlTransaction transaction)
{
    private static byte[] Key(Guid id)=>id.ToByteArray(bigEndian:true);
    private static bool Digest(ReadOnlySpan<byte> value)=>value.Length==32&&value.IndexOfAnyExcept((byte)0)>=0;
    private static InvalidOperationException Denied()=>new("Exact photo minimization terminal denied.");

    private MySqlCommand Command(string sql,params (string Name,object Value)[] parameters)
    {
        var cmd=new MySqlCommand(sql,connection,transaction);
        foreach(var (name,value) in parameters)cmd.Parameters.AddWithValue("@"+name,value);
        return cmd;
    }

    // Audit is closed and content-free. Bind its own generated IDs to the
    // exact proof and source context, without logging hashes or private text.
    private static byte[] AuditCommitment(ReadOnlySpan<byte> key,C06LockedPrivacyResolutionEvidence e,
        Guid auditId,Guid eventId,Guid executionId,Guid publicationId,ReadOnlySpan<byte> intent,ReadOnlySpan<byte> binding)
    {
        using var stream=new MemoryStream(256);
        using var writer=new BinaryWriter(stream,Encoding.UTF8,leaveOpen:true);
        writer.Write("CRECISOL/C06/profile-photo-minimization/audit/v1"u8);writer.Write((byte)0);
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
        long keyVersion,ReadOnlyMemory<byte> sourceKey,ReadOnlyMemory<byte> intentKey,ReadOnlyMemory<byte> auditKey,CancellationToken ct)
    {
        if(connection.State!=ConnectionState.Open||transaction.Connection!=connection||
           transaction.IsolationLevel!=IsolationLevel.Serializable)
            throw new InvalidOperationException("Serializable photo minimization terminal transaction required.");
        if(evidence is null||!C06PrivacyResolutionPolicy.CanExecute(evidence)||evidence.Target is null||
           evidence.Intent.Effect!=C06PrivacyResolutionEffect.CategoryMinimization||
           evidence.Intent.Handler!=C06ProfilePhotoMinimizationPolicy.Handler||
           evidence.Intent.Scope.Right!="erase"||evidence.Intent.Scope.Category!="profile"||
           !Digest(challengeHmac.Span)||!Digest(intentHmac.Span)||!Digest(bindingHmac.Span)||
           !Digest(sourceKey.Span)||!Digest(intentKey.Span)||!Digest(auditKey.Span)||keyVersion<=0||
           CryptographicOperations.FixedTimeEquals(auditKey.Span,sourceKey.Span)||
           CryptographicOperations.FixedTimeEquals(auditKey.Span,intentKey.Span)||
           CryptographicOperations.FixedTimeEquals(intentKey.Span,sourceKey.Span))throw Denied();
        var i=evidence.Intent;var scope=i.Scope;
        // The writer independently locks live sources, rechecks the persisted
        // consumed proof and exact before bytes, then stages and re-reads CAS.
        var staged=await new MySqlC06ProfilePhotoMinimizationWriter(connection,transaction)
            .StageAfterMfaAsync(evidence,challengeHmac,intentHmac,bindingHmac,keyVersion,sourceKey,intentKey,ct);

        // The writer has independently authenticated and re-read the exact applied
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
                VALUES(@t,@audit,@actor,@subject,'privacy/profile-photo-minimization/effect',1,@context,@now)
                """,("t",tenant),("audit",Key(auditId)),("actor",Key(evidence.Identity.ActorId.Value)),
                ("subject",subject),("context",auditDigest),("now",now));
            if(await audit.ExecuteNonQueryAsync(ct)!=1)throw Denied();
        }
        finally{CryptographicOperations.ZeroMemory(auditDigest);}
        await using(var execution=Command("""
            INSERT INTO c06_privacy_profile_photo_minimization_execution
            (tenant_id,request_id,plan_revision,subject_account_id,photo_removal_evidence_id,
             challenge_hmac,execution_id,publication_id,audit_id,after_cipher_sha256,after_profile_commitment,recorded_at_utc)
            SELECT @t,@q,@pr,@subject,@removal,@h,@execution,@publication,@audit,
              UNHEX(@cipher),UNHEX(@profile),@now
            FROM c05_identity_scoped_profile pf
            JOIN c06_privacy_profile_photo_minimization_source ps ON ps.tenant_id=pf.tenant_id AND ps.subject_account_id=pf.account_id
              AND ps.request_id=@q AND ps.plan_revision=@pr AND ps.photo_removal_evidence_id=@removal
            WHERE pf.tenant_id=@t AND pf.account_id=@subject AND pf.updated_at_utc=@now
              AND pf.photo_state=0 AND pf.photo_png IS NULL
              AND UNHEX(@cipher)=UNHEX(SHA2(pf.protected_profile,256)) AND UNHEX(@profile)=ps.profile_commitment
            """,("t",tenant),("q",request),("pr",i.Plan.Revision),("subject",subject),
            ("removal",Key(staged.RemovalEvidenceId)),("cipher",staged.AfterCipherSha256),("profile",staged.AfterProfileCommitment),("h",challengeHmac.ToArray()),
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
            JOIN c06_privacy_profile_photo_minimization_execution x ON x.tenant_id=n.tenant_id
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
              AND x.photo_removal_evidence_id=@removal AND x.recorded_at_utc=@now
              AND x.after_profile_commitment=UNHEX(@profile) AND x.after_cipher_sha256=UNHEX(@cipher)
              AND c.consumed_at_utc=@now AND c.accepted_step IS NOT NULL AND c.plan_revision=x.plan_revision
              AND au.action_code='privacy/profile-photo-minimization/effect' AND au.outcome_code=1 AND au.created_at_utc=@now
              AND pf.updated_at_utc=@now AND pf.photo_state=0 AND pf.photo_png IS NULL
              AND x.after_cipher_sha256=UNHEX(SHA2(pf.protected_profile,256))
            LIMIT 1 FOR SHARE
            """,("t",tenant),("q",request),("rev",revision),("event",Key(eventId)),
            ("publication",Key(publicationId)),("execution",Key(executionId)),("subject",subject),
            ("now",now),("attestation",i.Attestation.Revision),("h",challengeHmac.ToArray()),
            ("audit",Key(auditId)),("pr",i.Plan.Revision),("removal",Key(staged.RemovalEvidenceId)),("cipher",staged.AfterCipherSha256),("profile",staged.AfterProfileCommitment)))
        {
            var stored=await readback.ExecuteScalarAsync(ct);
            if(stored is not byte[] id||!id.AsSpan().SequenceEqual(Key(eventId)))throw Denied();
        }
        return C06PrivacyResolutionPolicy.Decide(evidence with
        {Execution=new(i,publicationId,executionId,evidence.NowUtc,true,true,true)},eventId)??throw Denied();
    }
}

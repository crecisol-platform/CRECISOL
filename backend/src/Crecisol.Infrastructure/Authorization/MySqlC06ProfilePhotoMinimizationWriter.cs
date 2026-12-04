using System.Data;
using System.Security.Cryptography;
using Crecisol.Domain.Authorization;
using MySqlConnector;

namespace Crecisol.Infrastructure.Authorization;

/// <summary>
/// Internal staged photo-only CAS. No route, DI registration, privileges,
/// transaction creation or commit. The future terminal MUST atomically
/// append the verified effect, audit and subject publication after this
/// stage; any failure must roll back the whole consumed-MFA transaction.
/// Neither the returned source reference nor a successful stage is a receipt.
/// </summary>
internal sealed class MySqlC06ProfilePhotoMinimizationWriter(MySqlConnection connection,MySqlTransaction transaction)
{
    private sealed record LockedRow(byte[] ProtectedProfile,DateTimeOffset Updated,int PhotoState,byte[] Photo):IDisposable
    {
        public void Dispose(){CryptographicOperations.ZeroMemory(ProtectedProfile);CryptographicOperations.ZeroMemory(Photo);}
        public override string ToString()=>"LockedRow[redacted]";
    }
    private static byte[] Key(Guid id)=>id.ToByteArray(bigEndian:true);
    private static bool Digest(ReadOnlySpan<byte> value)=>value.Length==32&&value.IndexOfAnyExcept((byte)0)>=0;
    private static InvalidOperationException Denied()=>new("Exact photo minimization stage denied.");
    private void RequireTransaction()
    {
        if(connection.State!=ConnectionState.Open||transaction.Connection!=connection||
           transaction.IsolationLevel!=IsolationLevel.Serializable)
            throw new InvalidOperationException("Serializable photo minimization writer transaction required.");
    }
    private MySqlCommand Command(string sql,params (string Name,object Value)[] args)
    {
        var cmd=new MySqlCommand(sql,connection,transaction);
        foreach(var (name,value) in args)cmd.Parameters.AddWithValue("@"+name,value);
        return cmd;
    }
    private async Task<LockedRow?> ReadLockedAsync(C06PrivacyReviewScope scope,CancellationToken ct)
    {
        await using var cmd=Command("""
            SELECT protected_profile,updated_at_utc,photo_state,photo_png
            FROM c05_identity_scoped_profile
            WHERE tenant_id=@t AND account_id=@a FOR UPDATE
            """,("t",Key(scope.Tenant.Value)),("a",Key(scope.Subject.Value)));
        await using var row=await cmd.ExecuteReaderAsync(ct);
        if(!await row.ReadAsync(ct))return null;
        var profile=(byte[])row.GetValue(0);
        var updated=new DateTimeOffset(DateTime.SpecifyKind(row.GetDateTime(1),DateTimeKind.Utc));
        var state=Convert.ToInt32(row.GetValue(2));bool absent=row.IsDBNull(3);
        var photo=absent?Array.Empty<byte>():(byte[])row.GetValue(3);
        if(await row.ReadAsync(ct)||profile.Length is <29 or >2048||
           (state==0?!absent:state!=2||absent||photo.Length is <1 or >24576))
        {CryptographicOperations.ZeroMemory(profile);CryptographicOperations.ZeroMemory(photo);return null;}
        return new(profile,updated,state,photo);
    }
    private static bool Separate(ReadOnlySpan<byte> sourceKey,ReadOnlySpan<byte> intentKey)=>
        Digest(sourceKey)&&Digest(intentKey)&&!CryptographicOperations.FixedTimeEquals(sourceKey,intentKey);
    private static bool Scope(C06LockedPrivacyResolutionEvidence e)=>
        e.Intent.Effect==C06PrivacyResolutionEffect.CategoryMinimization&&e.Intent.Handler==C06ProfilePhotoMinimizationPolicy.Handler&&
        e.Intent.Scope.Right=="erase"&&e.Intent.Scope.Category=="profile"&&e.Target is not null;
    private async Task<bool> CurrentAsync(C06LockedPrivacyResolutionEvidence e,CancellationToken ct)=>
        await new MySqlC06PrivacyResolutionSources(connection,transaction)
            .MatchesCurrentAsync(e.Intent.Scope,e.Plan,e.Authority,e.Recipient,e.Target,e.NowUtc,ct);
    private C06ProfilePhotoMinimizationSnapshot? Snapshot(C06LockedPrivacyResolutionEvidence e,LockedRow row,
        long keyVersion,ReadOnlyMemory<byte> sourceKey)=>
        C06ProfilePhotoMinimizationCommitment.Snapshot(sourceKey.Span,keyVersion,e.Intent.Scope,row.Updated,
            row.PhotoState,row.ProtectedProfile,row.Photo);

    internal async Task<byte[]?> PrepareIntentAsync(C06LockedPrivacyResolutionEvidence? evidence,long keyVersion,
        ReadOnlyMemory<byte> sourceKey,ReadOnlyMemory<byte> intentKey,CancellationToken ct)
    {
        RequireTransaction();
        if(evidence is null||evidence.Proof is not null||keyVersion<=0||!Separate(sourceKey.Span,intentKey.Span)||
           !C06PrivacyResolutionPolicy.CanPrepare(evidence)||!Scope(evidence)||!await CurrentAsync(evidence,ct))return null;
        using var old=await ReadLockedAsync(evidence.Intent.Scope,ct);
        if(old is null||old.PhotoState!=2)return null;
        var before=Snapshot(evidence,old,keyVersion,sourceKey);
        if(before is null)return null;
        var verified=await new MySqlC06ProfilePhotoMinimizationSources(connection,transaction)
            .ReadVerifiedAsync(evidence,before,keyVersion,sourceKey,ct);
        return verified?.ConfirmationIntent(intentKey.Span,sourceKey.Span,evidence,before);
    }

    // Verify the exact consumed DB proof, not merely a domain proof object.
    // FOR SHARE retains locks without requiring UPDATE on authority tables.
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
            JOIN c06_privacy_profile_photo_minimization_source ps ON ps.tenant_id=p.tenant_id AND ps.request_id=p.request_id
              AND ps.plan_revision=p.revision AND ps.plan_id=p.plan_id AND ps.recorded_at_utc<=c.issued_at_utc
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
              AND p.effect_code=4 AND p.handler_id=UNHEX('7F060011A00140008000000000000003')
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
            ("now",e.NowUtc.UtcDateTime));
        await using var row=await cmd.ExecuteReaderAsync(ct);
        if(!await row.ReadAsync(ct))return false;
        var storedIntent=(byte[])row.GetValue(0);var storedBinding=(byte[])row.GetValue(1);
        try{return CryptographicOperations.FixedTimeEquals(storedIntent,intent.Span)&&
            CryptographicOperations.FixedTimeEquals(storedBinding,binding.Span)&&!await row.ReadAsync(ct);}
        finally{CryptographicOperations.ZeroMemory(storedIntent);CryptographicOperations.ZeroMemory(storedBinding);}
    }

    internal sealed record StagedEffect(Guid RemovalEvidenceId,string AfterProfileCommitment,string AfterCipherSha256)
    {public override string ToString()=>"StagedEffect[redacted;not_a_receipt]";}

    internal async Task<StagedEffect> StageAfterMfaAsync(C06LockedPrivacyResolutionEvidence? evidence,
        ReadOnlyMemory<byte> challengeHmac,ReadOnlyMemory<byte> intentHmac,ReadOnlyMemory<byte> bindingHmac,
        long keyVersion,ReadOnlyMemory<byte> sourceKey,ReadOnlyMemory<byte> intentKey,CancellationToken ct)
    {
        RequireTransaction();
        if(evidence is null||!C06PrivacyResolutionPolicy.CanExecute(evidence)||!Scope(evidence)||
           keyVersion<=0||!Separate(sourceKey.Span,intentKey.Span)||!Digest(challengeHmac.Span)||
           !Digest(intentHmac.Span)||!Digest(bindingHmac.Span)||!await CurrentAsync(evidence,ct))throw Denied();
        var scope=evidence.Intent.Scope;
        using var old=await ReadLockedAsync(scope,ct);
        if(old is null||old.PhotoState!=2)throw Denied();
        var before=Snapshot(evidence,old,keyVersion,sourceKey)??throw Denied();
        var verified=await new MySqlC06ProfilePhotoMinimizationSources(connection,transaction)
            .ReadVerifiedAsync(evidence,before,keyVersion,sourceKey,ct)??throw Denied();
        var actual=verified.ConfirmationIntent(intentKey.Span,sourceKey.Span,evidence,before);
        try
        {if(actual is null||!CryptographicOperations.FixedTimeEquals(actual,intentHmac.Span))throw Denied();}
        finally{if(actual is not null)CryptographicOperations.ZeroMemory(actual);}
        if(!await HasConsumedProofAsync(evidence,challengeHmac,intentHmac,bindingHmac,ct))throw Denied();
        var mutation=C06ProfilePhotoMinimizationPolicy.PlanAfterMfa(evidence,verified.Source,before)??throw Denied();
        // Exact old version and bytes, scoped by BOTH tenant and subject.
        // Never rewrite the protected profile envelope, accounts or history.
        await using var cas=Command("""
            UPDATE c05_identity_scoped_profile
            SET photo_state=0,photo_png=NULL,updated_at_utc=@now
            WHERE tenant_id=@t AND account_id=@a
              AND updated_at_utc=@oldtime AND protected_profile=@old
              AND photo_state=2 AND photo_png=@photo
            """,("now",evidence.NowUtc.UtcDateTime),("t",Key(scope.Tenant.Value)),("a",Key(scope.Subject.Value)),
            ("oldtime",old.Updated.UtcDateTime),("old",old.ProtectedProfile),("photo",old.Photo));
        if(await cas.ExecuteNonQueryAsync(ct)!=1)throw Denied();
        // From this point every failure is an exception requiring outer rollback.
        using var observed=await ReadLockedAsync(scope,ct);
        if(observed is null||observed.PhotoState!=0||observed.Photo.Length!=0||
           !CryptographicOperations.FixedTimeEquals(observed.ProtectedProfile,old.ProtectedProfile))throw Denied();
        var after=Snapshot(evidence,observed,keyVersion,sourceKey);
        if(!C06ProfilePhotoMinimizationPolicy.MatchesApplied(evidence,verified.Source,before,mutation,after))throw Denied();
        var cipherDigest=SHA256.HashData(observed.ProtectedProfile);
        try{return new(verified.Source.PhotoRemovalEvidenceId,after!.ProtectedProfileCommitment,Convert.ToHexString(cipherDigest));}
        finally{CryptographicOperations.ZeroMemory(cipherDigest);}
    }
}

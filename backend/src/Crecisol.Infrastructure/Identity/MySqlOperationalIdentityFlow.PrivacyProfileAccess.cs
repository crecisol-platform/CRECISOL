using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Crecisol.Application.Identity;
using Crecisol.Domain.Authorization;

namespace Crecisol.Infrastructure.Identity;

public sealed partial class MySqlOperationalIdentityFlow
{
    private static readonly Guid ProfileAccessHandler=Guid.ParseExact("7f060011-a001-4000-8000-000000000001","D");
    // HMAC of the exact protected profile, canonical photo, scope and target.
    // No content is copied into the publication ledger.
    private byte[] ProfileAccessCommitment(C06PrivacyReviewScope scope,C06PrivacyVersionRef target,
        Dictionary<string,object> row)
    {
        using var stream=new MemoryStream();using var writer=new BinaryWriter(stream,Encoding.UTF8,true);
        writer.Write("CRECISOL/C06/profile-access-target/v1");
        writer.Write(scope.Tenant.Value.ToByteArray(true));writer.Write(scope.Subject.Value.ToByteArray(true));
        writer.Write(scope.RequestId.ToByteArray(true));writer.Write(target.Id.ToByteArray(true));writer.Write(target.Revision);
        writer.Write(Utc(row,"updated_at_utc").UtcDateTime.Ticks);
        var encrypted=Bytes(row,"protected_profile");
        writer.Write(encrypted.Length);writer.Write(encrypted);writer.Write(Number(row,"photo_state"));
        var photo=row["photo_png"] is DBNull?Array.Empty<byte>():Bytes(row,"photo_png");
        writer.Write(photo.Length);writer.Write(photo);writer.Flush();
        var data=stream.ToArray();
        try{return HMACSHA256.HashData(tokenKey,data);}
        finally{CryptographicOperations.ZeroMemory(data);if(stream.TryGetBuffer(out var buffer))CryptographicOperations.ZeroMemory(buffer.AsSpan());}
    }

    private async Task<Dictionary<string,object>?> ReadExactProfileTarget(Unit u,C06PrivacyReviewScope scope,
        C06PrivacyVersionRef target,DateTimeOffset now)
    {
        if(scope.Right!="access"||scope.Category!="profile"||target.Id==Guid.Empty||target.Revision<=0)return null;
        var row=await u.One("""
            SELECT rt.verification_ref,pa.profile_commitment,pf.updated_at_utc,pf.protected_profile,pf.photo_state,pf.photo_png
            FROM c06_privacy_resolution_target rt
            JOIN c06_privacy_profile_access_target pa ON pa.tenant_id=rt.tenant_id AND pa.request_id=rt.request_id
              AND pa.target_revision=rt.revision AND pa.target_id=rt.target_id AND pa.verification_ref=rt.verification_ref
            JOIN c06_privacy_request q ON q.tenant_id=rt.tenant_id AND q.request_id=rt.request_id
              AND q.account_id=rt.subject_account_id AND q.account_id=pa.subject_account_id
            JOIN c05_identity_scoped_profile pf ON pf.tenant_id=pa.tenant_id AND pf.account_id=pa.subject_account_id
            WHERE rt.tenant_id=@t AND rt.request_id=@q AND rt.subject_account_id=@subject
              AND q.right_code='access' AND q.category_code='profile' AND q.identity_state='mfa-verified'
              AND rt.target_id=@target AND rt.revision=@rev AND rt.handler_id=@handler AND rt.handler_revision=1
              AND rt.withdrawn_at_utc IS NULL AND rt.protected_records_excluded=1 AND rt.verified_at_utc<=@now
              AND pf.updated_at_utc=pa.profile_updated_at_utc AND pf.photo_state IN(0,2)
              AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_target newer WHERE newer.tenant_id=rt.tenant_id
                AND newer.request_id=rt.request_id AND newer.revision>rt.revision)
            LIMIT 1 FOR SHARE
            """,("t",scope.Tenant.Value.ToByteArray(true)),("q",scope.RequestId.ToByteArray(true)),
            ("subject",scope.Subject.Value.ToByteArray(true)),("target",target.Id.ToByteArray(true)),("rev",target.Revision),
            ("handler",ProfileAccessHandler.ToByteArray(true)),("now",now.UtcDateTime));
        if(row is null)return null;
        var computed=ProfileAccessCommitment(scope,target,row);
        try{return CryptographicOperations.FixedTimeEquals(computed,Bytes(row,"profile_commitment"))?row:null;}
        finally{CryptographicOperations.ZeroMemory(computed);}
    }

    private async Task<OperationalIdentityResult> C06ReadOwnProfileAccess(Unit u,byte[] tenant,byte[] actor,OperationalIdentityRequest r)
    {
        // Only the authenticated subject can discover the latest approved
        // publication or open an explicitly selected exact publication.
        // Invalid explicit selectors must never become discovery.
        if(r.Fields.Count is not (1 or 2)||!r.Fields.TryGetValue("requestId",out var q)||
           !Guid.TryParseExact(q,"D",out var request)||request==Guid.Empty)return new(false);
        bool latest=r.Fields.Count==1;
        Guid publication=Guid.Empty;
        if(!latest&&(!r.Fields.TryGetValue("publicationId",out var p)||
           !Guid.TryParseExact(p,"D",out publication)||publication==Guid.Empty))return new(false);
        var row=await u.One("""
            SELECT n.publication_id,n.revision,n.recorded_at_utc,p.target_id,p.target_revision,UTC_TIMESTAMP(6) AS trusted_now_utc
            FROM c06_privacy_notice_event n
            JOIN c06_privacy_request q ON q.tenant_id=n.tenant_id AND q.request_id=n.request_id
              AND q.account_id=n.subject_account_id
            JOIN c06_privacy_notice_confirmation c ON c.tenant_id=n.tenant_id AND c.request_id=n.request_id
              AND c.challenge_hmac=n.challenge_hmac
            JOIN c06_privacy_resolution_plan p ON p.tenant_id=c.tenant_id AND p.request_id=c.request_id
              AND p.plan_id=c.plan_id AND p.revision=c.plan_revision
            JOIN c06_privacy_resolution_recipient rp ON rp.tenant_id=c.tenant_id AND rp.request_id=c.request_id
              AND rp.recipient_id=c.recipient_id AND rp.revision=c.recipient_revision AND rp.subject_account_id=q.account_id
            JOIN c06_privacy_review_policy pol ON pol.tenant_id=p.tenant_id AND pol.policy_id=p.policy_id AND pol.revision=p.policy_revision
            JOIN c06_privacy_review_basis b ON b.tenant_id=p.tenant_id AND b.request_id=p.request_id
              AND b.basis_id=p.basis_id AND b.revision=p.basis_revision
              AND b.policy_id=pol.policy_id AND b.policy_revision=pol.revision
            JOIN c06_privacy_review_event att ON att.tenant_id=p.tenant_id AND att.request_id=p.request_id
              AND att.event_id=p.attestation_id AND att.revision=p.attestation_revision
            WHERE n.tenant_id=@t AND n.request_id=@q AND n.subject_account_id=@a
              AND (@latest=1 OR n.publication_id=@p)
              AND n.status_code=4 AND n.category_execution_id IS NOT NULL
              AND q.right_code='access' AND q.category_code='profile' AND q.identity_state='mfa-verified'
              AND c.outcome_code=4 AND c.consumed_at_utc=n.recorded_at_utc AND c.accepted_step IS NOT NULL
              AND c.expected_revision=n.revision-1 AND p.effect_code=2 AND p.handler_id=@handler AND p.handler_revision=1
              AND p.protected_records_excluded=1 AND c.attestation_id=att.event_id AND c.attestation_revision=att.revision
              AND n.attestation_revision=att.revision AND att.command_code=2 AND att.outcome_code=4
              AND att.basis_id=b.basis_id AND att.basis_revision=b.revision
              AND att.policy_id=pol.policy_id AND att.policy_revision=pol.revision
              AND b.applicability=1 AND b.identity_ref IS NOT NULL AND b.purpose_ref IS NOT NULL
              AND b.legal_ref IS NOT NULL AND b.retention_ref IS NOT NULL AND b.hold_ref IS NOT NULL
              AND b.retention_state<>0 AND b.hold_state<>0
              AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_basis newer WHERE newer.tenant_id=b.tenant_id
                AND newer.request_id=b.request_id AND newer.revision>b.revision)
              AND p.withdrawn_at_utc IS NULL AND p.valid_from_utc<=UTC_TIMESTAMP(6) AND p.valid_until_utc>UTC_TIMESTAMP(6)
              AND rp.withdrawn_at_utc IS NULL AND rp.valid_from_utc<=UTC_TIMESTAMP(6) AND rp.valid_until_utc>UTC_TIMESTAMP(6)
              AND pol.withdrawn_at_utc IS NULL AND pol.valid_from_utc<=UTC_TIMESTAMP(6) AND pol.valid_until_utc>UTC_TIMESTAMP(6)
              AND pol.right_code='access' AND pol.category_code='profile'
              AND NOT EXISTS(SELECT 1 FROM c06_privacy_notice_event newer WHERE newer.tenant_id=n.tenant_id
                AND newer.request_id=n.request_id AND newer.revision>n.revision)
              AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_recipient newer WHERE newer.tenant_id=rp.tenant_id
                AND newer.request_id=rp.request_id AND newer.revision>rp.revision)
              AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_plan newer WHERE newer.tenant_id=p.tenant_id
                AND newer.request_id=p.request_id AND newer.revision>p.revision)
              AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_event newer WHERE newer.tenant_id=p.tenant_id
                AND newer.request_id=p.request_id AND newer.revision>p.attestation_revision)
              AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_policy newer WHERE newer.tenant_id=pol.tenant_id
                AND newer.right_code=pol.right_code AND newer.category_code=pol.category_code AND newer.revision>pol.revision)
            LIMIT 1 FOR SHARE
            """,("t",tenant),("q",request.ToByteArray(true)),("p",publication.ToByteArray(true)),("a",actor),
            ("handler",ProfileAccessHandler.ToByteArray(true)),("latest",latest?1:0));
        if(row is null)return new(false);
        var scope=new C06PrivacyReviewScope(DbTenant(tenant),DbActor(actor),request,"access","profile");
        var target=await ReadExactProfileTarget(u,scope,NoticeVersion(row,"target_id","target_revision"),Utc(row,"trusted_now_utc"));
        if(target is null)return new(false);
        var projection=DecodeProfileAccess(tenant,actor,target,
            new(request,DbId(Bytes(row,"publication_id")),Number(row,"revision"),Utc(row,"recorded_at_utc")));
        if(projection is null)return new(false);
        u.Subject=actor;
        return new(true,projection);
    }

    // Confirm must prove that the committed snapshot is readable, not merely
    // that a pointer exists. Only the subject path returns the decoded value.
    private C06ProfileAccessProjection? DecodeProfileAccess(byte[] tenant,byte[] subject,
        Dictionary<string,object> target,C06ProfileAccessPublication publication)
    {
        byte[]? plain=null;byte[]? canonical=null;
        try
        {
            var encrypted=Bytes(target,"protected_profile");
            if(encrypted.Length<=28||encrypted.Length>2048)return null;
            plain=Unprotect(encrypted,"scoped-profile:"+Hex(tenant)+Hex(subject));
            var profile=JsonSerializer.Deserialize<ScopedProfile>(plain);
            if(profile is null||profile.DisplayName is null||profile.Language is null||profile.TimeZone is null)return null;
            var state=Number(target,"photo_state");
            if(state==2)canonical=CanonicalProfilePng.Normalize(Bytes(target,"photo_png"));
            else if(state!=0)return null;
            return new C06ProfileAccessProjection(publication,profile.DisplayName,profile.Language,profile.TimeZone,
                canonical is null?null:Convert.ToBase64String(canonical));
        }
        catch(Exception ex) when(ex is CryptographicException or JsonException or InvalidOperationException)
        {return null;}
        finally{if(plain is not null)CryptographicOperations.ZeroMemory(plain);if(canonical is not null)CryptographicOperations.ZeroMemory(canonical);}
    }
}

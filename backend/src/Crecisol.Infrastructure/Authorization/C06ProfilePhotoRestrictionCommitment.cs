using System.Security.Cryptography;
using System.Text;
using Crecisol.Domain.Authorization;

namespace Crecisol.Infrastructure.Authorization;

// Canonical, versioned HMAC of independent source metadata only. No image,
// profile content, runtime grant or proof of effect. Observation time changes
// on each locked read; persisted approval time is included in the MAC.
internal static class C06ProfilePhotoRestrictionCommitment
{
    private static bool Utc(DateTimeOffset t)=>t.Offset==TimeSpan.Zero&&t>DateTimeOffset.UnixEpoch&&t.UtcTicks%10==0;
    private static bool Version(C06PrivacyVersionRef? v)=>v is not null&&v.Id!=Guid.Empty&&v.Revision>0;
    private static void G(BinaryWriter w,Guid id)=>w.Write(id.ToByteArray(bigEndian:true));
    private static void V(BinaryWriter w,C06PrivacyVersionRef v){G(w,v.Id);w.Write(v.Revision);}

    internal static byte[]? Source(ReadOnlySpan<byte> key,long keyVersion,
        C06ProfilePhotoRestrictionSource? source,DateTimeOffset recordedAtUtc)
    {
        if(key.Length!=32||key.IndexOfAnyExcept((byte)0)<0||keyVersion<=0||
           source is not {} s||s.Scope is not {Tenant:not null,Subject:not null} scope||
           scope.RequestId==Guid.Empty||scope.Right!="object"||scope.Category!="profile"||
           !Version(s.Plan)||!Version(s.Target)||s.Handler!=C06ProfilePhotoRestrictionPolicy.Handler||
           s.PlanApprovalEvidenceId==Guid.Empty||s.TargetVerificationEvidenceId==Guid.Empty||
           s.PurposeRuleId==Guid.Empty||s.PurposeEvidenceId==Guid.Empty||
           s.RestrictionApprovalEvidenceId==Guid.Empty||
           s.RestrictionApprovalEvidenceId==s.PlanApprovalEvidenceId||
           s.RestrictionApprovalEvidenceId==s.TargetVerificationEvidenceId||
           s.RestrictionApprovalEvidenceId==s.PurposeEvidenceId||
           s.ApprovedBefore is not {} prior||prior.Tenant!=scope.Tenant||prior.Subject!=scope.Subject||
           prior.Revision!=0||prior.RequestId is not null||prior.RestrictedAtUtc is not null||
           !s.CurrentVerified||!Utc(recordedAtUtc)||!Utc(s.VerifiedAtUtc)||recordedAtUtc>s.VerifiedAtUtc)return null;
        using var stream=new MemoryStream(512);
        try
        {
            using(var w=new BinaryWriter(stream,Encoding.UTF8,leaveOpen:true))
            {
                w.Write("CRECISOL/C06/profile-photo-restriction/source/v1"u8);w.Write((byte)0);
                G(w,scope.Tenant.Value);G(w,scope.Subject.Value);G(w,scope.RequestId);
                V(w,s.Plan);V(w,s.Target);V(w,s.Handler);
                G(w,s.PlanApprovalEvidenceId);G(w,s.TargetVerificationEvidenceId);
                G(w,s.PurposeRuleId);G(w,s.PurposeEvidenceId);G(w,s.RestrictionApprovalEvidenceId);
                w.Write(keyVersion);w.Write(recordedAtUtc.UtcTicks);w.Write(prior.Revision);
            }
            return HMACSHA256.HashData(key,stream.GetBuffer().AsSpan(0,checked((int)stream.Length)));
        }
        finally{CryptographicOperations.ZeroMemory(stream.GetBuffer());}
    }

    internal static bool MatchesSource(ReadOnlySpan<byte> key,long keyVersion,
        C06ProfilePhotoRestrictionSource? source,DateTimeOffset recordedAtUtc,
        C06LockedProfilePhotoRestriction? locked,ReadOnlySpan<byte> storedMac)
    {
        if(source is null||locked is null||source.ApprovedBefore!=locked.State||
           locked.VerifiedAtUtc!=source.VerifiedAtUtc||locked.VerifiedAtUtc.Offset!=TimeSpan.Zero||
           storedMac.Length!=32||storedMac.IndexOfAnyExcept((byte)0)<0)return false;
        var actual=Source(key,keyVersion,source,recordedAtUtc);
        try{return actual is not null&&CryptographicOperations.FixedTimeEquals(actual,storedMac);}
        finally{if(actual is not null)CryptographicOperations.ZeroMemory(actual);}
    }

    // Separate purpose key. Stable across the prepare/confirm observation
    // clocks, but bound to the exact authenticated source, policy and actor.
    internal static byte[]? ConfirmationIntent(ReadOnlySpan<byte> intentKey,ReadOnlySpan<byte> sourceKey,
        long keyVersion,C06LockedPrivacyResolutionEvidence? e,C06ProfilePhotoRestrictionSource? source,
        DateTimeOffset recordedAtUtc,C06LockedProfilePhotoRestriction? locked,ReadOnlySpan<byte> storedMac)
    {
        if(intentKey.Length!=32||sourceKey.Length!=32||intentKey.IndexOfAnyExcept((byte)0)<0||
           sourceKey.IndexOfAnyExcept((byte)0)<0||CryptographicOperations.FixedTimeEquals(intentKey,sourceKey)||
           e is null||source is null||locked is null||
           !MatchesSource(sourceKey,keyVersion,source,recordedAtUtc,locked,storedMac)||
           (e.Proof is null?!C06ProfilePhotoRestrictionPolicy.CanPrepare(e,source,locked):
               C06ProfilePhotoRestrictionPolicy.PlanAfterMfa(e,source,locked) is null))return null;
        var i=e.Intent;var identity=e.Identity;
        using var stream=new MemoryStream(1536);
        try
        {
            using(var w=new BinaryWriter(stream,Encoding.UTF8,leaveOpen:true))
            {
                w.Write("CRECISOL/C06/profile-photo-restriction/confirmation-intent/v1"u8);w.Write((byte)0);
                G(w,i.Scope.Tenant.Value);G(w,i.Scope.Subject.Value);G(w,i.Scope.RequestId);
                V(w,i.Plan);V(w,i.Target!);V(w,i.Handler!);
                w.Write(keyVersion);w.Write(recordedAtUtc.UtcTicks);w.Write(storedMac);
                G(w,identity.ActorId.Value);G(w,identity.MembershipId);G(w,e.SessionId);
                w.Write(identity.SessionRevision);w.Write(identity.AccountRevision);w.Write(identity.MembershipRevision);
                w.Write(identity.HostRevision);w.Write(identity.TenantCatalogRevision);
                V(w,i.Assessment);V(w,i.Attestation);V(w,i.Policy);V(w,i.Basis);V(w,i.Authority);
                V(w,i.Recipient);V(w,i.ResponseTemplate);w.Write((int)i.Effect);w.Write((int)e.LatestAttestation.Outcome);
                G(w,i.PreviousResolutionId);w.Write(i.ExpectedResolutionRevision);
                foreach(var reviewer in new[]{e.AssessorAuthority,e.AttesterAuthority})
                {
                    G(w,reviewer.Reviewer.Value);G(w,reviewer.MembershipId);G(w,reviewer.AuthorityId);
                    w.Write(reviewer.Revision);w.Write(reviewer.AccountRevision);w.Write(reviewer.MembershipRevision);
                    G(w,reviewer.AuthorityEvidenceId);
                }
                G(w,e.Policy.ApprovalEvidenceId);G(w,e.Policy.PurposeRuleId);
                G(w,e.Policy.LegalBasisRuleId);G(w,e.Policy.RetentionRuleId);
                G(w,e.Basis.IdentityEvidenceId);G(w,e.Basis.PurposeEvidenceId);G(w,e.Basis.LegalEvidenceId);
                G(w,e.Basis.RetentionEvidenceId);G(w,e.Basis.HoldEvidenceId);G(w,e.Basis.VerificationEvidenceId);
                w.Write((int)e.Basis.Applicability);w.Write((int)e.Basis.Retention);w.Write((int)e.Basis.Hold);
                w.Write(e.Basis.RetainUntilUtc?.UtcTicks??0L);w.Write(e.Basis.EvaluatedAtUtc.UtcTicks);
                G(w,e.Authority.ApprovalEvidenceId);G(w,e.Recipient.VerificationEvidenceId);
                w.Write(e.Plan.FromUtc.UtcTicks);w.Write(e.Plan.UntilUtc.UtcTicks);
                w.Write(e.Authority.FromUtc.UtcTicks);w.Write(e.Authority.UntilUtc.UtcTicks);
                w.Write(e.Recipient.FromUtc.UtcTicks);w.Write(e.Recipient.UntilUtc.UtcTicks);
                w.Write(e.Policy.FromUtc.UtcTicks);w.Write(e.Policy.UntilUtc.UtcTicks);
                w.Write(e.Request.SubmittedAtUtc.UtcTicks);
            }
            return HMACSHA256.HashData(intentKey,stream.GetBuffer().AsSpan(0,checked((int)stream.Length)));
        }
        finally{CryptographicOperations.ZeroMemory(stream.GetBuffer());}
    }
}

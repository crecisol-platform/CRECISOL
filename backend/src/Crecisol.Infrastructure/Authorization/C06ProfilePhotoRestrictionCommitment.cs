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
}

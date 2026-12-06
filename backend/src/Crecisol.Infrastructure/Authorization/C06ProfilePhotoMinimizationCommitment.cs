using System.Security.Cryptography;
using System.Text;
using Crecisol.Domain.Authorization;

namespace Crecisol.Infrastructure.Authorization;

// Server-only, versioned canonical commitments. The future adapter must
// reconstruct the locked snapshot independently from current database bytes,
// verify the persisted source and independently authorized evidence, and
// consume MFA transactionally. No commitment alone is a grant or receipt.
internal static class C06ProfilePhotoMinimizationCommitment
{
    private static bool Key(ReadOnlySpan<byte> k)=>k.Length==32&&k.IndexOfAnyExcept((byte)0)>=0;
    private static bool Version(C06PrivacyVersionRef? v)=>v is not null&&v.Id!=Guid.Empty&&v.Revision>0;
    private static bool Utc(DateTimeOffset t)=>t.Offset==TimeSpan.Zero&&t>DateTimeOffset.UnixEpoch&&t.UtcTicks%10==0;
    private static bool Scope(C06PrivacyReviewScope? s)=>s is {Tenant:not null,Subject:not null}&&
        s.Tenant.Value!=Guid.Empty&&s.Subject.Value!=Guid.Empty&&s.RequestId!=Guid.Empty&&s.Right=="erase"&&s.Category=="profile";
    private static bool Digest(string? s)=>s is {Length:64}&&s.All(c=>c is >= '0' and <= '9' or >= 'A' and <= 'F')&&s.Any(c=>c!='0');
    private static void G(BinaryWriter w,Guid id)=>w.Write(id.ToByteArray(bigEndian:true));
    private static void V(BinaryWriter w,C06PrivacyVersionRef v){G(w,v.Id);w.Write(v.Revision);}
    private static void S(BinaryWriter w,C06PrivacyReviewScope s)
    {G(w,s.Tenant.Value);G(w,s.Subject.Value);G(w,s.RequestId);}
    private static byte[] Hash(ReadOnlySpan<byte> key,MemoryStream stream)=>
        HMACSHA256.HashData(key,stream.GetBuffer().AsSpan(0,checked((int)stream.Length)));

    // Content HMAC excludes row timestamp and photo state so the profile
    // commitment stays identical after a photo-only CAS.
    private static string Content(ReadOnlySpan<byte> key,long version,C06PrivacyReviewScope scope,
        ReadOnlySpan<byte> purpose,ReadOnlySpan<byte> bytes)
    {
        using var stream=new MemoryStream(32768);
        byte[]? digest=null;
        try
        {
            using(var w=new BinaryWriter(stream,Encoding.UTF8,leaveOpen:true))
            {w.Write(purpose);w.Write((byte)0);S(w,scope);w.Write(version);w.Write(bytes.Length);w.Write(bytes);}
            digest=Hash(key,stream);
            return Convert.ToHexString(digest);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(stream.GetBuffer());
            if(digest is not null)CryptographicOperations.ZeroMemory(digest);
        }
    }

    internal static C06ProfilePhotoMinimizationSnapshot? Snapshot(ReadOnlySpan<byte> key,long version,
        C06PrivacyReviewScope? scope,DateTimeOffset updated,int photoState,
        ReadOnlySpan<byte> protectedProfile,ReadOnlySpan<byte> photo)
    {
        if(!Key(key)||version<=0||!Scope(scope)||!Utc(updated)||protectedProfile.Length is <29 or >2048||
           (photoState==0?!photo.IsEmpty:photoState!=2||photo.Length is <1 or >24576))return null;
        var p=Content(key,version,scope!,"CRECISOL/C06/profile-photo-minimization/profile/v1"u8,protectedProfile);
        var f=photoState==0?null:Content(key,version,scope!,"CRECISOL/C06/profile-photo-minimization/photo/v1"u8,photo);
        return new(scope!,updated,version,p,photoState,f);
    }

    private static bool ValidSource(C06ProfilePhotoMinimizationSource? s)=>
        s is not null&&Scope(s.Scope)&&Version(s.Plan)&&Version(s.Target)&&s.Handler==C06ProfilePhotoMinimizationPolicy.Handler&&
        s.PlanApprovalEvidenceId!=Guid.Empty&&s.TargetVerificationEvidenceId!=Guid.Empty&&s.PhotoRemovalEvidenceId!=Guid.Empty&&
        s.PhotoRemovalEvidenceId!=s.PlanApprovalEvidenceId&&s.PhotoRemovalEvidenceId!=s.TargetVerificationEvidenceId&&s.CurrentVerified&&
        s.ApprovedBefore is {} row&&row.Scope==s.Scope&&Utc(row.UpdatedAtUtc)&&Utc(s.VerifiedAtUtc)&&
        row.UpdatedAtUtc<s.VerifiedAtUtc&&row.CommitmentKeyVersion>0&&row.PhotoState==2&&
        Digest(row.ProtectedProfileCommitment)&&Digest(row.PhotoCommitment)&&row.PhotoCommitment!=row.ProtectedProfileCommitment;

    // The current observation time is not immutable source data. The source
    // MAC binds the original row timestamp, exact content and plan provenance.
    internal static byte[]? Source(ReadOnlySpan<byte> key,C06ProfilePhotoMinimizationSource? source)
    {
        if(!Key(key)||!ValidSource(source))return null;
        var s=source!;var row=s.ApprovedBefore;
        using var stream=new MemoryStream(512);
        var p=Convert.FromHexString(row.ProtectedProfileCommitment);var f=Convert.FromHexString(row.PhotoCommitment!);
        try
        {
            using(var w=new BinaryWriter(stream,Encoding.UTF8,leaveOpen:true))
            {
                w.Write("CRECISOL/C06/profile-photo-minimization/source/v1"u8);w.Write((byte)0);
                S(w,s.Scope);V(w,s.Plan);V(w,s.Target);V(w,s.Handler);
                G(w,s.PlanApprovalEvidenceId);G(w,s.TargetVerificationEvidenceId);G(w,s.PhotoRemovalEvidenceId);
                w.Write(row.UpdatedAtUtc.UtcTicks);w.Write(row.CommitmentKeyVersion);w.Write((byte)row.PhotoState);w.Write(p);w.Write(f);
            }
            return Hash(key,stream);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(stream.GetBuffer());
            CryptographicOperations.ZeroMemory(p);CryptographicOperations.ZeroMemory(f);
        }
    }

    internal static bool MatchesSource(ReadOnlySpan<byte> key,C06ProfilePhotoMinimizationSource? source,
        C06ProfilePhotoMinimizationSnapshot? lockedSnapshot,ReadOnlySpan<byte> storedSourceMac)
    {
        if(source is null||lockedSnapshot is null||source.ApprovedBefore!=lockedSnapshot||
           storedSourceMac.Length!=32||storedSourceMac.IndexOfAnyExcept((byte)0)<0)return false;
        var actual=Source(key,source);
        try{return actual is not null&&CryptographicOperations.FixedTimeEquals(actual,storedSourceMac);}
        finally{if(actual is not null)CryptographicOperations.ZeroMemory(actual);}
    }

    internal static byte[]? ConfirmationIntent(ReadOnlySpan<byte> intentKey,ReadOnlySpan<byte> sourceKey,
        C06LockedPrivacyResolutionEvidence? e,C06ProfilePhotoMinimizationSource? source,
        C06ProfilePhotoMinimizationSnapshot? lockedSnapshot,ReadOnlySpan<byte> storedSourceMac)
    {
        if(!Key(intentKey)||!Key(sourceKey)||CryptographicOperations.FixedTimeEquals(intentKey,sourceKey)||
           e is null||source is null||lockedSnapshot is null||!MatchesSource(sourceKey,source,lockedSnapshot,storedSourceMac)||
           (e.Proof is null?!C06ProfilePhotoMinimizationPolicy.CanPrepare(e,source,lockedSnapshot):
             C06ProfilePhotoMinimizationPolicy.PlanAfterMfa(e,source,lockedSnapshot) is null))return null;
        var i=e.Intent;var identity=e.Identity;
        using var stream=new MemoryStream(1024);
        try
        {
            using(var w=new BinaryWriter(stream,Encoding.UTF8,leaveOpen:true))
            {
                w.Write("CRECISOL/C06/profile-photo-minimization/confirmation-intent/v1"u8);w.Write((byte)0);
                S(w,i.Scope);V(w,i.Plan);V(w,i.Target!);V(w,i.Handler!);
                w.Write(lockedSnapshot.CommitmentKeyVersion);w.Write(storedSourceMac);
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
                }
                G(w,e.Policy.ApprovalEvidenceId);G(w,e.Basis.VerificationEvidenceId);
                G(w,e.Authority.ApprovalEvidenceId);G(w,e.Recipient.VerificationEvidenceId);
                G(w,e.Basis.LegalEvidenceId);G(w,e.Basis.RetentionEvidenceId);G(w,e.Basis.HoldEvidenceId);
            }
            return Hash(intentKey,stream);
        }
        finally{CryptographicOperations.ZeroMemory(stream.GetBuffer());}
    }
}

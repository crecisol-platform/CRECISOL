using System.Security.Cryptography;
using System.Text;
using Crecisol.Domain.Authorization;

namespace Crecisol.Infrastructure.Authorization;

// Metadata of an independently approved, opaque replacement reference.
// The caller must independently authenticate the exact encrypted replacement
// obtained from that reference, resolve the original sources, and decrypt
// only in the authorized transaction. No plaintext is accepted here.
internal sealed record C06ProfileRectificationBinding(
    C06PrivacyReviewScope Scope,C06PrivacyVersionRef Plan,C06PrivacyVersionRef Target,
    C06PrivacyVersionRef Handler,Guid PlanApprovalEvidenceId,Guid TargetVerificationEvidenceId,
    Guid ReplacementEvidenceId,DateTimeOffset ProfileUpdatedAtUtc,int PhotoState)
{
    public override string ToString()=>"C06ProfileRectificationBinding[redacted]";
}

/// <summary>
/// Versioned commitment to the exact existing encrypted profile, original
/// canonical photo bytes, and approved replacement envelope. Never a token,
/// a grant, a decrypted profile, or a substitute for live source validation.
/// Use a separate server-only 32-byte commitment key; no key in a request.
/// </summary>
internal static class C06ProfileRectificationCommitment
{
    private static bool Version(C06PrivacyVersionRef? value)=>
        value is not null&&value.Id!=Guid.Empty&&value.Revision>0;

    // Shared canonical metadata: preserve the original commitment v1 bytes.
    internal static bool ValidBinding(C06ProfileRectificationBinding? b)
    {
        if(b?.Scope is not {Tenant:not null,Subject:not null} scope||
           scope.Tenant.Value==Guid.Empty||scope.Subject.Value==Guid.Empty||scope.RequestId==Guid.Empty||
           scope.Right!="rectify"||scope.Category!="profile"||!Version(b.Plan)||!Version(b.Target)||
           b.Handler!=C06ProfileRectificationPolicy.Handler||
           b.PlanApprovalEvidenceId==Guid.Empty||b.TargetVerificationEvidenceId==Guid.Empty||
           b.ReplacementEvidenceId==Guid.Empty||b.ProfileUpdatedAtUtc.Offset!=TimeSpan.Zero||
           b.ProfileUpdatedAtUtc<=DateTimeOffset.UnixEpoch||b.ProfileUpdatedAtUtc.UtcDateTime.Ticks%10!=0)return false;
        return b.PhotoState is 0 or 2;
    }

    private static bool Valid(C06ProfileRectificationBinding? b,
        ReadOnlySpan<byte> profileEnvelope,ReadOnlySpan<byte> photo,ReadOnlySpan<byte> replacementEnvelope)
    {
        if(!ValidBinding(b)||profileEnvelope.Length is <29 or >2048||
           replacementEnvelope.Length is <29 or >1024)return false;
        return b!.PhotoState==0?photo.IsEmpty:photo.Length is >=1 and <=24576;
    }

    internal static void WriteBinding(BinaryWriter writer,C06ProfileRectificationBinding b)
    {
        void G(Guid value)=>writer.Write(value.ToByteArray(bigEndian:true));
        void V(C06PrivacyVersionRef value){G(value.Id);writer.Write(value.Revision);}
        G(b.Scope.Tenant.Value);G(b.Scope.Subject.Value);G(b.Scope.RequestId);
        writer.Write("rectify"u8);writer.Write((byte)0);
        writer.Write("profile"u8);writer.Write((byte)0);
        V(b.Plan);V(b.Target);V(b.Handler);
        G(b.PlanApprovalEvidenceId);G(b.TargetVerificationEvidenceId);G(b.ReplacementEvidenceId);
        writer.Write(b.ProfileUpdatedAtUtc.UtcDateTime.Ticks);writer.Write((byte)b.PhotoState);
    }

    internal static byte[]? Compute(ReadOnlySpan<byte> key,C06ProfileRectificationBinding? binding,
        ReadOnlySpan<byte> profileEnvelope,ReadOnlySpan<byte> photo,ReadOnlySpan<byte> replacementEnvelope)
    {
        if(key.Length!=32||key.IndexOfAnyExcept((byte)0)<0)
            throw new InvalidOperationException("Dedicated rectification commitment key required.");
        if(!Valid(binding,profileEnvelope,photo,replacementEnvelope))return null;
        var b=binding!;
        // Bounded capacity exceeds all permitted binary fields and metadata.
        // The buffer is zeroed in every exit path; no managed plaintext copy.
        using var stream=new MemoryStream(32768);
        try
        {
            using(var writer=new BinaryWriter(stream,Encoding.UTF8,leaveOpen:true))
            {
                void Blob(ReadOnlySpan<byte> value){writer.Write(value.Length);writer.Write(value);}
                writer.Write("CRECISOL/C06/profile-rectification-source/v1"u8);writer.Write((byte)0);
                WriteBinding(writer,b);
                Blob(profileEnvelope);Blob(photo);Blob(replacementEnvelope);
            }
            return HMACSHA256.HashData(key,stream.GetBuffer().AsSpan(0,checked((int)stream.Length)));
        }
        finally{CryptographicOperations.ZeroMemory(stream.GetBuffer());}
    }

    // Stable across preparation and confirmation: bind the challenge to
    // the exact independent source, profile version, replacement and keys,
    // as well as all server-owned authorization versions. Exclude clock and
    // consumed-proof fields, which must instead be revalidated on each call.
    internal static byte[]? ConfirmationIntent(ReadOnlySpan<byte> key,C06LockedPrivacyResolutionEvidence? e,
        C06ProfileRectificationBinding? b,long commitmentKeyVersion,long replacementKeyVersion,
        ReadOnlySpan<byte> sourceCommitment)
    {
        if(key.Length!=32||key.IndexOfAnyExcept((byte)0)<0||sourceCommitment.Length!=32||
           sourceCommitment.IndexOfAnyExcept((byte)0)<0||commitmentKeyVersion<=0||replacementKeyVersion<=0||
           e is null||b is null||!ValidBinding(b)||
           (e.Proof is null?!C06PrivacyResolutionPolicy.CanPrepare(e):!C06PrivacyResolutionPolicy.CanExecute(e))||
           !C06ProfileRectificationPolicy.CanOverwriteWithoutPreservation(e.Basis,e.NowUtc))return null;
        var i=e.Intent;var identity=e.Identity;var target=e.Target;
        if(i.Scope!=b.Scope||i.Plan!=b.Plan||i.Target!=b.Target||i.Handler!=b.Handler||
           i.Effect!=C06PrivacyResolutionEffect.CategoryRectification||e.Plan.ApprovalEvidenceId!=b.PlanApprovalEvidenceId||
           target is null||target.VerificationEvidenceId!=b.TargetVerificationEvidenceId||b.ProfileUpdatedAtUtc>=e.NowUtc)return null;
        using var stream=new MemoryStream(1024);
        try
        {
            using(var output=new BinaryWriter(stream,Encoding.UTF8,leaveOpen:true))
            {
                void G(Guid id)=>output.Write(id.ToByteArray(bigEndian:true));
                void V(C06PrivacyVersionRef value){G(value.Id);output.Write(value.Revision);}
                output.Write("CRECISOL/C06/profile-rectification/confirmation-intent/v1"u8);output.Write((byte)0);
                WriteBinding(output,b);
                output.Write(commitmentKeyVersion);output.Write(replacementKeyVersion);output.Write(sourceCommitment);
                G(identity.ActorId.Value);G(identity.MembershipId);G(e.SessionId);
                output.Write(identity.SessionRevision);output.Write(identity.AccountRevision);output.Write(identity.MembershipRevision);
                output.Write(identity.HostRevision);output.Write(identity.TenantCatalogRevision);
                V(i.Assessment);V(i.Attestation);V(i.Policy);V(i.Basis);V(i.Authority);V(i.Recipient);V(i.ResponseTemplate);
                output.Write((int)i.Effect);output.Write((int)e.LatestAttestation.Outcome);
                G(i.PreviousResolutionId);output.Write(i.ExpectedResolutionRevision);
                foreach(var reviewer in new[]{e.AssessorAuthority,e.AttesterAuthority})
                {
                    G(reviewer.Reviewer.Value);G(reviewer.MembershipId);G(reviewer.AuthorityId);
                    output.Write(reviewer.Revision);output.Write(reviewer.AccountRevision);output.Write(reviewer.MembershipRevision);
                }
                G(e.Policy.ApprovalEvidenceId);G(e.Basis.VerificationEvidenceId);
                G(e.Authority.ApprovalEvidenceId);G(e.Recipient.VerificationEvidenceId);
            }
            return HMACSHA256.HashData(key,stream.GetBuffer().AsSpan(0,checked((int)stream.Length)));
        }
        finally{CryptographicOperations.ZeroMemory(stream.GetBuffer());}
    }

    internal static bool Matches(ReadOnlySpan<byte> key,C06ProfileRectificationBinding? binding,
        ReadOnlySpan<byte> profileEnvelope,ReadOnlySpan<byte> photo,ReadOnlySpan<byte> replacementEnvelope,
        ReadOnlySpan<byte> approvedCommitment)
    {
        if(approvedCommitment.Length!=32||approvedCommitment.IndexOfAnyExcept((byte)0)<0)return false;
        var actual=Compute(key,binding,profileEnvelope,photo,replacementEnvelope);
        try{return actual is not null&&CryptographicOperations.FixedTimeEquals(actual,approvedCommitment);}
        finally{if(actual is not null)CryptographicOperations.ZeroMemory(actual);}
    }
}

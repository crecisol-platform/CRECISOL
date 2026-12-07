using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Crecisol.Domain.Authorization;
using Crecisol.Domain.Identity;

namespace Crecisol.Infrastructure.Authorization;

/// <summary>
/// Internal authenticated replacement payload. Not an approval, identity,
/// access token or writer. The independent source must bind the resulting
/// envelope to the original row via the existing v1 commitment. The caller
/// must resolve and authorize the exact source before opening any content.
/// The envelope is fixed length to avoid revealing the display-name length.
/// </summary>
internal sealed record C06ApprovedProfileReplacement(string Value,C06ProfileRectificationPreferencePatch? PreferencePatch)
{
    public override string ToString()=>"C06ApprovedProfileReplacement[redacted]";
}

internal static class C06ProfileRectificationReplacementEnvelope
{
    private const int PlainLength=256;
    private const int NonceLength=12;
    private const int TagLength=16;
    private const int CipherOffset=1+NonceLength+TagLength;
    internal const int EnvelopeLength=CipherOffset+PlainLength;
    private static readonly UTF8Encoding StrictUtf8=new(false,true);

    private static bool ValidKey(ReadOnlySpan<byte> key,long version)=>
        version>0&&key.Length==32&&key.IndexOfAnyExcept((byte)0)>=0;

    private static byte[] Aad(C06ProfileRectificationBinding binding,long version,byte format=1)
    {
        using var stream=new MemoryStream(256);
        using var writer=new BinaryWriter(stream,Encoding.UTF8,leaveOpen:true);
        if(format==1)writer.Write("CRECISOL/C06/profile-rectification-replacement/v1"u8);
        else if(format==2)writer.Write("CRECISOL/C06/profile-rectification-replacement/v2"u8);
        else throw new ArgumentException("Unknown replacement format.",nameof(format));
        writer.Write((byte)0);
        writer.Write(version);
        C06ProfileRectificationCommitment.WriteBinding(writer,binding);
        writer.Flush();return stream.ToArray();
    }

    internal static byte[]? Seal(ReadOnlySpan<byte> key,long keyVersion,C06ProfileRectificationBinding? binding,
        string? approvedName)
    {
        if(!ValidKey(key,keyVersion)||!C06ProfileRectificationCommitment.ValidBinding(binding))return null;
        var name=C06ProfileRectificationPolicy.ParseReplacement(approvedName);
        if(name is null)return null;
        Span<byte> plain=stackalloc byte[PlainLength];
        plain.Clear();
        var aad=Aad(binding!,keyVersion);
        try
        {
            int count=StrictUtf8.GetBytes(name.Value.AsSpan(),plain[2..]);
            BinaryPrimitives.WriteUInt16LittleEndian(plain,checked((ushort)count));
            var envelope=new byte[EnvelopeLength];envelope[0]=1;
            RandomNumberGenerator.Fill(envelope.AsSpan(1,NonceLength));
            using var aes=new AesGcm(key,TagLength);
            aes.Encrypt(envelope.AsSpan(1,NonceLength),plain,envelope.AsSpan(CipherOffset),
                envelope.AsSpan(1+NonceLength,TagLength),aad);
            return envelope;
        }
        catch(ArgumentException){return null;}
        finally{CryptographicOperations.ZeroMemory(plain);CryptographicOperations.ZeroMemory(aad);}
    }

    // v2 uses a closed authenticated field byte, length and canonical UTF-8.
    internal static byte[]? SealPreference(ReadOnlySpan<byte> key,long keyVersion,
        C06ProfileRectificationBinding? binding,C06ProfileRectificationPreferencePatch? patch)
    {
        if(!ValidKey(key,keyVersion)||!C06ProfileRectificationCommitment.ValidBinding(binding)||
           patch is null||!C06ProfileRectificationPolicy.ValidPreferencePatch(patch))return null;
        Span<byte> plain=stackalloc byte[PlainLength];plain.Clear();
        var aad=Aad(binding!,keyVersion,2);
        try
        {
            plain[0]=(byte)patch.Field;
            int count=StrictUtf8.GetBytes(patch.Value.AsSpan(),plain[3..]);
            BinaryPrimitives.WriteUInt16LittleEndian(plain[1..],checked((ushort)count));
            var envelope=new byte[EnvelopeLength];envelope[0]=2;
            RandomNumberGenerator.Fill(envelope.AsSpan(1,NonceLength));
            using var aes=new AesGcm(key,TagLength);
            aes.Encrypt(envelope.AsSpan(1,NonceLength),plain,envelope.AsSpan(CipherOffset),
                envelope.AsSpan(1+NonceLength,TagLength),aad);
            return envelope;
        }
        catch(ArgumentException){return null;}
        finally{CryptographicOperations.ZeroMemory(plain);CryptographicOperations.ZeroMemory(aad);}
    }

    private static C06ProfileRectificationPreferencePatch? OpenPreference(ReadOnlySpan<byte> key,long keyVersion,
        C06ProfileRectificationBinding binding,ReadOnlySpan<byte> envelope)
    {
        if(!ValidKey(key,keyVersion)||envelope.Length!=EnvelopeLength||envelope[0]!=2||
           !C06ProfileRectificationCommitment.ValidBinding(binding))return null;
        Span<byte> plain=stackalloc byte[PlainLength];plain.Clear();
        var aad=Aad(binding,keyVersion,2);
        try
        {
            using var aes=new AesGcm(key,TagLength);
            aes.Decrypt(envelope.Slice(1,NonceLength),envelope[CipherOffset..],
                envelope.Slice(1+NonceLength,TagLength),plain,aad);
            int count=BinaryPrimitives.ReadUInt16LittleEndian(plain[1..]);
            if(count is <1 or >64||plain[(count+3)..].IndexOfAnyExcept((byte)0)>=0)return null;
            var patch=new C06ProfileRectificationPreferencePatch((C06ProfileRectificationPreference)plain[0],
                StrictUtf8.GetString(plain.Slice(3,count)));
            return C06ProfileRectificationPolicy.ValidPreferencePatch(patch)?patch:null;
        }
        catch(Exception ex) when(ex is CryptographicException or ArgumentException){return null;}
        finally{CryptographicOperations.ZeroMemory(plain);CryptographicOperations.ZeroMemory(aad);}
    }

    // Called only after the database provider has verified the exact
    // source commitment with its distinct key and current encrypted row.
    // Re-evaluate live domain evidence; preparation does not consume MFA.
    internal static C06ApprovedProfileReplacement? OpenAuthorized(C06LockedPrivacyResolutionEvidence? evidence,
        C06ProfileRectificationBinding? binding,DateTimeOffset checkedAtUtc,bool afterMfa,
        long keyVersion,ReadOnlySpan<byte> key,ReadOnlySpan<byte> envelope)
    {
        if(evidence is null||binding is null||evidence.NowUtc!=checkedAtUtc||
           !C06ProfileRectificationCommitment.ValidBinding(binding)||
           (afterMfa?!C06PrivacyResolutionPolicy.CanExecute(evidence):
               evidence.Proof is not null||!C06PrivacyResolutionPolicy.CanPrepare(evidence))||
           !C06ProfileRectificationPolicy.CanOverwriteWithoutPreservation(evidence.Basis,checkedAtUtc))return null;
        var intent=evidence.Intent;var target=evidence.Target;
        if(intent.Scope!=binding.Scope||intent.Plan!=binding.Plan||intent.Target!=binding.Target||
           intent.Handler!=binding.Handler||intent.Effect!=C06PrivacyResolutionEffect.CategoryRectification||
           evidence.Plan.ApprovalEvidenceId!=binding.PlanApprovalEvidenceId||
           target is null||target.VerificationEvidenceId!=binding.TargetVerificationEvidenceId||
           binding.ProfileUpdatedAtUtc>=checkedAtUtc)return null;
        if(envelope.Length!=EnvelopeLength)return null;
        if(envelope[0]==1)
        {
            var name=Open(key,keyVersion,binding,envelope);
            return name is null?null:new(name.Value,null);
        }
        var patch=OpenPreference(key,keyVersion,binding,envelope);
        return patch is null?null:new("",patch);
    }

    internal static PrivateDisplayName? Open(ReadOnlySpan<byte> key,long keyVersion,
        C06ProfileRectificationBinding? binding,ReadOnlySpan<byte> envelope)
    {
        if(!ValidKey(key,keyVersion)||!C06ProfileRectificationCommitment.ValidBinding(binding)||
           envelope.Length!=EnvelopeLength||envelope[0]!=1)return null;
        Span<byte> plain=stackalloc byte[PlainLength];
        plain.Clear();var aad=Aad(binding!,keyVersion);
        try
        {
            using var aes=new AesGcm(key,TagLength);
            aes.Decrypt(envelope.Slice(1,NonceLength),envelope[CipherOffset..],
                envelope.Slice(1+NonceLength,TagLength),plain,aad);
            int count=BinaryPrimitives.ReadUInt16LittleEndian(plain);
            if(count is <2 or >240||plain[(count+2)..].IndexOfAnyExcept((byte)0)>=0)return null;
            return C06ProfileRectificationPolicy.ParseReplacement(StrictUtf8.GetString(plain.Slice(2,count)));
        }
        catch(Exception ex) when(ex is CryptographicException or ArgumentException){return null;}
        finally{CryptographicOperations.ZeroMemory(plain);CryptographicOperations.ZeroMemory(aad);}
    }
}

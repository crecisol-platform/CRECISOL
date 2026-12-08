using System.Security.Cryptography;
using System.Text;

namespace Crecisol.C07Recovery;

internal sealed record RecoveryEvent(long Sequence,long UtcTicks,byte[] Digest);
internal sealed record RecoveryManifest(Guid Source,Guid Target,Guid Tenant,long CutoffTicks,int Count,byte[] Hash)
{
    public override string ToString()=>"RecoveryManifest[redacted]";
}
internal sealed record RecoveryEnvelope(RecoveryManifest Manifest,byte[] Nonce,byte[] Ciphertext,byte[] Tag)
{
    public override string ToString()=>"RecoveryEnvelope[redacted]";
}

// Fixed-size, versioned, authenticated fixture format. Not a general backup
// format, key manager, authorization mechanism or production recovery tool.
internal static class RecoveryCodec
{
    internal const int MaxEvents=1000;
    private const int RowBytes=8+8+32;
    private static readonly byte[] Domain=Encoding.ASCII.GetBytes("CRECISOL:C07:RECOVERY:FIXTURE:1");

    private static bool ValidTime(long ticks)=>ticks>DateTime.UnixEpoch.Ticks&&ticks<=DateTime.MaxValue.Ticks;
    private static bool ValidDigest(byte[]? digest)=>digest is {Length:32}&&digest.Any(x=>x!=0);
    private static bool ValidKey(byte[]? key)=>ValidDigest(key);
    private static bool ValidScope(Guid source,Guid target,Guid tenant)=>
        source!=Guid.Empty&&target!=Guid.Empty&&source!=target&&tenant!=Guid.Empty;
    private static bool ValidRows(IReadOnlyList<RecoveryEvent> rows,long cutoff)
    {
        if(rows.Count is <1 or >MaxEvents||!ValidTime(cutoff)) return false;
        long previous=0;
        for(int i=0;i<rows.Count;i++)
        {
            var row=rows[i];
            if(row is null||row.Sequence!=i+1||!ValidTime(row.UtcTicks)||
               row.UtcTicks<previous||row.UtcTicks>cutoff||!ValidDigest(row.Digest)) return false;
            previous=row.UtcTicks;
        }
        return true;
    }
    private static byte[] Aad(RecoveryManifest m)
    {
        using var stream=new MemoryStream();
        using(var w=new BinaryWriter(stream,Encoding.UTF8,leaveOpen:true))
        {
            w.Write(Domain);w.Write(m.Source.ToByteArray(bigEndian:true));
            w.Write(m.Target.ToByteArray(bigEndian:true));w.Write(m.Tenant.ToByteArray(bigEndian:true));
            w.Write(m.CutoffTicks);w.Write(m.Count);w.Write(m.Hash);
        }
        return stream.ToArray();
    }
    internal static RecoveryEnvelope Seal(Guid source,Guid target,Guid tenant,long cutoff,
        IReadOnlyList<RecoveryEvent> rows,byte[] key)
    {
        if(!ValidScope(source,target,tenant)||!ValidKey(key)||!ValidRows(rows,cutoff))
            throw new ArgumentException("Invalid synthetic backup input.");
        var plain=new byte[checked(rows.Count*RowBytes)];
        try
        {
            using(var stream=new MemoryStream(plain,writable:true))
            using(var w=new BinaryWriter(stream))
                foreach(var row in rows){w.Write(row.Sequence);w.Write(row.UtcTicks);w.Write(row.Digest);}
            var manifest=new RecoveryManifest(source,target,tenant,cutoff,rows.Count,SHA256.HashData(plain));
            var nonce=RandomNumberGenerator.GetBytes(12);
            var tag=new byte[16];var cipher=new byte[plain.Length];
            using var aes=new AesGcm(key,tag.Length);
            aes.Encrypt(nonce,plain,cipher,tag,Aad(manifest));
            return new(manifest,nonce,cipher,tag);
        }
        finally{CryptographicOperations.ZeroMemory(plain);}
    }

    internal static IReadOnlyList<RecoveryEvent>? Open(RecoveryEnvelope? envelope,Guid source,Guid target,
        Guid tenant,byte[] key)
    {
        if(envelope?.Manifest is not { } m||!ValidScope(source,target,tenant)||!ValidKey(key)||
           m.Source!=source||m.Target!=target||m.Tenant!=tenant||!ValidTime(m.CutoffTicks)||
           m.Count is <1 or >MaxEvents||!ValidDigest(m.Hash)||
           envelope.Nonce is not {Length:12}||envelope.Tag is not {Length:16}||
           envelope.Ciphertext is null||envelope.Ciphertext.Length!=m.Count*RowBytes) return null;
        var plain=new byte[envelope.Ciphertext.Length];
        try
        {
            using var aes=new AesGcm(key,envelope.Tag.Length);
            aes.Decrypt(envelope.Nonce,envelope.Ciphertext,envelope.Tag,plain,Aad(m));
            if(!CryptographicOperations.FixedTimeEquals(SHA256.HashData(plain),m.Hash)) return null;
            using var stream=new MemoryStream(plain,writable:false);
            using var reader=new BinaryReader(stream);
            var rows=new List<RecoveryEvent>(m.Count);
            for(int i=0;i<m.Count;i++) rows.Add(new(reader.ReadInt64(),reader.ReadInt64(),reader.ReadBytes(32)));
            return stream.Position==stream.Length&&ValidRows(rows,m.CutoffTicks)?rows:null;
        }
        catch(CryptographicException){return null;}
        finally{CryptographicOperations.ZeroMemory(plain);}
    }
}

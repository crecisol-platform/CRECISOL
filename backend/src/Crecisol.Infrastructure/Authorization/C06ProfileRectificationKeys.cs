using System.Security.Cryptography;

namespace Crecisol.Infrastructure.Authorization;

/// <summary>
/// Explicit trusted composition for the isolated rectification handler.
/// No request, environment fallback, default key, or implicit derivation.
/// The flow owns a separate copy and disposes it with its C05 keys.
/// </summary>
public sealed class C06ProfileRectificationKeys : IDisposable
{
    private readonly byte[][] material;
    private bool disposed;
    internal long CommitmentVersion { get; }
    internal long ReplacementVersion { get; }
    private static bool Valid(byte[]? key)=>key is {Length:32}&&key.AsSpan().IndexOfAnyExcept((byte)0)>=0;
    internal ReadOnlyMemory<byte> Commitment=>Get(0);
    internal ReadOnlyMemory<byte> Replacement=>Get(1);
    internal ReadOnlyMemory<byte> Intent=>Get(2);
    internal ReadOnlyMemory<byte> Audit=>Get(3);

    public C06ProfileRectificationKeys(long commitmentVersion,byte[] commitment,
        long replacementVersion,byte[] replacement,byte[] intent,byte[] audit)
    {
        byte[][] input=[commitment,replacement,intent,audit];
        if(commitmentVersion<=0||replacementVersion<=0||input.Any(k=>!Valid(k)))
            throw new InvalidOperationException("Dedicated rectification key configuration required.");
        for(int i=0;i<input.Length;i++)
            for(int j=0;j<i;j++)
                if(CryptographicOperations.FixedTimeEquals(input[i],input[j]))
                    throw new InvalidOperationException("Rectification key separation required.");
        CommitmentVersion=commitmentVersion;
        ReplacementVersion=replacementVersion;
        material=input.Select(k=>k.ToArray()).ToArray();
    }

    private ReadOnlyMemory<byte> Get(int index)
    {
        ObjectDisposedException.ThrowIf(disposed,this);
        return material[index];
    }

    internal C06ProfileRectificationKeys CloneFor(params byte[][] operationalKeys)
    {
        ObjectDisposedException.ThrowIf(disposed,this);
        if(operationalKeys.Length!=4||operationalKeys.Any(k=>!Valid(k))||
           material.Any(k=>operationalKeys.Any(other=>CryptographicOperations.FixedTimeEquals(k,other))))
            throw new InvalidOperationException("Rectification and identity key separation required.");
        return new(CommitmentVersion,material[0],ReplacementVersion,material[1],material[2],material[3]);
    }

    public void Dispose()
    {
        if(disposed)return;
        foreach(var key in material)CryptographicOperations.ZeroMemory(key);
        disposed=true;
    }

    public override string ToString()=>"C06ProfileRectificationKeys[redacted]";
}

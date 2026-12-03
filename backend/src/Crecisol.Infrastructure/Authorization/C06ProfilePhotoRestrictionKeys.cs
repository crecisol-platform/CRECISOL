using System.Security.Cryptography;

namespace Crecisol.Infrastructure.Authorization;

/// <summary>
/// Explicit trusted composition for the isolated optional photo restriction handler.
/// No environment/key derivation or default registration. Own independent
/// copies; reject key reuse across purposes and operational identity.
/// </summary>
public sealed class C06ProfilePhotoRestrictionKeys : IDisposable
{
    private readonly byte[][] material;
    private bool disposed;
    internal long SourceVersion {get;}
    private static bool Valid(byte[]? key)=>key is {Length:32}&&key.AsSpan().IndexOfAnyExcept((byte)0)>=0;
    internal ReadOnlyMemory<byte> Source=>Get(0);
    internal ReadOnlyMemory<byte> Intent=>Get(1);
    internal ReadOnlyMemory<byte> Audit=>Get(2);

    public C06ProfilePhotoRestrictionKeys(long sourceVersion,byte[] source,byte[] intent,byte[] audit)
    {
        byte[][] input=[source,intent,audit];
        if(sourceVersion<=0||input.Any(k=>!Valid(k)))
            throw new InvalidOperationException("Dedicated photo restriction key configuration required.");
        for(int i=0;i<input.Length;i++)
            for(int j=0;j<i;j++)
                if(CryptographicOperations.FixedTimeEquals(input[i],input[j]))
                    throw new InvalidOperationException("Photo restriction key separation required.");
        SourceVersion=sourceVersion;
        material=input.Select(k=>k.ToArray()).ToArray();
    }
    private ReadOnlyMemory<byte> Get(int index)
    {
        ObjectDisposedException.ThrowIf(disposed,this);
        return material[index];
    }
    internal C06ProfilePhotoRestrictionKeys CloneFor(params byte[][] operationalKeys)
    {
        ObjectDisposedException.ThrowIf(disposed,this);
        if(operationalKeys.Length!=4||operationalKeys.Any(k=>!Valid(k))||
           material.Any(k=>operationalKeys.Any(other=>CryptographicOperations.FixedTimeEquals(k,other))))
            throw new InvalidOperationException("Photo restriction and identity key separation required.");
        return new(SourceVersion,material[0],material[1],material[2]);
    }
    public void Dispose()
    {
        if(disposed)return;
        foreach(var key in material)CryptographicOperations.ZeroMemory(key);
        disposed=true;
    }
    public override string ToString()=>"C06ProfilePhotoRestrictionKeys[redacted]";
}

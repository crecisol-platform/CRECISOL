using System.Security.Cryptography;
using System.Text;

using Crecisol.Domain.Security;

namespace Crecisol.Infrastructure.Security;

// An independently anchored chain verifier, not a signature, grant, clock,
// durable custody store or retention authorization. No evidence payloads here.
public sealed record C07CustodyEntry(C07IncidentScope Scope,C07IncidentReason Reason,
    int Ordinal,Guid EvidenceId,Guid ActorId,DateTimeOffset RecordedUtc,
    string ArtifactSha256,string PreviousSha256,string EntrySha256)
{
    public override string ToString()=>"C07CustodyEntry[redacted;not_authority]";
}

public static class C07EvidenceCustodyPolicy
{
    public const int MaxEntries=6;
    public static readonly string Genesis=new('0',64);
    private static bool Hash(string? s,bool zero=false)=>s is {Length:64}&&
        s.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f')&&(zero||s.Any(c=>c!='0'));
    private static bool Equal(string a,string b)=>
        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(a),Convert.FromHexString(b));
    private static bool Valid(C07CustodyEntry? e)=>
        e is not null&&e.Scope is {IsValid:true}&&Enum.IsDefined(e.Reason)&&
        e.Ordinal is >=1 and <=MaxEntries&&e.EvidenceId!=Guid.Empty&&e.ActorId!=Guid.Empty&&
        e.RecordedUtc.Offset==TimeSpan.Zero&&e.RecordedUtc>DateTimeOffset.UnixEpoch&&
        Hash(e.ArtifactSha256)&&Hash(e.PreviousSha256,e.Ordinal==1)&&
        (e.Ordinal==1?e.PreviousSha256==Genesis:e.PreviousSha256!=Genesis);

    private static string Compute(C07CustodyEntry entry)
    {
        using var stream=new MemoryStream();
        using(var writer=new BinaryWriter(stream,Encoding.UTF8,leaveOpen:true))
        {
            writer.Write("CRECISOL:C07:CUSTODY:1");
            writer.Write((int)entry.Scope.Realm);
            writer.Write((entry.Scope.TenantId??Guid.Empty).ToByteArray(bigEndian:true));
            writer.Write((entry.Scope.BranchId??Guid.Empty).ToByteArray(bigEndian:true));
            writer.Write(entry.Scope.IncidentId.ToByteArray(bigEndian:true));
            writer.Write((int)entry.Reason);
            writer.Write(entry.Ordinal);
            writer.Write(entry.EvidenceId.ToByteArray(bigEndian:true));
            writer.Write(entry.ActorId.ToByteArray(bigEndian:true));
            writer.Write(entry.RecordedUtc.UtcTicks);
            writer.Write(Convert.FromHexString(entry.ArtifactSha256));
            writer.Write(Convert.FromHexString(entry.PreviousSha256));
        }
        return Convert.ToHexStringLower(SHA256.HashData(stream.ToArray()));
    }

    public static C07CustodyEntry? Seal(C07IncidentScope scope,C07IncidentReason reason,
        int ordinal,Guid evidenceId,Guid actorId,DateTimeOffset recordedUtc,
        string artifactSha256,string previousSha256)
    {
        var candidate=new C07CustodyEntry(scope,reason,ordinal,evidenceId,actorId,recordedUtc,
            artifactSha256,previousSha256,Genesis);
        return Valid(candidate)?candidate with {EntrySha256=Compute(candidate)}:null;
    }

    // The expected count and tail must originate from separately protected
    // committed metadata. Deriving them from a caller's entries is unsafe.
    public static bool Verify(IReadOnlyList<C07CustodyEntry>? entries,C07IncidentScope expectedScope,
        C07IncidentReason expectedReason,int expectedCount,string expectedTailSha256)
    {
        if(entries is null||expectedScope is not {IsValid:true}||!Enum.IsDefined(expectedReason)||
           expectedCount is <1 or >MaxEntries||entries.Count!=expectedCount||!Hash(expectedTailSha256))
            return false;
        var prior=Genesis;
        var time=DateTimeOffset.UnixEpoch;
        var ids=new HashSet<Guid>();
        for(int i=0;i<entries.Count;i++)
        {
            var entry=entries[i];
            if(!Valid(entry)||entry.Scope!=expectedScope||entry.Reason!=expectedReason||entry.Ordinal!=i+1||
               entry.RecordedUtc<time||!ids.Add(entry.EvidenceId)||!Hash(entry.EntrySha256)||
               !Equal(entry.PreviousSha256,prior)||!Equal(entry.EntrySha256,Compute(entry))) return false;
            time=entry.RecordedUtc;prior=entry.EntrySha256;
        }
        return Equal(prior,expectedTailSha256);
    }
}

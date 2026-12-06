using System.Security.Cryptography;
using System.Text;
using Crecisol.Domain.Authorization;

namespace Crecisol.Infrastructure.Authorization;

/// <summary>
/// Internal, versioned binding for the full root intent shared by both
/// independent MFA stages. Not a token, proof of possession, live authorization,
/// or persistence layer. Use a dedicated server-only intent HMAC key distinct
/// from session, factor, login and encryption keys. The future adapter must
/// reconstruct the exact intent from trusted records (including DB timestamp
/// precision), verify each stage/session/authority separately, and consume
/// the proofs atomically. Never deserialize this model from browser claims.
/// </summary>
internal static class C06RootIntentCommitment
{
    private static bool Utc(DateTimeOffset t)=>t!=default&&t.Offset==TimeSpan.Zero;
    private static bool ValidScope(C06DelegationScope? s)=>
        s is {Tenant:not null,Branch:not null,Resource:not null,Action:not null}&&
        s.Tenant.Value!=Guid.Empty&&s.Branch.Value!=Guid.Empty&&s.Resource.Value!=Guid.Empty&&
        s.Action.Value=="identity.private.read";

    private static bool Valid(C06RootGovernanceIntent? i)
    {
        if(i is null||!Enum.IsDefined(i.Command)||!ValidScope(i.Scope)||
           i.RequestId==Guid.Empty||i.Owner is null||i.Owner.Value==Guid.Empty||
           i.OwnerMembershipId==Guid.Empty||i.RootReference==Guid.Empty||
           i.PolicyRevision<=0||!Utc(i.DeadlineUtc))return false;
        if(i.Command==C06RootGovernanceCommand.Issue)
        {
            return i.ExpectedRevision==0&&i.WithdrawalTarget is null&&i.Issue is { } t&&
                t.OwnerAccountRevision>0&&t.OwnerMembershipRevision>0&&t.EntitlementRevision>0&&
                t.CatalogRevision>0&&t.CeilingRevision==1&&t.SourceGrantId!=Guid.Empty&&
                t.SourceGrantRevision>0&&t.ResourceOwner is not null&&t.ResourceOwner.Value!=Guid.Empty&&
                (t.MayAssign||t.MayRevoke)&&Utc(t.UntilUtc);
        }
        if(i.ExpectedRevision!=1||i.Issue is not null||i.WithdrawalTarget is not { } r||
           r.ApprovedCeiling is not { } c||r.Reference!=i.RootReference||r.Revision!=1||
           r.WithdrawnAtUtc is not null||!ValidScope(c.Scope)||c.Scope!=i.Scope||c.Actor!=i.Owner||
           c.ActorMembershipId!=i.OwnerMembershipId||c.Revision!=1||c.RevokedAtUtc is not null||
           (!c.MayAssign&&!c.MayRevoke)||!Utc(c.FromUtc)||!Utc(c.UntilUtc)||
           !Utc(r.RecordedAtUtc)||c.FromUtc>r.RecordedAtUtc||r.RecordedAtUtc>=c.UntilUtc||
           r.OwnerAccountRevision<=0||r.OwnerMembershipRevision<=0||r.EntitlementRevision<=0||
           r.SourceGrantId==Guid.Empty||r.SourceGrantRevision<=0||r.ResourceOwner is null||
           r.ResourceOwner.Value==Guid.Empty)return false;
        return true;
    }

    internal static byte[]? Compute(ReadOnlySpan<byte> intentKey,C06RootGovernanceIntent? intent)
    {
        if(intentKey.Length!=32||intentKey.IndexOfAnyExcept((byte)0)<0)
            throw new InvalidOperationException("Dedicated root intent key required.");
        if(!Valid(intent))return null;
        var i=intent!;
        using var stream=new MemoryStream();
        try
        {
            using(var writer=new BinaryWriter(stream,Encoding.UTF8,leaveOpen:true))
            {
                // Fixed layout: domain + zero, byte command, big-endian GUIDs,
                // length-prefixed UTF-8 action, little-endian Int64 revisions
                // and UTC ticks, one-byte booleans and explicit null markers.
                void G(Guid value)=>writer.Write(value.ToByteArray(bigEndian:true));
                void Scope(C06DelegationScope scope)
                {
                    G(scope.Tenant.Value);G(scope.Branch.Value);G(scope.Resource.Value);
                    writer.Write(scope.Action.Value);
                }
                void Time(DateTimeOffset value)=>writer.Write(value.UtcTicks);
                void OptionalTime(DateTimeOffset? value)
                {
                    writer.Write(value.HasValue);
                    if(value.HasValue)Time(value.Value);
                }
                writer.Write("CRECISOL/C06/root-intent/v1"u8);writer.Write((byte)0);
                writer.Write((byte)i.Command);G(i.RequestId);Scope(i.Scope);
                G(i.Owner.Value);G(i.OwnerMembershipId);G(i.RootReference);
                writer.Write(i.ExpectedRevision);writer.Write(i.PolicyRevision);Time(i.DeadlineUtc);
                if(i.Command==C06RootGovernanceCommand.Issue)
                {
                    var t=i.Issue!;
                    writer.Write(t.OwnerAccountRevision);writer.Write(t.OwnerMembershipRevision);
                    writer.Write(t.EntitlementRevision);writer.Write(t.CatalogRevision);
                    writer.Write(t.CeilingRevision);G(t.SourceGrantId);writer.Write(t.SourceGrantRevision);
                    G(t.ResourceOwner.Value);writer.Write(t.MayAssign);writer.Write(t.MayRevoke);
                    Time(t.UntilUtc);
                }
                else
                {
                    // Bind every field of the historic snapshot, not just the
                    // reference/revision. No reissue or narrowing via a stale
                    // snapshot can be represented as the same withdrawal.
                    var r=i.WithdrawalTarget!;var c=r.ApprovedCeiling;
                    G(r.Reference);writer.Write(r.Revision);Scope(c.Scope);G(c.Actor.Value);
                    G(c.ActorMembershipId);writer.Write(c.Revision);writer.Write(c.MayAssign);
                    writer.Write(c.MayRevoke);Time(c.FromUtc);Time(c.UntilUtc);OptionalTime(c.RevokedAtUtc);
                    writer.Write(r.OwnerAccountRevision);writer.Write(r.OwnerMembershipRevision);
                    writer.Write(r.EntitlementRevision);G(r.SourceGrantId);writer.Write(r.SourceGrantRevision);
                    G(r.ResourceOwner.Value);Time(r.RecordedAtUtc);OptionalTime(r.WithdrawnAtUtc);
                }
            }
            return HMACSHA256.HashData(intentKey,stream.GetBuffer().AsSpan(0,checked((int)stream.Length)));
        }
        finally { CryptographicOperations.ZeroMemory(stream.GetBuffer()); }
    }
}

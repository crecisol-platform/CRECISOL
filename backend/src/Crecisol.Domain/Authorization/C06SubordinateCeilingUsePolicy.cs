using Crecisol.Domain.Tenancy;

namespace Crecisol.Domain.Authorization;

/// <summary>Exact immutable issuance and its independently consumed proof.
/// Both must be reconstructed from persisted rows in the trusted adapter.
/// This type is not an HTTP contract and does not validate cryptographic MFA.
/// Original session/factor identifiers are historical, not standing rights.</summary>
public sealed record C06SubordinateCeilingIssuance(
    Guid EventId,C06CeilingAdminIntent Intent,C06OwnerAdminStepUp Proof,
    TenantActorId ResourceOwner,DateTimeOffset IssuedAtUtc)
{
    public override string ToString()=>"C06SubordinateCeilingIssuance[redacted;server_only]";
}

/// <summary>Independent root approval (034), distinct from its raw ceiling.
/// Only an owner's root may be a parent. No third level of administration.</summary>
public sealed record C06OwnerRootApproval(
    Guid Reference,long Revision,C06DelegationCeiling ApprovedCeiling,
    long OwnerAccountRevision,long OwnerMembershipRevision,long EntitlementRevision,
    Guid SourceGrantId,long SourceGrantRevision,TenantActorId ResourceOwner,
    DateTimeOffset RecordedAtUtc,DateTimeOffset? WithdrawnAtUtc)
{
    public override string ToString()=>"C06OwnerRootApproval[redacted]";
}

/// <summary>Metadata of the one independently resolved current C05 grant.
/// MatchingGrantCount includes every current matching scope-1/2 read grant,
/// not just the stored source ID. No content is needed for this check.</summary>
public sealed record C06OwnerReadSource(
    TenantId Tenant,TenantActorId Actor,TenantBranchId Branch,TenantResourceId? Resource,
    Guid GrantId,long Revision,string PermissionCode,int ScopeKind,int MatchingGrantCount,
    DateTimeOffset FromUtc,DateTimeOffset UntilUtc,DateTimeOffset? RevokedAtUtc)
{
    public override string ToString()=>"C06OwnerReadSource[redacted]";
}

/// <summary>Live server rows locked within one transaction. Memberships are
/// independent of the old issuing session. A normal logout does not by itself
/// revoke delegated authority; a changed account/membership revision does.
/// No evidence here constitutes the current user's authenticated context.</summary>
public sealed record C06LockedSubordinateCeilingEvidence(
    C06SubordinateCeilingIssuance Issuance,
    C06DelegationScope VerifiedScope,TenantActorId CurrentResourceOwner,bool TenantActive,long CurrentCatalogRevision,
    bool BranchActive,bool ResourceActive,
    C06CeilingRecipient Owner,C06CeilingRecipient Administrator,
    C06OwnerAdminAuthority Authority,C06OwnerAdminEntitlement Entitlement,
    C06OwnerRootApproval Root,C06DelegationCeiling RawParent,C06OwnerReadSource OwnerRead,
    C06DelegationCeiling RawChild,DateTimeOffset NowUtc)
{
    public override string ToString()=>"C06LockedSubordinateCeilingEvidence[redacted;server_only]";
}

/// <summary>Live ceiling provenance policy, not a resource-access policy.
/// Call before any subordinate ceiling is used for assignment or effective
/// delegated read. Downstream still needs C06-03 identity, its own current
/// ABAC/source grant, role, grant, revision and exact scope. Revocation by an
/// independently authorized owner is a separate terminal operation and must
/// not require this policy to succeed on an already invalidated ceiling.
/// No reader/writer is activated merely by adding this pure policy.</summary>
public static class C06SubordinateCeilingUsePolicy
{
    private static bool Utc(DateTimeOffset value)=>value!=default&&value.Offset==TimeSpan.Zero;
    private static bool Window(DateTimeOffset from,DateTimeOffset until,DateTimeOffset now)=>
        Utc(from)&&Utc(until)&&from<=now&&now<until;
    private static bool Scope(C06DelegationScope? scope)=>
        scope is {Tenant:not null,Branch:not null,Resource:not null,Action:not null}&&
        scope.Action.Value=="identity.private.read";
    private static bool Inside(DateTimeOffset from,DateTimeOffset until,DateTimeOffset innerFrom,DateTimeOffset innerUntil)=>
        Utc(from)&&Utc(until)&&Utc(innerFrom)&&Utc(innerUntil)&&from<=innerFrom&&innerFrom<innerUntil&&innerUntil<=until;
    private static bool Covers(bool assign,bool revoke,bool requestedAssign,bool requestedRevoke)=>
        (!requestedAssign||assign)&&(!requestedRevoke||revoke);
    private static bool Membership(C06CeilingRecipient? m,TenantId tenant,TenantActorId actor,Guid id,
        long accountRevision,long membershipRevision,DateTimeOffset now)=>
        m is not null&&m.Tenant==tenant&&m.Actor==actor&&m.MembershipId==id&&id!=Guid.Empty&&
        m.AccountRevision==accountRevision&&accountRevision>0&&m.MembershipRevision==membershipRevision&&membershipRevision>0&&
        m.MembershipActive&&m.AccountActive&&m.MailboxVerified&&Window(m.FromUtc,m.UntilUtc,now);
    private static bool Ceiling(C06DelegationCeiling? c,C06DelegationScope scope,TenantActorId actor,Guid member,DateTimeOffset now)=>
        c is not null&&c.Scope==scope&&c.Actor==actor&&c.ActorMembershipId==member&&
        c.Revision==1&&c.RevokedAtUtc is null&&(c.MayAssign||c.MayRevoke)&&Window(c.FromUtc,c.UntilUtc,now);

    public static C06DelegationCeiling? Resolve(C06LockedSubordinateCeilingEvidence? e)
    {
        if(e is null||e.Issuance is not { } issuance||issuance.Intent is not { } i||
           issuance.Proof is not { } p||i.Binding is not { } binding||e.Owner is not { } owner||
           e.Administrator is not { } admin||e.Authority is not { } auth||e.Entitlement is not { } ent||
           e.Root is not { } root||root.ApprovedCeiling is not { } approved||
           e.RawParent is not { } parent||e.RawChild is not { } child||e.OwnerRead is not { } source||
           !Scope(i.Scope)||!Scope(e.VerifiedScope)||i.Scope!=e.VerifiedScope)return null;

        var scope=i.Scope;var tenant=scope.Tenant;var now=e.NowUtc;var issued=issuance.IssuedAtUtc;
        if(!Utc(now)||!Utc(issued)||issued>now||issuance.EventId==Guid.Empty||
           i.Command!=C06CeilingAdminCommand.Issue||i.ExpectedRevision!=0||binding.Tenant!=tenant||
           binding.AuthorityId==Guid.Empty||binding.ApprovalReference==Guid.Empty||binding.AuthorityRevision!=1||
           binding.EntitlementRevision<=0||i.ParentCeilingRevision!=1||
           i.ParentRootApprovalReference==Guid.Empty||i.SourceGrantId==Guid.Empty||i.SourceGrantRevision<=0||
           i.Recipient is null||p.Actor is null||p.Actor==i.Recipient||p.MembershipId==i.RecipientMembershipId||
           i.UntilUtc is not { } until||!Window(issued,until,now)||(!i.MayAssign&&!i.MayRevoke)||
           issuance.ResourceOwner is null||issuance.ResourceOwner!=e.CurrentResourceOwner||
           !e.TenantActive||e.CurrentCatalogRevision<=0||!e.BranchActive||!e.ResourceActive)return null;

        // Consumed proof is historical and exact. Do not require the original
        // owner session to remain alive, but require its issuance revisions.
        if(p.Intent!=i||p.Tenant!=tenant||p.ConsumedAtUtc!=issued||p.SessionId==Guid.Empty||p.FactorId==Guid.Empty||
           p.SessionRevision<=0||p.FactorRevision<=0||p.HostRevision<=0||p.CatalogRevision!=e.CurrentCatalogRevision||
           !Membership(owner,tenant,p.Actor,p.MembershipId,p.AccountRevision,p.MembershipRevision,now)||
           owner.RoleCode is not ("OWNER" or "tenant-owner")||
           !Membership(admin,tenant,i.Recipient,i.RecipientMembershipId,i.RecipientAccountRevision,i.RecipientMembershipRevision,now)||
           admin.RoleCode is not ("ADMIN" or "tenant-admin")||
           !Inside(owner.FromUtc,owner.UntilUtc,issued,until)||!Inside(admin.FromUtc,admin.UntilUtc,issued,until))return null;

        // Exact original approval and commercial revision must still be current.
        if(auth.Tenant!=tenant||auth.Owner!=p.Actor||auth.OwnerMembershipId!=p.MembershipId||
           auth.OwnerAccountRevision!=p.AccountRevision||auth.OwnerMembershipRevision!=p.MembershipRevision||
           auth.AuthorityId!=binding.AuthorityId||auth.ApprovalReference!=binding.ApprovalReference||
           auth.Revision!=binding.AuthorityRevision||auth.RevokedAtUtc is not null||auth.Scope!=scope||
           (auth.Actions&C06OwnerAdminActions.IssueCeiling)==0||
           (auth.Actions&~(C06OwnerAdminActions.IssueCeiling|C06OwnerAdminActions.RevokeCeiling))!=0||
           !Covers(auth.MayAssign,auth.MayRevoke,i.MayAssign,i.MayRevoke)||
           !Inside(auth.FromUtc,auth.UntilUtc,issued,until)||
           ent.Tenant!=tenant||!ent.Enabled||ent.Revision!=binding.EntitlementRevision||
           !Inside(ent.FromUtc,ent.UntilUtc,issued,until))return null;

        // The root reference cannot be substituted by a newer approval or
        // another administrator. Check both the approved and raw parent.
        if(root.Reference!=i.ParentRootApprovalReference||root.Revision!=1||root.WithdrawnAtUtc is not null||
           !Utc(root.RecordedAtUtc)||root.RecordedAtUtc>issued||root.RecordedAtUtc<approved.FromUtc||
           root.OwnerAccountRevision!=p.AccountRevision||root.OwnerMembershipRevision!=p.MembershipRevision||
           root.EntitlementRevision!=binding.EntitlementRevision||root.ResourceOwner!=issuance.ResourceOwner||
           root.SourceGrantId!=i.SourceGrantId||root.SourceGrantRevision!=i.SourceGrantRevision||
           !Ceiling(approved,scope,p.Actor,p.MembershipId,now)||!Ceiling(parent,scope,p.Actor,p.MembershipId,now)||
           !Covers(parent.MayAssign,parent.MayRevoke,approved.MayAssign,approved.MayRevoke)||
           !Covers(approved.MayAssign,approved.MayRevoke,i.MayAssign,i.MayRevoke)||
           !Inside(parent.FromUtc,parent.UntilUtc,approved.FromUtc,approved.UntilUtc)||
           !Inside(owner.FromUtc,owner.UntilUtc,approved.FromUtc,approved.UntilUtc)||
           !Inside(ent.FromUtc,ent.UntilUtc,approved.FromUtc,approved.UntilUtc)||
           !Inside(approved.FromUtc,approved.UntilUtc,issued,until))return null;

        // Re-evaluate the original independent owner read, not a replacement.
        // Scope 1 is owner-only; scope 2 is an explicit privileged branch read.
        if(source.Tenant!=tenant||source.Actor!=p.Actor||source.Branch!=scope.Branch||
           source.GrantId!=i.SourceGrantId||source.Revision!=i.SourceGrantRevision||
           source.PermissionCode!="RESOURCE_READ"||source.MatchingGrantCount!=1||source.RevokedAtUtc is not null||
           !Inside(source.FromUtc,source.UntilUtc,approved.FromUtc,approved.UntilUtc)||
           !((source.ScopeKind==1&&source.Resource==scope.Resource&&issuance.ResourceOwner==p.Actor)||
             (source.ScopeKind==2&&source.Resource is null)))return null;

        // Exactly the issued child; no flags or dates can be widened or
        // replaced by a later raw row. Return the bounded ceiling only.
        if(!Ceiling(child,scope,i.Recipient,i.RecipientMembershipId,now)||
           child.FromUtc!=issued||child.UntilUtc!=until||child.MayAssign!=i.MayAssign||child.MayRevoke!=i.MayRevoke)
            return null;
        return child;
    }
}

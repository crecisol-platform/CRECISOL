using Crecisol.Domain.Tenancy;

namespace Crecisol.Domain.Authorization;

// Server-only administration decisions for the existing bounded C06-11
// ledger. Neither a tenant role label, an ordinary delegation ceiling nor
// an issuance decision constitutes administrative authority. No HTTP DTOs.
[Flags]
public enum C06OwnerAdminActions
{
    CreateRole=1, RetireRole=2, IssueCeiling=4, RevokeCeiling=8
}
public enum C06RoleAdminCommand { Create=1, Retire=2 }
public enum C06CeilingAdminCommand { Issue=1, Revoke=2 }

public sealed record C06OwnerAdminBinding(
    TenantId Tenant, Guid AuthorityId, long AuthorityRevision, Guid ApprovalReference, long EntitlementRevision)
{
    public override string ToString() => "C06OwnerAdminBinding[redacted]";
}

public abstract record C06OwnerAdminIntent(C06OwnerAdminBinding Binding,long ExpectedRevision);
public sealed record C06RoleAdminIntent(
    C06OwnerAdminBinding Binding,long ExpectedRevision,C06RoleAdminCommand Command,Guid RoleId,string RoleCode)
    : C06OwnerAdminIntent(Binding,ExpectedRevision)
{
    public override string ToString() => "C06RoleAdminIntent[redacted]";
}
public sealed record C06CeilingAdminIntent(
    C06OwnerAdminBinding Binding,long ExpectedRevision,C06CeilingAdminCommand Command,
    C06DelegationScope Scope,TenantActorId Recipient,Guid RecipientMembershipId,
    long RecipientMembershipRevision,long RecipientAccountRevision,
    bool MayAssign,bool MayRevoke,DateTimeOffset? UntilUtc,
    long ParentCeilingRevision,Guid ParentRootApprovalReference,Guid SourceGrantId,long SourceGrantRevision)
    : C06OwnerAdminIntent(Binding,ExpectedRevision)
{
    public override string ToString() => "C06CeilingAdminIntent[redacted]";
}

/// <summary>Independent owner-management approval loaded from a trusted store.
/// The future adapter must verify provenance; this policy never creates its
/// own approval, interprets a role label as one, or enables subdelegation.</summary>
public sealed record C06OwnerAdminAuthority(
    TenantId Tenant,TenantActorId Owner,Guid OwnerMembershipId,long OwnerAccountRevision,
    long OwnerMembershipRevision,Guid AuthorityId,long Revision,Guid ApprovalReference,
    C06OwnerAdminActions Actions,C06DelegationScope? Scope,bool MayAssign,bool MayRevoke,
    DateTimeOffset FromUtc,DateTimeOffset UntilUtc,DateTimeOffset? RevokedAtUtc)
{
    public override string ToString() => "C06OwnerAdminAuthority[redacted;server_only]";
}
public sealed record C06OwnerAdminEntitlement(
    TenantId Tenant,long Revision,bool Enabled,DateTimeOffset FromUtc,DateTimeOffset UntilUtc)
{
    public override string ToString() => "C06OwnerAdminEntitlement[redacted]";
}

/// <summary>Only a trusted adapter may construct this after atomic consumption
/// of a fresh operation-specific proof. Domain equality alone is not MFA.</summary>
public sealed record C06OwnerAdminStepUp(
    C06OwnerAdminIntent Intent,TenantId Tenant,TenantActorId Actor,Guid MembershipId,
    Guid SessionId,long SessionRevision,long AccountRevision,long MembershipRevision,
    Guid FactorId,long FactorRevision,long HostRevision,long CatalogRevision,DateTimeOffset ConsumedAtUtc)
{
    public override string ToString() => "C06OwnerAdminStepUp[redacted;not_a_token]";
}
public sealed record C06OwnerAdminContext(
    C06OperationalMembershipContext Identity,string OwnerRole,DateTimeOffset OwnerMembershipUntilUtc,
    Guid SessionId,Guid FactorId,long FactorRevision,C06OwnerAdminAuthority Authority,
    C06OwnerAdminEntitlement Entitlement,C06OwnerAdminStepUp? Proof,DateTimeOffset NowUtc)
{
    public override string ToString() => "C06OwnerAdminContext[redacted;server_only]";
}

public sealed record C06AdministeredRole(
    TenantId Tenant,Guid RoleId,string RoleCode,long Revision,DateTimeOffset CreatedAtUtc,DateTimeOffset? RetiredAtUtc)
{
    public override string ToString() => "C06AdministeredRole[redacted]";
}
public sealed record C06CeilingRecipient(
    TenantId Tenant,TenantActorId Actor,Guid MembershipId,long MembershipRevision,long AccountRevision,
    string RoleCode,bool MembershipActive,bool AccountActive,bool MailboxVerified,
    DateTimeOffset FromUtc,DateTimeOffset UntilUtc)
{
    public override string ToString() => "C06CeilingRecipient[redacted]";
}
public sealed record C06LockedRoleAdminEvidence(
    C06OwnerAdminContext Context,C06RoleAdminIntent Intent,
    C06AdministeredRole? ExistingById,C06AdministeredRole? ExistingByCode)
{
    public override string ToString() => "C06LockedRoleAdminEvidence[redacted]";
}
public sealed record C06LockedCeilingAdminEvidence(
    C06OwnerAdminContext Context,C06CeilingAdminIntent Intent,C06DelegationScope VerifiedScope,
    bool BranchActive,bool ResourceActive,C06CeilingRecipient Recipient,
    C06DelegationCeiling? Existing,C06DelegationCeiling? ParentCeiling,
    C06CaseAbacEvidence? OwnerRead,Guid ParentRootApprovalReference,Guid SourceGrantId)
{
    public override string ToString() => "C06LockedCeilingAdminEvidence[redacted]";
}
public sealed record C06RoleAdminDecision(C06RoleAdminCommand Command,long ExpectedRevision,long NextRevision);
public sealed record C06CeilingAdminDecision(C06CeilingAdminCommand Command,long ExpectedRevision,long NextRevision);

public static class C06OwnerAdministrationPolicy
{
    private const C06OwnerAdminActions RoleActions=C06OwnerAdminActions.CreateRole|C06OwnerAdminActions.RetireRole;
    private const C06OwnerAdminActions CeilingActions=C06OwnerAdminActions.IssueCeiling|C06OwnerAdminActions.RevokeCeiling;
    // Match migration 024 exactly. Custom/general roles need an independently
    // approved catalogue successor; no platform or owner role can be created.
    private static bool RoleCode(string? code) =>
        code is "tenant-staff" or "tenant-viewer" or "tenant-branch-manager";
    private static bool Utc(DateTimeOffset value) => value!=default&&value.Offset==TimeSpan.Zero;
    private static bool Window(DateTimeOffset from,DateTimeOffset until,DateTimeOffset now) =>
        Utc(from)&&Utc(until)&&from<=now&&now<until;
    private static bool Scope(C06DelegationScope? s) =>
        s is {Tenant:not null,Branch:not null,Resource:not null,Action:not null}&&
        s.Action.Value=="identity.private.read";

    private static bool Common(C06OwnerAdminContext? c,C06OwnerAdminIntent? i,
        C06OwnerAdminActions required,C06OwnerAdminActions allowed,bool requireProof)
    {
        if(c is null||i is null||c.Identity is null||i.Binding is null||c.Authority is null||c.Entitlement is null)
            return false;
        var a=c.Authority;var b=i.Binding;var id=c.Identity;var n=c.NowUtc;var ent=c.Entitlement;
        if(!Utc(n)||id.VerifiedAtUtc!=n||c.OwnerRole is not ("OWNER" or "tenant-owner")||
           c.SessionId==Guid.Empty||c.FactorId==Guid.Empty||c.FactorRevision<=0||
           !Utc(c.OwnerMembershipUntilUtc)||c.OwnerMembershipUntilUtc<=n||
           b.Tenant is null||b.Tenant!=id.TenantId||a.Tenant!=id.TenantId||
           a.Owner!=id.ActorId||a.OwnerMembershipId!=id.MembershipId||
           a.OwnerAccountRevision!=id.AccountRevision||a.OwnerMembershipRevision!=id.MembershipRevision||
           b.AuthorityId==Guid.Empty||b.AuthorityId!=a.AuthorityId||b.AuthorityRevision<=0||b.AuthorityRevision!=a.Revision||
           a.ApprovalReference==Guid.Empty||b.ApprovalReference!=a.ApprovalReference||a.RevokedAtUtc is not null||
           !Window(a.FromUtc,a.UntilUtc,n)||(a.Actions&required)!=required||(a.Actions&~allowed)!=0||
           ent.Tenant!=id.TenantId||!ent.Enabled||b.EntitlementRevision<=0||ent.Revision!=b.EntitlementRevision||
           !Window(ent.FromUtc,ent.UntilUtc,n))
            return false;
        if(!requireProof)return true;
        var p=c.Proof;
        return p is not null&&p.Intent==i&&p.Tenant==id.TenantId&&p.Actor==id.ActorId&&
            p.MembershipId==id.MembershipId&&p.SessionId==c.SessionId&&p.SessionRevision==id.SessionRevision&&
            p.AccountRevision==id.AccountRevision&&p.MembershipRevision==id.MembershipRevision&&
            p.FactorId==c.FactorId&&p.FactorRevision==c.FactorRevision&&
            p.HostRevision==id.HostRevision&&p.CatalogRevision==id.TenantCatalogRevision&&p.ConsumedAtUtc==n;
    }

    public static bool CanPrepareRole(C06LockedRoleAdminEvidence? e)=>RoleDecision(e,false)is not null;
    public static C06RoleAdminDecision? DecideRole(C06LockedRoleAdminEvidence? e)=>RoleDecision(e,true);
    private static C06RoleAdminDecision? RoleDecision(C06LockedRoleAdminEvidence? e,bool requireProof)
    {
        if(e is null||e.Intent is null||e.Context is null||!Enum.IsDefined(e.Intent.Command))return null;
        var i=e.Intent;var c=e.Context;
        var action=i.Command==C06RoleAdminCommand.Create?C06OwnerAdminActions.CreateRole:C06OwnerAdminActions.RetireRole;
        if(!Common(c,i,action,RoleActions,requireProof)||c.Authority.Scope is not null||
           c.Authority.MayAssign||c.Authority.MayRevoke||i.RoleId==Guid.Empty||!RoleCode(i.RoleCode))return null;
        if(i.Command==C06RoleAdminCommand.Create)
        {
            // Both unique keys must have been locked/checked. Retired codes
            // are not reusable: no second row, reset, update or reactivation.
            if(i.ExpectedRevision!=0||e.ExistingById is not null||e.ExistingByCode is not null)return null;
        }
        else
        {
            if(i.ExpectedRevision!=1||e.ExistingById is not { } role||e.ExistingByCode!=role||
               role.Tenant!=i.Binding.Tenant||role.RoleId!=i.RoleId||role.RoleCode!=i.RoleCode||
               role.Revision!=i.ExpectedRevision||role.RetiredAtUtc is not null||
               !Utc(role.CreatedAtUtc)||role.CreatedAtUtc>c.NowUtc)return null;
        }
        return new(i.Command,i.ExpectedRevision,i.ExpectedRevision+1);
    }

    public static bool CanPrepareCeiling(C06LockedCeilingAdminEvidence? e)=>CeilingDecision(e,false)is not null;
    public static C06CeilingAdminDecision? DecideCeiling(C06LockedCeilingAdminEvidence? e)=>CeilingDecision(e,true);
    private static C06CeilingAdminDecision? CeilingDecision(C06LockedCeilingAdminEvidence? e,bool requireProof)
    {
        if(e is null||e.Intent is null||e.Context is null||e.Recipient is null||!Enum.IsDefined(e.Intent.Command))return null;
        var i=e.Intent;var c=e.Context;var recipient=e.Recipient;var n=c.NowUtc;
        var action=i.Command==C06CeilingAdminCommand.Issue?C06OwnerAdminActions.IssueCeiling:C06OwnerAdminActions.RevokeCeiling;
        if(!Common(c,i,action,CeilingActions,requireProof)||!Scope(i.Scope)||!Scope(e.VerifiedScope)||
           i.Scope!=e.VerifiedScope||i.Scope.Tenant!=i.Binding.Tenant||c.Authority.Scope!=i.Scope||
           i.Recipient is null||i.Recipient==c.Identity.ActorId||i.RecipientMembershipId==Guid.Empty||
           i.RecipientMembershipId==c.Identity.MembershipId||
           recipient.Tenant!=i.Scope.Tenant||recipient.Actor!=i.Recipient||recipient.MembershipId!=i.RecipientMembershipId||
           i.RecipientMembershipRevision<=0||recipient.MembershipRevision!=i.RecipientMembershipRevision||
           i.RecipientAccountRevision<=0||recipient.AccountRevision!=i.RecipientAccountRevision)return null;

        if(i.Command==C06CeilingAdminCommand.Revoke)
        {
            // An exact terminal transition may close an expired/inactive
            // recipient or inactive resource. No need to read private content.
            if(i.ExpectedRevision!=1||i.MayAssign||i.MayRevoke||i.UntilUtc is not null||
               i.ParentCeilingRevision!=0||i.ParentRootApprovalReference!=Guid.Empty||i.SourceGrantId!=Guid.Empty||i.SourceGrantRevision!=0||
               e.ParentCeiling is not null||e.OwnerRead is not null||e.ParentRootApprovalReference!=Guid.Empty||e.SourceGrantId!=Guid.Empty||
               e.Existing is not { } existing||existing.Scope!=i.Scope||existing.Actor!=i.Recipient||
               existing.ActorMembershipId!=i.RecipientMembershipId||existing.Revision!=1||
               existing.RevokedAtUtc is not null||(!existing.MayAssign&&!existing.MayRevoke)||
               !Utc(existing.FromUtc)||!Utc(existing.UntilUtc)||existing.FromUtc>n||existing.FromUtc>=existing.UntilUtc)
                return null;
        }
        else
        {
            var parent=e.ParentCeiling;var own=e.OwnerRead;var auth=c.Authority;
            if(i.ExpectedRevision!=0||e.Existing is not null||!e.BranchActive||!e.ResourceActive||
               recipient.RoleCode is not ("ADMIN" or "tenant-admin")||!recipient.MembershipActive||
               !recipient.AccountActive||!recipient.MailboxVerified||!Window(recipient.FromUtc,recipient.UntilUtc,n)||
               (!i.MayAssign&&!i.MayRevoke)||(i.MayAssign&&!auth.MayAssign)||(i.MayRevoke&&!auth.MayRevoke)||
               parent is null||parent.Scope!=i.Scope||parent.Actor!=c.Identity.ActorId||
               parent.ActorMembershipId!=c.Identity.MembershipId||i.ParentCeilingRevision!=1||
               i.ParentRootApprovalReference==Guid.Empty||i.ParentRootApprovalReference!=e.ParentRootApprovalReference||
               parent.Revision!=i.ParentCeilingRevision||parent.RevokedAtUtc is not null||
               !Window(parent.FromUtc,parent.UntilUtc,n)||(i.MayAssign&&!parent.MayAssign)||(i.MayRevoke&&!parent.MayRevoke)||
               i.SourceGrantId==Guid.Empty||i.SourceGrantId!=e.SourceGrantId||i.SourceGrantRevision<=0||
               own is null||own.Identity!=c.Identity||own.RoleCode!=c.OwnerRole||own.CheckedAtUtc!=n||
               own.ResourceTenant!=i.Scope.Tenant||own.ResourceBranch!=i.Scope.Branch||
               own.ResourceId!=i.Scope.Resource||own.RequiredAction!=i.Scope.Action||own.GrantRevision!=i.SourceGrantRevision||
               !C06CaseAbacPolicy.Allows(own)||own.GrantExpiresAtUtc is not { } ownUntil||
               i.UntilUtc is not { } until||!Utc(until)||until<=n||until>ownUntil||until>parent.UntilUtc||
               until>auth.UntilUtc||until>recipient.UntilUtc||until>c.OwnerMembershipUntilUtc||until>c.Entitlement.UntilUtc)
                return null;
        }
        return new(i.Command,i.ExpectedRevision,i.ExpectedRevision+1);
    }
}

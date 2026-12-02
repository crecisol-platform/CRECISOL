using Crecisol.Domain.Tenancy;

namespace Crecisol.Domain.Authorization;

// Server-only decision contract for the bounded 034 root approval.
// This neither provisions a governance grant nor verifies cryptographic MFA.
// It must never be bound to an HTTP request or treated as a private-read grant.
public enum C06RootGovernanceCommand { Issue=1, Withdraw=2 }
public enum C06RootGovernanceStage { Propose=1, Ratify=2 }

public sealed record C06RootIssueTerms(
    long OwnerAccountRevision,long OwnerMembershipRevision,long EntitlementRevision,
    long CatalogRevision,long CeilingRevision,Guid SourceGrantId,long SourceGrantRevision,
    TenantActorId ResourceOwner,bool MayAssign,bool MayRevoke,DateTimeOffset UntilUtc)
{
    public override string ToString()=>"C06RootIssueTerms[redacted]";
}
public sealed record C06RootGovernanceIntent(
    C06RootGovernanceCommand Command,Guid RequestId,C06DelegationScope Scope,
    TenantActorId Owner,Guid OwnerMembershipId,Guid RootReference,long ExpectedRevision,
    long PolicyRevision,DateTimeOffset DeadlineUtc,C06RootIssueTerms? Issue,
    C06OwnerRootApproval? WithdrawalTarget)
{
    public override string ToString()=>"C06RootGovernanceIntent[redacted]";
}

// Dedicated independent authority, not a tenant membership, support grant,
// ordinary platform role, or a permission to inspect content. Adapter must
// resolve the current grant and actor/factor revisions from protected rows.
public sealed record C06RootGovernanceAuthority(
    Guid AuthorityId,long Revision,TenantActorId Actor,long AccountRevision,
    Guid FactorId,long FactorRevision,bool ActorActive,bool MailboxVerified,
    C06DelegationScope Scope,TenantActorId Owner,Guid OwnerMembershipId,
    C06RootGovernanceCommand Command,C06RootGovernanceStage Stage,long PolicyRevision,
    bool MayAssign,bool MayRevoke,DateTimeOffset FromUtc,DateTimeOffset UntilUtc,
    DateTimeOffset? WithdrawnAtUtc)
{
    public override string ToString()=>"C06RootGovernanceAuthority[redacted;server_only]";
}

// Reconstructed consumed proof; the historical proposer session is checked
// at consumption, not required to remain logged in. The ratifier must have
// a current independently verified session and freshly consumed MFA.
public sealed record C06RootGovernanceProof(
    Guid ProofId,C06RootGovernanceIntent Intent,C06RootGovernanceStage Stage,
    Guid AuthorityId,long AuthorityRevision,long AccountRevision,
    Guid SessionId,TrustedActorSessionSnapshot Session,Guid FactorId,long FactorRevision,
    DateTimeOffset IssuedAtUtc,DateTimeOffset ConsumedAtUtc)
{
    public override string ToString()=>"C06RootGovernanceProof[redacted;not_a_token]";
}
public sealed record C06LockedRootIssueEvidence(
    C06CeilingRecipient Owner,C06DelegationCeiling RawCeiling,C06OwnerReadSource Source,
    C06OwnerAdminEntitlement Entitlement,TenantActorId ResourceOwner,
    bool TenantActive,long CatalogRevision,bool BranchActive,bool ResourceActive)
{
    public override string ToString()=>"C06LockedRootIssueEvidence[redacted]";
}

// A null existing root means absence only after BOTH unique-key lookups
// under the same server transaction. The request terminal marker is also
// checked under lock; this pure decision cannot itself enforce concurrency.
public sealed record C06LockedRootGovernanceEvidence(
    C06RootGovernanceIntent Intent,C06DelegationScope VerifiedScope,long CurrentPolicyRevision,
    C06RootGovernanceAuthority Proposer,C06RootGovernanceAuthority Ratifier,
    C06RootGovernanceProof ProposalProof,C06RootGovernanceProof RatificationProof,
    C06OwnerRootApproval? ExistingByReference,C06OwnerRootApproval? ExistingByScope,
    bool RequestAlreadyFinalized,C06LockedRootIssueEvidence? Issuance,DateTimeOffset NowUtc)
{
    public override string ToString()=>"C06LockedRootGovernanceEvidence[redacted;server_only]";
}

public static class C06RootGovernancePolicy
{
    // Independent lifetime of an approved proposal, not the age of either MFA proof.
    private static readonly TimeSpan MaximumProposalLifetime=TimeSpan.FromMinutes(5);
    private static bool Utc(DateTimeOffset t)=>t!=default&&t.Offset==TimeSpan.Zero;
    private static bool Window(DateTimeOffset from,DateTimeOffset until,DateTimeOffset at)=>
        Utc(from)&&Utc(until)&&Utc(at)&&from<=at&&at<until;
    private static bool Scope(C06DelegationScope? s)=>
        s is {Tenant:not null,Branch:not null,Resource:not null,Action:not null}&&s.Action.Value=="identity.private.read";
    private static bool Covers(bool assign,bool revoke,bool requestedAssign,bool requestedRevoke)=>
        (!requestedAssign||assign)&&(!requestedRevoke||revoke);

    private static bool ValidAuthority(C06RootGovernanceAuthority? a,C06RootGovernanceProof? p,
        C06RootGovernanceIntent i,C06RootGovernanceStage stage,DateTimeOffset now)
    {
        if(a is null||p is null||p.Session is null||
           a.AuthorityId==Guid.Empty||a.Revision<=0||a.Actor is null||a.Actor==i.Owner||
           !a.ActorActive||!a.MailboxVerified||a.AccountRevision<=0||
           a.FactorId==Guid.Empty||a.FactorRevision<=0||a.WithdrawnAtUtc is not null||
           a.Scope!=i.Scope||a.Owner!=i.Owner||a.OwnerMembershipId!=i.OwnerMembershipId||
           a.Command!=i.Command||a.Stage!=stage||a.PolicyRevision!=i.PolicyRevision||
           !Window(a.FromUtc,a.UntilUtc,now)||!Window(a.FromUtc,a.UntilUtc,p.ConsumedAtUtc)||
           p.ProofId==Guid.Empty||p.Intent!=i||p.Stage!=stage||
           p.AuthorityId!=a.AuthorityId||p.AuthorityRevision!=a.Revision||
           p.AccountRevision!=a.AccountRevision||p.FactorId!=a.FactorId||p.FactorRevision!=a.FactorRevision||
           p.SessionId==Guid.Empty||p.Session.ActorId!=a.Actor||
           p.Session.LastValidatedAtUtc!=p.ConsumedAtUtc||!Utc(p.IssuedAtUtc)||!Utc(p.ConsumedAtUtc)||
           p.IssuedAtUtc<p.Session.AuthenticatedAtUtc||p.IssuedAtUtc>p.ConsumedAtUtc||
           p.ConsumedAtUtc>now||p.ConsumedAtUtc-p.IssuedAtUtc>TimeSpan.FromMinutes(5)||
           !p.Session.IsActiveAtUtc(p.ConsumedAtUtc))return false;
        // A withdrawal authority is terminal-only, without issuance faculties.
        return i.Command==C06RootGovernanceCommand.Withdraw
            ?!a.MayAssign&&!a.MayRevoke
            :i.Issue is { } terms&&Covers(a.MayAssign,a.MayRevoke,terms.MayAssign,terms.MayRevoke);
    }

    public static C06OwnerRootApproval? Decide(C06LockedRootGovernanceEvidence? e)
    {
        if(e is null||e.Intent is not { } i||!Enum.IsDefined(i.Command)||
           !Scope(i.Scope)||i.Scope!=e.VerifiedScope||i.Owner is null||
           i.OwnerMembershipId==Guid.Empty||i.RootReference==Guid.Empty||i.RequestId==Guid.Empty||
           i.PolicyRevision<=0||i.PolicyRevision!=e.CurrentPolicyRevision||
           !Utc(e.NowUtc)||!Utc(i.DeadlineUtc)||e.NowUtc>=i.DeadlineUtc||e.RequestAlreadyFinalized)return null;
        var now=e.NowUtc;
        if(!ValidAuthority(e.Proposer,e.ProposalProof,i,C06RootGovernanceStage.Propose,now)||
           !ValidAuthority(e.Ratifier,e.RatificationProof,i,C06RootGovernanceStage.Ratify,now))return null;
        var a=e.Proposer;var b=e.Ratifier;var p=e.ProposalProof;var r=e.RatificationProof;
        if(a.Actor==b.Actor||a.AuthorityId==b.AuthorityId||p.ProofId==r.ProofId||
           p.SessionId==r.SessionId||p.FactorId==r.FactorId||
           p.ConsumedAtUtc>=now||r.ConsumedAtUtc!=now||r.IssuedAtUtc<p.ConsumedAtUtc||
           i.DeadlineUtc>a.UntilUtc||i.DeadlineUtc-p.ConsumedAtUtc>MaximumProposalLifetime)return null;

        if(i.Command==C06RootGovernanceCommand.Withdraw)
        {
            // Withdraw the exact historic root, even when its live source or
            // owner is inactive. Never revalidate a read right to remove it.
            if(i.ExpectedRevision!=1||i.Issue is not null||e.Issuance is not null||
               i.WithdrawalTarget is not { } target||target.ApprovedCeiling is not { } ceiling||
               target!=e.ExistingByReference||target!=e.ExistingByScope||
               target.Reference!=i.RootReference||target.Revision!=1||target.WithdrawnAtUtc is not null||
               ceiling.Scope!=i.Scope||ceiling.Actor!=i.Owner||ceiling.ActorMembershipId!=i.OwnerMembershipId||
               ceiling.Revision!=1||ceiling.RevokedAtUtc is not null||(!ceiling.MayAssign&&!ceiling.MayRevoke)||
               target.OwnerAccountRevision<=0||target.OwnerMembershipRevision<=0||target.EntitlementRevision<=0||
               target.SourceGrantId==Guid.Empty||target.SourceGrantRevision<=0||target.ResourceOwner is null||
               target.ResourceOwner==a.Actor||target.ResourceOwner==b.Actor||
               !Window(ceiling.FromUtc,ceiling.UntilUtc,target.RecordedAtUtc)||target.RecordedAtUtc>p.ConsumedAtUtc)return null;
            return target with {Revision=2,WithdrawnAtUtc=now};
        }

        if(i.ExpectedRevision!=0||i.WithdrawalTarget is not null||
           e.ExistingByReference is not null||e.ExistingByScope is not null||
           i.Issue is not { } t||e.Issuance is not { } live||
           live.Owner is not { } owner||live.RawCeiling is not { } raw||
           live.Source is not { } source||live.Entitlement is not { } ent)return null;
        if(!live.TenantActive||!live.BranchActive||!live.ResourceActive||
           t.CatalogRevision<=0||t.CatalogRevision!=live.CatalogRevision||
           t.ResourceOwner is null||t.ResourceOwner!=live.ResourceOwner||
           t.ResourceOwner==a.Actor||t.ResourceOwner==b.Actor||
           owner.Tenant!=i.Scope.Tenant||owner.Actor!=i.Owner||owner.MembershipId!=i.OwnerMembershipId||
           owner.RoleCode is not ("OWNER" or "tenant-owner")||!owner.AccountActive||
           !owner.MembershipActive||!owner.MailboxVerified||
           t.OwnerAccountRevision<=0||t.OwnerAccountRevision!=owner.AccountRevision||
           t.OwnerMembershipRevision<=0||t.OwnerMembershipRevision!=owner.MembershipRevision||
           !Window(owner.FromUtc,owner.UntilUtc,now)||
           ent.Tenant!=i.Scope.Tenant||!ent.Enabled||t.EntitlementRevision<=0||t.EntitlementRevision!=ent.Revision||
           !Window(ent.FromUtc,ent.UntilUtc,now)||
           raw.Scope!=i.Scope||raw.Actor!=i.Owner||raw.ActorMembershipId!=i.OwnerMembershipId||
           t.CeilingRevision!=1||raw.Revision!=t.CeilingRevision||raw.RevokedAtUtc is not null||
           !Window(raw.FromUtc,raw.UntilUtc,now)||(!t.MayAssign&&!t.MayRevoke)||
           !Covers(raw.MayAssign,raw.MayRevoke,t.MayAssign,t.MayRevoke)||
           source.Tenant!=i.Scope.Tenant||source.Actor!=i.Owner||source.Branch!=i.Scope.Branch||
           t.SourceGrantId==Guid.Empty||source.GrantId!=t.SourceGrantId||
           t.SourceGrantRevision<=0||source.Revision!=t.SourceGrantRevision||
           source.PermissionCode!="RESOURCE_READ"||source.MatchingGrantCount!=1||source.RevokedAtUtc is not null||
           !Window(source.FromUtc,source.UntilUtc,now)||
           !((source.ScopeKind==1&&source.Resource==i.Scope.Resource&&t.ResourceOwner==i.Owner)||
             (source.ScopeKind==2&&source.Resource is null))||
           !Utc(t.UntilUtc)||t.UntilUtc<=now||t.UntilUtc>owner.UntilUtc||t.UntilUtc>ent.UntilUtc||
           t.UntilUtc>raw.UntilUtc||t.UntilUtc>source.UntilUtc||t.UntilUtc>a.UntilUtc||t.UntilUtc>b.UntilUtc)return null;
        // No backdating, widening, raw-ceiling creation, read grant or renewal.
        var approved=new C06DelegationCeiling(i.Scope,i.Owner,i.OwnerMembershipId,1,
            t.MayAssign,t.MayRevoke,now,t.UntilUtc,null);
        return new C06OwnerRootApproval(i.RootReference,1,approved,t.OwnerAccountRevision,
            t.OwnerMembershipRevision,t.EntitlementRevision,t.SourceGrantId,t.SourceGrantRevision,
            t.ResourceOwner,now,null);
    }
}

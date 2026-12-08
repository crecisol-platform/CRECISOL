namespace Crecisol.Domain.Security;

// Pure incident decision core. The evidence below must be resolved independently
// by a trusted, locked persistence adapter. None of these values is a browser DTO,
// grant, authentication mechanism, cryptographic verification or a live command.
public enum C07IncidentRealm { Tenant=1, Platform=2 }
public enum C07IncidentState
{
    Received=1, Triaged=2, Contained=3, Investigated=4, Recovered=5, Reviewed=6, Closed=7
}
public enum C07IncidentDuty { Author=1, IndependentReviewer=2 }
public enum C07IncidentReason { Credential=1, TenantLeak=2, Ransomware=3, Database=4, Service=5 }
[Flags]
public enum C07IncidentFacts : long
{
    None=0, Classification=1L<<0, ImpactScope=1L<<1, Owner=1L<<2,
    Manifest=1L<<3, MitigationPlan=1L<<4, CauseOrUnknown=1L<<5,
    Communication=1L<<6, RecoveryTest=1L<<7, IntegrityCheck=1L<<8,
    Postmortem=1L<<9, RemediationOwner=1L<<10, FollowupDeadline=1L<<11,
    ResidualRisk=1L<<12, NoOpenP0P1=1L<<13
}

// First increment intentionally supports an exact tenant branch, or a separate
// platform incident. Tenant-wide and cross-placement incidents need a reviewed
// future authority model; a missing branch NEVER widens the scope.
public sealed record C07IncidentScope(C07IncidentRealm Realm, Guid? TenantId, Guid? BranchId, Guid IncidentId)
{
    public override string ToString() => "C07IncidentScope[redacted]";
    public bool IsValid => IncidentId!=Guid.Empty && (Realm switch
    {
        C07IncidentRealm.Tenant => TenantId.HasValue && TenantId.Value!=Guid.Empty &&
                                    BranchId.HasValue && BranchId.Value!=Guid.Empty,
        C07IncidentRealm.Platform => TenantId is null && BranchId is null,
        _ => false
    });
}
public sealed record C07IncidentPrincipal(C07IncidentRealm Realm, Guid? TenantId, Guid? BranchId,
    Guid ActorId, Guid AccountId, Guid MembershipId, Guid SessionId,
    long SessionRevision, long AccountRevision, long MembershipRevision)
{
    public override string ToString() => "C07IncidentPrincipal[redacted]";
    internal bool Matches(C07IncidentScope scope) =>
        Realm==scope.Realm && TenantId==scope.TenantId && BranchId==scope.BranchId &&
        ActorId!=Guid.Empty && AccountId!=Guid.Empty && MembershipId!=Guid.Empty &&
        SessionId!=Guid.Empty && SessionRevision>0 && AccountRevision>0 && MembershipRevision>0;
}
public sealed record C07IncidentHead(C07IncidentScope Scope,C07IncidentState State,long Version)
{
    public override string ToString() => "C07IncidentHead[redacted]";
}
public sealed record C07IncidentIntent(C07IncidentScope Scope,C07IncidentPrincipal Author,
    C07IncidentState From,C07IncidentState To,long ExpectedVersion,long PolicyRevision,
    Guid AuthorityId,long AuthorityRevision,Guid IdempotencyKey,C07IncidentReason Reason,
    string ManifestSha256)
{
    public override string ToString() => "C07IncidentIntent[redacted]";
}
public sealed record C07IncidentAuthority(C07IncidentScope Scope,C07IncidentPrincipal Principal,
    C07IncidentDuty Duty,C07IncidentState Target,Guid AuthorityId,long Revision,long PolicyRevision,
    DateTimeOffset FromUtc,DateTimeOffset UntilUtc,bool Active,DateTimeOffset? RevokedAtUtc)
{
    public override string ToString() => "C07IncidentAuthority[redacted;not_a_grant]";
}
public sealed record C07IncidentEvidence(C07IncidentIntent Intent,Guid EvidenceId,
    C07IncidentFacts Facts,DateTimeOffset VerifiedAtUtc,bool ManifestVerified)
{
    public override string ToString() => "C07IncidentEvidence[redacted]";
}
public sealed record C07IncidentMfa(C07IncidentIntent Intent,C07IncidentPrincipal Principal,
    Guid ProofId,DateTimeOffset ConsumedAtUtc)
{
    public override string ToString() => "C07IncidentMfa[redacted]";
}
public sealed record C07IncidentApproval(C07IncidentIntent Intent,Guid ApprovalId,
    C07IncidentAuthority Reviewer,C07IncidentMfa ReviewerProof,
    DateTimeOffset ApprovedAtUtc,DateTimeOffset ExpiresAtUtc)
{
    public override string ToString() => "C07IncidentApproval[redacted]";
}
public sealed record C07IncidentPolicyRevision(long Revision,TimeSpan MfaMaxAge,TimeSpan ApprovalMaxAge,
    DateTimeOffset FromUtc,DateTimeOffset UntilUtc,bool Active)
{
    public override string ToString() => "C07IncidentPolicyRevision[redacted]";
}

// Both author and reviewer context must be independently re-read in the same
// transaction as the head. Missing authority sources cannot be synthesized.
public sealed record C07IncidentLockedSnapshot(C07IncidentHead Head,C07IncidentIntent Intent,
    C07IncidentPolicyRevision Policy,C07IncidentAuthority AuthorAuthority,
    C07IncidentEvidence Evidence,DateTimeOffset DatabaseUtc,
    C07IncidentMfa? AuthorProof,C07IncidentApproval? Approval)
{
    public override string ToString() => "C07IncidentLockedSnapshot[redacted]";
}
public sealed record C07IncidentDecision(C07IncidentState Next,long NextVersion)
{
    public override string ToString() => "C07IncidentDecision[redacted;not_a_commit]";
}

public static class C07IncidentTransitionPolicy
{
    private const C07IncidentFacts KnownFacts=(C07IncidentFacts)((1L<<14)-1);

    public static C07IncidentFacts RequiredFacts(C07IncidentState target) => target switch
    {
        C07IncidentState.Triaged => C07IncidentFacts.Classification|C07IncidentFacts.ImpactScope|
            C07IncidentFacts.Owner|C07IncidentFacts.Manifest,
        C07IncidentState.Contained => C07IncidentFacts.MitigationPlan|C07IncidentFacts.Manifest,
        C07IncidentState.Investigated => C07IncidentFacts.Manifest|C07IncidentFacts.CauseOrUnknown|
            C07IncidentFacts.ImpactScope|C07IncidentFacts.Communication,
        C07IncidentState.Recovered => C07IncidentFacts.RecoveryTest|C07IncidentFacts.IntegrityCheck|
            C07IncidentFacts.Manifest,
        C07IncidentState.Reviewed => C07IncidentFacts.Postmortem|C07IncidentFacts.RemediationOwner|
            C07IncidentFacts.FollowupDeadline|C07IncidentFacts.Communication|C07IncidentFacts.ResidualRisk,
        C07IncidentState.Closed => C07IncidentFacts.RecoveryTest|C07IncidentFacts.IntegrityCheck|
            C07IncidentFacts.Postmortem|C07IncidentFacts.NoOpenP0P1|C07IncidentFacts.Manifest|
            C07IncidentFacts.Communication|C07IncidentFacts.ResidualRisk,
        _ => C07IncidentFacts.None
    };

    public static bool RequiresIndependentApproval(C07IncidentState target) =>
        target is C07IncidentState.Contained or C07IncidentState.Recovered or C07IncidentState.Closed;

    private static bool Utc(DateTimeOffset value) => value.Offset==TimeSpan.Zero && value> DateTimeOffset.UnixEpoch;
    private static bool Window(DateTimeOffset from,DateTimeOffset until,DateTimeOffset now) =>
        Utc(from)&&Utc(until)&&from<=now&&now<until;
    private static bool Digest(string? value) => value is { Length:64 } &&
        value.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f') && value.Any(c=>c!='0');
    private static bool Recent(DateTimeOffset at,DateTimeOffset now,TimeSpan maxAge) =>
        Utc(at)&&at<=now&&now-at<=maxAge;

    private static bool Authority(C07IncidentAuthority? a,C07IncidentIntent i,
        C07IncidentDuty duty,DateTimeOffset now) =>
        a is not null && a.Scope==i.Scope && a.Principal is not null && a.Principal.Matches(i.Scope) &&
        a.Duty==duty && a.Target==i.To && a.AuthorityId!=Guid.Empty && a.Revision>0 &&
        a.PolicyRevision==i.PolicyRevision && a.Active && a.RevokedAtUtc is null &&
        Window(a.FromUtc,a.UntilUtc,now);

    private static bool Proof(C07IncidentMfa? p,C07IncidentIntent i,C07IncidentPrincipal principal,
        DateTimeOffset now,TimeSpan maxAge) => p is not null && p.Intent==i &&
        p.Principal==principal && p.ProofId!=Guid.Empty && Recent(p.ConsumedAtUtc,now,maxAge);

    public static C07IncidentDecision? Evaluate(C07IncidentLockedSnapshot? s)
    {
        if(s is null || s.Head is null || s.Intent is null || s.Policy is null ||
           s.AuthorAuthority is null || s.Evidence is null) return null;
        var h=s.Head; var i=s.Intent; var p=s.Policy; var now=s.DatabaseUtc;
        if(i.Scope is null || !i.Scope.IsValid || i.Author is null || !i.Author.Matches(i.Scope) ||
           h.Scope!=i.Scope || h.State!=i.From || h.Version!=i.ExpectedVersion ||
           h.Version<=0 || h.Version==long.MaxValue || !Enum.IsDefined(h.State) ||
           !Enum.IsDefined(i.To) || h.State==C07IncidentState.Closed ||
           (int)i.To!=(int)h.State+1 || !Enum.IsDefined(i.Reason) || i.IdempotencyKey==Guid.Empty ||
           !Digest(i.ManifestSha256) || i.AuthorityId==Guid.Empty || i.AuthorityRevision<=0 ||
           i.PolicyRevision<=0 || !Utc(now) || p.Revision!=i.PolicyRevision || !p.Active ||
           !Window(p.FromUtc,p.UntilUtc,now) || p.MfaMaxAge<=TimeSpan.Zero ||
           p.MfaMaxAge>TimeSpan.FromMinutes(5) || p.ApprovalMaxAge<=TimeSpan.Zero ||
           p.ApprovalMaxAge>TimeSpan.FromMinutes(5)) return null;
        if(!Authority(s.AuthorAuthority,i,C07IncidentDuty.Author,now) ||
           s.AuthorAuthority.Principal!=i.Author || s.AuthorAuthority.AuthorityId!=i.AuthorityId ||
           s.AuthorAuthority.Revision!=i.AuthorityRevision) return null;
        var required=RequiredFacts(i.To);
        var e=s.Evidence;
        if(required==C07IncidentFacts.None || e.Intent!=i || e.EvidenceId==Guid.Empty ||
           !e.ManifestVerified || !Utc(e.VerifiedAtUtc) || e.VerifiedAtUtc>now ||
           e.VerifiedAtUtc<p.FromUtc || (e.Facts&~KnownFacts)!=0 ||
           (e.Facts&required)!=required) return null;
        if(RequiresIndependentApproval(i.To))
        {
            var a=s.Approval;
            if(!Proof(s.AuthorProof,i,i.Author,now,p.MfaMaxAge) ||
               s.AuthorProof!.ConsumedAtUtc<p.FromUtc || s.AuthorProof.ConsumedAtUtc<s.AuthorAuthority.FromUtc ||
               a is null ||
               a.Intent!=i || a.ApprovalId==Guid.Empty ||
               !Authority(a.Reviewer,i,C07IncidentDuty.IndependentReviewer,now) ||
               a.Reviewer.AuthorityId==i.AuthorityId ||
               a.Reviewer.Principal.ActorId==i.Author.ActorId ||
               a.Reviewer.Principal.AccountId==i.Author.AccountId ||
               a.Reviewer.Principal.MembershipId==i.Author.MembershipId ||
               a.Reviewer.Principal.SessionId==i.Author.SessionId ||
               !Proof(a.ReviewerProof,i,a.Reviewer.Principal,now,p.MfaMaxAge) ||
               a.ReviewerProof.ConsumedAtUtc<p.FromUtc || a.ReviewerProof.ConsumedAtUtc<a.Reviewer.FromUtc ||
               a.ReviewerProof.ProofId==s.AuthorProof!.ProofId ||
               !Recent(a.ApprovedAtUtc,now,p.ApprovalMaxAge) ||
               !Utc(a.ExpiresAtUtc) || a.ExpiresAtUtc<=now ||
               a.ExpiresAtUtc-a.ApprovedAtUtc>p.ApprovalMaxAge ||
               a.ApprovedAtUtc<e.VerifiedAtUtc || a.ApprovedAtUtc<a.ReviewerProof.ConsumedAtUtc)
                return null;
        }
        else if(s.AuthorProof is not null || s.Approval is not null)
            return null; // no ambiguous or surplus approval envelope
        return new C07IncidentDecision(i.To,h.Version+1);
    }
}

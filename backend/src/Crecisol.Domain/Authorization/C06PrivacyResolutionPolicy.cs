using Crecisol.Domain.Tenancy;

namespace Crecisol.Domain.Authorization;

// Server-only planning and receipt contracts. A review is not a permission
// to disclose, change or erase data. No law, retention duration, executor,
// response text, delivery address or authority is selected by the browser.
public enum C06PrivacyResolutionEffect
{
    Notice=1, SubjectAccessProjection=2, CategoryRectification=3,
    CategoryMinimization=4, ProcessingRestriction=5
}
public enum C06PrivacyResolutionStatus
{
    EvidenceRequested=1, Deferred=2, NonApplicabilityResponseRecorded=3, CategoryActionRecorded=4
}

public sealed record C06PrivacyVersionRef(Guid Id,long Revision)
{
    public override string ToString()=>"C06PrivacyVersionRef[redacted]";
}
public sealed record C06PrivacyResolutionIntent(
    C06PrivacyReviewScope Scope,C06PrivacyVersionRef Assessment,C06PrivacyVersionRef Attestation,
    C06PrivacyVersionRef Policy,C06PrivacyVersionRef Basis,C06PrivacyVersionRef Authority,
    C06PrivacyVersionRef Plan,C06PrivacyVersionRef Recipient,C06PrivacyVersionRef ResponseTemplate,
    C06PrivacyVersionRef? Handler,C06PrivacyVersionRef? Target,C06PrivacyResolutionEffect Effect,
    Guid PreviousResolutionId,long ExpectedResolutionRevision)
{
    public override string ToString()=>"C06PrivacyResolutionIntent[redacted]";
}

// Explicit separate authority for one effect and exact request. The two
// review permissions never imply resolution authority. Current actor
// revisions must be independently resolved inside the locked adapter.
public sealed record C06PrivacyResolutionAuthority(
    C06PrivacyReviewScope Scope,C06PrivacyVersionRef Version,TenantActorId Actor,
    Guid MembershipId,long AccountRevision,long MembershipRevision,
    Guid ApprovalEvidenceId,C06PrivacyResolutionEffect Effect,
    DateTimeOffset FromUtc,DateTimeOffset UntilUtc,DateTimeOffset? RevokedAtUtc,bool CurrentApproved)
{
    public override string ToString()=>"C06PrivacyResolutionAuthority[redacted]";
}

// An approved, immutable plan references a category-specific handler and
// exact target snapshot, not arbitrary SQL, URLs, objects or field names.
// Protected records, including audit, holds and unrelated data, stay excluded.
public sealed record C06PrivacyResolutionPlan(
    C06PrivacyReviewScope Scope,C06PrivacyVersionRef Version,
    C06PrivacyVersionRef Attestation,C06PrivacyVersionRef Policy,C06PrivacyVersionRef Basis,
    C06PrivacyVersionRef ResponseTemplate,C06PrivacyVersionRef? Handler,C06PrivacyVersionRef? Target,
    C06PrivacyResolutionEffect Effect,Guid ApprovalEvidenceId,
    DateTimeOffset FromUtc,DateTimeOffset UntilUtc,bool CurrentApproved,bool ProtectedRecordsExcluded)
{
    public override string ToString()=>"C06PrivacyResolutionPlan[redacted]";
}

// The future adapter resolves a current, verified subject-specific recipient.
// This intentionally does not require an active subject membership: a separate
// verified identity/recovery path may serve former members. No arbitrary
// mailbox/recipient selector and no exposure of subject identity to a reviewer.
public sealed record C06PrivacyResolutionRecipient(
    C06PrivacyReviewScope Scope,C06PrivacyVersionRef Version,Guid VerificationEvidenceId,
    DateTimeOffset FromUtc,DateTimeOffset UntilUtc,bool CurrentVerified)
{
    public override string ToString()=>"C06PrivacyResolutionRecipient[redacted]";
}
public sealed record C06PrivacyResolutionTarget(
    C06PrivacyReviewScope Scope,C06PrivacyVersionRef Version,C06PrivacyVersionRef Handler,
    Guid VerificationEvidenceId,DateTimeOffset VerifiedAtUtc,bool CurrentVerified,bool ProtectedRecordsExcluded)
{
    public override string ToString()=>"C06PrivacyResolutionTarget[redacted]";
}
public sealed record C06PrivacyResolutionProof(
    C06PrivacyResolutionIntent Intent,TenantId Tenant,TenantActorId Actor,Guid MembershipId,
    Guid SessionId,long SessionRevision,long AccountRevision,long MembershipRevision,DateTimeOffset ConsumedAtUtc)
{
    public override string ToString()=>"C06PrivacyResolutionProof[redacted]";
}

// The subject response is a protected inbox record created transactionally.
// Publication is NOT external delivery, actual reading, or final legal
// compliance. An actual data effect needs a separate verified category receipt.
public sealed record C06PrivacyResolutionExecution(
    C06PrivacyResolutionIntent Intent,Guid ResponsePublicationId,Guid? CategoryExecutionId,
    DateTimeOffset RecordedAtUtc,bool SubjectPublicationVerified,bool CategoryEffectVerified,
    bool ProtectedRecordsPreserved)
{
    public override string ToString()=>"C06PrivacyResolutionExecution[redacted]";
}
public sealed record C06PrivacyResolutionEvent(
    C06PrivacyResolutionIntent Intent,Guid EventId,long Revision,C06PrivacyResolutionStatus Status,
    Guid ResponsePublicationId,Guid? CategoryExecutionId,TenantActorId Actor,Guid MembershipId,
    DateTimeOffset RecordedAtUtc)
{
    public override string ToString()=>"C06PrivacyResolutionEvent[redacted;not_legal_fulfilment]";
}

public sealed record C06LockedPrivacyResolutionEvidence
{
    public required C06OperationalMembershipContext Identity {get;init;}
    public required Guid SessionId {get;init;}
    public required C06PrivacyResolutionIntent Intent {get;init;}
    public required C06PrivacyReviewRequest Request {get;init;}
    public required C06PrivacyPolicyVersion Policy {get;init;}
    public required C06PrivacyAssessmentBasis Basis {get;init;}
    public required C06PrivacyReviewEvent Assessment {get;init;}
    // Latest review event, loaded independently by exact key under lock.
    public required C06PrivacyReviewEvent LatestAttestation {get;init;}
    public required C06PrivacyReviewerAuthority AssessorAuthority {get;init;}
    public required C06PrivacyReviewerAuthority AttesterAuthority {get;init;}
    public required C06PrivacyResolutionAuthority Authority {get;init;}
    public required C06PrivacyResolutionPlan Plan {get;init;}
    public required C06PrivacyResolutionRecipient Recipient {get;init;}
    public required C06PrivacyResolutionTarget? Target {get;init;}
    // Latest resolution, independently looked up under the same lock.
    public required C06PrivacyResolutionEvent? PreviousResolution {get;init;}
    public required C06PrivacyResolutionProof? Proof {get;init;}
    public required C06PrivacyResolutionExecution? Execution {get;init;}
    public required DateTimeOffset NowUtc {get;init;}
    public override string ToString()=>"C06LockedPrivacyResolutionEvidence[redacted;server_only]";
}

public static class C06PrivacyResolutionPolicy
{
    private static bool Utc(DateTimeOffset t)=>t.Offset==TimeSpan.Zero&&t>DateTimeOffset.UnixEpoch;
    private static bool Window(DateTimeOffset from,DateTimeOffset until,DateTimeOffset now)=>
        Utc(from)&&Utc(until)&&from<=now&&now<until;
    private static bool Version(C06PrivacyVersionRef? v)=>v is not null&&v.Id!=Guid.Empty&&v.Revision>0;
    private static bool Exact(C06PrivacyVersionRef? v,Guid id,long revision)=>
        v is not null&&Version(v)&&v.Id==id&&v.Revision==revision;
    private static bool Advances(C06PrivacyVersionRef next,C06PrivacyVersionRef prior)=>
        next.Id!=prior.Id||next.Revision>prior.Revision;
    private static bool Scope(C06PrivacyReviewScope? s)=>s is not null&&s.Tenant is not null&&s.Subject is not null&&
        s.RequestId!=Guid.Empty&&C06PrivacyRequestPolicy.IsRequest(s.Right,s.Category);
    private static bool Reviewer(C06PrivacyReviewerAuthority a,C06PrivacyReviewScope s,
        C06PrivacyReviewEvent e,DateTimeOffset now)=>
        C06PrivacyAssessmentPolicy.LiveAuthority(a,s,now)&&a.Reviewer==e.Reviewer&&
        a.MembershipId==e.ReviewerMembershipId&&a.AuthorityId==e.AuthorityId&&a.Revision==e.AuthorityRevision&&
        a.AccountRevision==e.AccountRevision&&a.MembershipRevision==e.MembershipRevision&&
        a.FromUtc<=e.RecordedAtUtc&&e.RecordedAtUtc<a.UntilUtc&&
        (e.Command==C06PrivacyReviewCommand.Assess?a.MayAssess:a.MayAttest);

    private static C06PrivacyResolutionEffect? RequiredEffect(C06PrivacyReviewOutcome outcome,string right)=>
        outcome switch
        {
            C06PrivacyReviewOutcome.NeedsEvidence or C06PrivacyReviewOutcome.Deferred or
                C06PrivacyReviewOutcome.NotApplicable=>C06PrivacyResolutionEffect.Notice,
            C06PrivacyReviewOutcome.FurtherReview=>right switch
            {
                "access"=>C06PrivacyResolutionEffect.SubjectAccessProjection,
                "rectify"=>C06PrivacyResolutionEffect.CategoryRectification,
                "erase"=>C06PrivacyResolutionEffect.CategoryMinimization,
                "object"=>C06PrivacyResolutionEffect.ProcessingRestriction,
                _=>null
            },
            _=>null
        };

    // No grant or reusable token. Adapter must repeat under transaction locks.
    public static bool CanPrepare(C06LockedPrivacyResolutionEvidence? e)=>Valid(e,false)&&e!.Execution is null;
    public static bool CanExecute(C06LockedPrivacyResolutionEvidence? e)=>Valid(e,true)&&e!.Execution is null;

    // Writer must enforce unused IDs, exact CAS, verified category effects,
    // secure inbox publication, append-only ledger, MFA and audit atomically.
    // If any check fails, rollback; never claim success on a partial effect.
    public static C06PrivacyResolutionEvent? Decide(C06LockedPrivacyResolutionEvidence? e,Guid eventId)
    {
        if(e is null||eventId==Guid.Empty||!Valid(e,true)||e.Execution is not { } x)return null;
        var i=e.Intent;var previous=e.PreviousResolution;var notice=i.Effect==C06PrivacyResolutionEffect.Notice;
        if(eventId==i.PreviousResolutionId||eventId==x.ResponsePublicationId||eventId==x.CategoryExecutionId||
           eventId==i.Assessment.Id||eventId==i.Attestation.Id||
           x.Intent!=i||x.ResponsePublicationId==Guid.Empty||
           x.ResponsePublicationId==previous?.ResponsePublicationId||
           x.ResponsePublicationId==previous?.CategoryExecutionId||
           x.RecordedAtUtc!=e.NowUtc||!x.SubjectPublicationVerified||!x.ProtectedRecordsPreserved||
           (notice&&(x.CategoryEffectVerified||x.CategoryExecutionId is not null))||
           (!notice&&(!x.CategoryEffectVerified||x.CategoryExecutionId is null||
             x.CategoryExecutionId==Guid.Empty||x.CategoryExecutionId==x.ResponsePublicationId||
             x.CategoryExecutionId==previous?.CategoryExecutionId||x.CategoryExecutionId==previous?.ResponsePublicationId)))
            return null;
        var status=e.LatestAttestation.Outcome switch
        {
            C06PrivacyReviewOutcome.NeedsEvidence=>C06PrivacyResolutionStatus.EvidenceRequested,
            C06PrivacyReviewOutcome.Deferred=>C06PrivacyResolutionStatus.Deferred,
            C06PrivacyReviewOutcome.NotApplicable=>C06PrivacyResolutionStatus.NonApplicabilityResponseRecorded,
            _=>C06PrivacyResolutionStatus.CategoryActionRecorded
        };
        return new(i,eventId,checked(i.ExpectedResolutionRevision+1),status,x.ResponsePublicationId,
            x.CategoryExecutionId,e.Identity.ActorId,e.Identity.MembershipId,e.NowUtc);
    }

    private static bool Valid(C06LockedPrivacyResolutionEvidence? e,bool requireProof)
    {
        if(e is null||e.Identity is null||e.Intent is null||e.Request is null||e.Policy is null||
           e.Basis is null||e.Assessment is null||e.LatestAttestation is null||e.AssessorAuthority is null||
           e.AttesterAuthority is null||e.Authority is null||e.Plan is null||e.Recipient is null)return false;
        var i=e.Intent;var s=i.Scope;var now=e.NowUtc;var a=e.Assessment;var t=e.LatestAttestation;
        var p=e.Policy;var b=e.Basis;var auth=e.Authority;var plan=e.Plan;var recipient=e.Recipient;
        if(!Scope(s)||!Utc(now)||e.Identity.VerifiedAtUtc!=now||e.Identity.TenantId!=s.Tenant||
           e.SessionId==Guid.Empty||!Enum.IsDefined(i.Effect)||e.Request.Scope!=s||!e.Request.IntakeIdentityVerified||
           !Utc(e.Request.SubmittedAtUtc)||e.Request.SubmittedAtUtc>now||
           a.Scope!=s||t.Scope!=s||a.Command!=C06PrivacyReviewCommand.Assess||t.Command!=C06PrivacyReviewCommand.Attest||
           !Exact(i.Assessment,a.EventId,a.Revision)||!Exact(i.Attestation,t.EventId,t.Revision)||
           a.EventId==t.EventId||a.Revision==long.MaxValue||t.Revision!=a.Revision+1||t.PreviousEventId!=a.EventId||
           !Utc(a.RecordedAtUtc)||!Utc(t.RecordedAtUtc)||a.RecordedAtUtc<e.Request.SubmittedAtUtc||
           t.RecordedAtUtc<a.RecordedAtUtc||t.RecordedAtUtc>now||a.Reviewer==t.Reviewer||
           a.ReviewerMembershipId==t.ReviewerMembershipId||a.AuthorityId==t.AuthorityId||
           !Reviewer(e.AssessorAuthority,s,a,now)||!Reviewer(e.AttesterAuthority,s,t,now)||
           a.Outcome!=t.Outcome||RequiredEffect(t.Outcome,s.Right)!=i.Effect||
           p.Tenant!=s.Tenant||p.Right!=s.Right||p.Category!=s.Category||!p.CurrentApproved||
           !Exact(i.Policy,p.PolicyId,p.Revision)||p.ApprovalEvidenceId==Guid.Empty||p.PurposeRuleId==Guid.Empty||
           p.LegalBasisRuleId==Guid.Empty||p.RetentionRuleId==Guid.Empty||!Window(p.FromUtc,p.UntilUtc,now)||
           a.PolicyId!=p.PolicyId||t.PolicyId!=p.PolicyId||a.PolicyRevision!=p.Revision||t.PolicyRevision!=p.Revision||
           b.Scope!=s||!b.CurrentVerified||!Exact(i.Basis,b.BasisId,b.Revision)||b.VerificationEvidenceId==Guid.Empty||
           b.PolicyId!=p.PolicyId||b.PolicyRevision!=p.Revision||!Utc(b.EvaluatedAtUtc)||
           b.EvaluatedAtUtc<e.Request.SubmittedAtUtc||b.EvaluatedAtUtc<p.FromUtc||b.EvaluatedAtUtc>a.RecordedAtUtc||
           a.BasisId!=b.BasisId||t.BasisId!=b.BasisId||a.BasisRevision!=b.Revision||t.BasisRevision!=b.Revision||
           C06PrivacyAssessmentPolicy.Outcome(b,now)!=t.Outcome)return false;

        // Revalidate the current independent execution authority; no self
        // resolution and no promotion from reviewer or ordinary read grants.
        if(auth.Scope!=s||!Version(i.Authority)||auth.Version!=i.Authority||!auth.CurrentApproved||
           auth.ApprovalEvidenceId==Guid.Empty||auth.Actor!=e.Identity.ActorId||
           auth.Actor==s.Subject||auth.Actor==a.Reviewer||auth.Actor==t.Reviewer||
           auth.Version.Id==a.AuthorityId||auth.Version.Id==t.AuthorityId||
           auth.MembershipId!=e.Identity.MembershipId||auth.MembershipId==a.ReviewerMembershipId||
           auth.MembershipId==t.ReviewerMembershipId||auth.AccountRevision!=e.Identity.AccountRevision||
           auth.MembershipRevision!=e.Identity.MembershipRevision||auth.RevokedAtUtc is not null||
           auth.Effect!=i.Effect||!Window(auth.FromUtc,auth.UntilUtc,now)||
           plan.Scope!=s||!Version(i.Plan)||plan.Version!=i.Plan||!plan.CurrentApproved||
           plan.ApprovalEvidenceId==Guid.Empty||!plan.ProtectedRecordsExcluded||plan.Effect!=i.Effect||
           plan.Attestation!=i.Attestation||plan.Policy!=i.Policy||plan.Basis!=i.Basis||
           !Version(i.ResponseTemplate)||plan.ResponseTemplate!=i.ResponseTemplate||!Window(plan.FromUtc,plan.UntilUtc,now)||
           plan.FromUtc<t.RecordedAtUtc||recipient.Scope!=s||!Version(i.Recipient)||recipient.Version!=i.Recipient||
           !recipient.CurrentVerified||recipient.VerificationEvidenceId==Guid.Empty||
           !Window(recipient.FromUtc,recipient.UntilUtc,now))return false;

        if(i.Effect==C06PrivacyResolutionEffect.Notice)
        {
            if(i.Handler is not null||i.Target is not null||plan.Handler is not null||plan.Target is not null||
               e.Target is not null)return false;
        }
        else
        {
            var target=e.Target;
            if(!Version(i.Handler)||!Version(i.Target)||plan.Handler!=i.Handler||plan.Target!=i.Target||
               target is null||target.Scope!=s||target.Version!=i.Target||target.Handler!=i.Handler||
               target.VerificationEvidenceId==Guid.Empty||!target.CurrentVerified||!target.ProtectedRecordsExcluded||
               target.VerifiedAtUtc!=now||b.Applicability!=C06PrivacyApplicability.Applicable)return false;
            // Do not treat "further review" as permission to purge. The
            // category handler must independently preserve mandatory records.
            if(i.Effect==C06PrivacyResolutionEffect.CategoryMinimization&&
               (b.Hold!=C06PrivacyHold.Clear||
                (b.Retention!=C06PrivacyRetention.NoMandatoryRetention&&
                 !(b.Retention==C06PrivacyRetention.RetainUntil&&b.RetainUntilUtc<=now))))return false;
        }

        if(i.ExpectedResolutionRevision<0||i.ExpectedResolutionRevision==long.MaxValue)return false;
        var previous=e.PreviousResolution;
        if(previous is null)
        {
            if(i.ExpectedResolutionRevision!=0||i.PreviousResolutionId!=Guid.Empty)return false;
        }
        else if(previous.Intent is null||previous.Intent.Scope!=s||previous.EventId==Guid.Empty||previous.EventId!=i.PreviousResolutionId||
                previous.Revision<=0||previous.Revision!=i.ExpectedResolutionRevision||
                previous.Intent.ExpectedResolutionRevision!=previous.Revision-1||
                !Enum.IsDefined(previous.Status)||previous.ResponsePublicationId==Guid.Empty||
                !Version(previous.Intent.Attestation)||previous.Intent.Attestation.Revision>=t.Revision||
                !Utc(previous.RecordedAtUtc)||previous.RecordedAtUtc<e.Request.SubmittedAtUtc||
                previous.RecordedAtUtc>now||previous.RecordedAtUtc>a.RecordedAtUtc||
                !Version(previous.Intent.Plan)||!Advances(i.Plan,previous.Intent.Plan)||
                (previous.Intent.Target is { } oldTarget&&i.Target is { } newTarget&&
                 (!Version(oldTarget)||!Advances(newTarget,oldTarget))))
            return false;

        var proof=e.Proof;
        return !requireProof||(proof is not null&&proof.Intent==i&&proof.Tenant==s.Tenant&&
            proof.Actor==auth.Actor&&proof.MembershipId==auth.MembershipId&&proof.SessionId==e.SessionId&&
            proof.SessionRevision==e.Identity.SessionRevision&&proof.AccountRevision==e.Identity.AccountRevision&&
            proof.MembershipRevision==e.Identity.MembershipRevision&&proof.ConsumedAtUtc==now);
    }
}

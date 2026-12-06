using Crecisol.Domain.Tenancy;

namespace Crecisol.Domain.Authorization;

/// <summary>Closed self-service privacy request vocabulary, not a legal
/// determination, deletion instruction, export authority or reviewer grant.
/// Retention, legal basis, holds and final disposition require independent
/// assessed policy. Unknown categories and rights never enable a mutation.</summary>
public static class C06PrivacyRequestPolicy
{
    public const string Received="received";
    public const string AssessmentPending="pending";
    public static bool IsRight(string value)=>value is "access" or "rectify" or "erase" or "object";
    public static bool IsCategory(string value)=>value is "profile" or "identity" or "security" or "case-records";
    public static bool IsRequest(string right,string category)=>IsRight(right)&&IsCategory(category);
    // Intake, not fulfilment: only verified own identity can enter the queue.
    // No commercial flag or consent/terms acceptance can substitute identity
    // or automatically reject a request about a subject's own data.
    public static bool MaySubmit(Guid requestKey,string right,string category,string reason)=>
        requestKey!=Guid.Empty && IsRequest(right,category) && reason.Length is >=8 and <=240 &&
        reason.Trim().Length>=8 && !reason.Any(char.IsControl) && reason.Any(char.IsLetterOrDigit);
}

// Separate assessment contract: trusted metadata, not a browser DTO, legal
// rule catalogue, grant to inspect PII or executable disposition instruction.
public enum C06PrivacyReviewCommand { Assess=1, Attest=2 }
public enum C06PrivacyApplicability { Unknown=0, Applicable=1, NotApplicable=2 }
public enum C06PrivacyRetention { Unknown=0, NoMandatoryRetention=1, RetainUntil=2, Indefinite=3 }
public enum C06PrivacyHold { Unknown=0, Clear=1, Active=2 }
public enum C06PrivacyReviewOutcome { NeedsEvidence=1, Deferred=2, NotApplicable=3, FurtherReview=4 }

public sealed record C06PrivacyReviewScope(TenantId Tenant,TenantActorId Subject,Guid RequestId,
    string Right,string Category)
{
    public override string ToString()=>"C06PrivacyReviewScope[redacted]";
}
public sealed record C06PrivacyReviewRequest(C06PrivacyReviewScope Scope,bool IntakeIdentityVerified,
    DateTimeOffset SubmittedAtUtc)
{
    public override string ToString()=>"C06PrivacyReviewRequest[redacted]";
}
// Every reference must be resolved in the approved tenant/category/right
// policy store by the adapter. No hard-coded legal basis or retention period.
public sealed record C06PrivacyPolicyVersion(TenantId Tenant,string Right,string Category,Guid PolicyId,
    long Revision,Guid ApprovalEvidenceId,Guid PurposeRuleId,Guid LegalBasisRuleId,Guid RetentionRuleId,
    DateTimeOffset FromUtc,DateTimeOffset UntilUtc,bool CurrentApproved)
{
    public override string ToString()=>"C06PrivacyPolicyVersion[redacted]";
}
public sealed record C06PrivacyAssessmentBasis(C06PrivacyReviewScope Scope,Guid BasisId,long Revision,
    Guid PolicyId,long PolicyRevision,Guid IdentityEvidenceId,Guid PurposeEvidenceId,Guid LegalEvidenceId,
    Guid RetentionEvidenceId,Guid HoldEvidenceId,Guid VerificationEvidenceId,C06PrivacyApplicability Applicability,
    C06PrivacyRetention Retention,DateTimeOffset? RetainUntilUtc,C06PrivacyHold Hold,
    DateTimeOffset EvaluatedAtUtc,bool CurrentVerified)
{
    public override string ToString()=>"C06PrivacyAssessmentBasis[redacted]";
}
// Authority is explicitly assigned for this exact request. An administrator
// label, ordinary case-read permission or platform access cannot substitute it.
public sealed record C06PrivacyReviewerAuthority(C06PrivacyReviewScope Scope,TenantActorId Reviewer,
    Guid MembershipId,Guid AuthorityId,long Revision,long AccountRevision,long MembershipRevision,
    Guid AuthorityEvidenceId,bool Active,bool MayAssess,bool MayAttest,DateTimeOffset FromUtc,DateTimeOffset UntilUtc,
    DateTimeOffset? RevokedAtUtc)
{
    public override string ToString()=>"C06PrivacyReviewerAuthority[redacted]";
}
public sealed record C06PrivacyReviewIntent(C06PrivacyReviewScope Scope,C06PrivacyReviewCommand Command,
    Guid PolicyId,long PolicyRevision,Guid BasisId,long BasisRevision,Guid AuthorityId,long AuthorityRevision,
    Guid PreviousEventId,long ExpectedRevision,C06PrivacyReviewOutcome Outcome)
{
    public override string ToString()=>"C06PrivacyReviewIntent[redacted]";
}
public sealed record C06PrivacyReviewProof(C06PrivacyReviewIntent Intent,TenantId Tenant,TenantActorId Actor,
    Guid MembershipId,Guid SessionId,long SessionRevision,long AccountRevision,long MembershipRevision,
    DateTimeOffset ConsumedAtUtc)
{
    public override string ToString()=>"C06PrivacyReviewProof[redacted]";
}
// Append-only assessment or attestation. Attestation is not fulfilment,
// delivery, data access, correction, erasure, or a legal authorization.
public sealed record C06PrivacyReviewEvent(C06PrivacyReviewScope Scope,Guid EventId,long Revision,
    Guid PreviousEventId,C06PrivacyReviewCommand Command,C06PrivacyReviewOutcome Outcome,
    Guid PolicyId,long PolicyRevision,Guid BasisId,long BasisRevision,TenantActorId Reviewer,
    Guid ReviewerMembershipId,Guid AuthorityId,long AuthorityRevision,long AccountRevision,
    long MembershipRevision,DateTimeOffset RecordedAtUtc)
{
    public override string ToString()=>"C06PrivacyReviewEvent[redacted;not_a_grant]";
}
public sealed record C06LockedPrivacyReviewEvidence
{
    public required C06OperationalMembershipContext Identity { get; init; }
    public required Guid SessionId { get; init; }
    public required C06PrivacyReviewIntent Intent { get; init; }
    public required C06PrivacyReviewRequest Request { get; init; }
    public required C06PrivacyPolicyVersion Policy { get; init; }
    public required C06PrivacyAssessmentBasis Basis { get; init; }
    public required C06PrivacyReviewerAuthority Authority { get; init; }
    // Read the latest event independently under the transaction lock.
    // Null is meaningful only after a trusted exact lookup.
    public required C06PrivacyReviewEvent? Previous { get; init; }
    public required C06PrivacyReviewerAuthority? PreviousReviewerAuthority { get; init; }
    public required C06PrivacyReviewProof? Proof { get; init; }
    public required DateTimeOffset NowUtc { get; init; }
    public override string ToString()=>"C06LockedPrivacyReviewEvidence[redacted;server_only]";
}

public static class C06PrivacyAssessmentPolicy
{
    private static bool Utc(DateTimeOffset value)=>value.Offset==TimeSpan.Zero&&value>DateTimeOffset.UnixEpoch;
    private static bool ScopeValid(C06PrivacyReviewScope? s)=>s is not null&&s.Tenant is not null&&
        s.Subject is not null&&s.RequestId!=Guid.Empty&&C06PrivacyRequestPolicy.IsRequest(s.Right,s.Category);
    internal static bool LiveAuthority(C06PrivacyReviewerAuthority? a,C06PrivacyReviewScope s,DateTimeOffset now)=>
        a is not null&&a.Scope==s&&a.Reviewer is not null&&a.Reviewer!=s.Subject&&
        a.MembershipId!=Guid.Empty&&a.AuthorityId!=Guid.Empty&&a.AuthorityEvidenceId!=Guid.Empty&&a.Revision>0&&
        a.AccountRevision>0&&a.MembershipRevision>0&&a.Active&&a.RevokedAtUtc is null&&
        Utc(a.FromUtc)&&Utc(a.UntilUtc)&&a.FromUtc<=now&&a.UntilUtc>now;

    // Only request-specific, verified findings enter the state machine.
    // No disposition command exists. Missing evidence is an explicit outcome;
    // it must not become a definitive legal rejection or a positive finding.
    internal static C06PrivacyReviewOutcome? Outcome(C06PrivacyAssessmentBasis b,DateTimeOffset now)
    {
        if(!Enum.IsDefined(b.Applicability)||!Enum.IsDefined(b.Retention)||!Enum.IsDefined(b.Hold))
            return null;
        if(b.Retention==C06PrivacyRetention.RetainUntil)
        {
            if(b.RetainUntilUtc is not { } until||!Utc(until))
                return null;
        }
        else if(b.RetainUntilUtc is not null)return null;

        if(b.IdentityEvidenceId==Guid.Empty||b.PurposeEvidenceId==Guid.Empty||
           b.LegalEvidenceId==Guid.Empty||b.RetentionEvidenceId==Guid.Empty||b.HoldEvidenceId==Guid.Empty||
           b.Applicability==C06PrivacyApplicability.Unknown||b.Retention==C06PrivacyRetention.Unknown||
           b.Hold==C06PrivacyHold.Unknown)
            return C06PrivacyReviewOutcome.NeedsEvidence;
        // Holds and mandatory retention block destructive recommendations;
        // they are NOT a blanket denial of access, correction or opposition.
        if(b.Scope.Right=="erase"&&(b.Hold==C06PrivacyHold.Active||
            b.Retention==C06PrivacyRetention.Indefinite||
            (b.Retention==C06PrivacyRetention.RetainUntil&&b.RetainUntilUtc>now)))
            return C06PrivacyReviewOutcome.Deferred;
        return b.Applicability==C06PrivacyApplicability.NotApplicable
            ?C06PrivacyReviewOutcome.NotApplicable:C06PrivacyReviewOutcome.FurtherReview;
    }

    public static bool CanPrepare(C06LockedPrivacyReviewEvidence? e)=>Valid(e,false);

    public static C06PrivacyReviewEvent? Decide(C06LockedPrivacyReviewEvidence? e,Guid newEventId)
    {
        if(e is null||e.Intent is not { } i||e.Authority is not { } a||
           newEventId==Guid.Empty||newEventId==i.PreviousEventId||!Valid(e,true))return null;
        // Writer must prove this ID unused, compare latest revision, insert
        // this exact event, consume MFA and append audit in one transaction.
        return new(i.Scope,newEventId,checked(i.ExpectedRevision+1),i.PreviousEventId,i.Command,i.Outcome,
            i.PolicyId,i.PolicyRevision,i.BasisId,i.BasisRevision,a.Reviewer,a.MembershipId,
            a.AuthorityId,a.Revision,a.AccountRevision,a.MembershipRevision,e.NowUtc);
    }

    private static bool Valid(C06LockedPrivacyReviewEvidence? e,bool requireProof)
    {
        if(e is null||e.Identity is null||e.Intent is null||e.Request is null||
           e.Policy is null||e.Basis is null||e.Authority is null)return false;
        var i=e.Intent;var s=i.Scope;var q=e.Request;var p=e.Policy;var b=e.Basis;var a=e.Authority;var now=e.NowUtc;
        if(!ScopeValid(s)||!Utc(now)||e.Identity.VerifiedAtUtc!=now||e.Identity.TenantId!=s.Tenant||
           e.SessionId==Guid.Empty||!Enum.IsDefined(i.Command)||!Enum.IsDefined(i.Outcome)||
           q.Scope!=s||!q.IntakeIdentityVerified||!Utc(q.SubmittedAtUtc)||q.SubmittedAtUtc>now||
           !LiveAuthority(a,s,now)||a.Reviewer!=e.Identity.ActorId||a.MembershipId!=e.Identity.MembershipId||
           a.AccountRevision!=e.Identity.AccountRevision||a.MembershipRevision!=e.Identity.MembershipRevision||
           i.AuthorityId!=a.AuthorityId||i.AuthorityRevision!=a.Revision||
           (i.Command==C06PrivacyReviewCommand.Assess&&!a.MayAssess)||
           (i.Command==C06PrivacyReviewCommand.Attest&&!a.MayAttest)||
           p.Tenant!=s.Tenant||p.Right!=s.Right||p.Category!=s.Category||!p.CurrentApproved||
           p.PolicyId==Guid.Empty||p.Revision<=0||p.ApprovalEvidenceId==Guid.Empty||
           p.PurposeRuleId==Guid.Empty||p.LegalBasisRuleId==Guid.Empty||p.RetentionRuleId==Guid.Empty||
           !Utc(p.FromUtc)||!Utc(p.UntilUtc)||p.FromUtc>now||p.UntilUtc<=now||
           i.PolicyId!=p.PolicyId||i.PolicyRevision!=p.Revision||
           b.Scope!=s||!b.CurrentVerified||b.BasisId==Guid.Empty||b.VerificationEvidenceId==Guid.Empty||b.Revision<=0||
           b.PolicyId!=p.PolicyId||b.PolicyRevision!=p.Revision||
           i.BasisId!=b.BasisId||i.BasisRevision!=b.Revision||
           !Utc(b.EvaluatedAtUtc)||b.EvaluatedAtUtc<q.SubmittedAtUtc||b.EvaluatedAtUtc>now||
           b.EvaluatedAtUtc<p.FromUtc||b.EvaluatedAtUtc>=p.UntilUtc||
           i.ExpectedRevision<0||i.ExpectedRevision==long.MaxValue||
           (i.Command==C06PrivacyReviewCommand.Assess&&i.ExpectedRevision>long.MaxValue-2)||
           Outcome(b,now)!=i.Outcome)return false;

        var previous=e.Previous;
        if(previous is null)
        {
            if(i.Command!=C06PrivacyReviewCommand.Assess||i.ExpectedRevision!=0||
               i.PreviousEventId!=Guid.Empty||e.PreviousReviewerAuthority is not null)return false;
        }
        else
        {
            if(previous.Scope!=s||previous.EventId==Guid.Empty||i.PreviousEventId!=previous.EventId||
               previous.Revision<=0||i.ExpectedRevision!=previous.Revision||
               !Enum.IsDefined(previous.Command)||!Enum.IsDefined(previous.Outcome)||
               !Utc(previous.RecordedAtUtc)||previous.RecordedAtUtc<q.SubmittedAtUtc||
               previous.RecordedAtUtc>now||previous.BasisId==Guid.Empty||previous.BasisRevision<=0||
               previous.PolicyId==Guid.Empty||previous.PolicyRevision<=0)return false;
            if(i.Command==C06PrivacyReviewCommand.Assess)
            {
                // A new assessment must be backed by strictly newer
                // verified evidence; an earlier decision is never overwritten.
                if(b.Revision<=previous.BasisRevision||b.BasisId==previous.BasisId||
                   b.EvaluatedAtUtc<previous.RecordedAtUtc||
                   e.PreviousReviewerAuthority is not null)return false;
            }
            else
            {
                var prior=e.PreviousReviewerAuthority;
                if(previous.Command!=C06PrivacyReviewCommand.Assess||previous.Reviewer==a.Reviewer||
                   previous.ReviewerMembershipId==a.MembershipId||previous.AuthorityId==a.AuthorityId||
                   previous.BasisId!=b.BasisId||previous.BasisRevision!=b.Revision||
                   previous.PolicyId!=p.PolicyId||previous.PolicyRevision!=p.Revision||
                   previous.Outcome!=i.Outcome||!LiveAuthority(prior,s,now)||prior is null||
                   !prior.MayAssess||prior.Reviewer!=previous.Reviewer||
                   previous.RecordedAtUtc<prior.FromUtc||previous.RecordedAtUtc>=prior.UntilUtc||
                   prior.MembershipId!=previous.ReviewerMembershipId||prior.AuthorityId!=previous.AuthorityId||
                   prior.Revision!=previous.AuthorityRevision||prior.AccountRevision!=previous.AccountRevision||
                   prior.MembershipRevision!=previous.MembershipRevision)return false;
            }
        }

        var proof=e.Proof;
        return !requireProof||(proof is not null&&proof.Intent==i&&proof.Tenant==s.Tenant&&
            proof.Actor==a.Reviewer&&proof.MembershipId==a.MembershipId&&proof.SessionId==e.SessionId&&
            proof.SessionRevision==e.Identity.SessionRevision&&proof.AccountRevision==a.AccountRevision&&
            proof.MembershipRevision==a.MembershipRevision&&proof.ConsumedAtUtc==now);
    }
}

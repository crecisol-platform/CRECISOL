using Crecisol.Domain.Tenancy;

namespace Crecisol.Domain.Authorization;

// Narrow optional-photo treatments only. Ordinary profile projection includes
// the hasPhoto flag and the raster endpoint. Subject-right access, removal,
// retention and mandatory identity/security processing are distinct purposes.
public enum C06OptionalProfilePhotoTreatment
{
    OrdinaryProjection=1, Upload=2
}

// Server-only state, keyed by tenant and subject (not by request or session).
// Revision zero is synthesized ONLY after an authoritative locked lookup
// proves absence. An unavailable lookup must never be converted to zero.
// This version models one monotonic restriction, not its future lifting.
public sealed record C06ProfilePhotoRestrictionState(
    TenantId Tenant,TenantActorId Subject,long Revision,Guid? RequestId,
    DateTimeOffset? RestrictedAtUtc)
{
    public override string ToString()=>"C06ProfilePhotoRestrictionState[redacted]";
}

public sealed record C06LockedProfilePhotoRestriction(
    C06ProfilePhotoRestrictionState State,DateTimeOffset VerifiedAtUtc)
{
    public override string ToString()=>"C06LockedProfilePhotoRestriction[redacted;server_only]";
}

public sealed record C06ProfilePhotoRestrictionSource(
    C06PrivacyReviewScope Scope,C06PrivacyVersionRef Plan,C06PrivacyVersionRef Target,
    C06PrivacyVersionRef Handler,Guid PlanApprovalEvidenceId,Guid TargetVerificationEvidenceId,
    Guid PurposeRuleId,Guid PurposeEvidenceId,Guid RestrictionApprovalEvidenceId,
    C06ProfilePhotoRestrictionState ApprovedBefore,DateTimeOffset VerifiedAtUtc,bool CurrentVerified)
{
    public override string ToString()=>"C06ProfilePhotoRestrictionSource[redacted]";
}

public sealed record C06ProfilePhotoRestrictionMutation(
    C06PrivacyResolutionIntent Intent,C06ProfilePhotoRestrictionState Before,
    C06ProfilePhotoRestrictionState After)
{
    public override string ToString()=>"C06ProfilePhotoRestrictionMutation[redacted;not_a_receipt]";
}

/// <summary>
/// Candidate domain contract for object/profile, limited to ordinary
/// projection and uploads of the optional photo. No deletion or change to
/// profile bytes, credentials, membership, audit, retention or hold records.
/// A successful plan does not prove any runtime restriction. An adapter must
/// lock the same tenant/subject for writes AND optional processing, verify
/// evidence, persist the transition, consume MFA and publish atomically.
/// Never use this policy as a replacement for normal identity authorization.
/// </summary>
public static class C06ProfilePhotoRestrictionPolicy
{
    public static C06PrivacyVersionRef Handler {get;}=
        new(Guid.Parse("7f060011-a001-4000-8000-000000000004"),1);

    private static bool UtcMicrosecond(DateTimeOffset value)=>
        value.Offset==TimeSpan.Zero&&value>DateTimeOffset.UnixEpoch&&value.UtcDateTime.Ticks%10==0;

    private static bool Valid(C06LockedProfilePhotoRestriction? locked,TenantId tenant,
        TenantActorId subject,DateTimeOffset now)
    {
        if(tenant is null||subject is null||!UtcMicrosecond(now)||
           locked?.State is not { } row||locked.VerifiedAtUtc!=now||
           locked.VerifiedAtUtc.Offset!=TimeSpan.Zero||
           row.Tenant!=tenant||row.Subject!=subject)return false;
        return row.Revision switch
        {
            0=>row.RequestId is null&&row.RestrictedAtUtc is null,
            1=>row.RequestId is Guid request&&request!=Guid.Empty&&
               row.RestrictedAtUtc is DateTimeOffset since&&UtcMicrosecond(since)&&since<=now,
            _=>false
        };
    }

    // Restriction is durable, independent of expiry/revocation of the old
    // resolution authority, request visibility or current photo presence.
    // Unknown treatments and unknown/corrupt state fail closed.
    public static bool MayProcess(C06OptionalProfilePhotoTreatment treatment,TenantId tenant,
        TenantActorId subject,C06LockedProfilePhotoRestriction? locked,DateTimeOffset now)=>
        (treatment is C06OptionalProfilePhotoTreatment.OrdinaryProjection or C06OptionalProfilePhotoTreatment.Upload)&&
        Valid(locked,tenant,subject,now)&&locked!.State.Revision==0;

    public static bool CanPrepare(C06LockedPrivacyResolutionEvidence? evidence,
        C06ProfilePhotoRestrictionSource? source,C06LockedProfilePhotoRestriction? locked)=>
        Build(evidence,source,locked,false) is not null;

    public static C06ProfilePhotoRestrictionMutation? PlanAfterMfa(
        C06LockedPrivacyResolutionEvidence? evidence,C06ProfilePhotoRestrictionSource? source,
        C06LockedProfilePhotoRestriction? locked)=>Build(evidence,source,locked,true);

    private static C06ProfilePhotoRestrictionMutation? Build(
        C06LockedPrivacyResolutionEvidence? evidence,C06ProfilePhotoRestrictionSource? source,
        C06LockedProfilePhotoRestriction? locked,bool confirmed)
    {
        if(evidence is null||source is null||locked is null)return null;
        if(confirmed?!C06PrivacyResolutionPolicy.CanExecute(evidence):
            (evidence.Proof is not null||!C06PrivacyResolutionPolicy.CanPrepare(evidence)))return null;
        var i=evidence.Intent;var target=evidence.Target;var now=evidence.NowUtc;
        if(i.Scope.Right!="object"||i.Scope.Category!="profile"||
           i.Effect!=C06PrivacyResolutionEffect.ProcessingRestriction||i.Handler!=Handler||
           target is null||target.Handler!=Handler||source.Handler!=Handler||
           source.Scope!=i.Scope||source.Plan!=i.Plan||
           source.Target!=i.Target||source.Target!=target.Version||
           source.PlanApprovalEvidenceId!=evidence.Plan.ApprovalEvidenceId||
           source.TargetVerificationEvidenceId!=target.VerificationEvidenceId||
           source.PurposeRuleId!=evidence.Policy.PurposeRuleId||
           source.PurposeEvidenceId!=evidence.Basis.PurposeEvidenceId||
           source.RestrictionApprovalEvidenceId==Guid.Empty||
           source.RestrictionApprovalEvidenceId==source.PlanApprovalEvidenceId||
           source.RestrictionApprovalEvidenceId==source.TargetVerificationEvidenceId||
           source.RestrictionApprovalEvidenceId==source.PurposeEvidenceId||
           !source.CurrentVerified||source.VerifiedAtUtc!=now||
           source.VerifiedAtUtc.Offset!=TimeSpan.Zero||
           !Valid(locked,i.Scope.Tenant,i.Scope.Subject,now)||
           locked.State.Revision!=0||source.ApprovedBefore!=locked.State)return null;

        // A repeated request is not a second effective restriction. Store a
        // unique tenant/subject key and reject a competing insertion.
        return new(i,locked.State,locked.State with
            {Revision=1,RequestId=i.Scope.RequestId,RestrictedAtUtc=now});
    }

    public static bool MatchesApplied(C06LockedPrivacyResolutionEvidence? evidence,
        C06ProfilePhotoRestrictionSource? source,C06LockedProfilePhotoRestriction? lockedBefore,
        C06ProfilePhotoRestrictionMutation? mutation,C06LockedProfilePhotoRestriction? observedAfter)
    {
        var expected=PlanAfterMfa(evidence,source,lockedBefore);
        return expected is not null&&mutation==expected&&
            Valid(observedAfter,expected.After.Tenant,expected.After.Subject,evidence!.NowUtc)&&
            observedAfter!.State==expected.After;
    }
}

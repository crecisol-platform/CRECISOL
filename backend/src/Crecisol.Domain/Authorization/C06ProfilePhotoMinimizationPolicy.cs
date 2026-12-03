namespace Crecisol.Domain.Authorization;

// Server-only commitments from independently authenticated, locked records.
// Commitments are purpose-separated HMACs of the protected profile envelope
// and exact photo bytes; the adapter must verify them, not accept browser
// digests. No plaintext profile fields or photo bytes enter this contract.
public sealed record C06ProfilePhotoMinimizationSnapshot(
    C06PrivacyReviewScope Scope,DateTimeOffset UpdatedAtUtc,long CommitmentKeyVersion,
    string ProtectedProfileCommitment,int PhotoState,string? PhotoCommitment)
{
    public override string ToString()=>"C06ProfilePhotoMinimizationSnapshot[redacted]";
}

public sealed record C06ProfilePhotoMinimizationSource(
    C06PrivacyReviewScope Scope,C06PrivacyVersionRef Plan,C06PrivacyVersionRef Target,
    C06PrivacyVersionRef Handler,Guid PlanApprovalEvidenceId,Guid TargetVerificationEvidenceId,
    Guid PhotoRemovalEvidenceId,C06ProfilePhotoMinimizationSnapshot ApprovedBefore,
    DateTimeOffset VerifiedAtUtc,bool CurrentVerified)
{
    public override string ToString()=>"C06ProfilePhotoMinimizationSource[redacted]";
}

// An expected mutation is not a receipt, legal fulfilment or proof of purge.
public sealed record C06ProfilePhotoMinimizationMutation(
    C06PrivacyResolutionIntent Intent,C06ProfilePhotoMinimizationSnapshot Before,
    C06ProfilePhotoMinimizationSnapshot After)
{
    public override string ToString()=>"C06ProfilePhotoMinimizationMutation[redacted;not_a_receipt]";
}

/// <summary>
/// First narrow erase/profile handler: remove only the optional profile photo.
/// The approved old snapshot, both commitments and their key version must
/// match the locked current row. Retention/hold, independent authority,
/// attestation, recipient, exact target and consumed MFA are enforced by the
/// common resolution policy. No account, credential, name, language, time
/// zone, membership, audit or other protected record may change.
/// This domain contract is not wired to any writer, HTTP route or grant.
/// </summary>
public static class C06ProfilePhotoMinimizationPolicy
{
    public static C06PrivacyVersionRef Handler {get;}=
        new(Guid.Parse("7f060011-a001-4000-8000-000000000003"),1);

    private static bool UtcMicrosecond(DateTimeOffset value)=>
        value.Offset==TimeSpan.Zero&&value>DateTimeOffset.UnixEpoch&&value.UtcDateTime.Ticks%10==0;

    private static bool Commitment(string? value)=>
        value is {Length:64}&&value.All(c=>c is >= '0' and <= '9' or >= 'A' and <= 'F')&&
        value.Any(c=>c!='0');

    private static bool ValidSnapshot(C06ProfilePhotoMinimizationSnapshot? row)=>
        row is not null&&row.Scope is not null&&UtcMicrosecond(row.UpdatedAtUtc)&&
        row.CommitmentKeyVersion>0&&Commitment(row.ProtectedProfileCommitment)&&
        (row.PhotoState==0?row.PhotoCommitment is null:
            row.PhotoState==2&&Commitment(row.PhotoCommitment)&&
            row.PhotoCommitment!=row.ProtectedProfileCommitment);

    public static bool CanPrepare(C06LockedPrivacyResolutionEvidence? evidence,
        C06ProfilePhotoMinimizationSource? source,C06ProfilePhotoMinimizationSnapshot? lockedBefore)=>
        Build(evidence,source,lockedBefore,false) is not null;

    public static C06ProfilePhotoMinimizationMutation? PlanAfterMfa(
        C06LockedPrivacyResolutionEvidence? evidence,C06ProfilePhotoMinimizationSource? source,
        C06ProfilePhotoMinimizationSnapshot? lockedBefore)=>Build(evidence,source,lockedBefore,true);

    private static C06ProfilePhotoMinimizationMutation? Build(
        C06LockedPrivacyResolutionEvidence? evidence,C06ProfilePhotoMinimizationSource? source,
        C06ProfilePhotoMinimizationSnapshot? lockedBefore,bool confirmed)
    {
        if(evidence is null||source is null||lockedBefore is null)return null;
        if(confirmed?!C06PrivacyResolutionPolicy.CanExecute(evidence):
            (evidence.Proof is not null||!C06PrivacyResolutionPolicy.CanPrepare(evidence)))return null;
        var i=evidence.Intent;var target=evidence.Target;
        if(i.Scope.Right!="erase"||i.Scope.Category!="profile"||
           i.Effect!=C06PrivacyResolutionEffect.CategoryMinimization||i.Handler!=Handler||
           target is null||target.Handler!=Handler||source.Handler!=Handler||
           source.Scope!=i.Scope||lockedBefore.Scope!=i.Scope||source.Plan!=i.Plan||
           source.Target!=i.Target||source.Target!=target.Version||
           source.PlanApprovalEvidenceId!=evidence.Plan.ApprovalEvidenceId||
           source.TargetVerificationEvidenceId!=target.VerificationEvidenceId||
           source.PhotoRemovalEvidenceId==Guid.Empty||
           source.PhotoRemovalEvidenceId==source.PlanApprovalEvidenceId||
           source.PhotoRemovalEvidenceId==source.TargetVerificationEvidenceId||
           !source.CurrentVerified||!UtcMicrosecond(evidence.NowUtc)||
           source.VerifiedAtUtc!=evidence.NowUtc||source.VerifiedAtUtc.Offset!=TimeSpan.Zero||
           !ValidSnapshot(lockedBefore)||!ValidSnapshot(source.ApprovedBefore)||
           source.ApprovedBefore!=lockedBefore||lockedBefore.UpdatedAtUtc>=evidence.NowUtc||
           lockedBefore.PhotoState!=2)return null;

        // Never turn an already absent photo into a false positive effect.
        // Preserve the exact protected profile envelope commitment and key
        // version; a future adapter must re-read all affected state under lock.
        return new(i,lockedBefore,lockedBefore with
        {PhotoState=0,PhotoCommitment=null,UpdatedAtUtc=evidence.NowUtc});
    }

    public static bool MatchesApplied(C06LockedPrivacyResolutionEvidence? evidence,
        C06ProfilePhotoMinimizationSource? source,C06ProfilePhotoMinimizationSnapshot? lockedBefore,
        C06ProfilePhotoMinimizationMutation? mutation,C06ProfilePhotoMinimizationSnapshot? observedAfter)
    {
        var expected=PlanAfterMfa(evidence,source,lockedBefore);
        return expected is not null&&mutation==expected&&ValidSnapshot(observedAfter)&&
            observedAfter==expected.After;
    }
}

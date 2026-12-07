using System.Text;
using Crecisol.Domain.Identity;

namespace Crecisol.Domain.Authorization;

// Internal values reconstructed from the authenticated profile row and an
// independently approved, authenticated source. Never a browser contract.
// The adapter must verify the exact encrypted row and photo commitment while
// locked, and must not persist or log a plaintext copy of these values.
public sealed record C06ProfileRectificationSnapshot(
    C06PrivacyReviewScope Scope,DateTimeOffset UpdatedAtUtc,string DisplayName,
    string Language,string TimeZone,int PhotoState,string? PhotoCommitment)
{
    public override string ToString()=>"C06ProfileRectificationSnapshot[redacted]";
}

public enum C06ProfileRectificationPreference : byte { Language=1,TimeZone=2 }
public sealed record C06ProfileRectificationPreferencePatch(C06ProfileRectificationPreference Field,string Value)
{
    public override string ToString()=>"C06ProfileRectificationPreferencePatch[redacted]";
}

public sealed record C06ProfileRectificationSource(
    C06PrivacyReviewScope Scope,C06PrivacyVersionRef Plan,C06PrivacyVersionRef Target,
    C06PrivacyVersionRef Handler,Guid PlanApprovalEvidenceId,Guid TargetVerificationEvidenceId,
    Guid ReplacementEvidenceId,
    C06ProfileRectificationSnapshot ApprovedBefore,string ReplacementDisplayName,
    DateTimeOffset VerifiedAtUtc,bool CurrentVerified,C06ProfileRectificationPreferencePatch? PreferencePatch=null)
{
    public override string ToString()=>"C06ProfileRectificationSource[redacted]";
}

// No grant, receipt or assertion that a database effect has occurred.
// Only the exact independently authorized single-field transformation is represented.
public sealed record C06ProfileRectificationMutation(
    C06PrivacyResolutionIntent Intent,C06ProfileRectificationSnapshot Before,
    C06ProfileRectificationSnapshot After)
{
    public override string ToString()=>"C06ProfileRectificationMutation[redacted;not_a_receipt]";
}

/// <summary>
/// Closed rectify/profile handler: name (v1) or one approved language/timezone
/// preference (v2), exact old/new values, independent authorization and MFA.
/// No photo, account, credential or membership changes.
/// An adapter must still perform the CAS, verify the actual readback, preserve
/// all protected records and commit MFA, audit, effect and publication together.
/// </summary>
public static class C06ProfileRectificationPolicy
{
    public static C06PrivacyVersionRef Handler {get;}=
        new(Guid.Parse("7f060011-a001-4000-8000-000000000002"),1);

    private static bool UtcMicrosecond(DateTimeOffset value)=>
        value.Offset==TimeSpan.Zero&&value>DateTimeOffset.UnixEpoch&&value.UtcDateTime.Ticks%10==0;

    private static bool PhotoMatchesShape(C06ProfileRectificationSnapshot row)=>
        row.PhotoState==0?row.PhotoCommitment is null:
        row.PhotoState==2&&row.PhotoCommitment is {Length:64} hash&&
        hash.All(c=>c is >= '0' and <= '9' or >= 'A' and <= 'F')&&hash.Any(c=>c!='0');

    private static bool ValidSnapshot(C06ProfileRectificationSnapshot? row)=>
        row is not null&&row.Scope is not null&&UtcMicrosecond(row.UpdatedAtUtc)&&
        row.DisplayName is {Length:<=80}&&row.Language is ("es-HN" or "es" or "en")&&
        row.TimeZone is {Length:>=1 and <=64}&&
        row.TimeZone.All(c=>char.IsAsciiLetterOrDigit(c)||c is '/' or '_' or '+' or '-')&&
        PhotoMatchesShape(row);

    public static PrivateDisplayName? ParseReplacement(string? value)
    {
        // The operational encrypted profile has an 80 UTF-16-unit limit.
        // Reuse the existing stricter private-display-name value object;
        // do not reinterpret, silently trim or normalize an approved value.
        if(value is not {Length:>=2 and <=80})return null;
        try
        {
            var name=PrivateDisplayName.Parse(value);
            foreach(var rune in name.Value.EnumerateRunes())
                if(Rune.IsLetterOrDigit(rune))return name;
            return null;
        }
        catch(InvalidOperationException){return null;}
        catch(ArgumentException){return null;}
    }

    public static bool ValidPreferencePatch(C06ProfileRectificationPreferencePatch? patch)=>
        patch is not null&&(patch.Field switch
        {
            C06ProfileRectificationPreference.Language=>patch.Value is "es-HN" or "es" or "en",
            C06ProfileRectificationPreference.TimeZone=>patch.Value is {Length:>=1 and <=64} zone&&
                zone.All(c=>char.IsAsciiLetterOrDigit(c)||c is '/' or '_' or '+' or '-')&&
                TimeZoneInfo.TryFindSystemTimeZoneById(zone,out _),
            _=>false
        });

    public static bool CanPrepare(C06LockedPrivacyResolutionEvidence? evidence,
        C06ProfileRectificationSource? source,C06ProfileRectificationSnapshot? lockedBefore)=>
        Build(evidence,source,lockedBefore,false) is not null;

    public static C06ProfileRectificationMutation? PlanAfterMfa(
        C06LockedPrivacyResolutionEvidence? evidence,C06ProfileRectificationSource? source,
        C06ProfileRectificationSnapshot? lockedBefore)=>Build(evidence,source,lockedBefore,true);

    private static C06ProfileRectificationMutation? Build(
        C06LockedPrivacyResolutionEvidence? evidence,C06ProfileRectificationSource? source,
        C06ProfileRectificationSnapshot? lockedBefore,bool confirmed)
    {
        if(evidence is null||source is null||lockedBefore is null)return null;
        if(confirmed?!C06PrivacyResolutionPolicy.CanExecute(evidence):
            !C06PrivacyResolutionPolicy.CanPrepare(evidence))return null;
        var i=evidence.Intent;
        var target=evidence.Target;
        if(i.Scope.Right!="rectify"||i.Scope.Category!="profile"||
           i.Effect!=C06PrivacyResolutionEffect.CategoryRectification||i.Handler!=Handler||
           target is null||target.Handler!=Handler||source.Handler!=Handler||
           source.Scope!=i.Scope||lockedBefore.Scope!=i.Scope||source.Plan!=i.Plan||
           source.Target!=i.Target||source.Target!=target.Version||
           source.PlanApprovalEvidenceId!=evidence.Plan.ApprovalEvidenceId||
           source.TargetVerificationEvidenceId!=target.VerificationEvidenceId||
           source.ReplacementEvidenceId==Guid.Empty||
           !source.CurrentVerified||!UtcMicrosecond(source.VerifiedAtUtc)||
           source.VerifiedAtUtc!=evidence.NowUtc||!UtcMicrosecond(evidence.NowUtc)||
           !ValidSnapshot(lockedBefore)||!ValidSnapshot(source.ApprovedBefore)||
           source.ApprovedBefore!=lockedBefore||lockedBefore.UpdatedAtUtc>=evidence.NowUtc)return null;

        // This deliberately narrow overwrite has no old-value preservation
        // mechanism. Do not execute it while retention/hold requires one.
        // This is a handler denial, not a legal rejection of rectification.
        if(!CanOverwriteWithoutPreservation(evidence.Basis,evidence.NowUtc))return null;

        if(source.PreferencePatch is { } patch)
        {
            if(source.ReplacementDisplayName!=""||!ValidPreferencePatch(patch))return null;
            C06ProfileRectificationSnapshot? after=patch.Field switch
            {
                C06ProfileRectificationPreference.Language when patch.Value!=lockedBefore.Language=>
                    lockedBefore with {Language=patch.Value,UpdatedAtUtc=evidence.NowUtc},
                C06ProfileRectificationPreference.TimeZone when patch.Value!=lockedBefore.TimeZone=>
                    lockedBefore with {TimeZone=patch.Value,UpdatedAtUtc=evidence.NowUtc},
                _=>null
            };
            return after is null?null:new(i,lockedBefore,after);
        }
        var name=ParseReplacement(source.ReplacementDisplayName);
        if(name is null||name.Value==lockedBefore.DisplayName)return null;
        return new(i,lockedBefore,lockedBefore with
        {DisplayName=name.Value,UpdatedAtUtc=evidence.NowUtc});
    }

    // Shared conservative gate for authorized opening and actual mutation.
    // Does not determine legal disposition or replace live evidence.
    public static bool CanOverwriteWithoutPreservation(C06PrivacyAssessmentBasis? basis,DateTimeOffset now)
    {
        if(basis is null||!UtcMicrosecond(now)||basis.Hold!=C06PrivacyHold.Clear||
           (basis.Retention!=C06PrivacyRetention.NoMandatoryRetention&&
            !(basis.Retention==C06PrivacyRetention.RetainUntil&&
              basis.RetainUntilUtc is { } until&&until<=now)))return false;
        return true;
    }

    // The adapter supplies an independently re-read row under the same lock.
    // No synthetic success flag can replace the exact before/after comparison.
    public static bool MatchesApplied(C06LockedPrivacyResolutionEvidence? evidence,
        C06ProfileRectificationSource? source,C06ProfileRectificationSnapshot? lockedBefore,
        C06ProfileRectificationMutation? mutation,C06ProfileRectificationSnapshot? observedAfter)
    {
        var expected=PlanAfterMfa(evidence,source,lockedBefore);
        return expected is not null&&mutation==expected&&ValidSnapshot(observedAfter)&&
            observedAfter==expected.After;
    }
}

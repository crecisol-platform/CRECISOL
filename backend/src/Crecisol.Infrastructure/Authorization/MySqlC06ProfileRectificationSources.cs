using System.Data;
using Crecisol.Domain.Authorization;
using MySqlConnector;

namespace Crecisol.Infrastructure.Authorization;

// This record carries only metadata and a keyed commitment, never the
// original profile, photo or replacement value. It is not an authority.
// Resolve the opaque replacement reference independently before verifying.
internal sealed class C06ProfileRectificationStoredSource
{
    private readonly byte[] commitment;
    internal C06ProfileRectificationBinding Binding {get;}
    internal long CommitmentKeyVersion {get;}
    internal DateTimeOffset RecordedAtUtc {get;}
    internal C06ProfileRectificationStoredSource(C06ProfileRectificationBinding binding,
        long commitmentKeyVersion,DateTimeOffset recordedAtUtc,byte[] commitment)
    {
        Binding=binding;CommitmentKeyVersion=commitmentKeyVersion;RecordedAtUtc=recordedAtUtc;
        this.commitment=(byte[])commitment.Clone();
    }

    // The independent, trusted caller must supply the authenticated original
    // ciphertext, original photo bytes and approved replacement ciphertext.
    // The source metadata reader has no privileges for those payloads.
    internal bool MatchesCiphertexts(long keyVersion,ReadOnlySpan<byte> dedicatedKey,
        ReadOnlySpan<byte> currentProfile,ReadOnlySpan<byte> currentPhoto,
        ReadOnlySpan<byte> approvedReplacement)=>
        keyVersion==CommitmentKeyVersion&&
        C06ProfileRectificationCommitment.Matches(dedicatedKey,Binding,currentProfile,currentPhoto,
            approvedReplacement,commitment);

    internal byte[]? ConfirmationIntent(ReadOnlySpan<byte> intentKey,C06LockedPrivacyResolutionEvidence evidence,
        long replacementKeyVersion)=>C06ProfileRectificationCommitment.ConfirmationIntent(intentKey,evidence,Binding,
            CommitmentKeyVersion,replacementKeyVersion,commitment);

    public override string ToString()=>"C06ProfileRectificationStoredSource[redacted;not_a_grant]";
}

/// <summary>
/// Read-only, serializable source comparison. It verifies current immutable
/// metadata and holds the relevant row/range locks in the caller's transaction.
/// A match alone does not authorize reading, changing or disclosing a profile.
/// Resolver identity, both live reviewer authorities, recipient, retention,
/// hold, authenticated payload, actual MFA and CAS must be verified separately
/// before a future writer can apply an effect.
/// </summary>
internal sealed class MySqlC06ProfileRectificationSources(MySqlConnection connection,MySqlTransaction transaction)
{
    private static bool Version(C06PrivacyVersionRef? v)=>v is not null&&v.Id!=Guid.Empty&&v.Revision>0;
    private static bool Utc(DateTimeOffset t)=>t.Offset==TimeSpan.Zero&&t>DateTimeOffset.UnixEpoch&&t.UtcTicks%10==0;
    private static byte[] Key(Guid value)=>value.ToByteArray(bigEndian:true);
    private static DateTimeOffset Time(DateTime value)=>new(DateTime.SpecifyKind(value,DateTimeKind.Utc));

    internal async Task<C06ProfileRectificationStoredSource?> ReadExactAsync(C06PrivacyReviewScope? scope,
        C06PrivacyResolutionPlan? plan,C06PrivacyResolutionTarget? target,DateTimeOffset now,CancellationToken ct)
    {
        if(transaction.Connection!=connection||transaction.IsolationLevel!=IsolationLevel.Serializable)
            throw new InvalidOperationException("Serializable rectification source transaction required.");
        if(scope is null||scope.Tenant is null||scope.Subject is null||scope.Tenant.Value==Guid.Empty||
           scope.Subject.Value==Guid.Empty||scope.RequestId==Guid.Empty||scope.Right!="rectify"||
           scope.Category!="profile"||!Utc(now)||plan is null||target is null||
           plan.Scope!=scope||target.Scope!=scope||!Version(plan.Version)||!Version(target.Version)||
           !Version(plan.Attestation)||!Version(plan.Policy)||!Version(plan.Basis)||!Version(plan.ResponseTemplate)||
           plan.Effect!=C06PrivacyResolutionEffect.CategoryRectification||
           plan.Handler!=C06ProfileRectificationPolicy.Handler||target.Handler!=plan.Handler||
           plan.Target!=target.Version||plan.ApprovalEvidenceId==Guid.Empty||target.VerificationEvidenceId==Guid.Empty||
           !plan.CurrentApproved||!plan.ProtectedRecordsExcluded||!target.CurrentVerified||
           !target.ProtectedRecordsExcluded||target.VerifiedAtUtc!=now||
           !Utc(plan.FromUtc)||!Utc(plan.UntilUtc)||plan.FromUtc>now||plan.UntilUtc<=now)return null;

        // Never read protected_profile, photo_png, replacement ciphertext,
        // protected_detail, account credentials or contact addresses here.
        await using var cmd=new MySqlCommand("""
            SELECT s.replacement_evidence_id,s.profile_updated_at_utc,s.photo_state,
              s.commitment_key_version,s.source_commitment,s.recorded_at_utc
            FROM c06_privacy_profile_rectification_source s
            JOIN c06_privacy_request q ON q.tenant_id=s.tenant_id AND q.request_id=s.request_id
              AND q.account_id=s.subject_account_id
            JOIN c06_privacy_resolution_plan p ON p.tenant_id=s.tenant_id AND p.request_id=s.request_id
              AND p.plan_id=s.plan_id AND p.revision=s.plan_revision
            JOIN c06_privacy_resolution_target rt ON rt.tenant_id=s.tenant_id AND rt.request_id=s.request_id
              AND rt.target_id=s.target_id AND rt.revision=s.target_revision
              AND rt.target_id=p.target_id AND rt.revision=p.target_revision AND rt.subject_account_id=q.account_id
            JOIN c05_identity_scoped_profile pf ON pf.tenant_id=q.tenant_id AND pf.account_id=q.account_id
            JOIN c06_privacy_review_policy pol ON pol.tenant_id=p.tenant_id AND pol.policy_id=p.policy_id
              AND pol.revision=p.policy_revision AND pol.right_code=q.right_code AND pol.category_code=q.category_code
            JOIN c06_privacy_review_basis b ON b.tenant_id=q.tenant_id AND b.request_id=q.request_id
              AND b.basis_id=p.basis_id AND b.revision=p.basis_revision
              AND b.policy_id=pol.policy_id AND b.policy_revision=pol.revision
            JOIN c06_privacy_review_event att ON att.tenant_id=p.tenant_id AND att.request_id=p.request_id
              AND att.event_id=p.attestation_id AND att.revision=p.attestation_revision AND att.command_code=2 AND att.outcome_code=4
            JOIN c06_privacy_review_provenance ap ON ap.tenant_id=att.tenant_id AND ap.request_id=att.request_id
              AND ap.event_revision=att.revision AND ap.event_id=att.event_id
            JOIN c06_privacy_review_event ass ON ass.tenant_id=att.tenant_id AND ass.request_id=att.request_id
              AND ass.event_id=att.previous_event_id AND ass.revision=att.previous_revision
              AND ass.command_code=1 AND ass.outcome_code=4
            JOIN c06_privacy_review_provenance sp ON sp.tenant_id=ass.tenant_id AND sp.request_id=ass.request_id
              AND sp.event_revision=ass.revision AND sp.event_id=ass.event_id
            WHERE s.tenant_id=@t AND s.request_id=@q AND s.subject_account_id=@subject
              AND q.right_code='rectify' AND q.category_code='profile' AND q.identity_state='mfa-verified'
              AND s.plan_id=@plan AND s.plan_revision=@pr AND s.plan_approval_ref=@approval
              AND s.target_id=@target AND s.target_revision=@tr AND s.target_verification_ref=@verification
              AND p.effect_code=3 AND p.handler_id=@handler AND p.handler_revision=1
              AND p.approval_ref=s.plan_approval_ref AND p.protected_records_excluded=1 AND p.withdrawn_at_utc IS NULL
              AND p.attestation_id=@att AND p.attestation_revision=@ar
              AND p.policy_id=@policy AND p.policy_revision=@polr AND p.basis_id=@basis AND p.basis_revision=@br
              AND p.response_template_id=@template AND p.response_template_revision=@tempr
              AND p.valid_from_utc=@from AND p.valid_until_utc=@until
              AND p.valid_from_utc<=s.recorded_at_utc AND p.valid_until_utc>UTC_TIMESTAMP(6)
              AND rt.handler_id=p.handler_id AND rt.handler_revision=p.handler_revision
              AND rt.verification_ref=s.target_verification_ref AND rt.protected_records_excluded=1
              AND rt.withdrawn_at_utc IS NULL AND rt.verified_at_utc<=p.valid_from_utc
              AND pf.updated_at_utc=s.profile_updated_at_utc AND pf.photo_state=s.photo_state AND pf.photo_state IN(0,2)
              AND s.profile_updated_at_utc<s.recorded_at_utc AND s.recorded_at_utc<=@now
              AND pol.withdrawn_at_utc IS NULL AND pol.valid_from_utc<=@now AND pol.valid_until_utc>UTC_TIMESTAMP(6)
              AND ass.reviewer_account_id<>att.reviewer_account_id AND ass.reviewer_membership_id<>att.reviewer_membership_id
              AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_plan np WHERE np.tenant_id=p.tenant_id
                AND np.request_id=p.request_id AND np.revision>p.revision)
              AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_target nt WHERE nt.tenant_id=rt.tenant_id
                AND nt.request_id=rt.request_id AND nt.revision>rt.revision)
              AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_basis nb WHERE nb.tenant_id=b.tenant_id
                AND nb.request_id=b.request_id AND nb.revision>b.revision)
              AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_policy nr WHERE nr.tenant_id=pol.tenant_id
                AND nr.right_code=pol.right_code AND nr.category_code=pol.category_code AND nr.revision>pol.revision)
              AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_event ne WHERE ne.tenant_id=att.tenant_id
                AND ne.request_id=att.request_id AND ne.revision>att.revision)
              AND NOT EXISTS(SELECT 1 FROM c06_privacy_profile_rectification_source ns WHERE ns.tenant_id=s.tenant_id
                AND ns.request_id=s.request_id AND ns.plan_revision>s.plan_revision)
            LIMIT 1 FOR SHARE
            """,connection,transaction);
        foreach(var (name,value) in new (string,object)[]{
            ("t",Key(scope.Tenant.Value)),("q",Key(scope.RequestId)),("subject",Key(scope.Subject.Value)),
            ("plan",Key(plan.Version.Id)),("pr",plan.Version.Revision),("approval",Key(plan.ApprovalEvidenceId)),
            ("target",Key(target.Version.Id)),("tr",target.Version.Revision),("verification",Key(target.VerificationEvidenceId)),
            ("handler",Key(C06ProfileRectificationPolicy.Handler.Id)),
            ("att",Key(plan.Attestation.Id)),("ar",plan.Attestation.Revision),("policy",Key(plan.Policy.Id)),("polr",plan.Policy.Revision),
            ("basis",Key(plan.Basis.Id)),("br",plan.Basis.Revision),("template",Key(plan.ResponseTemplate.Id)),
            ("tempr",plan.ResponseTemplate.Revision),("from",plan.FromUtc.UtcDateTime),("until",plan.UntilUtc.UtcDateTime),
            ("now",now.UtcDateTime)})
            cmd.Parameters.AddWithValue("@"+name,value);
        await using var row=await cmd.ExecuteReaderAsync(ct);
        if(!await row.ReadAsync(ct))return null;
        var replacement=new Guid((byte[])row.GetValue(0),bigEndian:true);
        var updated=Time(row.GetDateTime(1));var photoState=Convert.ToInt32(row.GetValue(2));
        var keyVersion=row.GetInt64(3);var commitment=(byte[])row.GetValue(4);var recorded=Time(row.GetDateTime(5));
        if(replacement==Guid.Empty||!Utc(updated)||!Utc(recorded)||updated>=recorded||recorded>now||
           photoState is not (0 or 2)||keyVersion<=0||commitment.Length!=32||commitment.All(b=>b==0)||
           await row.ReadAsync(ct))return null;
        var binding=new C06ProfileRectificationBinding(scope,plan.Version,target.Version,
            C06ProfileRectificationPolicy.Handler,plan.ApprovalEvidenceId,target.VerificationEvidenceId,replacement,updated,photoState);
        return new(binding,keyVersion,recorded,commitment);
    }
}

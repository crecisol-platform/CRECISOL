using System.Data;
using System.Security.Cryptography;
using Crecisol.Domain.Authorization;
using MySqlConnector;

namespace Crecisol.Infrastructure.Authorization;

// Verified metadata only. A handle is not an execution receipt or grant.
internal sealed class C06VerifiedPhotoMinimizationSource
{
    private readonly byte[] sourceMac;
    internal C06ProfilePhotoMinimizationSource Source {get;}
    internal C06VerifiedPhotoMinimizationSource(C06ProfilePhotoMinimizationSource source,byte[] mac)
    {Source=source;sourceMac=(byte[])mac.Clone();}
    internal byte[]? ConfirmationIntent(ReadOnlySpan<byte> intentKey,ReadOnlySpan<byte> sourceKey,
        C06LockedPrivacyResolutionEvidence evidence,C06ProfilePhotoMinimizationSnapshot lockedSnapshot)=>
        C06ProfilePhotoMinimizationCommitment.ConfirmationIntent(intentKey,sourceKey,evidence,Source,lockedSnapshot,sourceMac);
    public override string ToString()=>"C06VerifiedPhotoMinimizationSource[redacted;not_a_grant]";
}

// No protected-profile or photo payload is selected here. The trusted
// writer must independently reconstruct lockedSnapshot from the actual row,
// using the dedicated versioned source key, in this same transaction.
internal sealed class MySqlC06ProfilePhotoMinimizationSources(MySqlConnection connection,MySqlTransaction transaction)
{
    private static byte[] Key(Guid id)=>id.ToByteArray(bigEndian:true);
    private static DateTimeOffset Time(DateTime t)=>new(DateTime.SpecifyKind(t,DateTimeKind.Utc));
    private static bool Utc(DateTimeOffset t)=>t.Offset==TimeSpan.Zero&&t>DateTimeOffset.UnixEpoch&&t.UtcTicks%10==0;
    internal async Task<C06VerifiedPhotoMinimizationSource?> ReadVerifiedAsync(
        C06LockedPrivacyResolutionEvidence? evidence,C06ProfilePhotoMinimizationSnapshot? lockedSnapshot,
        long keyVersion,ReadOnlyMemory<byte> sourceKey,CancellationToken ct)
    {
        if(connection.State!=ConnectionState.Open||transaction.Connection!=connection||
           transaction.IsolationLevel!=IsolationLevel.Serializable)
            throw new InvalidOperationException("Serializable photo minimization source transaction required.");
        if(evidence is null||lockedSnapshot is null||keyVersion<=0||lockedSnapshot.CommitmentKeyVersion!=keyVersion||
           sourceKey.Length!=32||sourceKey.Span.IndexOfAnyExcept((byte)0)<0||
           (evidence.Proof is null?!C06PrivacyResolutionPolicy.CanPrepare(evidence):!C06PrivacyResolutionPolicy.CanExecute(evidence))||
           evidence.Intent.Scope.Right!="erase"||evidence.Intent.Scope.Category!="profile"||
           evidence.Intent.Effect!=C06PrivacyResolutionEffect.CategoryMinimization||
           evidence.Intent.Handler!=C06ProfilePhotoMinimizationPolicy.Handler||evidence.Target is null||
           lockedSnapshot.Scope!=evidence.Intent.Scope||lockedSnapshot.PhotoState!=2||!Utc(evidence.NowUtc))return null;
        var scope=evidence.Intent.Scope;var plan=evidence.Plan;var target=evidence.Target;var now=evidence.NowUtc;
        await using var cmd=new MySqlCommand("""
            SELECT s.photo_removal_evidence_id,s.profile_updated_at_utc,s.photo_state,
              s.commitment_key_version,s.profile_commitment,s.photo_commitment,s.source_commitment,s.recorded_at_utc
            FROM c06_privacy_profile_photo_minimization_source s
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
              AND q.right_code='erase' AND q.category_code='profile' AND q.identity_state='mfa-verified'
              AND s.plan_id=@plan AND s.plan_revision=@pr AND s.plan_approval_ref=@approval
              AND s.target_id=@target AND s.target_revision=@tr AND s.target_verification_ref=@verification
              AND p.effect_code=4 AND p.handler_id=@handler AND p.handler_revision=1
              AND p.approval_ref=s.plan_approval_ref AND p.protected_records_excluded=1 AND p.withdrawn_at_utc IS NULL
              AND p.attestation_id=@att AND p.attestation_revision=@ar
              AND p.policy_id=@policy AND p.policy_revision=@polr AND p.basis_id=@basis AND p.basis_revision=@br
              AND p.response_template_id=@template AND p.response_template_revision=@tempr
              AND p.valid_from_utc=@from AND p.valid_until_utc=@until
              AND p.valid_from_utc<=s.recorded_at_utc AND p.valid_until_utc>UTC_TIMESTAMP(6)
              AND rt.handler_id=p.handler_id AND rt.handler_revision=p.handler_revision
              AND rt.verification_ref=s.target_verification_ref AND rt.protected_records_excluded=1
              AND rt.withdrawn_at_utc IS NULL AND rt.verified_at_utc<=p.valid_from_utc
              AND pf.updated_at_utc=s.profile_updated_at_utc AND pf.photo_state=s.photo_state AND pf.photo_state=2
              AND b.applicability=1 AND b.hold_state=1 AND b.identity_ref IS NOT NULL AND b.purpose_ref IS NOT NULL
              AND b.legal_ref IS NOT NULL AND b.retention_ref IS NOT NULL AND b.hold_ref IS NOT NULL
              AND (b.retention_state=1 OR (b.retention_state=2 AND b.retain_until_utc<=@now))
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
              AND NOT EXISTS(SELECT 1 FROM c06_privacy_profile_photo_minimization_source ns WHERE ns.tenant_id=s.tenant_id
                AND ns.request_id=s.request_id AND ns.plan_revision>s.plan_revision)
            LIMIT 1 FOR SHARE
            """,connection,transaction);
        foreach(var (name,value) in new (string,object)[]{
            ("t",Key(scope.Tenant.Value)),("q",Key(scope.RequestId)),("subject",Key(scope.Subject.Value)),
            ("plan",Key(plan.Version.Id)),("pr",plan.Version.Revision),("approval",Key(plan.ApprovalEvidenceId)),
            ("target",Key(target.Version.Id)),("tr",target.Version.Revision),("verification",Key(target.VerificationEvidenceId)),
            ("handler",Key(C06ProfilePhotoMinimizationPolicy.Handler.Id)),
            ("att",Key(plan.Attestation.Id)),("ar",plan.Attestation.Revision),("policy",Key(plan.Policy.Id)),("polr",plan.Policy.Revision),
            ("basis",Key(plan.Basis.Id)),("br",plan.Basis.Revision),("template",Key(plan.ResponseTemplate.Id)),
            ("tempr",plan.ResponseTemplate.Revision),("from",plan.FromUtc.UtcDateTime),("until",plan.UntilUtc.UtcDateTime),
            ("now",now.UtcDateTime)})
            cmd.Parameters.AddWithValue("@"+name,value);
        await using var row=await cmd.ExecuteReaderAsync(ct);
        if(!await row.ReadAsync(ct))return null;
        var removal=new Guid((byte[])row.GetValue(0),bigEndian:true);
        var updated=Time(row.GetDateTime(1));var photoState=Convert.ToInt32(row.GetValue(2));
        var storedVersion=row.GetInt64(3);var profile=(byte[])row.GetValue(4);var photo=(byte[])row.GetValue(5);
        var mac=(byte[])row.GetValue(6);var recorded=Time(row.GetDateTime(7));
        try
        {
            if(removal==Guid.Empty||!Utc(updated)||!Utc(recorded)||updated>=recorded||recorded>now||photoState!=2||
               storedVersion!=keyVersion||profile.Length!=32||photo.Length!=32||mac.Length!=32||await row.ReadAsync(ct))return null;
            var stored=new C06ProfilePhotoMinimizationSnapshot(scope,updated,storedVersion,Convert.ToHexString(profile),photoState,Convert.ToHexString(photo));
            var source=new C06ProfilePhotoMinimizationSource(scope,plan.Version,target.Version,C06ProfilePhotoMinimizationPolicy.Handler,
                plan.ApprovalEvidenceId,target.VerificationEvidenceId,removal,stored,now,true);
            if(!C06ProfilePhotoMinimizationCommitment.MatchesSource(sourceKey.Span,source,lockedSnapshot,mac)||
               (evidence.Proof is null?!C06ProfilePhotoMinimizationPolicy.CanPrepare(evidence,source,lockedSnapshot):
                 C06ProfilePhotoMinimizationPolicy.PlanAfterMfa(evidence,source,lockedSnapshot) is null))return null;
            return new(source,mac);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(profile);CryptographicOperations.ZeroMemory(photo);CryptographicOperations.ZeroMemory(mac);
        }
    }
}

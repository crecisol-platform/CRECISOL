using System.Data;
using System.Security.Cryptography;
using Crecisol.Domain.Authorization;
using MySqlConnector;

namespace Crecisol.Infrastructure.Authorization;

// Authenticated source metadata is valid only in its original transaction.
internal sealed class C06VerifiedPhotoRestrictionSource : IDisposable
{
    private readonly MySqlConnection connection;
    private readonly MySqlTransaction transaction;
    private readonly byte[] sourceMac;
    private readonly long keyVersion;
    private readonly DateTimeOffset recordedAtUtc;
    private bool disposed;
    internal C06ProfilePhotoRestrictionSource Source {get;}
    internal C06VerifiedPhotoRestrictionSource(MySqlConnection connection,MySqlTransaction transaction,
        C06ProfilePhotoRestrictionSource source,long keyVersion,DateTimeOffset recordedAtUtc,byte[] mac)
    {
        this.connection=connection;this.transaction=transaction;Source=source;
        this.keyVersion=keyVersion;this.recordedAtUtc=recordedAtUtc;sourceMac=(byte[])mac.Clone();
    }
    internal bool IsActiveIn(MySqlConnection db,MySqlTransaction tx)=>
        !disposed&&ReferenceEquals(db,connection)&&ReferenceEquals(tx,transaction)&&
        connection.State==ConnectionState.Open&&transaction.Connection==connection&&
        transaction.IsolationLevel==IsolationLevel.Serializable;
    internal byte[]? ConfirmationIntent(MySqlConnection db,MySqlTransaction tx,ReadOnlySpan<byte> intentKey,
        ReadOnlySpan<byte> sourceKey,C06LockedPrivacyResolutionEvidence e,C06LockedProfilePhotoRestriction locked)=>
        IsActiveIn(db,tx)?C06ProfilePhotoRestrictionCommitment.ConfirmationIntent(intentKey,sourceKey,
            keyVersion,e,Source,recordedAtUtc,locked,sourceMac):null;
    public void Dispose()
    {
        if(disposed)return;
        disposed=true;CryptographicOperations.ZeroMemory(sourceMac);
    }
    public override string ToString()=>"C06VerifiedPhotoRestrictionSource[redacted;not_a_grant]";
}

// No payload, mutation or authority issuance. Caller independently locks
// tenant/subject processing state and authenticates review provenance before
// use; no zero state is synthesized here on a missing read.
internal sealed class MySqlC06ProfilePhotoRestrictionSources(MySqlConnection connection,MySqlTransaction transaction)
{
    private static byte[] Key(Guid id)=>id.ToByteArray(bigEndian:true);
    private static DateTimeOffset Time(DateTime t)=>new(DateTime.SpecifyKind(t,DateTimeKind.Utc));
    private static bool Utc(DateTimeOffset t)=>t.Offset==TimeSpan.Zero&&t>DateTimeOffset.UnixEpoch&&t.UtcTicks%10==0;
    internal async Task<C06VerifiedPhotoRestrictionSource?> ReadVerifiedAsync(
        C06LockedPrivacyResolutionEvidence? evidence,C06LockedProfilePhotoRestriction? locked,
        long keyVersion,ReadOnlyMemory<byte> sourceKey,CancellationToken ct)
    {
        if(connection.State!=ConnectionState.Open||transaction.Connection!=connection||
           transaction.IsolationLevel!=IsolationLevel.Serializable)
            throw new InvalidOperationException("Serializable photo restriction source transaction required.");
        if(evidence is null||locked is null||keyVersion<=0||
           sourceKey.Length!=32||sourceKey.Span.IndexOfAnyExcept((byte)0)<0||
           (evidence.Proof is null?!C06PrivacyResolutionPolicy.CanPrepare(evidence):!C06PrivacyResolutionPolicy.CanExecute(evidence))||
           evidence.Intent.Scope.Right!="object"||evidence.Intent.Scope.Category!="profile"||
           evidence.Intent.Effect!=C06PrivacyResolutionEffect.ProcessingRestriction||
           evidence.Intent.Handler!=C06ProfilePhotoRestrictionPolicy.Handler||evidence.Target is null||
           !Utc(evidence.NowUtc)||!C06ProfilePhotoRestrictionPolicy.MayProcess(
               C06OptionalProfilePhotoTreatment.OrdinaryProjection,evidence.Intent.Scope.Tenant,
               evidence.Intent.Scope.Subject,locked,evidence.NowUtc))return null;
        var scope=evidence.Intent.Scope;var plan=evidence.Plan;var target=evidence.Target;var now=evidence.NowUtc;
        if(!await new MySqlC06PrivacyResolutionSources(connection,transaction).MatchesCurrentAsync(
            scope,plan,evidence.Authority,evidence.Recipient,target,now,ct))return null;
        await using var cmd=new MySqlCommand("""
            SELECT s.restriction_approval_id,s.purpose_rule_ref,s.purpose_evidence_ref,
              s.commitment_key_version,s.source_commitment,s.recorded_at_utc
            FROM c06_privacy_profile_photo_restriction_source s
            JOIN c06_privacy_request q ON q.tenant_id=s.tenant_id AND q.request_id=s.request_id
              AND q.account_id=s.subject_account_id
            JOIN c06_privacy_resolution_plan p ON p.tenant_id=s.tenant_id AND p.request_id=s.request_id
              AND p.plan_id=s.plan_id AND p.revision=s.plan_revision
            JOIN c06_privacy_resolution_target rt ON rt.tenant_id=s.tenant_id AND rt.request_id=s.request_id
              AND rt.target_id=s.target_id AND rt.revision=s.target_revision
              AND rt.target_id=p.target_id AND rt.revision=p.target_revision AND rt.subject_account_id=q.account_id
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
              AND q.right_code='object' AND q.category_code='profile' AND q.identity_state='mfa-verified'
              AND s.plan_id=@plan AND s.plan_revision=@pr AND s.plan_approval_ref=@approval
              AND s.target_id=@target AND s.target_revision=@tr AND s.target_verification_ref=@verification
              AND p.effect_code=5 AND p.handler_id=@handler AND p.handler_revision=1
              AND p.approval_ref=s.plan_approval_ref AND p.protected_records_excluded=1 AND p.withdrawn_at_utc IS NULL
              AND p.attestation_id=@att AND p.attestation_revision=@ar
              AND p.policy_id=@policy AND p.policy_revision=@polr AND p.basis_id=@basis AND p.basis_revision=@br
              AND p.response_template_id=@template AND p.response_template_revision=@tempr
              AND p.valid_from_utc=@from AND p.valid_until_utc=@until
              AND p.valid_from_utc<=s.recorded_at_utc AND p.valid_until_utc>UTC_TIMESTAMP(6)
              AND rt.handler_id=p.handler_id AND rt.handler_revision=p.handler_revision
              AND rt.verification_ref=s.target_verification_ref AND rt.protected_records_excluded=1
              AND rt.withdrawn_at_utc IS NULL AND rt.verified_at_utc<=p.valid_from_utc
              AND pol.purpose_rule_ref=s.purpose_rule_ref AND b.purpose_ref=s.purpose_evidence_ref
              AND s.purpose_rule_ref=@purpose_rule AND s.purpose_evidence_ref=@purpose_evidence
              AND b.applicability=1 AND b.hold_state IN(1,2) AND b.retention_state IN(1,2,3)
              AND b.identity_ref IS NOT NULL AND b.purpose_ref IS NOT NULL
              AND b.legal_ref IS NOT NULL AND b.retention_ref IS NOT NULL AND b.hold_ref IS NOT NULL
              AND s.recorded_at_utc<=@now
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
              AND NOT EXISTS(SELECT 1 FROM c06_privacy_profile_photo_restriction_source ns WHERE ns.tenant_id=s.tenant_id
                AND ns.request_id=s.request_id AND ns.plan_revision>s.plan_revision)
            LIMIT 1 FOR SHARE
            """,connection,transaction);
        foreach(var (name,value) in new (string,object)[]{
            ("t",Key(scope.Tenant.Value)),("q",Key(scope.RequestId)),("subject",Key(scope.Subject.Value)),
            ("plan",Key(plan.Version.Id)),("pr",plan.Version.Revision),("approval",Key(plan.ApprovalEvidenceId)),
            ("target",Key(target.Version.Id)),("tr",target.Version.Revision),("verification",Key(target.VerificationEvidenceId)),
            ("handler",Key(C06ProfilePhotoRestrictionPolicy.Handler.Id)),
            ("att",Key(plan.Attestation.Id)),("ar",plan.Attestation.Revision),("policy",Key(plan.Policy.Id)),("polr",plan.Policy.Revision),
            ("basis",Key(plan.Basis.Id)),("br",plan.Basis.Revision),("template",Key(plan.ResponseTemplate.Id)),
            ("tempr",plan.ResponseTemplate.Revision),("from",plan.FromUtc.UtcDateTime),("until",plan.UntilUtc.UtcDateTime),
            ("purpose_rule",Key(evidence.Policy.PurposeRuleId)),("purpose_evidence",Key(evidence.Basis.PurposeEvidenceId)),
            ("now",now.UtcDateTime)})
            cmd.Parameters.AddWithValue("@"+name,value);
        await using var row=await cmd.ExecuteReaderAsync(ct);
        if(!await row.ReadAsync(ct))return null;
        var approval=new Guid((byte[])row.GetValue(0),bigEndian:true);
        var purposeRule=new Guid((byte[])row.GetValue(1),bigEndian:true);
        var purposeEvidence=new Guid((byte[])row.GetValue(2),bigEndian:true);
        var version=row.GetInt64(3);var mac=(byte[])row.GetValue(4);var recorded=Time(row.GetDateTime(5));
        try
        {
            if(version!=keyVersion||!Utc(recorded)||recorded>now||mac.Length!=32||await row.ReadAsync(ct))return null;
            var source=new C06ProfilePhotoRestrictionSource(scope,plan.Version,target.Version,
                C06ProfilePhotoRestrictionPolicy.Handler,plan.ApprovalEvidenceId,target.VerificationEvidenceId,
                purposeRule,purposeEvidence,approval,locked.State,now,true);
            if(!C06ProfilePhotoRestrictionCommitment.MatchesSource(sourceKey.Span,keyVersion,source,recorded,locked,mac)||
               (evidence.Proof is null?!C06ProfilePhotoRestrictionPolicy.CanPrepare(evidence,source,locked):
                C06ProfilePhotoRestrictionPolicy.PlanAfterMfa(evidence,source,locked) is null))return null;
            return new(connection,transaction,source,keyVersion,recorded,mac);
        }
        finally{CryptographicOperations.ZeroMemory(mac);}
    }
}

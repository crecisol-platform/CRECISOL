using Crecisol.Application.Identity;
using Crecisol.Domain.Authorization;
using Crecisol.Infrastructure.Authorization;

namespace Crecisol.Infrastructure.Identity;

public sealed partial class MySqlOperationalIdentityFlow
{
    private static readonly Guid IdentityMembershipAccessHandler=MySqlC06IdentityMembershipAccessSource.Handler;

    private async Task<(C06IdentityMemberProjection Projection,Guid Verification)?> ReadExactIdentityMembershipTarget(
        Unit u,C06PrivacyReviewScope scope,C06PrivacyVersionRef target,DateTimeOffset now,CancellationToken ct)
    {
        if(scope.Right!="access"||scope.Category!="identity"||target.Id==Guid.Empty||target.Revision<=0)return null;
        // The approved target identifies the immutable source. The source
        // adapter rechecks the entire scope, current revisions and HMAC.
        var row=await u.One("""
            SELECT s.verification_ref FROM c06_privacy_identity_member_target s
            WHERE s.tenant_id=@t AND s.request_id=@q AND s.subject_account_id=@subject
              AND s.target_id=@target AND s.target_revision=@rev AND s.key_version=1
            LIMIT 1 FOR SHARE
            """,("t",scope.Tenant.Value.ToByteArray(true)),("q",scope.RequestId.ToByteArray(true)),
            ("subject",scope.Subject.Value.ToByteArray(true)),("target",target.Id.ToByteArray(true)),("rev",target.Revision));
        if(row is null)return null;
        var verification=ReviewRef(row,"verification_ref");
        var data=await u.IdentityMembershipAccessSource().ReadLockedAsync(scope,target,verification,1,tokenKey,now,ct);
        return data is null?null:(data,verification);
    }

    private async Task<OperationalIdentityResult> C06ReadOwnIdentityMembershipAccess(Unit u,byte[] tenant,byte[] actor,OperationalIdentityRequest r,CancellationToken ct)
    {
        // Only the authenticated subject can discover the latest approved
        // publication or open an explicitly selected exact publication.
        // Invalid explicit selectors must never become discovery.
        if(r.Fields.Count is not (1 or 2)||!r.Fields.TryGetValue("requestId",out var q)||
           !Guid.TryParseExact(q,"D",out var request)||request==Guid.Empty)return new(false);
        bool latest=r.Fields.Count==1;
        Guid publication=Guid.Empty;
        if(!latest&&(!r.Fields.TryGetValue("publicationId",out var p)||
           !Guid.TryParseExact(p,"D",out publication)||publication==Guid.Empty))return new(false);
        var row=await u.One("""
            SELECT n.publication_id,n.revision,n.recorded_at_utc,p.target_id,p.target_revision,UTC_TIMESTAMP(6) AS trusted_now_utc
            FROM c06_privacy_notice_event n
            JOIN c06_privacy_request q ON q.tenant_id=n.tenant_id AND q.request_id=n.request_id
              AND q.account_id=n.subject_account_id
            JOIN c06_privacy_notice_confirmation c ON c.tenant_id=n.tenant_id AND c.request_id=n.request_id
              AND c.challenge_hmac=n.challenge_hmac
            JOIN c06_privacy_resolution_plan p ON p.tenant_id=c.tenant_id AND p.request_id=c.request_id
              AND p.plan_id=c.plan_id AND p.revision=c.plan_revision
            JOIN c06_privacy_resolution_recipient rp ON rp.tenant_id=c.tenant_id AND rp.request_id=c.request_id
              AND rp.recipient_id=c.recipient_id AND rp.revision=c.recipient_revision AND rp.subject_account_id=q.account_id
            JOIN c06_privacy_review_policy pol ON pol.tenant_id=p.tenant_id AND pol.policy_id=p.policy_id AND pol.revision=p.policy_revision
            JOIN c06_privacy_review_basis b ON b.tenant_id=p.tenant_id AND b.request_id=p.request_id
              AND b.basis_id=p.basis_id AND b.revision=p.basis_revision
              AND b.policy_id=pol.policy_id AND b.policy_revision=pol.revision
            JOIN c06_privacy_review_event att ON att.tenant_id=p.tenant_id AND att.request_id=p.request_id
              AND att.event_id=p.attestation_id AND att.revision=p.attestation_revision
            WHERE n.tenant_id=@t AND n.request_id=@q AND n.subject_account_id=@a
              AND (@latest=1 OR n.publication_id=@p)
              AND n.status_code=4 AND n.category_execution_id IS NOT NULL
              AND q.right_code='access' AND q.category_code='identity' AND q.identity_state='mfa-verified'
              AND c.outcome_code=4 AND c.consumed_at_utc=n.recorded_at_utc AND c.accepted_step IS NOT NULL
              AND c.expected_revision=n.revision-1 AND p.effect_code=2 AND p.handler_id=@handler AND p.handler_revision=1
              AND p.protected_records_excluded=1 AND c.attestation_id=att.event_id AND c.attestation_revision=att.revision
              AND n.attestation_revision=att.revision AND att.command_code=2 AND att.outcome_code=4
              AND att.basis_id=b.basis_id AND att.basis_revision=b.revision
              AND att.policy_id=pol.policy_id AND att.policy_revision=pol.revision
              AND b.applicability=1 AND b.identity_ref IS NOT NULL AND b.purpose_ref IS NOT NULL
              AND b.legal_ref IS NOT NULL AND b.retention_ref IS NOT NULL AND b.hold_ref IS NOT NULL
              AND b.retention_state<>0 AND b.hold_state<>0
              AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_basis newer WHERE newer.tenant_id=b.tenant_id
                AND newer.request_id=b.request_id AND newer.revision>b.revision)
              AND p.withdrawn_at_utc IS NULL AND p.valid_from_utc<=UTC_TIMESTAMP(6) AND p.valid_until_utc>UTC_TIMESTAMP(6)
              AND rp.withdrawn_at_utc IS NULL AND rp.valid_from_utc<=UTC_TIMESTAMP(6) AND rp.valid_until_utc>UTC_TIMESTAMP(6)
              AND pol.withdrawn_at_utc IS NULL AND pol.valid_from_utc<=UTC_TIMESTAMP(6) AND pol.valid_until_utc>UTC_TIMESTAMP(6)
              AND pol.right_code='access' AND pol.category_code='identity'
              AND NOT EXISTS(SELECT 1 FROM c06_privacy_notice_event newer WHERE newer.tenant_id=n.tenant_id
                AND newer.request_id=n.request_id AND newer.revision>n.revision)
              AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_recipient newer WHERE newer.tenant_id=rp.tenant_id
                AND newer.request_id=rp.request_id AND newer.revision>rp.revision)
              AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_plan newer WHERE newer.tenant_id=p.tenant_id
                AND newer.request_id=p.request_id AND newer.revision>p.revision)
              AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_event newer WHERE newer.tenant_id=p.tenant_id
                AND newer.request_id=p.request_id AND newer.revision>p.attestation_revision)
              AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_policy newer WHERE newer.tenant_id=pol.tenant_id
                AND newer.right_code=pol.right_code AND newer.category_code=pol.category_code AND newer.revision>pol.revision)
            LIMIT 1 FOR SHARE
            """,("t",tenant),("q",request.ToByteArray(true)),("p",publication.ToByteArray(true)),("a",actor),
            ("handler",IdentityMembershipAccessHandler.ToByteArray(true)),("latest",latest?1:0));
        if(row is null)return new(false);
        var scope=new C06PrivacyReviewScope(DbTenant(tenant),DbActor(actor),request,"access","identity");
        var target=await ReadExactIdentityMembershipTarget(u,scope,NoticeVersion(row,"target_id","target_revision"),Utc(row,"trusted_now_utc"),ct);
        if(target is null)return new(false);
        var data=target.Value.Projection;
        u.Subject=actor;
        return new(true,new C06IdentityMembershipAccessProjection(
            new(request,DbId(Bytes(row,"publication_id")),Number(row,"revision"),Utc(row,"recorded_at_utc")),
            data.RoleCode,data.ProfileKind,data.GrantedAtUtc,data.ExpiresAtUtc,data.ChangedAtUtc,
            data.AccountCreatedAtUtc,data.MailboxVerifiedAtUtc));
    }

}

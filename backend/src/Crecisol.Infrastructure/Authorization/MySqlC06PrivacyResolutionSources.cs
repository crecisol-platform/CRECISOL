using System.Data;
using Crecisol.Domain.Authorization;
using Crecisol.Domain.Tenancy;
using MySqlConnector;

namespace Crecisol.Infrastructure.Authorization;

/// <summary>
/// Internal, read-only comparison of independently verified source metadata.
/// NOT a resolver, credential, evidence verifier, proof consumer or writer.
/// The caller must independently authenticate, resolve approved references and
/// current category evidence, revalidate the review/provenance chain, consume
/// MFA and apply the actual effect and publication in the same transaction.
/// Opaque references, matching SQL metadata and this result are never grants.
/// </summary>
internal sealed class MySqlC06PrivacyResolutionSources(MySqlConnection connection,MySqlTransaction transaction)
{
    internal async Task<bool> MatchesCurrentAsync(C06PrivacyReviewScope scope,
        C06PrivacyResolutionPlan plan,C06PrivacyResolutionAuthority authority,
        C06PrivacyResolutionRecipient recipient,C06PrivacyResolutionTarget? target,
        DateTimeOffset now,CancellationToken ct)
    {
        if(transaction.Connection!=connection||transaction.IsolationLevel!=IsolationLevel.Serializable)
            throw new InvalidOperationException("Serializable resolution sources transaction required.");
        if(scope is null||scope.Tenant is null||scope.Subject is null||scope.RequestId==Guid.Empty||
           !C06PrivacyRequestPolicy.IsRequest(scope.Right,scope.Category)||now.Offset!=TimeSpan.Zero||
           now<=DateTimeOffset.UnixEpoch||plan is null||authority is null||recipient is null||
           plan.Scope!=scope||authority.Scope!=scope||recipient.Scope!=scope||
           authority.Actor is null||authority.Actor==scope.Subject||
           !plan.CurrentApproved||!plan.ProtectedRecordsExcluded||!authority.CurrentApproved||!recipient.CurrentVerified||
           authority.RevokedAtUtc is not null||authority.Effect!=plan.Effect||!Enum.IsDefined(plan.Effect)||
           authority.MembershipId==Guid.Empty||authority.AccountRevision<=0||authority.MembershipRevision<=0||
           !Version(plan.Version)||!Version(plan.Attestation)||!Version(plan.Policy)||!Version(plan.Basis)||
           !Version(plan.ResponseTemplate)||!Version(authority.Version)||!Version(recipient.Version)||
           plan.ApprovalEvidenceId==Guid.Empty||authority.ApprovalEvidenceId==Guid.Empty||recipient.VerificationEvidenceId==Guid.Empty||
           !Window(plan.FromUtc,plan.UntilUtc,now)||!Window(authority.FromUtc,authority.UntilUtc,now)||
           !Window(recipient.FromUtc,recipient.UntilUtc,now))return false;
        if(plan.Effect==C06PrivacyResolutionEffect.Notice)
        {
            if(target is not null||plan.Handler is not null||plan.Target is not null)return false;
        }
        else if(target is null||target.Scope!=scope||!Version(target.Version)||!Version(target.Handler)||
                target.Version!=plan.Target||target.Handler!=plan.Handler||!target.CurrentVerified||
                !target.ProtectedRecordsExcluded||target.VerificationEvidenceId==Guid.Empty||
                target.VerifiedAtUtc!=now)return false;

        // Latest-version range locks are intentionally acquired without a
        // WHERE filter for "active" versions: a withdrawn head never revives
        // an older row. SELECT-only principal; no protected_detail.
        var tenant=Key(scope.Tenant.Value);var request=Key(scope.RequestId);
        if(!await MatchAsync("""
            SELECT (account_id=@subject AND right_code=@right AND category_code=@category
               AND identity_state='mfa-verified' AND submitted_at_utc<=@now)
            FROM c06_privacy_request WHERE tenant_id=@t AND request_id=@q LIMIT 1 FOR SHARE
            """,ct,("t",tenant),("q",request),("subject",Key(scope.Subject.Value)),("right",scope.Right),
            ("category",scope.Category),("now",now.UtcDateTime)))return false;

        if(!await MatchAsync("""
            SELECT (recipient_id=@id AND revision=@rev AND subject_account_id=@subject
               AND verification_ref=@verification AND valid_from_utc=@from AND valid_until_utc=@until
               AND withdrawn_at_utc IS NULL AND valid_from_utc<=@now AND valid_until_utc>UTC_TIMESTAMP(6))
            FROM c06_privacy_resolution_recipient WHERE tenant_id=@t AND request_id=@q
            ORDER BY revision DESC LIMIT 1 FOR SHARE
            """,ct,("t",tenant),("q",request),("subject",Key(scope.Subject.Value)),("id",Key(recipient.Version.Id)),
            ("rev",recipient.Version.Revision),("verification",Key(recipient.VerificationEvidenceId)),
            ("from",recipient.FromUtc.UtcDateTime),("until",recipient.UntilUtc.UtcDateTime),("now",now.UtcDateTime)))return false;
        if(target is not null&&!await MatchAsync("""
            SELECT (target_id=@id AND revision=@rev AND subject_account_id=@subject
               AND handler_id=@handler AND handler_revision=@handlerRevision AND verification_ref=@verification
               AND protected_records_excluded=1 AND withdrawn_at_utc IS NULL AND verified_at_utc<=@now)
            FROM c06_privacy_resolution_target WHERE tenant_id=@t AND request_id=@q
            ORDER BY revision DESC LIMIT 1 FOR SHARE
            """,ct,("t",tenant),("q",request),("subject",Key(scope.Subject.Value)),("id",Key(target.Version.Id)),
            ("rev",target.Version.Revision),("handler",Key(target.Handler.Id)),("handlerRevision",target.Handler.Revision),
            ("verification",Key(target.VerificationEvidenceId)),("now",now.UtcDateTime)))return false;

        if(!await MatchAsync("""
            SELECT (plan_id=@id AND revision=@rev AND attestation_id=@attestation AND attestation_revision=@attestationRev
               AND policy_id=@policy AND policy_revision=@policyRev AND basis_id=@basis AND basis_revision=@basisRev
               AND response_template_id=@template AND response_template_revision=@templateRev
               AND (handler_id<=>@handler) AND (handler_revision<=>@handlerRev)
               AND (target_id<=>@target) AND (target_revision<=>@targetRev)
               AND effect_code=@effect AND approval_ref=@approval AND protected_records_excluded=1
               AND valid_from_utc=@from AND valid_until_utc=@until AND withdrawn_at_utc IS NULL
               AND valid_from_utc<=@now AND valid_until_utc>UTC_TIMESTAMP(6))
            FROM c06_privacy_resolution_plan WHERE tenant_id=@t AND request_id=@q
            ORDER BY revision DESC LIMIT 1 FOR SHARE
            """,ct,("t",tenant),("q",request),("id",Key(plan.Version.Id)),("rev",plan.Version.Revision),
            ("attestation",Key(plan.Attestation.Id)),("attestationRev",plan.Attestation.Revision),
            ("policy",Key(plan.Policy.Id)),("policyRev",plan.Policy.Revision),("basis",Key(plan.Basis.Id)),
            ("basisRev",plan.Basis.Revision),("template",Key(plan.ResponseTemplate.Id)),("templateRev",plan.ResponseTemplate.Revision),
            ("handler",OptionalId(plan.Handler)),("handlerRev",OptionalRevision(plan.Handler)),
            ("target",OptionalId(plan.Target)),("targetRev",OptionalRevision(plan.Target)),
            ("effect",(int)plan.Effect),("approval",Key(plan.ApprovalEvidenceId)),("from",plan.FromUtc.UtcDateTime),
            ("until",plan.UntilUtc.UtcDateTime),("now",now.UtcDateTime)))return false;

        return await MatchAsync("""
            SELECT (r.authority_id=@id AND r.revision=@rev AND r.resolver_membership_id=@member
               AND r.account_revision=@accountRevision AND r.membership_revision=@memberRevision
               AND r.approval_ref=@approval AND r.effect_code=@effect
               AND r.valid_from_utc=@from AND r.valid_until_utc=@until AND r.revoked_at_utc IS NULL
               AND r.valid_from_utc<=@now AND r.valid_until_utc>UTC_TIMESTAMP(6)
               AND m.account_id=r.resolver_account_id AND m.membership_state=1
               AND m.approval_revision=r.membership_revision AND m.granted_at_utc<=@now
               AND m.expires_at_utc>UTC_TIMESTAMP(6) AND a.account_state=1
               AND a.security_revision=r.account_revision AND a.mailbox_verified_at_utc IS NOT NULL)
            FROM c06_privacy_resolution_authority r
            JOIN c05_identity_membership m ON m.tenant_id=r.tenant_id AND m.membership_id=r.resolver_membership_id
            JOIN c05_identity_account a ON a.account_id=r.resolver_account_id
            WHERE r.tenant_id=@t AND r.request_id=@q AND r.resolver_account_id=@actor
            ORDER BY r.revision DESC LIMIT 1 FOR SHARE
            """,ct,("t",tenant),("q",request),("actor",Key(authority.Actor.Value)),("id",Key(authority.Version.Id)),
            ("rev",authority.Version.Revision),("member",Key(authority.MembershipId)),("accountRevision",authority.AccountRevision),
            ("memberRevision",authority.MembershipRevision),("approval",Key(authority.ApprovalEvidenceId)),
            ("effect",(int)authority.Effect),("from",authority.FromUtc.UtcDateTime),("until",authority.UntilUtc.UtcDateTime),
            ("now",now.UtcDateTime));
    }
    private async Task<bool> MatchAsync(string sql,CancellationToken ct,params (string,object)[] parameters)
    {
        await using var cmd=new MySqlCommand(sql,connection,transaction);
        foreach(var (name,value) in parameters)cmd.Parameters.AddWithValue("@"+name,value);
        var result=await cmd.ExecuteScalarAsync(ct);
        return result is not null&&result is not DBNull&&Convert.ToInt32(result)==1;
    }
    private static bool Version(C06PrivacyVersionRef? v)=>v is not null&&v.Id!=Guid.Empty&&v.Revision>0;
    private static bool Window(DateTimeOffset from,DateTimeOffset until,DateTimeOffset now)=>
        from.Offset==TimeSpan.Zero&&until.Offset==TimeSpan.Zero&&from>DateTimeOffset.UnixEpoch&&from<=now&&now<until;
    private static byte[] Key(Guid value)=>value.ToByteArray(bigEndian:true);
    private static object OptionalId(C06PrivacyVersionRef? value)=>value is null?DBNull.Value:Key(value.Id);
    private static object OptionalRevision(C06PrivacyVersionRef? value)=>value is null?DBNull.Value:value.Revision;
}

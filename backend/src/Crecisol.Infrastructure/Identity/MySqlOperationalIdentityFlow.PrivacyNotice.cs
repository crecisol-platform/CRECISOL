using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Crecisol.Application.Identity;
using Crecisol.Domain.Authorization;

namespace Crecisol.Infrastructure.Identity;

// Internal, opt-in isolated notice operation. The source store contains
// synthetic approvals in this laboratory. Opt-in HTTP only; no actual legal
// approval, arbitrary message, category effect or external delivery.
public sealed partial class MySqlOperationalIdentityFlow
{
    private sealed record NoticeSelection(Guid RequestId,long ExpectedRevision,long PlanRevision,
        long RecipientRevision,long AuthorityRevision,long AttestationRevision,string? Challenge,string? Code)
    {
        public override string ToString()=>"NoticeSelection[redacted]";
    }

    private static NoticeSelection? ParseNotice(OperationalIdentityRequest r)
    {
        bool confirming=r.Operation is "privacy/identity-membership-access/confirm" or "privacy/notice/confirm" or "privacy/profile-access/confirm" or "privacy/profile-rectification/confirm" or "privacy/profile-photo-minimization/confirm" or "privacy/profile-photo-restriction/confirm";
        string[] names=["requestId","expectedRevision","planRevision","recipientRevision","authorityRevision","attestationRevision"];
        if(r.Fields.Count!=names.Length+(confirming?2:0)||
           names.Any(n=>!r.Fields.TryGetValue(n,out var value)||value is null||value.Length is <1 or >36)||
           !Guid.TryParseExact(r.Fields["requestId"],"D",out var id)||id==Guid.Empty||
           (confirming&&(!r.Fields.TryGetValue("challenge",out var h)||h is not {Length:64}||!h.All(Uri.IsHexDigit)||
            !r.Fields.TryGetValue("code",out var code)||code is not {Length:6}||!code.All(char.IsAsciiDigit))))
            return null;
        static long Revision(string value)=>long.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out var n)&&
            n>=0&&value==n.ToString(CultureInfo.InvariantCulture)?n:-1;
        var expected=Revision(r.Fields["expectedRevision"]);var plan=Revision(r.Fields["planRevision"]);
        var recipient=Revision(r.Fields["recipientRevision"]);var authority=Revision(r.Fields["authorityRevision"]);
        var attestation=Revision(r.Fields["attestationRevision"]);
        if(expected<0||expected==long.MaxValue||plan<=0||recipient<=0||authority<=0||attestation<=1)return null;
        return new(id,expected,plan,recipient,authority,attestation,confirming?r.Fields["challenge"].ToUpperInvariant():null,
            confirming?r.Fields["code"]:null);
    }
    private static C06PrivacyVersionRef NoticeVersion(Dictionary<string,object> row,string id,string revision)=>
        new(ReviewRef(row,id),Number(row,revision));

    private async Task<C06PrivacyResolutionEvent?> LoadPreviousNotice(Unit u,C06PrivacyReviewScope scope)
    {
        var row=await u.One("""
            SELECT n.event_id,n.revision,n.previous_event_id,n.publication_id,n.status_code,n.recorded_at_utc,
              c.expected_revision,c.consumed_at_utc,c.accepted_step,c.outcome_code,
              c.plan_id,c.plan_revision,c.recipient_id,c.recipient_revision,c.authority_id,c.authority_revision,
              c.attestation_id,c.attestation_revision,c.resolver_account_id,c.resolver_membership_id,
              p.policy_id,p.policy_revision,p.basis_id,p.basis_revision,p.response_template_id,p.response_template_revision,
              t.previous_event_id AS assessment_id,t.previous_revision AS assessment_revision
            FROM c06_privacy_notice_event n
            JOIN c06_privacy_notice_confirmation c ON c.tenant_id=n.tenant_id AND c.challenge_hmac=n.challenge_hmac
              AND c.request_id=n.request_id
            JOIN c06_privacy_resolution_plan p ON p.tenant_id=c.tenant_id AND p.request_id=c.request_id
              AND p.plan_id=c.plan_id AND p.revision=c.plan_revision
            JOIN c06_privacy_review_event t ON t.tenant_id=c.tenant_id AND t.request_id=c.request_id
              AND t.event_id=c.attestation_id AND t.revision=c.attestation_revision
            WHERE n.tenant_id=@t AND n.request_id=@q ORDER BY n.revision DESC LIMIT 1 FOR SHARE
            """,("t",scope.Tenant.Value.ToByteArray(true)),("q",scope.RequestId.ToByteArray(true)));
        if(row is null)return null;
        if(row["consumed_at_utc"] is DBNull||row["accepted_step"] is DBNull||
           Utc(row,"consumed_at_utc")!=Utc(row,"recorded_at_utc")||Number(row,"outcome_code")!=Number(row,"status_code")||
           Number(row,"expected_revision")!=Number(row,"revision")-1)
            throw new InvalidOperationException("Notice history provenance inconsistent.");
        var effect=C06PrivacyResolutionEffect.Notice;
        C06PrivacyVersionRef? handler=null,target=null;
        Guid? execution=null;
        if(Number(row,"status_code")==4)
        {
            var category=await u.One("""
                SELECT n.category_execution_id,p.handler_id,p.handler_revision,p.target_id,p.target_revision,p.effect_code
                FROM c06_privacy_notice_event n
                JOIN c06_privacy_notice_confirmation c ON c.tenant_id=n.tenant_id AND c.challenge_hmac=n.challenge_hmac
                JOIN c06_privacy_resolution_plan p ON p.tenant_id=c.tenant_id AND p.request_id=c.request_id
                  AND p.plan_id=c.plan_id AND p.revision=c.plan_revision
                WHERE n.tenant_id=@t AND n.request_id=@q AND n.event_id=@event AND n.status_code=4
                LIMIT 1 FOR SHARE
                """,("t",scope.Tenant.Value.ToByteArray(true)),("q",scope.RequestId.ToByteArray(true)),
                ("event",ReviewRef(row,"event_id").ToByteArray(true)));
            if(category is null||Number(category,"effect_code") is not (2 or 3 or 4 or 5)||category["category_execution_id"] is DBNull)
                throw new InvalidOperationException("Category publication provenance inconsistent.");
            handler=NoticeVersion(category,"handler_id","handler_revision");
            target=NoticeVersion(category,"target_id","target_revision");
            execution=ReviewRef(category,"category_execution_id");
            effect=(C06PrivacyResolutionEffect)Number(category,"effect_code");
            // Historical evidence is immutable; do not require a later live
            // profile version to match an already committed rectification.
            if(effect==C06PrivacyResolutionEffect.CategoryRectification)
            {
                if(scope.Right!="rectify"||scope.Category!="profile"||handler!=C06ProfileRectificationPolicy.Handler)
                    throw new InvalidOperationException("Rectification history scope inconsistent.");
                var proven=await u.One("""
                    SELECT x.execution_id FROM c06_privacy_profile_rectification_execution x
                    JOIN c06_privacy_notice_event n ON n.tenant_id=x.tenant_id AND n.request_id=x.request_id
                      AND n.category_execution_id=x.execution_id AND n.publication_id=x.publication_id
                      AND n.challenge_hmac=x.challenge_hmac AND n.subject_account_id=x.subject_account_id
                    JOIN c06_privacy_notice_confirmation c ON c.tenant_id=x.tenant_id AND c.request_id=x.request_id
                      AND c.challenge_hmac=x.challenge_hmac AND c.plan_revision=x.plan_revision
                    JOIN c05_identity_audit au ON au.tenant_id=x.tenant_id AND au.audit_id=x.audit_id
                      AND au.actor_account_id=c.resolver_account_id AND au.subject_account_id=x.subject_account_id
                    WHERE x.tenant_id=@t AND x.request_id=@q AND x.subject_account_id=@subject
                      AND x.execution_id=@execution AND n.event_id=@event AND n.status_code=4
                      AND x.recorded_at_utc=n.recorded_at_utc AND c.consumed_at_utc=n.recorded_at_utc
                      AND c.accepted_step IS NOT NULL AND au.action_code='privacy/profile-rectification/effect'
                      AND au.outcome_code=1 AND au.created_at_utc=x.recorded_at_utc
                    LIMIT 1 FOR SHARE
                    """,("t",scope.Tenant.Value.ToByteArray(true)),("q",scope.RequestId.ToByteArray(true)),
                    ("subject",scope.Subject.Value.ToByteArray(true)),("execution",execution.Value.ToByteArray(true)),
                    ("event",ReviewRef(row,"event_id").ToByteArray(true)));
                if(proven is null)throw new InvalidOperationException("Rectification history provenance inconsistent.");
            }
            else if(effect==C06PrivacyResolutionEffect.CategoryMinimization)
            {
                if(scope.Right!="erase"||scope.Category!="profile"||handler!=C06ProfilePhotoMinimizationPolicy.Handler)
                    throw new InvalidOperationException("Photo minimization history scope inconsistent.");
                var proven=await u.One("""
                    SELECT x.execution_id FROM c06_privacy_profile_photo_minimization_execution x
                    JOIN c06_privacy_notice_event n ON n.tenant_id=x.tenant_id AND n.request_id=x.request_id
                      AND n.category_execution_id=x.execution_id AND n.publication_id=x.publication_id
                      AND n.challenge_hmac=x.challenge_hmac AND n.subject_account_id=x.subject_account_id
                    JOIN c06_privacy_notice_confirmation c ON c.tenant_id=x.tenant_id AND c.request_id=x.request_id
                      AND c.challenge_hmac=x.challenge_hmac AND c.plan_revision=x.plan_revision
                    JOIN c05_identity_audit au ON au.tenant_id=x.tenant_id AND au.audit_id=x.audit_id
                      AND au.actor_account_id=c.resolver_account_id AND au.subject_account_id=x.subject_account_id
                    WHERE x.tenant_id=@t AND x.request_id=@q AND x.subject_account_id=@subject
                      AND x.execution_id=@execution AND n.event_id=@event AND n.status_code=4
                      AND x.recorded_at_utc=n.recorded_at_utc AND c.consumed_at_utc=n.recorded_at_utc
                      AND c.accepted_step IS NOT NULL AND au.action_code='privacy/profile-photo-minimization/effect'
                      AND au.outcome_code=1 AND au.created_at_utc=x.recorded_at_utc
                    LIMIT 1 FOR SHARE
                    """,("t",scope.Tenant.Value.ToByteArray(true)),("q",scope.RequestId.ToByteArray(true)),
                    ("subject",scope.Subject.Value.ToByteArray(true)),("execution",execution.Value.ToByteArray(true)),
                    ("event",ReviewRef(row,"event_id").ToByteArray(true)));
                if(proven is null)throw new InvalidOperationException("Photo minimization history provenance inconsistent.");
            }
            else if(effect==C06PrivacyResolutionEffect.ProcessingRestriction)
            {
                if(scope.Right!="object"||scope.Category!="profile"||handler!=C06ProfilePhotoRestrictionPolicy.Handler)
                    throw new InvalidOperationException("Photo restriction history scope inconsistent.");
                var clock=await u.One("SELECT UTC_TIMESTAMP(6) AS trusted_now_utc");
                if(clock is null)throw new InvalidOperationException("Restriction history clock unavailable.");
                var state=await u.ReadPhotoRestrictionStateAsync(scope,Utc(clock,"trusted_now_utc"));
                if(state is not {State.Revision:1}||state.State.RequestId!=scope.RequestId||
                   state.State.RestrictedAtUtc!=Utc(row,"recorded_at_utc"))
                    throw new InvalidOperationException("Photo restriction history provenance inconsistent.");
            }
        }
        var i=new C06PrivacyResolutionIntent(scope,NoticeVersion(row,"assessment_id","assessment_revision"),
            NoticeVersion(row,"attestation_id","attestation_revision"),NoticeVersion(row,"policy_id","policy_revision"),
            NoticeVersion(row,"basis_id","basis_revision"),NoticeVersion(row,"authority_id","authority_revision"),
            NoticeVersion(row,"plan_id","plan_revision"),NoticeVersion(row,"recipient_id","recipient_revision"),
            NoticeVersion(row,"response_template_id","response_template_revision"),handler,target,effect,
            ReviewRef(row,"previous_event_id"),Number(row,"expected_revision"));
        return new(i,ReviewRef(row,"event_id"),Number(row,"revision"),(C06PrivacyResolutionStatus)Number(row,"status_code"),
            ReviewRef(row,"publication_id"),execution,DbActor(Bytes(row,"resolver_account_id")),
            ReviewRef(row,"resolver_membership_id"),Utc(row,"recorded_at_utc"));
    }

    private async Task<C06LockedPrivacyResolutionEvidence?> LoadNoticeEvidence(Unit u,byte[] tenant,byte[] actor,
        Dictionary<string,object> account,Dictionary<string,object> member,Dictionary<string,object> session,
        Dictionary<string,object> factor,int idle,NoticeSelection selection,CancellationToken ct,bool profileAccess=false,bool rectification=false,bool minimization=false,bool restriction=false,bool identityAccess=false)
    {
        if((profileAccess?1:0)+(rectification?1:0)+(minimization?1:0)+(restriction?1:0)>1)return null;
        var request=selection.RequestId.ToByteArray(true);
        var receipt=await u.One("""
            SELECT q.account_id,q.right_code,q.category_code,q.submitted_at_utc,q.identity_state
            FROM c06_privacy_request q WHERE q.tenant_id=@t AND q.request_id=@q AND q.account_id<>@a
              AND EXISTS(SELECT 1 FROM c06_privacy_resolution_authority au WHERE au.tenant_id=q.tenant_id
                AND au.request_id=q.request_id AND au.resolver_account_id=@a AND au.resolver_membership_id=@m
                AND au.revision=@rev AND au.account_revision=@ar AND au.membership_revision=@mr
                AND au.effect_code=@effect AND au.revoked_at_utc IS NULL
                AND au.valid_from_utc<=UTC_TIMESTAMP(6) AND au.valid_until_utc>UTC_TIMESTAMP(6)
                AND au.revision=(SELECT latest.revision FROM c06_privacy_resolution_authority latest FORCE INDEX (uq_c06_pru_version)
                  WHERE latest.tenant_id=@t AND latest.request_id=@q AND latest.resolver_account_id=@a
                  ORDER BY latest.revision DESC LIMIT 1))
            LIMIT 1 FOR SHARE
            """,("t",tenant),("q",request),("a",actor),("m",Bytes(member,"membership_id")),
            ("rev",selection.AuthorityRevision),("ar",Number(account,"security_revision")),("mr",Number(member,"approval_revision")),("effect",restriction?5:minimization?4:rectification?3:profileAccess?2:1));
        if(receipt is null||u.VerifiedHost is null)return null;
        var scope=new C06PrivacyReviewScope(DbTenant(tenant),DbActor(Bytes(receipt,"account_id")),selection.RequestId,
            Text(receipt,"right_code"),Text(receipt,"category_code"));
        if(profileAccess&&!identityAccess&&(scope.Right!="access"||scope.Category!="profile"))return null;
        if(identityAccess&&(!profileAccess||scope.Right!="access"||scope.Category!="identity"))return null;
        if(rectification&&(scope.Right!="rectify"||scope.Category!="profile"))return null;
        if(minimization&&(scope.Right!="erase"||scope.Category!="profile"))return null;
        if(restriction&&(scope.Right!="object"||scope.Category!="profile"))return null;
        var policyRow=await u.One("""
            SELECT policy_id,revision,approval_ref,purpose_rule_ref,legal_basis_rule_ref,retention_rule_ref,
              valid_from_utc,valid_until_utc,withdrawn_at_utc
            FROM c06_privacy_review_policy WHERE tenant_id=@t AND right_code=@right AND category_code=@category
            ORDER BY revision DESC LIMIT 1 FOR SHARE
            """,("t",tenant),("right",scope.Right),("category",scope.Category));
        var basisRow=await u.One("""
            SELECT basis_id,revision,policy_id,policy_revision,identity_ref,purpose_ref,legal_ref,retention_ref,
              hold_ref,verification_ref,applicability,retention_state,retain_until_utc,hold_state,evaluated_at_utc
            FROM c06_privacy_review_basis WHERE tenant_id=@t AND request_id=@q ORDER BY revision DESC LIMIT 1 FOR SHARE
            """,("t",tenant),("q",request));
        if(policyRow is null||basisRow is null)return null;
        var policy=new C06PrivacyPolicyVersion(scope.Tenant,scope.Right,scope.Category,
            ReviewRef(policyRow,"policy_id"),Number(policyRow,"revision"),ReviewRef(policyRow,"approval_ref"),
            ReviewRef(policyRow,"purpose_rule_ref"),ReviewRef(policyRow,"legal_basis_rule_ref"),ReviewRef(policyRow,"retention_rule_ref"),
            Utc(policyRow,"valid_from_utc"),Utc(policyRow,"valid_until_utc"),policyRow["withdrawn_at_utc"] is DBNull);
        var basis=new C06PrivacyAssessmentBasis(scope,ReviewRef(basisRow,"basis_id"),Number(basisRow,"revision"),
            ReviewRef(basisRow,"policy_id"),Number(basisRow,"policy_revision"),ReviewRef(basisRow,"identity_ref"),
            ReviewRef(basisRow,"purpose_ref"),ReviewRef(basisRow,"legal_ref"),ReviewRef(basisRow,"retention_ref"),
            ReviewRef(basisRow,"hold_ref"),ReviewRef(basisRow,"verification_ref"),
            (C06PrivacyApplicability)Number(basisRow,"applicability"),(C06PrivacyRetention)Number(basisRow,"retention_state"),
            DbNullableUtc(basisRow,"retain_until_utc"),(C06PrivacyHold)Number(basisRow,"hold_state"),
            Utc(basisRow,"evaluated_at_utc"),true);
        var ledger=u.PrivacyReviewLedger();
        var t=await ledger.ReadLatestAsync(scope,ct);
        if(t is null||t.Revision!=selection.AttestationRevision||t.Command!=C06PrivacyReviewCommand.Attest||
           (profileAccess||rectification||minimization||restriction?t.Outcome!=C06PrivacyReviewOutcome.FurtherReview:
             t.Outcome is not (C06PrivacyReviewOutcome.NeedsEvidence or C06PrivacyReviewOutcome.Deferred or C06PrivacyReviewOutcome.NotApplicable)))
            return null;
        var a=await ledger.ReadExactAsync(scope,t.Revision-1,t.PreviousEventId,ct);
        if(a is null)return null;
        // Both event rows must have exact, consumed confirmation provenance.
        // No structural or unconfirmed event can authorize a notice.
        foreach(var e in new[]{a,t})
        {
            var proven=await u.One("""
                SELECT p.event_id FROM c06_privacy_review_provenance p
                JOIN c06_privacy_review_confirmation c ON c.tenant_id=p.tenant_id AND c.challenge_hmac=p.challenge_hmac
                  AND c.request_id=p.request_id
                JOIN c06_privacy_review_event ev ON ev.tenant_id=p.tenant_id AND ev.request_id=p.request_id
                  AND ev.revision=p.event_revision AND ev.event_id=p.event_id
                WHERE p.tenant_id=@t AND p.request_id=@q AND p.event_revision=@rev AND p.event_id=@id
                  AND c.intent_hmac=ev.intent_hmac AND c.consumed_at_utc=ev.recorded_at_utc AND c.accepted_step IS NOT NULL
                  AND c.reviewer_account_id=ev.reviewer_account_id AND c.reviewer_membership_id=ev.reviewer_membership_id
                  AND c.account_revision=ev.account_revision AND c.membership_revision=ev.membership_revision
                LIMIT 1 FOR SHARE
                """,("t",tenant),("q",request),("rev",e.Revision),("id",e.EventId.ToByteArray(true)));
            if(proven is null)return null;
        }
        var assessor=await LoadReviewAuthority(u,scope,a.Reviewer.Value.ToByteArray(true));
        var attester=await LoadReviewAuthority(u,scope,t.Reviewer.Value.ToByteArray(true));
        if(assessor is null||attester is null)return null;
        var planRow=await u.One("""
            SELECT plan_id,revision,attestation_id,attestation_revision,policy_id,policy_revision,basis_id,basis_revision,
              response_template_id,response_template_revision,handler_id,handler_revision,target_id,target_revision,
              effect_code,approval_ref,protected_records_excluded,valid_from_utc,valid_until_utc,withdrawn_at_utc
            FROM c06_privacy_resolution_plan WHERE tenant_id=@t AND request_id=@q ORDER BY revision DESC LIMIT 1 FOR SHARE
            """,("t",tenant),("q",request));
        var recipientRow=await u.One("""
            SELECT recipient_id,revision,subject_account_id,verification_ref,valid_from_utc,valid_until_utc,withdrawn_at_utc
            FROM c06_privacy_resolution_recipient WHERE tenant_id=@t AND request_id=@q ORDER BY revision DESC LIMIT 1 FOR SHARE
            """,("t",tenant),("q",request));
        var authorityRow=await u.One("""
            SELECT authority_id,revision,resolver_membership_id,account_revision,membership_revision,
              approval_ref,effect_code,valid_from_utc,valid_until_utc,revoked_at_utc
            FROM c06_privacy_resolution_authority WHERE tenant_id=@t AND request_id=@q AND resolver_account_id=@a
            ORDER BY revision DESC LIMIT 1 FOR SHARE
            """,("t",tenant),("q",request),("a",actor));
        if(planRow is null||recipientRow is null||authorityRow is null||
           Number(planRow,"revision")!=selection.PlanRevision||Number(recipientRow,"revision")!=selection.RecipientRevision||
           Number(authorityRow,"revision")!=selection.AuthorityRevision||Number(planRow,"effect_code")!=(restriction?5:minimization?4:rectification?3:profileAccess?2:1)||
           (!profileAccess&&!rectification&&!minimization&&!restriction&&(planRow["handler_id"] is not DBNull||planRow["handler_revision"] is not DBNull||
           planRow["target_id"] is not DBNull||planRow["target_revision"] is not DBNull))||
           !Bytes(recipientRow,"subject_account_id").SequenceEqual(Bytes(receipt,"account_id")))return null;
        C06PrivacyVersionRef? handler=null,targetVersion=null;
        if(profileAccess||rectification||minimization||restriction)
        {
            if(planRow["handler_id"] is DBNull||planRow["handler_revision"] is DBNull||
               planRow["target_id"] is DBNull||planRow["target_revision"] is DBNull)return null;
            handler=NoticeVersion(planRow,"handler_id","handler_revision");
            targetVersion=NoticeVersion(planRow,"target_id","target_revision");
            if(profileAccess&&(handler.Id!=(identityAccess?IdentityMembershipAccessHandler:ProfileAccessHandler)||handler.Revision!=1))return null;
            if(rectification&&handler!=C06ProfileRectificationPolicy.Handler)return null;
            if(minimization&&handler!=C06ProfilePhotoMinimizationPolicy.Handler)return null;
            if(restriction&&handler!=C06ProfilePhotoRestrictionPolicy.Handler)return null;
        }
        var effect=restriction?C06PrivacyResolutionEffect.ProcessingRestriction:
            minimization?C06PrivacyResolutionEffect.CategoryMinimization:
            rectification?C06PrivacyResolutionEffect.CategoryRectification:
            profileAccess?C06PrivacyResolutionEffect.SubjectAccessProjection:C06PrivacyResolutionEffect.Notice;
        var plan=new C06PrivacyResolutionPlan(scope,NoticeVersion(planRow,"plan_id","revision"),
            NoticeVersion(planRow,"attestation_id","attestation_revision"),NoticeVersion(planRow,"policy_id","policy_revision"),
            NoticeVersion(planRow,"basis_id","basis_revision"),NoticeVersion(planRow,"response_template_id","response_template_revision"),
            handler,targetVersion,effect,ReviewRef(planRow,"approval_ref"),Utc(planRow,"valid_from_utc"),
            Utc(planRow,"valid_until_utc"),planRow["withdrawn_at_utc"] is DBNull,Number(planRow,"protected_records_excluded")==1);
        var recipient=new C06PrivacyResolutionRecipient(scope,NoticeVersion(recipientRow,"recipient_id","revision"),
            ReviewRef(recipientRow,"verification_ref"),Utc(recipientRow,"valid_from_utc"),Utc(recipientRow,"valid_until_utc"),
            recipientRow["withdrawn_at_utc"] is DBNull);
        var authority=new C06PrivacyResolutionAuthority(scope,NoticeVersion(authorityRow,"authority_id","revision"),DbActor(actor),
            ReviewRef(authorityRow,"resolver_membership_id"),Number(authorityRow,"account_revision"),
            Number(authorityRow,"membership_revision"),ReviewRef(authorityRow,"approval_ref"),
            (C06PrivacyResolutionEffect)Number(authorityRow,"effect_code"),Utc(authorityRow,"valid_from_utc"),
            Utc(authorityRow,"valid_until_utc"),DbNullableUtc(authorityRow,"revoked_at_utc"),authorityRow["revoked_at_utc"] is DBNull);
        var previous=await LoadPreviousNotice(u,scope);
        if((previous?.Revision??0)!=selection.ExpectedRevision)return null;
        var clock=await u.One("SELECT UTC_TIMESTAMP(6) AS trusted_now_utc");
        if(clock is null)return null;
        var now=Utc(clock,"trusted_now_utc");
        C06PrivacyResolutionTarget? verifiedTarget=null;
        if(profileAccess)
        {
            if(identityAccess)
            {
                var current=await ReadExactIdentityMembershipTarget(u,scope,targetVersion!,now,ct);
                if(current is null)return null;
                verifiedTarget=new(scope,targetVersion!,handler!,current.Value.Verification,now,true,true);
            }
            else
            {
                var targetRow=await ReadExactProfileTarget(u,scope,targetVersion!,now);
                if(targetRow is null)return null;
                verifiedTarget=new(scope,targetVersion!,handler!,ReviewRef(targetRow,"verification_ref"),now,true,true);
            }
        }
        else if(rectification||minimization||restriction)
        {
            // Target metadata is not a grant. The writer authenticates the
            // exact previous ciphertext and replacement before preparation.
            var targetRow=await u.One("""
                SELECT rt.verification_ref FROM c06_privacy_resolution_target rt
                WHERE rt.tenant_id=@t AND rt.request_id=@q AND rt.subject_account_id=@subject
                  AND rt.target_id=@target AND rt.revision=@revision AND rt.handler_id=@handler
                  AND rt.handler_revision=1 AND rt.protected_records_excluded=1
                  AND rt.verified_at_utc<=@now AND rt.withdrawn_at_utc IS NULL
                  AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_target newer WHERE newer.tenant_id=rt.tenant_id
                    AND newer.request_id=rt.request_id AND newer.revision>rt.revision)
                LIMIT 1 FOR SHARE
                """,("t",tenant),("q",request),("subject",scope.Subject.Value.ToByteArray(true)),
                ("target",targetVersion!.Id.ToByteArray(true)),("revision",targetVersion!.Revision),
                ("handler",handler!.Id.ToByteArray(true)),("now",now.UtcDateTime));
            if(targetRow is null||(rectification&&!C06ProfileRectificationPolicy.CanOverwriteWithoutPreservation(basis,now)))return null;
            verifiedTarget=new(scope,targetVersion!,handler!,ReviewRef(targetRow,"verification_ref"),now,true,true);
        }
        var identity=ResolveC06TenantContextFromLockedRows(u.VerifiedHost,tenant,account,member,session,factor,idle,now);
        var intent=new C06PrivacyResolutionIntent(scope,new(a.EventId,a.Revision),new(t.EventId,t.Revision),
            new(policy.PolicyId,policy.Revision),new(basis.BasisId,basis.Revision),authority.Version,plan.Version,
            recipient.Version,plan.ResponseTemplate,handler,targetVersion,effect,
            previous?.EventId??Guid.Empty,selection.ExpectedRevision);
        var evidence=new C06LockedPrivacyResolutionEvidence
        {
            Identity=identity,SessionId=DbId(Bytes(session,"session_id")),Intent=intent,
            Request=new(scope,Text(receipt,"identity_state")=="mfa-verified",Utc(receipt,"submitted_at_utc")),
            Policy=policy,Basis=basis,Assessment=a,LatestAttestation=t,AssessorAuthority=assessor,AttesterAuthority=attester,
            Authority=authority,Plan=plan,Recipient=recipient,Target=verifiedTarget,PreviousResolution=previous,
            Proof=null,Execution=null,NowUtc=now
        };
        if(!C06PrivacyResolutionPolicy.CanPrepare(evidence)||
           !await u.PrivacyResolutionSources().MatchesCurrentAsync(scope,plan,authority,recipient,verifiedTarget,now,ct))return null;
        return evidence;
    }

    // Read-only exact-request inspection. These selectors are obtained from
    // the current database, then the same locked evidence loader used for
    // prepare/confirm must approve them. Neither the row nor its revisions
    // is an authority, challenge, subject disclosure or category action.
    private async Task<OperationalIdentityResult> C06InspectNotice(Unit u,byte[] tenant,byte[] actor,
        Dictionary<string,object> account,Dictionary<string,object> member,Dictionary<string,object> session,
        Dictionary<string,object> factor,int idle,OperationalIdentityRequest r,CancellationToken ct,bool profileAccess=false,bool rectification=false,bool minimization=false,bool restriction=false,bool identityAccess=false)
    {
        if(r.Fields.Count!=1||!r.Fields.TryGetValue("requestId",out var selected)||
           !Guid.TryParseExact(selected,"D",out var request)||request==Guid.Empty)return new(false);
        var row=await u.One("""
            SELECT au.revision AS authority_revision,
              COALESCE((SELECT n.revision FROM c06_privacy_notice_event n
                WHERE n.tenant_id=q.tenant_id AND n.request_id=q.request_id ORDER BY n.revision DESC LIMIT 1),0) AS expected_revision,
              COALESCE((SELECT p.revision FROM c06_privacy_resolution_plan p
                WHERE p.tenant_id=q.tenant_id AND p.request_id=q.request_id ORDER BY p.revision DESC LIMIT 1),0) AS plan_revision,
              COALESCE((SELECT rp.revision FROM c06_privacy_resolution_recipient rp
                WHERE rp.tenant_id=q.tenant_id AND rp.request_id=q.request_id ORDER BY rp.revision DESC LIMIT 1),0) AS recipient_revision,
              COALESCE((SELECT e.revision FROM c06_privacy_review_event e
                WHERE e.tenant_id=q.tenant_id AND e.request_id=q.request_id ORDER BY e.revision DESC LIMIT 1),0) AS attestation_revision
            FROM c06_privacy_request q
            JOIN c06_privacy_resolution_authority au ON au.tenant_id=q.tenant_id AND au.request_id=q.request_id
              AND au.resolver_account_id=@a AND au.revision=(
                SELECT latest.revision FROM c06_privacy_resolution_authority latest FORCE INDEX (uq_c06_pru_version)
                WHERE latest.tenant_id=@t AND latest.request_id=@q AND latest.resolver_account_id=@a
                ORDER BY latest.revision DESC LIMIT 1)
            WHERE q.tenant_id=@t AND q.request_id=@q AND q.account_id<>@a AND q.identity_state='mfa-verified'
              AND au.resolver_account_id=@a AND au.resolver_membership_id=@m
              AND au.account_revision=@ar AND au.membership_revision=@mr
              AND au.effect_code=@effect AND au.revoked_at_utc IS NULL
              AND au.valid_from_utc<=UTC_TIMESTAMP(6) AND au.valid_until_utc>UTC_TIMESTAMP(6)
            LIMIT 1 FOR SHARE
            """,("t",tenant),("q",request.ToByteArray(true)),("a",actor),("m",Bytes(member,"membership_id")),
            ("ar",Number(account,"security_revision")),("mr",Number(member,"approval_revision")),("effect",restriction?5:minimization?4:rectification?3:profileAccess?2:1));
        if(row is null)return new(false);
        var selection=new NoticeSelection(request,Number(row,"expected_revision"),Number(row,"plan_revision"),
            Number(row,"recipient_revision"),Number(row,"authority_revision"),Number(row,"attestation_revision"),null,null);
        if(selection.ExpectedRevision<0||selection.ExpectedRevision==long.MaxValue||selection.PlanRevision<=0||
           selection.RecipientRevision<=0||selection.AuthorityRevision<=0||selection.AttestationRevision<=1)return new(false);
        // Same active SHA1 step-up factor eligibility as publication, but
        // never call AcceptTotp, reserve a proof or access its protected seed.
        var stepFactor=await u.One("""
            SELECT factor_id FROM c05_identity_mfa_factor WHERE account_id=@a AND factor_kind=1
              AND factor_state=1 AND revoked_at_utc IS NULL FOR SHARE
            """,("a",actor));
        if(stepFactor is null)return new(false);
        var evidence=await LoadNoticeEvidence(u,tenant,actor,account,member,session,factor,idle,selection,ct,profileAccess,rectification,minimization,restriction,identityAccess);
        if(evidence is null)return new(false);
        if(rectification)
        {
            // Discovery itself authenticates the exact approved replacement
            // and current profile, but creates no proof and returns no payload.
            var keys=rectificationKeys;
            if(keys is null)return new(false);
            var verified=await u.RectificationWriter(Protect,Unprotect).PrepareIntentAsync(evidence,
                keys.CommitmentVersion,keys.Commitment,keys.ReplacementVersion,keys.Replacement,keys.Intent,ct);
            if(verified is null)return new(false);
            CryptographicOperations.ZeroMemory(verified);
        }
        if(minimization)
        {
            // The exact source must still authenticate the current optional
            // photo. Discovery returns no bytes, commitments or proof.
            var keys=photoMinimizationKeys;
            if(keys is null)return new(false);
            var verified=await u.PhotoMinimizationWriter().PrepareIntentAsync(evidence,
                keys.SourceVersion,keys.Source,keys.Intent,ct);
            if(verified is null)return new(false);
            CryptographicOperations.ZeroMemory(verified);
        }
        if(restriction)
        {
            var keys=photoRestrictionKeys;
            if(keys is null)return new(false);
            var verified=await u.PhotoRestrictionTerminal().PrepareIntentAsync(evidence,
                keys.SourceVersion,keys.Source,keys.Intent,ct);
            if(verified is null)return new(false);
            CryptographicOperations.ZeroMemory(verified);
        }
        var i=evidence.Intent;
        return new(true,new C06PrivacyNoticeInspection(i.Scope.RequestId,i.Scope.Right,i.Scope.Category,
            evidence.Request.SubmittedAtUtc,i.ExpectedResolutionRevision,i.Plan.Revision,i.Recipient.Revision,
            i.Authority.Revision,i.Attestation.Revision,evidence.LatestAttestation.Outcome));
    }

    // Bounded resolver catalog. A cursor is returned only after observing a
    // fourth fully authorized choice; never expose a denied row or a total.
    // Exhaustion without a proven end is a neutral denial, not a partial page.
    private async Task<OperationalIdentityResult> C06NoticeCatalog(Unit u,byte[] tenant,byte[] actor,
        Dictionary<string,object> account,Dictionary<string,object> member,Dictionary<string,object> session,
        Dictionary<string,object> factor,int idle,OperationalIdentityRequest r,CancellationToken ct,bool profileAccess=false,bool rectification=false,bool minimization=false,bool restriction=false,bool identityAccess=false)
    {
        if(r.Fields.Count!=1||!r.Fields.TryGetValue("cursor",out var cursor)||cursor is null||u.VerifiedHost is null)
            return new(false);
        var clock=await u.One("SELECT UTC_TIMESTAMP(6) AS trusted_now_utc");
        if(clock is null)return new(false);
        var now=Utc(clock,"trusted_now_utc");
        _=ResolveC06TenantContextFromLockedRows(u.VerifiedHost,tenant,account,member,session,factor,idle,now);
        var stepFactor=await u.One("""
            SELECT factor_id,factor_revision FROM c05_identity_mfa_factor WHERE account_id=@a AND factor_kind=1
              AND factor_state=1 AND revoked_at_utc IS NULL FOR SHARE
            """,("a",actor));
        if(stepFactor is null)return new(false);
        // Reuse the authenticated cursor envelope with a separate purpose.
        // Bind to the verified host and both session and step-up factor revisions.
        var purpose=(identityAccess?"c06-identity-membership-access-catalog/v1:":restriction?"c06-profile-photo-restriction-catalog/v1:":minimization?"c06-profile-photo-minimization-catalog/v1:":rectification?"c06-profile-rectification-catalog/v1:":profileAccess?"c06-profile-access-catalog/v1:":"c06-notice-catalog/v1:")+r.Host+":"+PrivacyContext(u,tenant,actor,account,member,session,factor)+
            ":"+Hex(Bytes(stepFactor,"factor_id"))+":"+Number(stepFactor,"factor_revision").ToString(CultureInfo.InvariantCulture);
        if(!TryReviewCursor(cursor,purpose,now,out var last))return new(false);
        var items=new List<C06PrivacyNoticeInspection>(C06PrivacyNoticePage.PageSize);
        // Read only the latest derived source per request and resolver.
        // Revoked/superseded sources must not consume the candidate budget.
        // The head is an index, NEVER authority; inspection independently
        // validates the latest original source and all locked evidence.
        // At most 32 current-source inspections plus one exhaustion probe.
        const int maximumCandidates=32;
        Task<Dictionary<string,object>?> NextRequest(byte[] after)=>u.One("""
            SELECT h.request_id FROM c06_privacy_resolution_authority_head h FORCE INDEX (ix_c06_prh_resolver_queue)
            WHERE h.tenant_id=@t AND h.resolver_account_id=@a AND h.resolver_membership_id=@m
              AND h.account_revision=@ar AND h.membership_revision=@mr
              AND h.effect_code=@effect AND h.revoked_at_utc IS NULL AND h.request_id>@last
              AND h.valid_from_utc<=@now AND h.valid_until_utc>@now
            ORDER BY h.request_id LIMIT 1 FOR SHARE
            """,("t",tenant),("a",actor),("m",Bytes(member,"membership_id")),
            ("ar",Number(account,"security_revision")),("mr",Number(member,"approval_revision")),
            ("last",after),("now",now.UtcDateTime),("effect",restriction?5:minimization?4:rectification?3:profileAccess?2:1));
        for(int inspected=0;inspected<=maximumCandidates;inspected++)
        {
            ct.ThrowIfCancellationRequested();
            var row=await NextRequest(last);
            if(row is null)return new(true,new C06PrivacyNoticePage(items.ToArray(),null));
            if(inspected==maximumCandidates)break;
            last=Bytes(row,"request_id");
            var id=DbId(last);
            var fields=new Dictionary<string,string>(StringComparer.Ordinal){["requestId"]=id.ToString("D")};
            var result=await C06InspectNotice(u,tenant,actor,account,member,session,factor,idle,
                r with {Operation=identityAccess?"privacy/identity-membership-access/inspect":restriction?"privacy/profile-photo-restriction/inspect":minimization?"privacy/profile-photo-minimization/inspect":rectification?"privacy/profile-rectification/inspect":profileAccess?"privacy/profile-access/inspect":"privacy/notice/inspect",Fields=fields},ct,profileAccess,rectification,minimization,restriction,identityAccess);
            if(!result.Allowed)continue;
            if(result.Value is not C06PrivacyNoticeInspection candidate||candidate.RequestId!=id)return new(false);
            if(items.Count==C06PrivacyNoticePage.PageSize)
                return new(true,new C06PrivacyNoticePage(items.ToArray(),
                    SealReviewCursor(items[^1].RequestId.ToByteArray(true),purpose,now)));
            items.Add(candidate);
        }
        return new(false);
    }

    private byte[] NoticeIntentDigest(C06LockedPrivacyResolutionEvidence e)
    {
        var i=e.Intent;var identity=e.Identity;
        using var stream=new MemoryStream();using var writer=new BinaryWriter(stream,Encoding.UTF8,leaveOpen:true);
        void IdValue(Guid id)=>writer.Write(id.ToByteArray(true));
        void Version(C06PrivacyVersionRef version){IdValue(version.Id);writer.Write(version.Revision);}
        writer.Write("CRECISOL/C06/privacy-notice/intent/v1");
        IdValue(i.Scope.Tenant.Value);IdValue(i.Scope.Subject.Value);IdValue(i.Scope.RequestId);
        writer.Write(i.Scope.Right);writer.Write(i.Scope.Category);
        IdValue(identity.ActorId.Value);IdValue(identity.MembershipId);IdValue(e.SessionId);
        writer.Write(identity.SessionRevision);writer.Write(identity.AccountRevision);writer.Write(identity.MembershipRevision);
        writer.Write(identity.HostRevision);writer.Write(identity.TenantCatalogRevision);
        Version(i.Assessment);Version(i.Attestation);Version(i.Policy);Version(i.Basis);Version(i.Authority);
        Version(i.Plan);Version(i.Recipient);Version(i.ResponseTemplate);
        writer.Write((int)i.Effect);writer.Write((int)e.LatestAttestation.Outcome);
        if(i.Effect==C06PrivacyResolutionEffect.SubjectAccessProjection)
        {
            Version(i.Handler!);Version(i.Target!);IdValue(e.Target!.VerificationEvidenceId);
        }
        IdValue(i.PreviousResolutionId);writer.Write(i.ExpectedResolutionRevision);
        foreach(var reviewer in new[]{e.AssessorAuthority,e.AttesterAuthority})
        {
            IdValue(reviewer.Reviewer.Value);IdValue(reviewer.MembershipId);IdValue(reviewer.AuthorityId);
            writer.Write(reviewer.Revision);writer.Write(reviewer.AccountRevision);writer.Write(reviewer.MembershipRevision);
        }
        IdValue(e.Plan.ApprovalEvidenceId);IdValue(e.Authority.ApprovalEvidenceId);IdValue(e.Recipient.VerificationEvidenceId);
        writer.Flush();var data=stream.ToArray();
        try{return HMACSHA256.HashData(tokenKey,data);}
        finally{CryptographicOperations.ZeroMemory(data);if(stream.TryGetBuffer(out var buffer))CryptographicOperations.ZeroMemory(buffer.AsSpan());}
    }

    private byte[] NoticeBinding(byte[] digest,Dictionary<string,object> factor,Dictionary<string,object> stepFactor)
    {
        using var stream=new MemoryStream();using var writer=new BinaryWriter(stream,Encoding.UTF8,leaveOpen:true);
        writer.Write("CRECISOL/C06/privacy-notice/confirmation/v1");writer.Write(digest);
        writer.Write(Bytes(factor,"factor_id"));writer.Write(Number(factor,"factor_revision"));
        writer.Write(Bytes(stepFactor,"factor_id"));writer.Write(Number(stepFactor,"factor_revision"));
        writer.Flush();var data=stream.ToArray();
        try{return HMACSHA256.HashData(tokenKey,data);}
        finally{CryptographicOperations.ZeroMemory(data);if(stream.TryGetBuffer(out var buffer))CryptographicOperations.ZeroMemory(buffer.AsSpan());}
    }

    private async Task<OperationalIdentityResult> C06ReadOwnNotice(Unit u,byte[] tenant,byte[] actor,OperationalIdentityRequest r,bool rectification=false,bool minimization=false,bool restriction=false)
    {
        // Two closed selector shapes: own request alone discovers its latest
        // publication; own request plus publicationId reads that exact receipt.
        // Never treat an invalid explicit publicationId as a discovery request.
        if(r.Fields.Count is not (1 or 2)||!r.Fields.TryGetValue("requestId",out var q)||
           !Guid.TryParseExact(q,"D",out var request)||request==Guid.Empty)
            return new(false);
        bool latest=r.Fields.Count==1;
        Guid publication=Guid.Empty;
        if(!latest&&(!r.Fields.TryGetValue("publicationId",out var p)||
           !Guid.TryParseExact(p,"D",out publication)||publication==Guid.Empty))
            return new(false);
        var row=await u.One("""
            SELECT n.publication_id,n.revision,n.status_code,n.recorded_at_utc
            FROM c06_privacy_notice_event n
            JOIN c06_privacy_request q ON q.tenant_id=n.tenant_id AND q.request_id=n.request_id
              AND q.account_id=n.subject_account_id
            JOIN c06_privacy_notice_confirmation c ON c.tenant_id=n.tenant_id AND c.challenge_hmac=n.challenge_hmac
              AND c.request_id=n.request_id
            JOIN c06_privacy_resolution_recipient rp ON rp.tenant_id=c.tenant_id AND rp.request_id=c.request_id
              AND rp.recipient_id=c.recipient_id AND rp.revision=c.recipient_revision AND rp.subject_account_id=q.account_id
            WHERE n.tenant_id=@t AND n.request_id=@q AND n.subject_account_id=@a
              AND (@latest=1 OR n.publication_id=@p)
              AND (@latest=0 OR NOT EXISTS(SELECT 1 FROM c06_privacy_notice_event newer_notice
                WHERE newer_notice.tenant_id=n.tenant_id AND newer_notice.request_id=n.request_id
                  AND newer_notice.revision>n.revision))
              AND q.identity_state='mfa-verified' AND rp.withdrawn_at_utc IS NULL
              AND (@rectify=0 OR (q.right_code='rectify' AND q.category_code='profile'
                AND n.status_code=4 AND n.category_execution_id IS NOT NULL
                AND NOT EXISTS(SELECT 1 FROM c06_privacy_notice_event successor
                  WHERE successor.tenant_id=n.tenant_id AND successor.request_id=n.request_id
                    AND successor.revision>n.revision)))
              AND (@minimize=0 OR (q.right_code='erase' AND q.category_code='profile'
                AND n.status_code=4 AND n.category_execution_id IS NOT NULL
                AND NOT EXISTS(SELECT 1 FROM c06_privacy_notice_event successor
                  WHERE successor.tenant_id=n.tenant_id AND successor.request_id=n.request_id
                    AND successor.revision>n.revision)))
              AND (@restrict=0 OR (q.right_code='object' AND q.category_code='profile'
                AND n.status_code=4 AND n.category_execution_id IS NOT NULL
                AND NOT EXISTS(SELECT 1 FROM c06_privacy_notice_event successor
                  WHERE successor.tenant_id=n.tenant_id AND successor.request_id=n.request_id
                    AND successor.revision>n.revision)))
              AND c.consumed_at_utc=n.recorded_at_utc AND c.accepted_step IS NOT NULL
              AND c.outcome_code=n.status_code AND c.expected_revision=n.revision-1
              AND rp.valid_from_utc<=UTC_TIMESTAMP(6) AND rp.valid_until_utc>UTC_TIMESTAMP(6)
              AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_recipient newer WHERE newer.tenant_id=rp.tenant_id
                AND newer.request_id=rp.request_id AND newer.revision>rp.revision)
            LIMIT 1 FOR SHARE
            """,("t",tenant),("q",request.ToByteArray(true)),("p",publication.ToByteArray(true)),("a",actor),
            ("latest",latest?1:0),("rectify",rectification?1:0),("minimize",minimization?1:0),("restrict",restriction?1:0));
        if(row is null)return new(false);
        var status=(C06PrivacyResolutionStatus)Number(row,"status_code");
        if(rectification)
        {
            // A historical receipt contains no profile snapshot. The current
            // verified recipient and exact latest immutable event are required.
            var scope=new C06PrivacyReviewScope(DbTenant(tenant),DbActor(actor),request,"rectify","profile");
            var recorded=await LoadPreviousNotice(u,scope);
            if(recorded is null||recorded.Intent.Scope!=scope||
               recorded.Intent.Effect!=C06PrivacyResolutionEffect.CategoryRectification||
               recorded.Intent.Handler!=C06ProfileRectificationPolicy.Handler||
               recorded.Status!=C06PrivacyResolutionStatus.CategoryActionRecorded||recorded.Status!=status||
               recorded.CategoryExecutionId is null||recorded.CategoryExecutionId==Guid.Empty||
               recorded.ResponsePublicationId!=DbId(Bytes(row,"publication_id"))||
               recorded.Revision!=Number(row,"revision")||recorded.RecordedAtUtc!=Utc(row,"recorded_at_utc"))
                return new(false);
            u.Subject=actor;
            return new(true,new C06ProfileRectificationPublication(request,recorded.ResponsePublicationId,
                recorded.Revision,recorded.RecordedAtUtc));
        }
        if(minimization)
        {
            // A historical receipt contains no profile snapshot. The current
            // verified recipient and exact latest immutable event are required.
            var scope=new C06PrivacyReviewScope(DbTenant(tenant),DbActor(actor),request,"erase","profile");
            var recorded=await LoadPreviousNotice(u,scope);
            if(recorded is null||recorded.Intent.Scope!=scope||
               recorded.Intent.Effect!=C06PrivacyResolutionEffect.CategoryMinimization||
               recorded.Intent.Handler!=C06ProfilePhotoMinimizationPolicy.Handler||
               recorded.Status!=C06PrivacyResolutionStatus.CategoryActionRecorded||recorded.Status!=status||
               recorded.CategoryExecutionId is null||recorded.CategoryExecutionId==Guid.Empty||
               recorded.ResponsePublicationId!=DbId(Bytes(row,"publication_id"))||
               recorded.Revision!=Number(row,"revision")||recorded.RecordedAtUtc!=Utc(row,"recorded_at_utc"))
                return new(false);
            u.Subject=actor;
            return new(true,new C06ProfilePhotoMinimizationPublication(request,recorded.ResponsePublicationId,
                recorded.Revision,recorded.RecordedAtUtc));
        }
        if(restriction)
        {
            // Exact committed history only, no current resolver keys or private photo.
            var scope=new C06PrivacyReviewScope(DbTenant(tenant),DbActor(actor),request,"object","profile");
            var recorded=await LoadPreviousNotice(u,scope);
            if(recorded is null||recorded.Intent.Scope!=scope||
               recorded.Intent.Effect!=C06PrivacyResolutionEffect.ProcessingRestriction||
               recorded.Intent.Handler!=C06ProfilePhotoRestrictionPolicy.Handler||
               recorded.Status!=C06PrivacyResolutionStatus.CategoryActionRecorded||recorded.Status!=status||
               recorded.CategoryExecutionId is null||recorded.CategoryExecutionId==Guid.Empty||
               recorded.ResponsePublicationId!=DbId(Bytes(row,"publication_id"))||
               recorded.Revision!=Number(row,"revision")||recorded.RecordedAtUtc!=Utc(row,"recorded_at_utc"))
                return new(false);
            u.Subject=actor;
            return new(true,new C06ProfilePhotoRestrictionPublication(request,recorded.ResponsePublicationId,
                recorded.Revision,recorded.RecordedAtUtc));
        }
        if(status is not (C06PrivacyResolutionStatus.EvidenceRequested or C06PrivacyResolutionStatus.Deferred or
            C06PrivacyResolutionStatus.NonApplicabilityResponseRecorded))return new(false);
        u.Subject=actor;
        return new(true,new C06PrivacyNoticeReceipt(request,DbId(Bytes(row,"publication_id")),Number(row,"revision"),status,Utc(row,"recorded_at_utc")));
    }

    private async Task<OperationalIdentityResult> C06NoticeTransition(Unit u,byte[] tenant,byte[] actor,
        Dictionary<string,object> account,Dictionary<string,object> member,Dictionary<string,object> session,
        Dictionary<string,object> factor,int idle,OperationalIdentityRequest r,CancellationToken ct)
    {
        if(Environment.GetEnvironmentVariable("CRECISOL_C06_PRIVACY_NOTICE_LAB_ENABLED")!="true"||
           !r.Host.EndsWith(".example.test",StringComparison.Ordinal)||!u.VerifiedActor||u.VerifiedHost is null)
            return new(false);
        bool identityAccess=r.Operation is "privacy/identity-membership-access/catalog" or "privacy/identity-membership-access/inspect" or "privacy/identity-membership-access/prepare" or "privacy/identity-membership-access/confirm" or "privacy/identity-membership-access/read";
        if(identityAccess&&Environment.GetEnvironmentVariable("CRECISOL_C06_PRIVACY_IDENTITY_MEMBERSHIP_ACCESS_LAB_ENABLED")!="true")return new(false);
        bool profileAccess=identityAccess||r.Operation is "privacy/profile-access/catalog" or "privacy/profile-access/inspect" or "privacy/profile-access/prepare" or "privacy/profile-access/confirm" or "privacy/profile-access/read";
        if(profileAccess&&!identityAccess&&Environment.GetEnvironmentVariable("CRECISOL_C06_PRIVACY_PROFILE_ACCESS_LAB_ENABLED")!="true")
            return new(false);
        bool rectification=r.Operation is "privacy/profile-rectification/catalog" or "privacy/profile-rectification/inspect" or "privacy/profile-rectification/prepare" or "privacy/profile-rectification/confirm" or "privacy/profile-rectification/read";
        bool minimization=r.Operation is "privacy/profile-photo-minimization/catalog" or "privacy/profile-photo-minimization/inspect" or "privacy/profile-photo-minimization/prepare" or "privacy/profile-photo-minimization/confirm" or "privacy/profile-photo-minimization/read";
        // Subject receipt is a distinct, read-only surface. A resolver flag
        // or expired resolver keys cannot revoke the durable restriction.
        if(r.Operation=="privacy/profile-photo-restriction/read")
        {
            if(Environment.GetEnvironmentVariable("CRECISOL_C06_PRIVACY_PHOTO_RESTRICTION_RECEIPT_HTTP_LAB_ENABLED")!="true"||
               r.Fields.Count!=1||!await u.PhotoRestrictionGateInstalledAsync())return new(false);
            return await C06ReadOwnNotice(u,tenant,actor,r,restriction:true);
        }
        bool restriction=r.Operation is "privacy/profile-photo-restriction/catalog" or "privacy/profile-photo-restriction/inspect" or "privacy/profile-photo-restriction/prepare" or "privacy/profile-photo-restriction/confirm";
        var restrictionKeySet=photoRestrictionKeys;
        if(restriction&&(restrictionKeySet is null||
           Environment.GetEnvironmentVariable("CRECISOL_C06_PRIVACY_PROFILE_PHOTO_RESTRICTION_LAB_ENABLED")!="true"||
           !await u.PhotoRestrictionGateInstalledAsync()))return new(false);
        var photoKeySet=photoMinimizationKeys;
        if(minimization&&(photoKeySet is null||Environment.GetEnvironmentVariable("CRECISOL_C06_PRIVACY_PROFILE_PHOTO_MINIMIZATION_LAB_ENABLED")!="true"))return new(false);
        var keySet=rectificationKeys;
        if(rectification&&(keySet is null||
           Environment.GetEnvironmentVariable("CRECISOL_C06_PRIVACY_PROFILE_RECTIFICATION_LAB_ENABLED")!="true"))
            return new(false);
        if(r.Operation=="privacy/identity-membership-access/read")return await C06ReadOwnIdentityMembershipAccess(u,tenant,actor,r,ct);
        if(r.Operation=="privacy/profile-access/read")return await C06ReadOwnProfileAccess(u,tenant,actor,r);
        if(r.Operation=="privacy/notice/read")return await C06ReadOwnNotice(u,tenant,actor,r);
        if(r.Operation=="privacy/profile-rectification/read")return await C06ReadOwnNotice(u,tenant,actor,r,rectification:true);
        if(r.Operation=="privacy/profile-photo-minimization/read")return await C06ReadOwnNotice(u,tenant,actor,r,minimization:true);
        if(r.Operation is "privacy/identity-membership-access/catalog" or "privacy/notice/catalog" or "privacy/profile-access/catalog" or "privacy/profile-rectification/catalog" or "privacy/profile-photo-minimization/catalog" or "privacy/profile-photo-restriction/catalog")return await C06NoticeCatalog(u,tenant,actor,account,member,session,factor,idle,r,ct,profileAccess,rectification,minimization,restriction,identityAccess);
        if(r.Operation is "privacy/identity-membership-access/inspect" or "privacy/notice/inspect" or "privacy/profile-access/inspect" or "privacy/profile-rectification/inspect" or "privacy/profile-photo-minimization/inspect" or "privacy/profile-photo-restriction/inspect")return await C06InspectNotice(u,tenant,actor,account,member,session,factor,idle,r,ct,profileAccess,rectification,minimization,restriction,identityAccess);
        if(!profileAccess&&!rectification&&!minimization&&!restriction&&r.Operation is not ("privacy/notice/prepare" or "privacy/notice/confirm"))return new(false);
        var selection=ParseNotice(r);if(selection is null)return new(false);
        var stepFactor=await u.One("""
            SELECT * FROM c05_identity_mfa_factor WHERE account_id=@a AND factor_kind=1
              AND factor_state=1 AND revoked_at_utc IS NULL FOR UPDATE
            """,("a",actor));
        if(stepFactor is null)return new(false);
        var evidence=await LoadNoticeEvidence(u,tenant,actor,account,member,session,factor,idle,selection,ct,profileAccess,rectification,minimization,restriction,identityAccess);
        if(evidence is null)return new(false);
        var i=evidence.Intent;var now=evidence.NowUtc;var identity=evidence.Identity;
        var request=i.Scope.RequestId.ToByteArray(true);var sessionId=Bytes(session,"session_id");
        var membership=Bytes(member,"membership_id");var factorId=Bytes(stepFactor,"factor_id");
        var digest=restriction
            ?await u.PhotoRestrictionTerminal().PrepareIntentAsync(evidence,restrictionKeySet!.SourceVersion,restrictionKeySet.Source,restrictionKeySet.Intent,ct)
            :minimization
            ?await u.PhotoMinimizationWriter().PrepareIntentAsync(evidence,photoKeySet!.SourceVersion,photoKeySet.Source,photoKeySet.Intent,ct)
            :rectification
            ?await u.RectificationWriter(Protect,Unprotect).PrepareIntentAsync(evidence,keySet!.CommitmentVersion,
                keySet!.Commitment,keySet!.ReplacementVersion,keySet!.Replacement,keySet!.Intent,ct)
            :NoticeIntentDigest(evidence);
        if(digest is null)return new(false);
        var binding=NoticeBinding(digest,factor,stepFactor);
        var challengePurpose=identityAccess?"c06-privacy-identity-membership-access-challenge":restriction?"c06-privacy-photo-restriction-challenge":minimization?"c06-privacy-photo-minimization-challenge":rectification?"c06-privacy-rectification-challenge":"c06-privacy-notice-challenge";
        try
        {
            if(r.Operation is "privacy/identity-membership-access/prepare" or "privacy/notice/prepare" or "privacy/profile-access/prepare" or "privacy/profile-rectification/prepare" or "privacy/profile-photo-minimization/prepare" or "privacy/profile-photo-restriction/prepare")
            {
                var pending=await u.One("""
                    SELECT COUNT(*) AS pending FROM c06_privacy_notice_confirmation
                    WHERE tenant_id=@t AND session_id=@s AND consumed_at_utc IS NULL AND expires_at_utc>UTC_TIMESTAMP(6)
                    """,("t",tenant),("s",sessionId));
                if(pending is null||Number(pending,"pending")>=3)return new(false);
                var until=new[]{now.AddMinutes(5),evidence.Plan.UntilUtc,evidence.Policy.UntilUtc,evidence.Authority.UntilUtc,
                    evidence.Recipient.UntilUtc,evidence.AssessorAuthority.UntilUtc,evidence.AttesterAuthority.UntilUtc,
                    Utc(member,"expires_at_utc"),Utc(session,"expires_at_utc")}.Min();
                if(until<=now)return new(false);
                var challenge=Token();var hash=Digest(challengePurpose,challenge);
                try
                {
                    if(await u.Run("""
                        INSERT INTO c06_privacy_notice_confirmation
                        (tenant_id,challenge_hmac,request_id,resolver_account_id,resolver_membership_id,session_id,
                         session_revision,account_revision,membership_revision,factor_id,factor_revision,
                         plan_id,plan_revision,recipient_id,recipient_revision,authority_id,authority_revision,
                         attestation_id,attestation_revision,expected_revision,previous_event_id,outcome_code,
                         intent_hmac,binding_hmac,issued_at_utc,expires_at_utc)
                        VALUES(@t,@h,@q,@a,@m,@s,@sr,@ar,@mr,@f,@fr,@plan,@pr,@recipient,@rr,@authority,@aur,
                         @attestation,@atr,@expected,@previous,@outcome,@intent,@binding,@now,@until)
                        """,("t",tenant),("h",hash),("q",request),("a",actor),("m",membership),("s",sessionId),
                        ("sr",identity.SessionRevision),("ar",identity.AccountRevision),("mr",identity.MembershipRevision),
                        ("f",factorId),("fr",Number(stepFactor,"factor_revision")),("plan",i.Plan.Id.ToByteArray(true)),
                        ("pr",i.Plan.Revision),("recipient",i.Recipient.Id.ToByteArray(true)),("rr",i.Recipient.Revision),
                        ("authority",i.Authority.Id.ToByteArray(true)),("aur",i.Authority.Revision),
                        ("attestation",i.Attestation.Id.ToByteArray(true)),("atr",i.Attestation.Revision),
                        ("expected",i.ExpectedResolutionRevision),("previous",i.PreviousResolutionId==Guid.Empty?
                            DBNull.Value:i.PreviousResolutionId.ToByteArray(true)),("outcome",(int)evidence.LatestAttestation.Outcome),
                        ("intent",digest),("binding",binding),("now",now.UtcDateTime),("until",until.UtcDateTime))!=1)
                        throw new InvalidOperationException("Notice preparation not appended.");
                    return new(true,new C06PrivacyPreparation(challenge,until));
                }
                finally{CryptographicOperations.ZeroMemory(hash);}
            }
            var h=Digest(challengePurpose,selection.Challenge!);
            try
            {
                var confirmed=await u.One("""
                    SELECT intent_hmac,binding_hmac FROM c06_privacy_notice_confirmation
                    WHERE tenant_id=@t AND request_id=@q AND resolver_account_id=@a AND resolver_membership_id=@m
                      AND session_id=@s AND challenge_hmac=@h AND consumed_at_utc IS NULL AND expires_at_utc>UTC_TIMESTAMP(6)
                    FOR UPDATE
                    """,("t",tenant),("q",request),("a",actor),("m",membership),("s",sessionId),("h",h));
                if(confirmed is null||!CryptographicOperations.FixedTimeEquals(Bytes(confirmed,"intent_hmac"),digest)||
                   !CryptographicOperations.FixedTimeEquals(Bytes(confirmed,"binding_hmac"),binding))return new(false);
                if(!await Reserve(tenant,"stepup:"+Hex(actor),8,ct)||
                   !await AcceptTotp(u,actor,stepFactor,selection.Code!,activate:false))return new(false);
                var accepted=await u.One("""
                    SELECT last_accepted_step FROM c05_identity_mfa_factor WHERE account_id=@a AND factor_id=@f
                      AND factor_revision=@revision FOR UPDATE
                    """,("a",actor),("f",factorId),("revision",Number(stepFactor,"factor_revision")));
                if(accepted is null||accepted["last_accepted_step"] is DBNull)
                    throw new InvalidOperationException("Notice factor step unavailable.");
                if(await u.Run("""
                    UPDATE c06_privacy_notice_confirmation SET consumed_at_utc=@now,accepted_step=@step
                    WHERE tenant_id=@t AND challenge_hmac=@h AND request_id=@q AND resolver_account_id=@a
                      AND resolver_membership_id=@m AND session_id=@s AND consumed_at_utc IS NULL AND expires_at_utc>UTC_TIMESTAMP(6)
                    """,("t",tenant),("h",h),("q",request),("a",actor),("m",membership),("s",sessionId),
                    ("now",now.UtcDateTime),("step",Number(accepted,"last_accepted_step")))!=1)
                    throw new InvalidOperationException("Notice confirmation changed.");
                var proved=evidence with {Proof=new(i,identity.TenantId,identity.ActorId,identity.MembershipId,
                    DbId(sessionId),identity.SessionRevision,identity.AccountRevision,identity.MembershipRevision,now)};
                if(!C06PrivacyResolutionPolicy.CanExecute(proved))throw new InvalidOperationException("Notice proof denied.");
                if(restriction)
                {
                    // Atomic, typed receipt after exact durable restriction readback.
                    var applied=await u.PhotoRestrictionTerminal().StageAndPublishAsync(proved,h,digest,binding,
                        restrictionKeySet!.SourceVersion,restrictionKeySet.Source,restrictionKeySet.Intent,restrictionKeySet.Audit,ct);
                    var reread=await LoadPreviousNotice(u,i.Scope);
                    if(reread!=applied)throw new InvalidOperationException("Exact photo restriction history unavailable.");
                    u.Subject=i.Scope.Subject.Value.ToByteArray(true);
                    return new(true,new C06ProfilePhotoRestrictionPublication(i.Scope.RequestId,applied.ResponsePublicationId,
                        applied.Revision,applied.RecordedAtUtc));
                }
                if(minimization)
                {
                    // Same genuine identity/MFA transaction and exact typed
                    // history. No successful result until the terminal and
                    // immutable readback complete; outer commit follows audit.
                    var applied=await u.PhotoMinimizationTerminal().StageAndPublishAsync(proved,h,digest,binding,
                        photoKeySet!.SourceVersion,photoKeySet.Source,photoKeySet.Intent,photoKeySet.Audit,ct);
                    var reread=await LoadPreviousNotice(u,i.Scope);
                    if(reread!=applied)throw new InvalidOperationException("Exact photo minimization history unavailable.");
                    u.Subject=i.Scope.Subject.Value.ToByteArray(true);
                    return new(true,new C06ProfilePhotoMinimizationPublication(i.Scope.RequestId,applied.ResponsePublicationId,
                        applied.Revision,applied.RecordedAtUtc));
                }
                if(rectification)
                {
                    // Same Unit and Serializable transaction: genuine C05
                    // TOTP, proof, exact CAS, audit, execution and publication.
                    var applied=await u.RectificationTerminal(Protect,Unprotect).StageAndPublishAsync(
                        proved,h,digest,binding,keySet!.CommitmentVersion,keySet!.Commitment,
                        keySet!.ReplacementVersion,keySet!.Replacement,keySet!.Intent,keySet!.Audit,ct);
                    var reread=await LoadPreviousNotice(u,i.Scope);
                    if(reread!=applied)throw new InvalidOperationException("Exact rectification history unavailable.");
                    u.Subject=i.Scope.Subject.Value.ToByteArray(true);
                    return new(true,new C06ProfileRectificationPublication(i.Scope.RequestId,applied.ResponsePublicationId,
                        applied.Revision,applied.RecordedAtUtc));
                }
                var eventId=Guid.NewGuid();var publicationId=Guid.NewGuid();
                var revision=checked(i.ExpectedResolutionRevision+1);var subject=i.Scope.Subject.Value.ToByteArray(true);
                var status=(C06PrivacyResolutionStatus)(int)evidence.LatestAttestation.Outcome;
                // Access publishes an exact version-bound pointer, not a second copy of data.
                Guid? executionId=profileAccess?Guid.NewGuid():null;
                if(profileAccess)
                {
                    if(identityAccess)
                    {
                        if(await ReadExactIdentityMembershipTarget(u,i.Scope,i.Target!,now,ct) is null)
                            throw new InvalidOperationException("Approved membership version is unavailable.");
                    }
                    else
                    {
                        var exactProfile=await ReadExactProfileTarget(u,i.Scope,i.Target!,now);
                        if(exactProfile is null||DecodeProfileAccess(tenant,subject,exactProfile,
                            new(i.Scope.RequestId,publicationId,revision,now)) is null)
                            throw new InvalidOperationException("Approved profile version is unavailable.");
                    }
                    if(await u.Run("""
                        INSERT INTO c06_privacy_notice_event
                        (tenant_id,request_id,revision,event_id,previous_revision,previous_event_id,publication_id,
                         subject_account_id,attestation_revision,status_code,challenge_hmac,recorded_at_utc,category_execution_id)
                        VALUES(@t,@q,@revision,@event,@previousRev,@previous,@publication,@subject,@attestation,@status,@h,@now,@execution)
                        """,("t",tenant),("q",request),("revision",revision),("event",eventId.ToByteArray(true)),
                        ("previousRev",revision==1?DBNull.Value:(object)i.ExpectedResolutionRevision),
                        ("previous",i.PreviousResolutionId==Guid.Empty?DBNull.Value:i.PreviousResolutionId.ToByteArray(true)),
                        ("publication",publicationId.ToByteArray(true)),("subject",subject),("attestation",i.Attestation.Revision),
                        ("status",(int)status),("h",h),("now",now.UtcDateTime),("execution",executionId!.Value.ToByteArray(true)))!=1)
                        throw new InvalidOperationException("Profile access publication not appended.");
                }
                else if(await u.Run("""
                    INSERT INTO c06_privacy_notice_event
                    (tenant_id,request_id,revision,event_id,previous_revision,previous_event_id,publication_id,
                     subject_account_id,attestation_revision,status_code,challenge_hmac,recorded_at_utc)
                    VALUES(@t,@q,@revision,@event,@previousRev,@previous,@publication,@subject,@attestation,@status,@h,@now)
                    """,("t",tenant),("q",request),("revision",revision),("event",eventId.ToByteArray(true)),
                    ("previousRev",revision==1?DBNull.Value:(object)i.ExpectedResolutionRevision),
                    ("previous",i.PreviousResolutionId==Guid.Empty?DBNull.Value:i.PreviousResolutionId.ToByteArray(true)),
                    ("publication",publicationId.ToByteArray(true)),("subject",subject),("attestation",i.Attestation.Revision),
                    ("status",(int)status),("h",h),("now",now.UtcDateTime))!=1)
                    throw new InvalidOperationException("Notice publication not appended.");
                var stored=await LoadPreviousNotice(u,i.Scope);
                var decision=C06PrivacyResolutionPolicy.Decide(proved with
                {
                    Execution=new(i,publicationId,executionId,now,true,profileAccess,true)
                },eventId);
                if(decision is null||stored!=decision)
                    throw new InvalidOperationException("Exact notice publication receipt not preserved.");
                // ExecuteCoreAsync commits audit, TOTP, confirmation and notice
                // together. Any late error throws and rolls the transaction back.
                u.Subject=subject;
                if(identityAccess)return new(true,new C06IdentityMembershipAccessPublication(i.Scope.RequestId,publicationId,revision,now));
                if(profileAccess)return new(true,new C06ProfileAccessPublication(i.Scope.RequestId,publicationId,revision,now));
                return new(true,new C06PrivacyNoticeReceipt(i.Scope.RequestId,publicationId,revision,status,now));
            }
            finally{CryptographicOperations.ZeroMemory(h);}
        }
        finally{CryptographicOperations.ZeroMemory(digest);CryptographicOperations.ZeroMemory(binding);}
    }
}

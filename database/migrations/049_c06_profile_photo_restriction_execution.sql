-- C06-11: immutable optional-photo restriction execution ledger.
-- Exclusive disposable-schema migration after 047/048; no runtime grants,
-- no profile mutation, no source seed and no legal disposition. One effect
-- per tenant/subject, linked to exact consumed MFA, source and audit. The
-- trusted writer must verify source/intent HMAC, lock subject state, and
-- append the subject publication in the same Serializable transaction.
CREATE TABLE c06_privacy_profile_photo_restriction_execution (
 tenant_id BINARY(16) NOT NULL,
 request_id BINARY(16) NOT NULL,
 plan_revision BIGINT NOT NULL,
 subject_account_id BINARY(16) NOT NULL,
 restriction_approval_id BINARY(16) NOT NULL,
 challenge_hmac BINARY(32) NOT NULL,
 execution_id BINARY(16) NOT NULL,
 publication_id BINARY(16) NOT NULL,
 audit_id BINARY(16) NOT NULL,
 restriction_revision BIGINT NOT NULL,
 recorded_at_utc DATETIME(6) NOT NULL,
 PRIMARY KEY(tenant_id,subject_account_id),
 UNIQUE KEY uq_c06_ppre_plan(tenant_id,request_id,plan_revision),
 UNIQUE KEY uq_c06_ppre_execution(tenant_id,execution_id),
 UNIQUE KEY uq_c06_ppre_publication(tenant_id,publication_id),
 UNIQUE KEY uq_c06_ppre_proof(tenant_id,challenge_hmac),
 UNIQUE KEY uq_c06_ppre_audit(tenant_id,audit_id),
 CONSTRAINT fk_c06_ppre_audit FOREIGN KEY(tenant_id,audit_id)
   REFERENCES c05_identity_audit(tenant_id,audit_id),
 CONSTRAINT fk_c06_ppre_source FOREIGN KEY(tenant_id,request_id,plan_revision)
   REFERENCES c06_privacy_profile_photo_restriction_source(tenant_id,request_id,plan_revision),
 CONSTRAINT fk_c06_ppre_proof FOREIGN KEY(tenant_id,challenge_hmac)
   REFERENCES c06_privacy_notice_confirmation(tenant_id,challenge_hmac),
 CONSTRAINT fk_c06_ppre_subject FOREIGN KEY(tenant_id,subject_account_id)
   REFERENCES c05_identity_membership(tenant_id,account_id),
 CONSTRAINT ck_c06_ppre_refs CHECK(plan_revision>0 AND execution_id<>publication_id
   AND execution_id<>UNHEX(REPEAT('00',16)) AND publication_id<>UNHEX(REPEAT('00',16))
   AND audit_id<>UNHEX(REPEAT('00',16)) AND audit_id<>execution_id AND audit_id<>publication_id
   AND restriction_revision=1 AND recorded_at_utc>'1970-01-01 00:00:00')
) ENGINE=InnoDB;

DELIMITER $$
CREATE TRIGGER trg_c06_ppre_insert BEFORE INSERT ON c06_privacy_profile_photo_restriction_execution FOR EACH ROW
BEGIN
 IF NEW.recorded_at_utc>UTC_TIMESTAMP(6)
 OR NOT EXISTS(
   SELECT 1 FROM c06_privacy_notice_confirmation c
   JOIN c06_privacy_request q ON q.tenant_id=c.tenant_id AND q.request_id=c.request_id
   JOIN c06_privacy_resolution_plan p ON p.tenant_id=c.tenant_id AND p.request_id=c.request_id
     AND p.plan_id=c.plan_id AND p.revision=c.plan_revision
   JOIN c06_privacy_resolution_authority au ON au.tenant_id=c.tenant_id AND au.request_id=c.request_id
     AND au.authority_id=c.authority_id AND au.revision=c.authority_revision
     AND au.resolver_account_id=c.resolver_account_id AND au.resolver_membership_id=c.resolver_membership_id
   JOIN c06_privacy_review_basis b ON b.tenant_id=p.tenant_id AND b.request_id=p.request_id
     AND b.basis_id=p.basis_id AND b.revision=p.basis_revision
   JOIN c06_privacy_profile_photo_restriction_source rs ON rs.tenant_id=p.tenant_id AND rs.request_id=p.request_id
     AND rs.plan_revision=p.revision AND rs.plan_id=p.plan_id AND rs.plan_approval_ref=p.approval_ref
   JOIN c06_privacy_resolution_target rt ON rt.tenant_id=rs.tenant_id AND rt.request_id=rs.request_id
     AND rt.revision=rs.target_revision AND rt.target_id=rs.target_id AND rt.verification_ref=rs.target_verification_ref
   JOIN c06_privacy_review_policy pol ON pol.tenant_id=p.tenant_id AND pol.policy_id=p.policy_id
     AND pol.revision=p.policy_revision AND pol.right_code=q.right_code AND pol.category_code=q.category_code
     AND b.policy_id=pol.policy_id AND b.policy_revision=pol.revision
   JOIN c05_identity_session se ON se.tenant_id=c.tenant_id AND se.session_id=c.session_id
     AND se.account_id=c.resolver_account_id AND se.membership_id=c.resolver_membership_id
   JOIN c05_identity_mfa_factor f ON f.account_id=c.resolver_account_id AND f.factor_id=c.factor_id
   JOIN c05_identity_audit aurow ON aurow.tenant_id=c.tenant_id AND aurow.audit_id=NEW.audit_id
     AND aurow.actor_account_id=c.resolver_account_id AND aurow.subject_account_id=q.account_id
     AND aurow.action_code='privacy/profile-photo-restriction/effect' AND aurow.outcome_code=1
     AND aurow.created_at_utc=NEW.recorded_at_utc AND aurow.context_hmac<>UNHEX(REPEAT('00',32))
   WHERE c.tenant_id=NEW.tenant_id AND c.request_id=NEW.request_id AND c.challenge_hmac=NEW.challenge_hmac
     AND c.plan_revision=NEW.plan_revision AND c.outcome_code=4 AND c.consumed_at_utc=NEW.recorded_at_utc
     AND c.accepted_step IS NOT NULL AND c.expires_at_utc>UTC_TIMESTAMP(6)
     AND se.revoked_at_utc IS NULL AND se.expires_at_utc>UTC_TIMESTAMP(6)
     AND se.session_revision=c.session_revision AND se.account_revision=c.account_revision
     AND se.membership_revision=c.membership_revision
     AND f.factor_kind=1 AND f.factor_state=1 AND f.factor_revision=c.factor_revision
     AND f.revoked_at_utc IS NULL AND f.last_accepted_step=c.accepted_step
     AND q.account_id=NEW.subject_account_id AND rs.subject_account_id=q.account_id
     AND q.right_code='object' AND q.category_code='profile' AND q.identity_state='mfa-verified'
     AND p.effect_code=5 AND p.handler_id=UNHEX('7F060011A00140008000000000000004') AND p.handler_revision=1
     AND p.protected_records_excluded=1 AND p.withdrawn_at_utc IS NULL AND p.valid_until_utc>UTC_TIMESTAMP(6)
     AND au.effect_code=5 AND au.revoked_at_utc IS NULL AND au.valid_until_utc>UTC_TIMESTAMP(6)
     AND b.applicability=1 AND b.hold_state IN(1,2) AND b.retention_state IN(1,2,3)
     AND b.identity_ref IS NOT NULL AND b.purpose_ref IS NOT NULL AND b.legal_ref IS NOT NULL
     AND b.retention_ref IS NOT NULL AND b.hold_ref IS NOT NULL
     AND pol.purpose_rule_ref=rs.purpose_rule_ref AND b.purpose_ref=rs.purpose_evidence_ref
     AND pol.withdrawn_at_utc IS NULL AND pol.valid_from_utc<=c.issued_at_utc
     AND pol.valid_until_utc>UTC_TIMESTAMP(6)
     AND rt.target_id=p.target_id AND rt.revision=p.target_revision AND rt.handler_id=p.handler_id
     AND rt.handler_revision=p.handler_revision AND rt.subject_account_id=q.account_id
     AND rt.withdrawn_at_utc IS NULL AND rt.protected_records_excluded=1
     AND rs.restriction_approval_id=NEW.restriction_approval_id
     AND rs.recorded_at_utc<=c.issued_at_utc AND NEW.restriction_revision=1
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_profile_photo_restriction_source newer WHERE newer.tenant_id=rs.tenant_id
       AND newer.request_id=rs.request_id AND newer.plan_revision>rs.plan_revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_policy newer WHERE newer.tenant_id=pol.tenant_id
       AND newer.right_code=pol.right_code AND newer.category_code=pol.category_code AND newer.revision>pol.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_authority newer WHERE newer.tenant_id=au.tenant_id
       AND newer.request_id=au.request_id AND newer.resolver_account_id=au.resolver_account_id AND newer.revision>au.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_plan newer WHERE newer.tenant_id=p.tenant_id
       AND newer.request_id=p.request_id AND newer.revision>p.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_target newer WHERE newer.tenant_id=rt.tenant_id
       AND newer.request_id=rt.request_id AND newer.revision>rt.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_basis newer WHERE newer.tenant_id=b.tenant_id
       AND newer.request_id=b.request_id AND newer.revision>b.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_notice_event prior WHERE prior.tenant_id=c.tenant_id
       AND (prior.challenge_hmac=c.challenge_hmac OR prior.category_execution_id=NEW.execution_id
         OR prior.publication_id=NEW.publication_id OR
         (prior.request_id=c.request_id AND prior.revision>c.expected_revision))))
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 photo restriction execution lacks exact consumed proof or source'; END IF;
END$$
CREATE TRIGGER trg_c06_ppre_no_update BEFORE UPDATE ON c06_privacy_profile_photo_restriction_execution FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 photo restriction execution immutable'; END$$
CREATE TRIGGER trg_c06_ppre_no_delete BEFORE DELETE ON c06_privacy_profile_photo_restriction_execution FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 photo restriction execution history immutable'; END$$
DELIMITER ;

-- Extend only the closed effect alternatives; preserve all 047 guards.
DROP TRIGGER trg_c06_pnc_insert;
DROP TRIGGER trg_c06_pnc_consume;
DROP TRIGGER trg_c06_pne_insert;
DELIMITER $$
CREATE TRIGGER trg_c06_pnc_insert BEFORE INSERT ON c06_privacy_notice_confirmation FOR EACH ROW
BEGIN
 IF NEW.consumed_at_utc IS NOT NULL OR NEW.accepted_step IS NOT NULL
 OR NEW.issued_at_utc>UTC_TIMESTAMP(6) OR NEW.expires_at_utc<=UTC_TIMESTAMP(6)
 OR NOT EXISTS(
   SELECT 1 FROM c06_privacy_request q
   JOIN c05_identity_session s ON s.tenant_id=q.tenant_id AND s.session_id=NEW.session_id
   JOIN c05_identity_membership m ON m.tenant_id=s.tenant_id AND m.membership_id=s.membership_id
     AND m.account_id=s.account_id
   JOIN c05_identity_account a ON a.account_id=s.account_id
   JOIN c05_identity_mfa_factor f ON f.account_id=a.account_id AND f.factor_id=NEW.factor_id
   WHERE q.tenant_id=NEW.tenant_id AND q.request_id=NEW.request_id
     AND q.account_id<>NEW.resolver_account_id AND q.identity_state='mfa-verified'
     AND s.account_id=NEW.resolver_account_id AND s.membership_id=NEW.resolver_membership_id
     AND s.session_revision=NEW.session_revision AND s.account_revision=NEW.account_revision
     AND s.membership_revision=NEW.membership_revision AND s.revoked_at_utc IS NULL
     AND s.expires_at_utc>=NEW.expires_at_utc
     AND m.membership_state=1 AND m.approval_revision=NEW.membership_revision
     AND m.granted_at_utc<=NEW.issued_at_utc AND m.expires_at_utc>=NEW.expires_at_utc
     AND a.account_state=1 AND a.security_revision=NEW.account_revision AND a.mailbox_verified_at_utc IS NOT NULL
     AND f.factor_kind=1 AND f.factor_state=1 AND f.revoked_at_utc IS NULL AND f.factor_revision=NEW.factor_revision)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 notice confirmation context denied'; END IF;
 IF NOT EXISTS(SELECT 1 FROM c06_privacy_request q
   JOIN c06_privacy_resolution_plan p ON p.tenant_id=q.tenant_id AND p.request_id=q.request_id
     AND p.plan_id=NEW.plan_id AND p.revision=NEW.plan_revision
   JOIN c06_privacy_resolution_recipient rp ON rp.tenant_id=q.tenant_id AND rp.request_id=q.request_id
     AND rp.recipient_id=NEW.recipient_id AND rp.revision=NEW.recipient_revision AND rp.subject_account_id=q.account_id
   JOIN c06_privacy_resolution_authority au ON au.tenant_id=q.tenant_id AND au.request_id=q.request_id
     AND au.authority_id=NEW.authority_id AND au.revision=NEW.authority_revision
     AND au.resolver_account_id=NEW.resolver_account_id AND au.resolver_membership_id=NEW.resolver_membership_id
   JOIN c06_privacy_review_event t ON t.tenant_id=p.tenant_id AND t.request_id=p.request_id
     AND t.event_id=p.attestation_id AND t.revision=p.attestation_revision AND t.command_code=2
   JOIN c06_privacy_review_provenance tp ON tp.tenant_id=t.tenant_id AND tp.request_id=t.request_id
     AND tp.event_revision=t.revision AND tp.event_id=t.event_id
   JOIN c06_privacy_review_event a ON a.tenant_id=t.tenant_id AND a.request_id=t.request_id
     AND a.event_id=t.previous_event_id AND a.revision=t.previous_revision AND a.command_code=1
   JOIN c06_privacy_review_provenance ap ON ap.tenant_id=a.tenant_id AND ap.request_id=a.request_id
     AND ap.event_revision=a.revision AND ap.event_id=a.event_id
   JOIN c06_privacy_review_basis b ON b.tenant_id=q.tenant_id AND b.request_id=q.request_id
     AND b.basis_id=p.basis_id AND b.revision=p.basis_revision
   JOIN c06_privacy_review_policy pol ON pol.tenant_id=b.tenant_id AND pol.policy_id=b.policy_id
     AND pol.revision=b.policy_revision AND pol.policy_id=p.policy_id AND pol.revision=p.policy_revision
     AND pol.right_code=q.right_code AND pol.category_code=q.category_code
   JOIN c05_identity_membership m ON m.tenant_id=au.tenant_id AND m.membership_id=au.resolver_membership_id
     AND m.account_id=au.resolver_account_id
   JOIN c05_identity_account ac ON ac.account_id=m.account_id
   WHERE q.tenant_id=NEW.tenant_id AND q.request_id=NEW.request_id AND q.identity_state='mfa-verified'
     AND q.account_id<>au.resolver_account_id
     AND au.resolver_account_id NOT IN(a.reviewer_account_id,t.reviewer_account_id)
     AND au.resolver_membership_id NOT IN(a.reviewer_membership_id,t.reviewer_membership_id)
     AND au.account_revision=NEW.account_revision AND au.membership_revision=NEW.membership_revision
     AND m.membership_state=1 AND m.approval_revision=au.membership_revision
     AND m.granted_at_utc<=UTC_TIMESTAMP(6) AND m.expires_at_utc>UTC_TIMESTAMP(6)
     AND ac.account_state=1 AND ac.security_revision=au.account_revision AND ac.mailbox_verified_at_utc IS NOT NULL
     AND ((p.effect_code=1 AND au.effect_code=1 AND p.handler_id IS NULL AND p.target_id IS NULL AND t.outcome_code IN(1,2,3))
       OR (p.effect_code=2 AND au.effect_code=2 AND t.outcome_code=4 AND q.right_code='access' AND q.category_code='profile'
         AND p.handler_id=UNHEX('7F060011A00140008000000000000001') AND p.handler_revision=1
         AND EXISTS(SELECT 1 FROM c06_privacy_resolution_target rt
           JOIN c06_privacy_profile_access_target pa ON pa.tenant_id=rt.tenant_id AND pa.request_id=rt.request_id
             AND pa.target_revision=rt.revision AND pa.target_id=rt.target_id AND pa.verification_ref=rt.verification_ref
           JOIN c05_identity_scoped_profile pf ON pf.tenant_id=pa.tenant_id AND pf.account_id=pa.subject_account_id
           WHERE rt.tenant_id=q.tenant_id AND rt.request_id=q.request_id AND rt.revision=p.target_revision
             AND rt.target_id=p.target_id AND rt.handler_id=p.handler_id AND rt.handler_revision=p.handler_revision
             AND rt.subject_account_id=q.account_id AND pa.subject_account_id=q.account_id
             AND rt.withdrawn_at_utc IS NULL AND rt.protected_records_excluded=1
             AND pf.updated_at_utc=pa.profile_updated_at_utc AND pf.photo_state IN(0,2)
             AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_target newer_target WHERE newer_target.tenant_id=rt.tenant_id
               AND newer_target.request_id=rt.request_id AND newer_target.revision>rt.revision)))
       OR (p.effect_code=3 AND au.effect_code=3 AND t.outcome_code=4 AND q.right_code='rectify' AND q.category_code='profile'
         AND p.handler_id=UNHEX('7F060011A00140008000000000000002') AND p.handler_revision=1
         AND b.hold_state=1 AND (b.retention_state=1 OR
           (b.retention_state=2 AND b.retain_until_utc<=UTC_TIMESTAMP(6)))
         AND EXISTS(SELECT 1 FROM c06_privacy_profile_rectification_source rs
           JOIN c06_privacy_profile_rectification_replacement rr ON rr.tenant_id=rs.tenant_id
             AND rr.request_id=rs.request_id AND rr.plan_revision=rs.plan_revision
             AND rr.replacement_evidence_id=rs.replacement_evidence_id
           JOIN c06_privacy_resolution_target rt ON rt.tenant_id=rs.tenant_id AND rt.request_id=rs.request_id
             AND rt.revision=rs.target_revision AND rt.target_id=rs.target_id
           JOIN c05_identity_scoped_profile pf ON pf.tenant_id=rs.tenant_id AND pf.account_id=rs.subject_account_id
           
           WHERE rs.tenant_id=q.tenant_id AND rs.request_id=q.request_id AND rs.subject_account_id=q.account_id
             AND rs.plan_id=p.plan_id AND rs.plan_revision=p.revision AND rs.plan_approval_ref=p.approval_ref
             AND rs.target_id=p.target_id AND rs.target_revision=p.target_revision
             AND rt.handler_id=p.handler_id AND rt.handler_revision=p.handler_revision
             AND rt.subject_account_id=q.account_id AND rt.verification_ref=rs.target_verification_ref
             AND rt.withdrawn_at_utc IS NULL AND rt.protected_records_excluded=1
             AND rs.recorded_at_utc<=rr.recorded_at_utc AND rr.recorded_at_utc<=UTC_TIMESTAMP(6)
             AND pf.photo_state=rs.photo_state
             AND pf.updated_at_utc=rs.profile_updated_at_utc
             AND NOT EXISTS(SELECT 1 FROM c06_privacy_profile_rectification_execution done
               WHERE done.tenant_id=rs.tenant_id AND done.request_id=rs.request_id AND done.plan_revision=rs.plan_revision)
             AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_target newer_target WHERE newer_target.tenant_id=rt.tenant_id
               AND newer_target.request_id=rt.request_id AND newer_target.revision>rt.revision)))
       OR (p.effect_code=4 AND au.effect_code=4 AND t.outcome_code=4 AND q.right_code='erase' AND q.category_code='profile'
         AND p.handler_id=UNHEX('7F060011A00140008000000000000003') AND p.handler_revision=1
         AND b.applicability=1 AND b.hold_state=1 AND (b.retention_state=1 OR
           (b.retention_state=2 AND b.retain_until_utc<=UTC_TIMESTAMP(6)))
         AND EXISTS(SELECT 1 FROM c06_privacy_profile_photo_minimization_source rs
           JOIN c06_privacy_resolution_target rt ON rt.tenant_id=rs.tenant_id AND rt.request_id=rs.request_id
             AND rt.revision=rs.target_revision AND rt.target_id=rs.target_id
           JOIN c05_identity_scoped_profile pf ON pf.tenant_id=rs.tenant_id AND pf.account_id=rs.subject_account_id
           
           WHERE rs.tenant_id=q.tenant_id AND rs.request_id=q.request_id AND rs.subject_account_id=q.account_id
             AND rs.plan_id=p.plan_id AND rs.plan_revision=p.revision AND rs.plan_approval_ref=p.approval_ref
             AND rs.target_id=p.target_id AND rs.target_revision=p.target_revision
             AND rt.handler_id=p.handler_id AND rt.handler_revision=p.handler_revision
             AND rt.subject_account_id=q.account_id AND rt.verification_ref=rs.target_verification_ref
             AND rt.withdrawn_at_utc IS NULL AND rt.protected_records_excluded=1
             AND rs.recorded_at_utc<=NEW.issued_at_utc AND rs.photo_state=2
             AND pf.photo_state=2 AND pf.photo_png IS NOT NULL
             AND pf.updated_at_utc=rs.profile_updated_at_utc
             AND NOT EXISTS(SELECT 1 FROM c06_privacy_profile_photo_minimization_execution done
               WHERE done.tenant_id=rs.tenant_id AND done.request_id=rs.request_id AND done.plan_revision=rs.plan_revision)
             AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_target newer_target WHERE newer_target.tenant_id=rt.tenant_id
               AND newer_target.request_id=rt.request_id AND newer_target.revision>rt.revision)))
       OR (p.effect_code=5 AND au.effect_code=5 AND t.outcome_code=4 AND q.right_code='object' AND q.category_code='profile'
         AND p.handler_id=UNHEX('7F060011A00140008000000000000004') AND p.handler_revision=1
         AND b.applicability=1 AND b.hold_state IN(1,2) AND b.retention_state IN(1,2,3)
         AND EXISTS(SELECT 1 FROM c06_privacy_profile_photo_restriction_source rs
           JOIN c06_privacy_resolution_target rt ON rt.tenant_id=rs.tenant_id AND rt.request_id=rs.request_id
             AND rt.revision=rs.target_revision AND rt.target_id=rs.target_id
           
           WHERE rs.tenant_id=q.tenant_id AND rs.request_id=q.request_id AND rs.subject_account_id=q.account_id
             AND rs.plan_id=p.plan_id AND rs.plan_revision=p.revision AND rs.plan_approval_ref=p.approval_ref
             AND rs.target_id=p.target_id AND rs.target_revision=p.target_revision
             AND rt.handler_id=p.handler_id AND rt.handler_revision=p.handler_revision
             AND rt.subject_account_id=q.account_id AND rt.verification_ref=rs.target_verification_ref
             AND rt.withdrawn_at_utc IS NULL AND rt.protected_records_excluded=1
             AND rs.recorded_at_utc<=NEW.issued_at_utc
             AND rs.purpose_rule_ref=pol.purpose_rule_ref AND rs.purpose_evidence_ref=b.purpose_ref
             AND NOT EXISTS(SELECT 1 FROM c06_privacy_profile_photo_restriction_execution done
               WHERE done.tenant_id=rs.tenant_id AND done.subject_account_id=rs.subject_account_id)
             AND NOT EXISTS(SELECT 1 FROM c06_privacy_profile_photo_restriction_source newer_source
               WHERE newer_source.tenant_id=rs.tenant_id AND newer_source.request_id=rs.request_id AND newer_source.plan_revision>rs.plan_revision)
             AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_target newer_target WHERE newer_target.tenant_id=rt.tenant_id
               AND newer_target.request_id=rt.request_id AND newer_target.revision>rt.revision))))
     AND p.withdrawn_at_utc IS NULL AND p.protected_records_excluded=1
     AND p.valid_from_utc<=NEW.issued_at_utc AND p.valid_until_utc>=NEW.expires_at_utc
     AND rp.withdrawn_at_utc IS NULL AND rp.valid_from_utc<=NEW.issued_at_utc AND rp.valid_until_utc>=NEW.expires_at_utc
     AND au.revoked_at_utc IS NULL AND au.valid_from_utc<=NEW.issued_at_utc AND au.valid_until_utc>=NEW.expires_at_utc
     AND pol.withdrawn_at_utc IS NULL AND pol.valid_from_utc<=NEW.issued_at_utc AND pol.valid_until_utc>=NEW.expires_at_utc
     AND t.event_id=NEW.attestation_id AND t.revision=NEW.attestation_revision
     AND a.reviewer_account_id<>t.reviewer_account_id AND a.reviewer_membership_id<>t.reviewer_membership_id
     AND a.authority_id<>t.authority_id AND t.outcome_code=NEW.outcome_code AND a.outcome_code=t.outcome_code
     AND a.policy_id=pol.policy_id AND t.policy_id=pol.policy_id AND a.policy_revision=pol.revision AND t.policy_revision=pol.revision
     AND a.basis_id=b.basis_id AND t.basis_id=b.basis_id AND a.basis_revision=b.revision AND t.basis_revision=b.revision
     AND t.outcome_code=CASE
       WHEN b.identity_ref IS NULL OR b.purpose_ref IS NULL OR b.legal_ref IS NULL OR b.retention_ref IS NULL OR
         b.hold_ref IS NULL OR b.applicability=0 OR b.retention_state=0 OR b.hold_state=0 THEN 1
       WHEN q.right_code='erase' AND (b.hold_state=2 OR b.retention_state=3 OR
         (b.retention_state=2 AND b.retain_until_utc>UTC_TIMESTAMP(6))) THEN 2
       WHEN b.applicability=2 THEN 3 ELSE 4 END
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_plan np WHERE np.tenant_id=p.tenant_id AND np.request_id=p.request_id AND np.revision>p.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_recipient nrp WHERE nrp.tenant_id=rp.tenant_id AND nrp.request_id=rp.request_id AND nrp.revision>rp.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_authority nau WHERE nau.tenant_id=au.tenant_id AND nau.request_id=au.request_id
       AND nau.resolver_account_id=au.resolver_account_id AND nau.revision>au.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_event ne WHERE ne.tenant_id=t.tenant_id AND ne.request_id=t.request_id AND ne.revision>t.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_basis nb WHERE nb.tenant_id=b.tenant_id AND nb.request_id=b.request_id AND nb.revision>b.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_policy npol WHERE npol.tenant_id=pol.tenant_id AND npol.right_code=pol.right_code
       AND npol.category_code=pol.category_code AND npol.revision>pol.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_event e
       WHERE e.tenant_id=q.tenant_id AND e.request_id=q.request_id AND e.revision IN(a.revision,t.revision)
         AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_authority ra
           JOIN c05_identity_membership rm ON rm.tenant_id=ra.tenant_id AND rm.membership_id=ra.reviewer_membership_id AND rm.account_id=ra.reviewer_account_id
           JOIN c05_identity_account rac ON rac.account_id=ra.reviewer_account_id
           WHERE ra.tenant_id=e.tenant_id AND ra.request_id=e.request_id AND ra.authority_id=e.authority_id AND ra.revision=e.authority_revision
             AND ra.reviewer_account_id=e.reviewer_account_id AND ra.reviewer_membership_id=e.reviewer_membership_id
             AND ra.account_revision=e.account_revision AND ra.membership_revision=e.membership_revision
             AND ra.revoked_at_utc IS NULL AND ra.valid_from_utc<=e.recorded_at_utc AND ra.valid_until_utc>=NEW.expires_at_utc
             AND ((e.command_code=1 AND ra.may_assess=1) OR (e.command_code=2 AND ra.may_attest=1))
             AND rm.membership_state=1 AND rm.approval_revision=ra.membership_revision
             AND rm.granted_at_utc<=UTC_TIMESTAMP(6) AND rm.expires_at_utc>UTC_TIMESTAMP(6)
             AND rac.account_state=1 AND rac.security_revision=ra.account_revision AND rac.mailbox_verified_at_utc IS NOT NULL
             AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_authority newer WHERE newer.tenant_id=ra.tenant_id
               AND newer.request_id=ra.request_id AND newer.reviewer_account_id=ra.reviewer_account_id AND newer.revision>ra.revision)))
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_notice_event n WHERE n.tenant_id=q.tenant_id AND n.request_id=q.request_id
       AND n.revision>NEW.expected_revision)
     AND ((NEW.expected_revision=0 AND NEW.previous_event_id IS NULL) OR EXISTS(
       SELECT 1 FROM c06_privacy_notice_event prev
       JOIN c06_privacy_notice_confirmation pc ON pc.tenant_id=prev.tenant_id AND pc.challenge_hmac=prev.challenge_hmac
       WHERE prev.tenant_id=q.tenant_id AND prev.request_id=q.request_id AND prev.revision=NEW.expected_revision
         AND prev.event_id=NEW.previous_event_id AND prev.attestation_revision<t.revision AND pc.plan_revision<p.revision
         AND prev.recorded_at_utc<=a.recorded_at_utc))
)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 notice current sources denied'; END IF;
END$$
CREATE TRIGGER trg_c06_pnc_consume BEFORE UPDATE ON c06_privacy_notice_confirmation FOR EACH ROW
BEGIN
 IF NEW.tenant_id<>OLD.tenant_id OR NEW.challenge_hmac<>OLD.challenge_hmac OR NEW.request_id<>OLD.request_id
 OR NEW.resolver_account_id<>OLD.resolver_account_id OR NEW.resolver_membership_id<>OLD.resolver_membership_id
 OR NEW.session_id<>OLD.session_id OR NEW.session_revision<>OLD.session_revision
 OR NEW.account_revision<>OLD.account_revision OR NEW.membership_revision<>OLD.membership_revision
 OR NEW.factor_id<>OLD.factor_id OR NEW.factor_revision<>OLD.factor_revision
 OR NOT(NEW.plan_id<=>OLD.plan_id)
 OR NOT(NEW.plan_revision<=>OLD.plan_revision)
 OR NOT(NEW.recipient_id<=>OLD.recipient_id)
 OR NOT(NEW.recipient_revision<=>OLD.recipient_revision)
 OR NOT(NEW.authority_id<=>OLD.authority_id)
 OR NOT(NEW.authority_revision<=>OLD.authority_revision)
 OR NOT(NEW.attestation_id<=>OLD.attestation_id)
 OR NOT(NEW.attestation_revision<=>OLD.attestation_revision)
 OR NOT(NEW.expected_revision<=>OLD.expected_revision)
 OR NOT(NEW.previous_event_id<=>OLD.previous_event_id)
 OR NOT(NEW.outcome_code<=>OLD.outcome_code)
 OR NEW.intent_hmac<>OLD.intent_hmac OR NEW.binding_hmac<>OLD.binding_hmac
 OR NEW.issued_at_utc<>OLD.issued_at_utc OR NEW.expires_at_utc<>OLD.expires_at_utc
 OR OLD.consumed_at_utc IS NOT NULL OR OLD.accepted_step IS NOT NULL
 OR NEW.consumed_at_utc IS NULL OR NEW.accepted_step IS NULL OR NEW.accepted_step<=0
 OR NEW.consumed_at_utc>UTC_TIMESTAMP(6) OR OLD.expires_at_utc<=UTC_TIMESTAMP(6)
 OR NOT EXISTS(
   SELECT 1 FROM c05_identity_session s
   JOIN c05_identity_membership m ON m.tenant_id=s.tenant_id AND m.membership_id=s.membership_id
     AND m.account_id=s.account_id
   JOIN c05_identity_account a ON a.account_id=s.account_id
   JOIN c05_identity_mfa_factor f ON f.account_id=a.account_id AND f.factor_id=NEW.factor_id
   WHERE s.tenant_id=NEW.tenant_id AND s.session_id=NEW.session_id
     AND s.account_id=NEW.resolver_account_id AND s.membership_id=NEW.resolver_membership_id
     AND s.session_revision=NEW.session_revision AND s.account_revision=NEW.account_revision
     AND s.membership_revision=NEW.membership_revision AND s.revoked_at_utc IS NULL
     AND s.expires_at_utc>UTC_TIMESTAMP(6)
     AND m.membership_state=1 AND m.approval_revision=NEW.membership_revision
     AND m.granted_at_utc<=NEW.consumed_at_utc AND m.expires_at_utc>UTC_TIMESTAMP(6)
     AND a.account_state=1 AND a.security_revision=NEW.account_revision AND a.mailbox_verified_at_utc IS NOT NULL
     AND f.factor_kind=1 AND f.factor_state=1 AND f.revoked_at_utc IS NULL AND f.factor_revision=NEW.factor_revision
     AND f.last_accepted_step=NEW.accepted_step)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 notice confirmation immutable or consumption denied'; END IF;
 IF NOT EXISTS(SELECT 1 FROM c06_privacy_request q
   JOIN c06_privacy_resolution_plan p ON p.tenant_id=q.tenant_id AND p.request_id=q.request_id
     AND p.plan_id=NEW.plan_id AND p.revision=NEW.plan_revision
   JOIN c06_privacy_resolution_recipient rp ON rp.tenant_id=q.tenant_id AND rp.request_id=q.request_id
     AND rp.recipient_id=NEW.recipient_id AND rp.revision=NEW.recipient_revision AND rp.subject_account_id=q.account_id
   JOIN c06_privacy_resolution_authority au ON au.tenant_id=q.tenant_id AND au.request_id=q.request_id
     AND au.authority_id=NEW.authority_id AND au.revision=NEW.authority_revision
     AND au.resolver_account_id=NEW.resolver_account_id AND au.resolver_membership_id=NEW.resolver_membership_id
   JOIN c06_privacy_review_event t ON t.tenant_id=p.tenant_id AND t.request_id=p.request_id
     AND t.event_id=p.attestation_id AND t.revision=p.attestation_revision AND t.command_code=2
   JOIN c06_privacy_review_provenance tp ON tp.tenant_id=t.tenant_id AND tp.request_id=t.request_id
     AND tp.event_revision=t.revision AND tp.event_id=t.event_id
   JOIN c06_privacy_review_event a ON a.tenant_id=t.tenant_id AND a.request_id=t.request_id
     AND a.event_id=t.previous_event_id AND a.revision=t.previous_revision AND a.command_code=1
   JOIN c06_privacy_review_provenance ap ON ap.tenant_id=a.tenant_id AND ap.request_id=a.request_id
     AND ap.event_revision=a.revision AND ap.event_id=a.event_id
   JOIN c06_privacy_review_basis b ON b.tenant_id=q.tenant_id AND b.request_id=q.request_id
     AND b.basis_id=p.basis_id AND b.revision=p.basis_revision
   JOIN c06_privacy_review_policy pol ON pol.tenant_id=b.tenant_id AND pol.policy_id=b.policy_id
     AND pol.revision=b.policy_revision AND pol.policy_id=p.policy_id AND pol.revision=p.policy_revision
     AND pol.right_code=q.right_code AND pol.category_code=q.category_code
   JOIN c05_identity_membership m ON m.tenant_id=au.tenant_id AND m.membership_id=au.resolver_membership_id
     AND m.account_id=au.resolver_account_id
   JOIN c05_identity_account ac ON ac.account_id=m.account_id
   WHERE q.tenant_id=NEW.tenant_id AND q.request_id=NEW.request_id AND q.identity_state='mfa-verified'
     AND q.account_id<>au.resolver_account_id
     AND au.resolver_account_id NOT IN(a.reviewer_account_id,t.reviewer_account_id)
     AND au.resolver_membership_id NOT IN(a.reviewer_membership_id,t.reviewer_membership_id)
     AND au.account_revision=NEW.account_revision AND au.membership_revision=NEW.membership_revision
     AND m.membership_state=1 AND m.approval_revision=au.membership_revision
     AND m.granted_at_utc<=UTC_TIMESTAMP(6) AND m.expires_at_utc>UTC_TIMESTAMP(6)
     AND ac.account_state=1 AND ac.security_revision=au.account_revision AND ac.mailbox_verified_at_utc IS NOT NULL
     AND ((p.effect_code=1 AND au.effect_code=1 AND p.handler_id IS NULL AND p.target_id IS NULL AND t.outcome_code IN(1,2,3))
       OR (p.effect_code=2 AND au.effect_code=2 AND t.outcome_code=4 AND q.right_code='access' AND q.category_code='profile'
         AND p.handler_id=UNHEX('7F060011A00140008000000000000001') AND p.handler_revision=1
         AND EXISTS(SELECT 1 FROM c06_privacy_resolution_target rt
           JOIN c06_privacy_profile_access_target pa ON pa.tenant_id=rt.tenant_id AND pa.request_id=rt.request_id
             AND pa.target_revision=rt.revision AND pa.target_id=rt.target_id AND pa.verification_ref=rt.verification_ref
           JOIN c05_identity_scoped_profile pf ON pf.tenant_id=pa.tenant_id AND pf.account_id=pa.subject_account_id
           WHERE rt.tenant_id=q.tenant_id AND rt.request_id=q.request_id AND rt.revision=p.target_revision
             AND rt.target_id=p.target_id AND rt.handler_id=p.handler_id AND rt.handler_revision=p.handler_revision
             AND rt.subject_account_id=q.account_id AND pa.subject_account_id=q.account_id
             AND rt.withdrawn_at_utc IS NULL AND rt.protected_records_excluded=1
             AND pf.updated_at_utc=pa.profile_updated_at_utc AND pf.photo_state IN(0,2)
             AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_target newer_target WHERE newer_target.tenant_id=rt.tenant_id
               AND newer_target.request_id=rt.request_id AND newer_target.revision>rt.revision)))
       OR (p.effect_code=3 AND au.effect_code=3 AND t.outcome_code=4 AND q.right_code='rectify' AND q.category_code='profile'
         AND p.handler_id=UNHEX('7F060011A00140008000000000000002') AND p.handler_revision=1
         AND b.hold_state=1 AND (b.retention_state=1 OR
           (b.retention_state=2 AND b.retain_until_utc<=UTC_TIMESTAMP(6)))
         AND EXISTS(SELECT 1 FROM c06_privacy_profile_rectification_source rs
           JOIN c06_privacy_profile_rectification_replacement rr ON rr.tenant_id=rs.tenant_id
             AND rr.request_id=rs.request_id AND rr.plan_revision=rs.plan_revision
             AND rr.replacement_evidence_id=rs.replacement_evidence_id
           JOIN c06_privacy_resolution_target rt ON rt.tenant_id=rs.tenant_id AND rt.request_id=rs.request_id
             AND rt.revision=rs.target_revision AND rt.target_id=rs.target_id
           JOIN c05_identity_scoped_profile pf ON pf.tenant_id=rs.tenant_id AND pf.account_id=rs.subject_account_id
           
           WHERE rs.tenant_id=q.tenant_id AND rs.request_id=q.request_id AND rs.subject_account_id=q.account_id
             AND rs.plan_id=p.plan_id AND rs.plan_revision=p.revision AND rs.plan_approval_ref=p.approval_ref
             AND rs.target_id=p.target_id AND rs.target_revision=p.target_revision
             AND rt.handler_id=p.handler_id AND rt.handler_revision=p.handler_revision
             AND rt.subject_account_id=q.account_id AND rt.verification_ref=rs.target_verification_ref
             AND rt.withdrawn_at_utc IS NULL AND rt.protected_records_excluded=1
             AND rs.recorded_at_utc<=rr.recorded_at_utc AND rr.recorded_at_utc<=UTC_TIMESTAMP(6)
             AND pf.photo_state=rs.photo_state
             AND pf.updated_at_utc=rs.profile_updated_at_utc
             AND NOT EXISTS(SELECT 1 FROM c06_privacy_profile_rectification_execution done
               WHERE done.tenant_id=rs.tenant_id AND done.request_id=rs.request_id AND done.plan_revision=rs.plan_revision)
             AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_target newer_target WHERE newer_target.tenant_id=rt.tenant_id
               AND newer_target.request_id=rt.request_id AND newer_target.revision>rt.revision)))
       OR (p.effect_code=4 AND au.effect_code=4 AND t.outcome_code=4 AND q.right_code='erase' AND q.category_code='profile'
         AND p.handler_id=UNHEX('7F060011A00140008000000000000003') AND p.handler_revision=1
         AND b.applicability=1 AND b.hold_state=1 AND (b.retention_state=1 OR
           (b.retention_state=2 AND b.retain_until_utc<=UTC_TIMESTAMP(6)))
         AND EXISTS(SELECT 1 FROM c06_privacy_profile_photo_minimization_source rs
           JOIN c06_privacy_resolution_target rt ON rt.tenant_id=rs.tenant_id AND rt.request_id=rs.request_id
             AND rt.revision=rs.target_revision AND rt.target_id=rs.target_id
           JOIN c05_identity_scoped_profile pf ON pf.tenant_id=rs.tenant_id AND pf.account_id=rs.subject_account_id
           
           WHERE rs.tenant_id=q.tenant_id AND rs.request_id=q.request_id AND rs.subject_account_id=q.account_id
             AND rs.plan_id=p.plan_id AND rs.plan_revision=p.revision AND rs.plan_approval_ref=p.approval_ref
             AND rs.target_id=p.target_id AND rs.target_revision=p.target_revision
             AND rt.handler_id=p.handler_id AND rt.handler_revision=p.handler_revision
             AND rt.subject_account_id=q.account_id AND rt.verification_ref=rs.target_verification_ref
             AND rt.withdrawn_at_utc IS NULL AND rt.protected_records_excluded=1
             AND rs.recorded_at_utc<=NEW.issued_at_utc AND rs.photo_state=2
             AND pf.photo_state=2 AND pf.photo_png IS NOT NULL
             AND pf.updated_at_utc=rs.profile_updated_at_utc
             AND NOT EXISTS(SELECT 1 FROM c06_privacy_profile_photo_minimization_execution done
               WHERE done.tenant_id=rs.tenant_id AND done.request_id=rs.request_id AND done.plan_revision=rs.plan_revision)
             AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_target newer_target WHERE newer_target.tenant_id=rt.tenant_id
               AND newer_target.request_id=rt.request_id AND newer_target.revision>rt.revision)))
       OR (p.effect_code=5 AND au.effect_code=5 AND t.outcome_code=4 AND q.right_code='object' AND q.category_code='profile'
         AND p.handler_id=UNHEX('7F060011A00140008000000000000004') AND p.handler_revision=1
         AND b.applicability=1 AND b.hold_state IN(1,2) AND b.retention_state IN(1,2,3)
         AND EXISTS(SELECT 1 FROM c06_privacy_profile_photo_restriction_source rs
           JOIN c06_privacy_resolution_target rt ON rt.tenant_id=rs.tenant_id AND rt.request_id=rs.request_id
             AND rt.revision=rs.target_revision AND rt.target_id=rs.target_id
           
           WHERE rs.tenant_id=q.tenant_id AND rs.request_id=q.request_id AND rs.subject_account_id=q.account_id
             AND rs.plan_id=p.plan_id AND rs.plan_revision=p.revision AND rs.plan_approval_ref=p.approval_ref
             AND rs.target_id=p.target_id AND rs.target_revision=p.target_revision
             AND rt.handler_id=p.handler_id AND rt.handler_revision=p.handler_revision
             AND rt.subject_account_id=q.account_id AND rt.verification_ref=rs.target_verification_ref
             AND rt.withdrawn_at_utc IS NULL AND rt.protected_records_excluded=1
             AND rs.recorded_at_utc<=NEW.issued_at_utc
             AND rs.purpose_rule_ref=pol.purpose_rule_ref AND rs.purpose_evidence_ref=b.purpose_ref
             AND NOT EXISTS(SELECT 1 FROM c06_privacy_profile_photo_restriction_execution done
               WHERE done.tenant_id=rs.tenant_id AND done.subject_account_id=rs.subject_account_id)
             AND NOT EXISTS(SELECT 1 FROM c06_privacy_profile_photo_restriction_source newer_source
               WHERE newer_source.tenant_id=rs.tenant_id AND newer_source.request_id=rs.request_id AND newer_source.plan_revision>rs.plan_revision)
             AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_target newer_target WHERE newer_target.tenant_id=rt.tenant_id
               AND newer_target.request_id=rt.request_id AND newer_target.revision>rt.revision))))
     AND p.withdrawn_at_utc IS NULL AND p.protected_records_excluded=1
     AND p.valid_from_utc<=NEW.issued_at_utc AND p.valid_until_utc>=NEW.expires_at_utc
     AND rp.withdrawn_at_utc IS NULL AND rp.valid_from_utc<=NEW.issued_at_utc AND rp.valid_until_utc>=NEW.expires_at_utc
     AND au.revoked_at_utc IS NULL AND au.valid_from_utc<=NEW.issued_at_utc AND au.valid_until_utc>=NEW.expires_at_utc
     AND pol.withdrawn_at_utc IS NULL AND pol.valid_from_utc<=NEW.issued_at_utc AND pol.valid_until_utc>=NEW.expires_at_utc
     AND t.event_id=NEW.attestation_id AND t.revision=NEW.attestation_revision
     AND a.reviewer_account_id<>t.reviewer_account_id AND a.reviewer_membership_id<>t.reviewer_membership_id
     AND a.authority_id<>t.authority_id AND t.outcome_code=NEW.outcome_code AND a.outcome_code=t.outcome_code
     AND a.policy_id=pol.policy_id AND t.policy_id=pol.policy_id AND a.policy_revision=pol.revision AND t.policy_revision=pol.revision
     AND a.basis_id=b.basis_id AND t.basis_id=b.basis_id AND a.basis_revision=b.revision AND t.basis_revision=b.revision
     AND t.outcome_code=CASE
       WHEN b.identity_ref IS NULL OR b.purpose_ref IS NULL OR b.legal_ref IS NULL OR b.retention_ref IS NULL OR
         b.hold_ref IS NULL OR b.applicability=0 OR b.retention_state=0 OR b.hold_state=0 THEN 1
       WHEN q.right_code='erase' AND (b.hold_state=2 OR b.retention_state=3 OR
         (b.retention_state=2 AND b.retain_until_utc>UTC_TIMESTAMP(6))) THEN 2
       WHEN b.applicability=2 THEN 3 ELSE 4 END
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_plan np WHERE np.tenant_id=p.tenant_id AND np.request_id=p.request_id AND np.revision>p.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_recipient nrp WHERE nrp.tenant_id=rp.tenant_id AND nrp.request_id=rp.request_id AND nrp.revision>rp.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_authority nau WHERE nau.tenant_id=au.tenant_id AND nau.request_id=au.request_id
       AND nau.resolver_account_id=au.resolver_account_id AND nau.revision>au.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_event ne WHERE ne.tenant_id=t.tenant_id AND ne.request_id=t.request_id AND ne.revision>t.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_basis nb WHERE nb.tenant_id=b.tenant_id AND nb.request_id=b.request_id AND nb.revision>b.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_policy npol WHERE npol.tenant_id=pol.tenant_id AND npol.right_code=pol.right_code
       AND npol.category_code=pol.category_code AND npol.revision>pol.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_event e
       WHERE e.tenant_id=q.tenant_id AND e.request_id=q.request_id AND e.revision IN(a.revision,t.revision)
         AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_authority ra
           JOIN c05_identity_membership rm ON rm.tenant_id=ra.tenant_id AND rm.membership_id=ra.reviewer_membership_id AND rm.account_id=ra.reviewer_account_id
           JOIN c05_identity_account rac ON rac.account_id=ra.reviewer_account_id
           WHERE ra.tenant_id=e.tenant_id AND ra.request_id=e.request_id AND ra.authority_id=e.authority_id AND ra.revision=e.authority_revision
             AND ra.reviewer_account_id=e.reviewer_account_id AND ra.reviewer_membership_id=e.reviewer_membership_id
             AND ra.account_revision=e.account_revision AND ra.membership_revision=e.membership_revision
             AND ra.revoked_at_utc IS NULL AND ra.valid_from_utc<=e.recorded_at_utc AND ra.valid_until_utc>=NEW.expires_at_utc
             AND ((e.command_code=1 AND ra.may_assess=1) OR (e.command_code=2 AND ra.may_attest=1))
             AND rm.membership_state=1 AND rm.approval_revision=ra.membership_revision
             AND rm.granted_at_utc<=UTC_TIMESTAMP(6) AND rm.expires_at_utc>UTC_TIMESTAMP(6)
             AND rac.account_state=1 AND rac.security_revision=ra.account_revision AND rac.mailbox_verified_at_utc IS NOT NULL
             AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_authority newer WHERE newer.tenant_id=ra.tenant_id
               AND newer.request_id=ra.request_id AND newer.reviewer_account_id=ra.reviewer_account_id AND newer.revision>ra.revision)))
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_notice_event n WHERE n.tenant_id=q.tenant_id AND n.request_id=q.request_id
       AND n.revision>NEW.expected_revision)
     AND ((NEW.expected_revision=0 AND NEW.previous_event_id IS NULL) OR EXISTS(
       SELECT 1 FROM c06_privacy_notice_event prev
       JOIN c06_privacy_notice_confirmation pc ON pc.tenant_id=prev.tenant_id AND pc.challenge_hmac=prev.challenge_hmac
       WHERE prev.tenant_id=q.tenant_id AND prev.request_id=q.request_id AND prev.revision=NEW.expected_revision
         AND prev.event_id=NEW.previous_event_id AND prev.attestation_revision<t.revision AND pc.plan_revision<p.revision
         AND prev.recorded_at_utc<=a.recorded_at_utc))
)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 notice current sources denied'; END IF;
END$$
CREATE TRIGGER trg_c06_pne_insert BEFORE INSERT ON c06_privacy_notice_event FOR EACH ROW
BEGIN
 IF NEW.recorded_at_utc>UTC_TIMESTAMP(6) OR NOT EXISTS(
SELECT 1 FROM c06_privacy_notice_confirmation c JOIN c06_privacy_request q ON q.tenant_id=c.tenant_id AND q.request_id=c.request_id
   JOIN c06_privacy_resolution_plan p ON p.tenant_id=q.tenant_id AND p.request_id=q.request_id
     AND p.plan_id=c.plan_id AND p.revision=c.plan_revision
   JOIN c06_privacy_resolution_recipient rp ON rp.tenant_id=q.tenant_id AND rp.request_id=q.request_id
     AND rp.recipient_id=c.recipient_id AND rp.revision=c.recipient_revision AND rp.subject_account_id=q.account_id
   JOIN c06_privacy_resolution_authority au ON au.tenant_id=q.tenant_id AND au.request_id=q.request_id
     AND au.authority_id=c.authority_id AND au.revision=c.authority_revision
     AND au.resolver_account_id=c.resolver_account_id AND au.resolver_membership_id=c.resolver_membership_id
   JOIN c06_privacy_review_event t ON t.tenant_id=p.tenant_id AND t.request_id=p.request_id
     AND t.event_id=p.attestation_id AND t.revision=p.attestation_revision AND t.command_code=2
   JOIN c06_privacy_review_provenance tp ON tp.tenant_id=t.tenant_id AND tp.request_id=t.request_id
     AND tp.event_revision=t.revision AND tp.event_id=t.event_id
   JOIN c06_privacy_review_event a ON a.tenant_id=t.tenant_id AND a.request_id=t.request_id
     AND a.event_id=t.previous_event_id AND a.revision=t.previous_revision AND a.command_code=1
   JOIN c06_privacy_review_provenance ap ON ap.tenant_id=a.tenant_id AND ap.request_id=a.request_id
     AND ap.event_revision=a.revision AND ap.event_id=a.event_id
   JOIN c06_privacy_review_basis b ON b.tenant_id=q.tenant_id AND b.request_id=q.request_id
     AND b.basis_id=p.basis_id AND b.revision=p.basis_revision
   JOIN c06_privacy_review_policy pol ON pol.tenant_id=b.tenant_id AND pol.policy_id=b.policy_id
     AND pol.revision=b.policy_revision AND pol.policy_id=p.policy_id AND pol.revision=p.policy_revision
     AND pol.right_code=q.right_code AND pol.category_code=q.category_code
   JOIN c05_identity_membership m ON m.tenant_id=au.tenant_id AND m.membership_id=au.resolver_membership_id
     AND m.account_id=au.resolver_account_id
   JOIN c05_identity_account ac ON ac.account_id=m.account_id
   WHERE q.tenant_id=c.tenant_id AND q.request_id=c.request_id AND q.identity_state='mfa-verified'
     AND q.account_id<>au.resolver_account_id
     AND au.resolver_account_id NOT IN(a.reviewer_account_id,t.reviewer_account_id)
     AND au.resolver_membership_id NOT IN(a.reviewer_membership_id,t.reviewer_membership_id)
     AND au.account_revision=c.account_revision AND au.membership_revision=c.membership_revision
     AND m.membership_state=1 AND m.approval_revision=au.membership_revision
     AND m.granted_at_utc<=UTC_TIMESTAMP(6) AND m.expires_at_utc>UTC_TIMESTAMP(6)
     AND ac.account_state=1 AND ac.security_revision=au.account_revision AND ac.mailbox_verified_at_utc IS NOT NULL
     AND ((p.effect_code=1 AND au.effect_code=1 AND p.handler_id IS NULL AND p.target_id IS NULL AND t.outcome_code IN(1,2,3))
       OR (p.effect_code=2 AND au.effect_code=2 AND t.outcome_code=4 AND q.right_code='access' AND q.category_code='profile'
         AND p.handler_id=UNHEX('7F060011A00140008000000000000001') AND p.handler_revision=1
         AND EXISTS(SELECT 1 FROM c06_privacy_resolution_target rt
           JOIN c06_privacy_profile_access_target pa ON pa.tenant_id=rt.tenant_id AND pa.request_id=rt.request_id
             AND pa.target_revision=rt.revision AND pa.target_id=rt.target_id AND pa.verification_ref=rt.verification_ref
           JOIN c05_identity_scoped_profile pf ON pf.tenant_id=pa.tenant_id AND pf.account_id=pa.subject_account_id
           WHERE rt.tenant_id=q.tenant_id AND rt.request_id=q.request_id AND rt.revision=p.target_revision
             AND rt.target_id=p.target_id AND rt.handler_id=p.handler_id AND rt.handler_revision=p.handler_revision
             AND rt.subject_account_id=q.account_id AND pa.subject_account_id=q.account_id
             AND rt.withdrawn_at_utc IS NULL AND rt.protected_records_excluded=1
             AND pf.updated_at_utc=pa.profile_updated_at_utc AND pf.photo_state IN(0,2)
             AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_target newer_target WHERE newer_target.tenant_id=rt.tenant_id
               AND newer_target.request_id=rt.request_id AND newer_target.revision>rt.revision)))
       OR (p.effect_code=3 AND au.effect_code=3 AND t.outcome_code=4 AND q.right_code='rectify' AND q.category_code='profile'
         AND p.handler_id=UNHEX('7F060011A00140008000000000000002') AND p.handler_revision=1
         AND b.hold_state=1 AND (b.retention_state=1 OR
           (b.retention_state=2 AND b.retain_until_utc<=UTC_TIMESTAMP(6)))
         AND EXISTS(SELECT 1 FROM c06_privacy_profile_rectification_source rs
           JOIN c06_privacy_profile_rectification_replacement rr ON rr.tenant_id=rs.tenant_id
             AND rr.request_id=rs.request_id AND rr.plan_revision=rs.plan_revision
             AND rr.replacement_evidence_id=rs.replacement_evidence_id
           JOIN c06_privacy_resolution_target rt ON rt.tenant_id=rs.tenant_id AND rt.request_id=rs.request_id
             AND rt.revision=rs.target_revision AND rt.target_id=rs.target_id
           JOIN c05_identity_scoped_profile pf ON pf.tenant_id=rs.tenant_id AND pf.account_id=rs.subject_account_id
           JOIN c06_privacy_profile_rectification_execution rx ON rx.tenant_id=rs.tenant_id
             AND rx.request_id=rs.request_id AND rx.plan_revision=rs.plan_revision
             AND rx.challenge_hmac=c.challenge_hmac AND rx.subject_account_id=rs.subject_account_id
             AND rx.replacement_evidence_id=rs.replacement_evidence_id
           WHERE rs.tenant_id=q.tenant_id AND rs.request_id=q.request_id AND rs.subject_account_id=q.account_id
             AND rs.plan_id=p.plan_id AND rs.plan_revision=p.revision AND rs.plan_approval_ref=p.approval_ref
             AND rs.target_id=p.target_id AND rs.target_revision=p.target_revision
             AND rt.handler_id=p.handler_id AND rt.handler_revision=p.handler_revision
             AND rt.subject_account_id=q.account_id AND rt.verification_ref=rs.target_verification_ref
             AND rt.withdrawn_at_utc IS NULL AND rt.protected_records_excluded=1
             AND rs.recorded_at_utc<=rr.recorded_at_utc AND rr.recorded_at_utc<=UTC_TIMESTAMP(6)
             AND pf.photo_state=rs.photo_state
             AND rx.recorded_at_utc=NEW.recorded_at_utc AND pf.updated_at_utc=rx.recorded_at_utc
             AND rx.execution_id=NEW.category_execution_id AND rx.publication_id=NEW.publication_id
             AND rx.after_cipher_sha256=UNHEX(SHA2(pf.protected_profile,256))
             AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_target newer_target WHERE newer_target.tenant_id=rt.tenant_id
               AND newer_target.request_id=rt.request_id AND newer_target.revision>rt.revision)))
       OR (p.effect_code=4 AND au.effect_code=4 AND t.outcome_code=4 AND q.right_code='erase' AND q.category_code='profile'
         AND p.handler_id=UNHEX('7F060011A00140008000000000000003') AND p.handler_revision=1
         AND b.applicability=1 AND b.hold_state=1 AND (b.retention_state=1 OR
           (b.retention_state=2 AND b.retain_until_utc<=UTC_TIMESTAMP(6)))
         AND EXISTS(SELECT 1 FROM c06_privacy_profile_photo_minimization_source rs
           JOIN c06_privacy_resolution_target rt ON rt.tenant_id=rs.tenant_id AND rt.request_id=rs.request_id
             AND rt.revision=rs.target_revision AND rt.target_id=rs.target_id
           JOIN c05_identity_scoped_profile pf ON pf.tenant_id=rs.tenant_id AND pf.account_id=rs.subject_account_id
           JOIN c06_privacy_profile_photo_minimization_execution rx ON rx.tenant_id=rs.tenant_id
             AND rx.request_id=rs.request_id AND rx.plan_revision=rs.plan_revision
             AND rx.challenge_hmac=c.challenge_hmac AND rx.subject_account_id=rs.subject_account_id
             AND rx.photo_removal_evidence_id=rs.photo_removal_evidence_id
           WHERE rs.tenant_id=q.tenant_id AND rs.request_id=q.request_id AND rs.subject_account_id=q.account_id
             AND rs.plan_id=p.plan_id AND rs.plan_revision=p.revision AND rs.plan_approval_ref=p.approval_ref
             AND rs.target_id=p.target_id AND rs.target_revision=p.target_revision
             AND rt.handler_id=p.handler_id AND rt.handler_revision=p.handler_revision
             AND rt.subject_account_id=q.account_id AND rt.verification_ref=rs.target_verification_ref
             AND rt.withdrawn_at_utc IS NULL AND rt.protected_records_excluded=1
             AND rs.recorded_at_utc<=c.issued_at_utc AND rs.photo_state=2
             AND pf.photo_state=0 AND pf.photo_png IS NULL
             AND rx.after_profile_commitment=rs.profile_commitment
             AND rx.recorded_at_utc=NEW.recorded_at_utc AND pf.updated_at_utc=rx.recorded_at_utc
             AND rx.execution_id=NEW.category_execution_id AND rx.publication_id=NEW.publication_id
             AND rx.after_cipher_sha256=UNHEX(SHA2(pf.protected_profile,256))
             AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_target newer_target WHERE newer_target.tenant_id=rt.tenant_id
               AND newer_target.request_id=rt.request_id AND newer_target.revision>rt.revision)))
       OR (p.effect_code=5 AND au.effect_code=5 AND t.outcome_code=4 AND q.right_code='object' AND q.category_code='profile'
         AND p.handler_id=UNHEX('7F060011A00140008000000000000004') AND p.handler_revision=1
         AND b.applicability=1 AND b.hold_state IN(1,2) AND b.retention_state IN(1,2,3)
         AND EXISTS(SELECT 1 FROM c06_privacy_profile_photo_restriction_source rs
           JOIN c06_privacy_resolution_target rt ON rt.tenant_id=rs.tenant_id AND rt.request_id=rs.request_id
             AND rt.revision=rs.target_revision AND rt.target_id=rs.target_id
           JOIN c06_privacy_profile_photo_restriction_execution rx ON rx.tenant_id=rs.tenant_id
             AND rx.request_id=rs.request_id AND rx.plan_revision=rs.plan_revision
             AND rx.challenge_hmac=c.challenge_hmac AND rx.subject_account_id=rs.subject_account_id
             AND rx.restriction_approval_id=rs.restriction_approval_id
           WHERE rs.tenant_id=q.tenant_id AND rs.request_id=q.request_id AND rs.subject_account_id=q.account_id
             AND rs.plan_id=p.plan_id AND rs.plan_revision=p.revision AND rs.plan_approval_ref=p.approval_ref
             AND rs.target_id=p.target_id AND rs.target_revision=p.target_revision
             AND rt.handler_id=p.handler_id AND rt.handler_revision=p.handler_revision
             AND rt.subject_account_id=q.account_id AND rt.verification_ref=rs.target_verification_ref
             AND rt.withdrawn_at_utc IS NULL AND rt.protected_records_excluded=1
             AND rs.recorded_at_utc<=c.issued_at_utc
             AND rs.purpose_rule_ref=pol.purpose_rule_ref AND rs.purpose_evidence_ref=b.purpose_ref
             AND rx.restriction_revision=1 AND rx.recorded_at_utc=NEW.recorded_at_utc
             AND rx.execution_id=NEW.category_execution_id AND rx.publication_id=NEW.publication_id
             AND NOT EXISTS(SELECT 1 FROM c06_privacy_profile_photo_restriction_source newer_source
               WHERE newer_source.tenant_id=rs.tenant_id AND newer_source.request_id=rs.request_id AND newer_source.plan_revision>rs.plan_revision)
             AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_target newer_target WHERE newer_target.tenant_id=rt.tenant_id
               AND newer_target.request_id=rt.request_id AND newer_target.revision>rt.revision))))
     AND p.withdrawn_at_utc IS NULL AND p.protected_records_excluded=1
     AND p.valid_from_utc<=c.issued_at_utc AND p.valid_until_utc>=c.expires_at_utc
     AND rp.withdrawn_at_utc IS NULL AND rp.valid_from_utc<=c.issued_at_utc AND rp.valid_until_utc>=c.expires_at_utc
     AND au.revoked_at_utc IS NULL AND au.valid_from_utc<=c.issued_at_utc AND au.valid_until_utc>=c.expires_at_utc
     AND pol.withdrawn_at_utc IS NULL AND pol.valid_from_utc<=c.issued_at_utc AND pol.valid_until_utc>=c.expires_at_utc
     AND t.event_id=c.attestation_id AND t.revision=c.attestation_revision
     AND a.reviewer_account_id<>t.reviewer_account_id AND a.reviewer_membership_id<>t.reviewer_membership_id
     AND a.authority_id<>t.authority_id AND t.outcome_code=c.outcome_code AND a.outcome_code=t.outcome_code
     AND a.policy_id=pol.policy_id AND t.policy_id=pol.policy_id AND a.policy_revision=pol.revision AND t.policy_revision=pol.revision
     AND a.basis_id=b.basis_id AND t.basis_id=b.basis_id AND a.basis_revision=b.revision AND t.basis_revision=b.revision
     AND t.outcome_code=CASE
       WHEN b.identity_ref IS NULL OR b.purpose_ref IS NULL OR b.legal_ref IS NULL OR b.retention_ref IS NULL OR
         b.hold_ref IS NULL OR b.applicability=0 OR b.retention_state=0 OR b.hold_state=0 THEN 1
       WHEN q.right_code='erase' AND (b.hold_state=2 OR b.retention_state=3 OR
         (b.retention_state=2 AND b.retain_until_utc>UTC_TIMESTAMP(6))) THEN 2
       WHEN b.applicability=2 THEN 3 ELSE 4 END
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_plan np WHERE np.tenant_id=p.tenant_id AND np.request_id=p.request_id AND np.revision>p.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_recipient nrp WHERE nrp.tenant_id=rp.tenant_id AND nrp.request_id=rp.request_id AND nrp.revision>rp.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_authority nau WHERE nau.tenant_id=au.tenant_id AND nau.request_id=au.request_id
       AND nau.resolver_account_id=au.resolver_account_id AND nau.revision>au.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_event ne WHERE ne.tenant_id=t.tenant_id AND ne.request_id=t.request_id AND ne.revision>t.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_basis nb WHERE nb.tenant_id=b.tenant_id AND nb.request_id=b.request_id AND nb.revision>b.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_policy npol WHERE npol.tenant_id=pol.tenant_id AND npol.right_code=pol.right_code
       AND npol.category_code=pol.category_code AND npol.revision>pol.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_event e
       WHERE e.tenant_id=q.tenant_id AND e.request_id=q.request_id AND e.revision IN(a.revision,t.revision)
         AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_authority ra
           JOIN c05_identity_membership rm ON rm.tenant_id=ra.tenant_id AND rm.membership_id=ra.reviewer_membership_id AND rm.account_id=ra.reviewer_account_id
           JOIN c05_identity_account rac ON rac.account_id=ra.reviewer_account_id
           WHERE ra.tenant_id=e.tenant_id AND ra.request_id=e.request_id AND ra.authority_id=e.authority_id AND ra.revision=e.authority_revision
             AND ra.reviewer_account_id=e.reviewer_account_id AND ra.reviewer_membership_id=e.reviewer_membership_id
             AND ra.account_revision=e.account_revision AND ra.membership_revision=e.membership_revision
             AND ra.revoked_at_utc IS NULL AND ra.valid_from_utc<=e.recorded_at_utc AND ra.valid_until_utc>=c.expires_at_utc
             AND ((e.command_code=1 AND ra.may_assess=1) OR (e.command_code=2 AND ra.may_attest=1))
             AND rm.membership_state=1 AND rm.approval_revision=ra.membership_revision
             AND rm.granted_at_utc<=UTC_TIMESTAMP(6) AND rm.expires_at_utc>UTC_TIMESTAMP(6)
             AND rac.account_state=1 AND rac.security_revision=ra.account_revision AND rac.mailbox_verified_at_utc IS NOT NULL
             AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_authority newer WHERE newer.tenant_id=ra.tenant_id
               AND newer.request_id=ra.request_id AND newer.reviewer_account_id=ra.reviewer_account_id AND newer.revision>ra.revision)))
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_notice_event n WHERE n.tenant_id=q.tenant_id AND n.request_id=q.request_id
       AND n.revision>c.expected_revision)
     AND ((c.expected_revision=0 AND c.previous_event_id IS NULL) OR EXISTS(
       SELECT 1 FROM c06_privacy_notice_event prev
       JOIN c06_privacy_notice_confirmation pc ON pc.tenant_id=prev.tenant_id AND pc.challenge_hmac=prev.challenge_hmac
       WHERE prev.tenant_id=q.tenant_id AND prev.request_id=q.request_id AND prev.revision=c.expected_revision
         AND prev.event_id=c.previous_event_id AND prev.attestation_revision<t.revision AND pc.plan_revision<p.revision
         AND prev.recorded_at_utc<=a.recorded_at_utc))
     AND c.tenant_id=NEW.tenant_id AND c.request_id=NEW.request_id AND c.challenge_hmac=NEW.challenge_hmac
     AND c.consumed_at_utc=NEW.recorded_at_utc AND c.accepted_step IS NOT NULL AND c.expires_at_utc>UTC_TIMESTAMP(6)
     AND EXISTS(SELECT 1 FROM c05_identity_session live_session
       JOIN c05_identity_mfa_factor live_factor ON live_factor.account_id=live_session.account_id AND live_factor.factor_id=c.factor_id
       WHERE live_session.tenant_id=c.tenant_id AND live_session.session_id=c.session_id
         AND live_session.account_id=c.resolver_account_id AND live_session.membership_id=c.resolver_membership_id
         AND live_session.session_revision=c.session_revision AND live_session.account_revision=c.account_revision
         AND live_session.membership_revision=c.membership_revision AND live_session.revoked_at_utc IS NULL
         AND live_session.expires_at_utc>UTC_TIMESTAMP(6) AND live_factor.factor_kind=1 AND live_factor.factor_state=1
         AND live_factor.revoked_at_utc IS NULL AND live_factor.factor_revision=c.factor_revision
         AND live_factor.last_accepted_step=c.accepted_step)
     AND q.account_id=NEW.subject_account_id AND c.expected_revision=NEW.revision-1
     AND (c.previous_event_id<=>NEW.previous_event_id) AND c.attestation_revision=NEW.attestation_revision
     AND c.outcome_code=NEW.status_code AND NEW.event_id<>t.event_id AND NEW.event_id<>a.event_id
     AND ((p.effect_code=1 AND NEW.category_execution_id IS NULL)
       OR (p.effect_code IN(2,3,4,5) AND NEW.category_execution_id IS NOT NULL
         AND NEW.category_execution_id<>t.event_id AND NEW.category_execution_id<>a.event_id))
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_notice_event older WHERE older.tenant_id=NEW.tenant_id
       AND (older.event_id=NEW.publication_id OR older.publication_id=NEW.event_id)))
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 notice publication lacks exact consumed proof or current sources'; END IF;
END$$
DELIMITER ;

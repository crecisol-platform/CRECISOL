-- C06-11: immutable keyed commitments to independently approved photo-only minimization.
-- Requires 012/029/030/032; sequence follows 045. No image or profile copy,
-- no new runtime privileges, no actual removal, publication or MFA consumption.
-- The reader must independently authenticate the stored HMAC and exact current
-- bytes under Serializable. SQL shape/provenance checks do not authorize an effect.
CREATE TABLE c06_privacy_profile_photo_minimization_source (
 tenant_id BINARY(16) NOT NULL,
 request_id BINARY(16) NOT NULL,
 plan_revision BIGINT NOT NULL,
 plan_id BINARY(16) NOT NULL,
 target_revision BIGINT NOT NULL,
 target_id BINARY(16) NOT NULL,
 subject_account_id BINARY(16) NOT NULL,
 plan_approval_ref BINARY(16) NOT NULL,
 target_verification_ref BINARY(16) NOT NULL,
 photo_removal_evidence_id BINARY(16) NOT NULL,
 profile_updated_at_utc DATETIME(6) NOT NULL,
 photo_state TINYINT UNSIGNED NOT NULL,
 commitment_key_version BIGINT NOT NULL,
 profile_commitment BINARY(32) NOT NULL,
 photo_commitment BINARY(32) NOT NULL,
 source_commitment BINARY(32) NOT NULL,
 recorded_at_utc DATETIME(6) NOT NULL,
 PRIMARY KEY(tenant_id,request_id,plan_revision),
 UNIQUE KEY uq_c06_ppms_removal(tenant_id,photo_removal_evidence_id),
 CONSTRAINT fk_c06_ppms_plan FOREIGN KEY(tenant_id,request_id,plan_revision,plan_id)
   REFERENCES c06_privacy_resolution_plan(tenant_id,request_id,revision,plan_id),
 CONSTRAINT fk_c06_ppms_target FOREIGN KEY(tenant_id,request_id,target_revision,target_id)
   REFERENCES c06_privacy_resolution_target(tenant_id,request_id,revision,target_id),
 CONSTRAINT fk_c06_ppms_subject FOREIGN KEY(tenant_id,subject_account_id)
   REFERENCES c05_identity_membership(tenant_id,account_id),
 CONSTRAINT ck_c06_ppms_refs CHECK(plan_revision>0 AND target_revision>0 AND commitment_key_version>0
   AND photo_removal_evidence_id<>UNHEX(REPEAT('00',16))
   AND photo_removal_evidence_id<>plan_approval_ref AND photo_removal_evidence_id<>target_verification_ref
   AND profile_commitment<>UNHEX(REPEAT('00',32)) AND photo_commitment<>UNHEX(REPEAT('00',32))
   AND profile_commitment<>photo_commitment AND source_commitment<>UNHEX(REPEAT('00',32))),
 CONSTRAINT ck_c06_ppms_photo CHECK(photo_state=2),
 CONSTRAINT ck_c06_ppms_time CHECK(profile_updated_at_utc<recorded_at_utc)
) ENGINE=InnoDB;

DELIMITER $$
CREATE TRIGGER trg_c06_ppms_insert BEFORE INSERT ON c06_privacy_profile_photo_minimization_source FOR EACH ROW
BEGIN
 IF NEW.recorded_at_utc>UTC_TIMESTAMP(6)
 OR EXISTS(SELECT 1 FROM c06_privacy_profile_photo_minimization_source prior
   WHERE prior.tenant_id=NEW.tenant_id AND prior.request_id=NEW.request_id AND prior.plan_revision>=NEW.plan_revision)
 OR NOT EXISTS(
   SELECT 1 FROM c06_privacy_request q
   JOIN c06_privacy_resolution_plan p ON p.tenant_id=q.tenant_id AND p.request_id=q.request_id
   JOIN c06_privacy_resolution_target rt ON rt.tenant_id=q.tenant_id AND rt.request_id=q.request_id
     AND rt.target_id=p.target_id AND rt.revision=p.target_revision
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
   WHERE q.tenant_id=NEW.tenant_id AND q.request_id=NEW.request_id AND q.account_id=NEW.subject_account_id
     AND q.right_code='erase' AND q.category_code='profile' AND q.identity_state='mfa-verified'
     AND p.plan_id=NEW.plan_id AND p.revision=NEW.plan_revision AND p.effect_code=4
     AND p.handler_id=UNHEX('7F060011A00140008000000000000003') AND p.handler_revision=1
     AND p.approval_ref=NEW.plan_approval_ref AND p.protected_records_excluded=1
     AND p.withdrawn_at_utc IS NULL AND p.valid_from_utc<=NEW.recorded_at_utc
     AND p.valid_until_utc>UTC_TIMESTAMP(6)
     AND rt.target_id=NEW.target_id AND rt.revision=NEW.target_revision AND rt.subject_account_id=q.account_id
     AND rt.handler_id=p.handler_id AND rt.handler_revision=p.handler_revision
     AND rt.verification_ref=NEW.target_verification_ref AND rt.protected_records_excluded=1
     AND rt.withdrawn_at_utc IS NULL AND rt.verified_at_utc<=p.valid_from_utc
     AND pf.updated_at_utc=NEW.profile_updated_at_utc AND pf.photo_state=NEW.photo_state
     AND pf.photo_state=2 AND OCTET_LENGTH(pf.protected_profile) BETWEEN 29 AND 2048
     AND pf.photo_png IS NOT NULL AND OCTET_LENGTH(pf.photo_png) BETWEEN 1 AND 24576
     AND b.applicability=1 AND b.hold_state=1 AND b.identity_ref IS NOT NULL AND b.purpose_ref IS NOT NULL
     AND b.legal_ref IS NOT NULL AND b.retention_ref IS NOT NULL AND b.hold_ref IS NOT NULL
     AND (b.retention_state=1 OR (b.retention_state=2 AND b.retain_until_utc<=NEW.recorded_at_utc))
     AND pol.withdrawn_at_utc IS NULL AND pol.valid_from_utc<=NEW.recorded_at_utc
     AND pol.valid_until_utc>UTC_TIMESTAMP(6)
     AND ass.reviewer_account_id<>att.reviewer_account_id
     AND ass.reviewer_membership_id<>att.reviewer_membership_id
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_plan np WHERE np.tenant_id=p.tenant_id
       AND np.request_id=p.request_id AND np.revision>p.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_target nt WHERE nt.tenant_id=rt.tenant_id
       AND nt.request_id=rt.request_id AND nt.revision>rt.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_basis nb WHERE nb.tenant_id=b.tenant_id
       AND nb.request_id=b.request_id AND nb.revision>b.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_policy nr WHERE nr.tenant_id=pol.tenant_id
       AND nr.right_code=pol.right_code AND nr.category_code=pol.category_code AND nr.revision>pol.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_event ne WHERE ne.tenant_id=att.tenant_id
       AND ne.request_id=att.request_id AND ne.revision>att.revision))
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 photo minimization source scope or version denied'; END IF;
END$$
CREATE TRIGGER trg_c06_ppms_no_update BEFORE UPDATE ON c06_privacy_profile_photo_minimization_source FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 photo minimization source immutable'; END$$
CREATE TRIGGER trg_c06_ppms_no_delete BEFORE DELETE ON c06_privacy_profile_photo_minimization_source FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 photo minimization source history immutable'; END$$
DELIMITER ;

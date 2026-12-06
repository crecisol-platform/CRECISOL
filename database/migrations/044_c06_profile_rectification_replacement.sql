-- C06-11: separate sealed display-name replacement, no original profile
-- copy. Requires 043. No seed, grants, effect, plaintext, endpoint or writer.
-- Only an independently authorized source may stage the exact committed
-- envelope. Opening requires live evidence, HMAC and AES-GCM in the adapter.
CREATE TABLE c06_privacy_profile_rectification_replacement (
 tenant_id BINARY(16) NOT NULL,
 request_id BINARY(16) NOT NULL,
 plan_revision BIGINT NOT NULL,
 replacement_evidence_id BINARY(16) NOT NULL,
 encryption_key_version BIGINT NOT NULL,
 replacement_envelope VARBINARY(285) NOT NULL,
 recorded_at_utc DATETIME(6) NOT NULL,
 PRIMARY KEY(tenant_id,request_id,plan_revision),
 UNIQUE KEY uq_c06_prreplace_replacement(tenant_id,replacement_evidence_id),
 CONSTRAINT fk_c06_prreplace_source FOREIGN KEY(tenant_id,request_id,plan_revision)
   REFERENCES c06_privacy_profile_rectification_source(tenant_id,request_id,plan_revision),
 CONSTRAINT fk_c06_prreplace_reference FOREIGN KEY(tenant_id,replacement_evidence_id)
   REFERENCES c06_privacy_profile_rectification_source(tenant_id,replacement_evidence_id),
 CONSTRAINT ck_c06_prreplace_ref CHECK(plan_revision>0 AND encryption_key_version>0
   AND replacement_evidence_id<>UNHEX(REPEAT('00',16))),
 CONSTRAINT ck_c06_prreplace_envelope CHECK(OCTET_LENGTH(replacement_envelope)=285
   AND SUBSTRING(replacement_envelope,1,1)=X'01')
) ENGINE=InnoDB;

DELIMITER $$
CREATE TRIGGER trg_c06_prreplace_insert BEFORE INSERT ON c06_privacy_profile_rectification_replacement FOR EACH ROW
BEGIN
 IF NEW.recorded_at_utc>UTC_TIMESTAMP(6)
 OR EXISTS(SELECT 1 FROM c06_privacy_profile_rectification_replacement prior
   WHERE prior.tenant_id=NEW.tenant_id AND prior.request_id=NEW.request_id AND prior.plan_revision>=NEW.plan_revision)
 OR NOT EXISTS(
   SELECT 1 FROM c06_privacy_profile_rectification_source s
   JOIN c06_privacy_request q ON q.tenant_id=s.tenant_id AND q.request_id=s.request_id AND q.account_id=s.subject_account_id
   JOIN c06_privacy_resolution_plan p ON p.tenant_id=s.tenant_id AND p.request_id=s.request_id
     AND p.revision=s.plan_revision AND p.plan_id=s.plan_id AND p.approval_ref=s.plan_approval_ref
   JOIN c06_privacy_resolution_target rt ON rt.tenant_id=s.tenant_id AND rt.request_id=s.request_id
     AND rt.revision=s.target_revision AND rt.target_id=s.target_id
     AND rt.target_id=p.target_id AND rt.revision=p.target_revision AND rt.subject_account_id=s.subject_account_id
   JOIN c05_identity_scoped_profile pf ON pf.tenant_id=s.tenant_id AND pf.account_id=s.subject_account_id
   JOIN c06_privacy_review_policy pol ON pol.tenant_id=p.tenant_id AND pol.policy_id=p.policy_id
     AND pol.revision=p.policy_revision AND pol.right_code=q.right_code AND pol.category_code=q.category_code
   JOIN c06_privacy_review_basis b ON b.tenant_id=q.tenant_id AND b.request_id=q.request_id
     AND b.basis_id=p.basis_id AND b.revision=p.basis_revision
     AND b.policy_id=pol.policy_id AND b.policy_revision=pol.revision
   WHERE s.tenant_id=NEW.tenant_id AND s.request_id=NEW.request_id AND s.plan_revision=NEW.plan_revision
     AND s.replacement_evidence_id=NEW.replacement_evidence_id AND s.recorded_at_utc<=NEW.recorded_at_utc
     AND q.right_code='rectify' AND q.category_code='profile' AND q.identity_state='mfa-verified'
     AND p.effect_code=3 AND p.handler_id=UNHEX('7F060011A00140008000000000000002') AND p.handler_revision=1
     AND p.protected_records_excluded=1 AND p.withdrawn_at_utc IS NULL
     AND p.valid_from_utc<=NEW.recorded_at_utc AND p.valid_until_utc>UTC_TIMESTAMP(6)
     AND rt.handler_id=p.handler_id AND rt.handler_revision=p.handler_revision
     AND rt.verification_ref=s.target_verification_ref AND rt.protected_records_excluded=1
     AND rt.withdrawn_at_utc IS NULL
     AND pf.updated_at_utc=s.profile_updated_at_utc AND pf.photo_state=s.photo_state
     AND pol.withdrawn_at_utc IS NULL AND pol.valid_until_utc>UTC_TIMESTAMP(6)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_plan np WHERE np.tenant_id=p.tenant_id
       AND np.request_id=p.request_id AND np.revision>p.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_target nt WHERE nt.tenant_id=rt.tenant_id
       AND nt.request_id=rt.request_id AND nt.revision>rt.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_basis nb WHERE nb.tenant_id=b.tenant_id
       AND nb.request_id=b.request_id AND nb.revision>b.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_policy nr WHERE nr.tenant_id=pol.tenant_id
       AND nr.right_code=pol.right_code AND nr.category_code=pol.category_code AND nr.revision>pol.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_event ne WHERE ne.tenant_id=p.tenant_id
       AND ne.request_id=p.request_id AND ne.revision>p.attestation_revision))
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 rectification replacement scope or version denied'; END IF;
END$$
CREATE TRIGGER trg_c06_prreplace_no_update BEFORE UPDATE ON c06_privacy_profile_rectification_replacement FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 rectification replacement immutable'; END$$
CREATE TRIGGER trg_c06_prreplace_no_delete BEFORE DELETE ON c06_privacy_profile_rectification_replacement FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 rectification replacement history requires approved retention'; END$$
DELIMITER ;

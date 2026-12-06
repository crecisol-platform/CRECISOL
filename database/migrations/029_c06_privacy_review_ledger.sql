-- C06-11 candidate: assessment metadata only. No legal policy seed,
-- authority bootstrap, runtime privilege, underlying content, fulfilment
-- or disposition. Requires 027 and exclusive isolated migration execution.
-- All policy and evidence references must be resolved by a future trusted
-- adapter. SQL is a structural oracle, NOT a TOTP verifier or legal decision.
CREATE TABLE c06_privacy_review_policy (
 tenant_id BINARY(16) NOT NULL,
 policy_id BINARY(16) NOT NULL,
 revision BIGINT NOT NULL,
 right_code VARCHAR(12) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
 category_code VARCHAR(20) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
 approval_ref BINARY(16) NOT NULL,
 purpose_rule_ref BINARY(16) NOT NULL,
 legal_basis_rule_ref BINARY(16) NOT NULL,
 retention_rule_ref BINARY(16) NOT NULL,
 valid_from_utc DATETIME(6) NOT NULL,
 valid_until_utc DATETIME(6) NOT NULL,
 withdrawn_at_utc DATETIME(6) NULL,
 PRIMARY KEY(tenant_id,policy_id,revision),
 UNIQUE KEY uq_c06_prp_version(tenant_id,right_code,category_code,revision),
 CONSTRAINT fk_c06_prp_tenant FOREIGN KEY(tenant_id) REFERENCES c04_tenant_catalog(tenant_id),
 CONSTRAINT ck_c06_prp_right CHECK(right_code IN('access','rectify','erase','object')),
 CONSTRAINT ck_c06_prp_category CHECK(category_code IN('profile','identity','security','case-records')),
 CONSTRAINT ck_c06_prp_refs CHECK(revision>0 AND
    policy_id<>UNHEX(REPEAT('00',16)) AND approval_ref<>UNHEX(REPEAT('00',16)) AND
    purpose_rule_ref<>UNHEX(REPEAT('00',16)) AND legal_basis_rule_ref<>UNHEX(REPEAT('00',16)) AND
    retention_rule_ref<>UNHEX(REPEAT('00',16))),
 CONSTRAINT ck_c06_prp_window CHECK(valid_until_utc>valid_from_utc)
) ENGINE=InnoDB;

CREATE TABLE c06_privacy_review_basis (
 tenant_id BINARY(16) NOT NULL,
 request_id BINARY(16) NOT NULL,
 basis_id BINARY(16) NOT NULL,
 revision BIGINT NOT NULL,
 policy_id BINARY(16) NOT NULL,
 policy_revision BIGINT NOT NULL,
 identity_ref BINARY(16) NULL,
 purpose_ref BINARY(16) NULL,
 legal_ref BINARY(16) NULL,
 retention_ref BINARY(16) NULL,
 hold_ref BINARY(16) NULL,
 verification_ref BINARY(16) NOT NULL,
 applicability TINYINT UNSIGNED NOT NULL,
 retention_state TINYINT UNSIGNED NOT NULL,
 retain_until_utc DATETIME(6) NULL,
 hold_state TINYINT UNSIGNED NOT NULL,
 evaluated_at_utc DATETIME(6) NOT NULL,
 PRIMARY KEY(tenant_id,request_id,revision),
 UNIQUE KEY uq_c06_prb_id(tenant_id,basis_id),
 UNIQUE KEY uq_c06_prb_exact(tenant_id,request_id,revision,basis_id),
 CONSTRAINT fk_c06_prb_request FOREIGN KEY(tenant_id,request_id) REFERENCES c06_privacy_request(tenant_id,request_id),
 CONSTRAINT fk_c06_prb_policy FOREIGN KEY(tenant_id,policy_id,policy_revision)
    REFERENCES c06_privacy_review_policy(tenant_id,policy_id,revision),
 CONSTRAINT ck_c06_prb_refs CHECK(revision>0 AND policy_revision>0 AND
    basis_id<>UNHEX(REPEAT('00',16)) AND verification_ref<>UNHEX(REPEAT('00',16)) AND
    (identity_ref IS NULL OR identity_ref<>UNHEX(REPEAT('00',16))) AND
    (purpose_ref IS NULL OR purpose_ref<>UNHEX(REPEAT('00',16))) AND
    (legal_ref IS NULL OR legal_ref<>UNHEX(REPEAT('00',16))) AND
    (retention_ref IS NULL OR retention_ref<>UNHEX(REPEAT('00',16))) AND
    (hold_ref IS NULL OR hold_ref<>UNHEX(REPEAT('00',16)))),
 CONSTRAINT ck_c06_prb_states CHECK(applicability IN(0,1,2) AND retention_state IN(0,1,2,3) AND hold_state IN(0,1,2)),
 CONSTRAINT ck_c06_prb_retention CHECK((retention_state=2 AND retain_until_utc IS NOT NULL) OR
    (retention_state<>2 AND retain_until_utc IS NULL))
) ENGINE=InnoDB;

CREATE TABLE c06_privacy_review_authority (
 tenant_id BINARY(16) NOT NULL,
 request_id BINARY(16) NOT NULL,
 authority_id BINARY(16) NOT NULL,
 revision BIGINT NOT NULL,
 reviewer_account_id BINARY(16) NOT NULL,
 reviewer_membership_id BINARY(16) NOT NULL,
 account_revision BIGINT NOT NULL,
 membership_revision BIGINT NOT NULL,
 authority_ref BINARY(16) NOT NULL,
 may_assess TINYINT UNSIGNED NOT NULL,
 may_attest TINYINT UNSIGNED NOT NULL,
 valid_from_utc DATETIME(6) NOT NULL,
 valid_until_utc DATETIME(6) NOT NULL,
 revoked_at_utc DATETIME(6) NULL,
 PRIMARY KEY(tenant_id,authority_id,revision),
 UNIQUE KEY uq_c06_pra_version(tenant_id,request_id,reviewer_account_id,revision),
 CONSTRAINT fk_c06_pra_request FOREIGN KEY(tenant_id,request_id) REFERENCES c06_privacy_request(tenant_id,request_id),
 CONSTRAINT fk_c06_pra_account FOREIGN KEY(reviewer_account_id) REFERENCES c05_identity_account(account_id),
 CONSTRAINT fk_c06_pra_member FOREIGN KEY(tenant_id,reviewer_membership_id)
    REFERENCES c05_identity_membership(tenant_id,membership_id),
 CONSTRAINT ck_c06_pra_refs CHECK(revision>0 AND account_revision>0 AND membership_revision>0 AND
    authority_id<>UNHEX(REPEAT('00',16)) AND authority_ref<>UNHEX(REPEAT('00',16))),
 CONSTRAINT ck_c06_pra_flags CHECK(may_assess IN(0,1) AND may_attest IN(0,1) AND (may_assess=1 OR may_attest=1)),
 CONSTRAINT ck_c06_pra_window CHECK(valid_until_utc>valid_from_utc)
) ENGINE=InnoDB;

CREATE TABLE c06_privacy_review_event (
 tenant_id BINARY(16) NOT NULL,
 request_id BINARY(16) NOT NULL,
 revision BIGINT NOT NULL,
 event_id BINARY(16) NOT NULL,
 previous_revision BIGINT NULL,
 previous_event_id BINARY(16) NULL,
 command_code TINYINT UNSIGNED NOT NULL,
 outcome_code TINYINT UNSIGNED NOT NULL,
 basis_id BINARY(16) NOT NULL,
 basis_revision BIGINT NOT NULL,
 policy_id BINARY(16) NOT NULL,
 policy_revision BIGINT NOT NULL,
 authority_id BINARY(16) NOT NULL,
 authority_revision BIGINT NOT NULL,
 reviewer_account_id BINARY(16) NOT NULL,
 reviewer_membership_id BINARY(16) NOT NULL,
 account_revision BIGINT NOT NULL,
 membership_revision BIGINT NOT NULL,
 recorded_at_utc DATETIME(6) NOT NULL,
 intent_hmac BINARY(32) NOT NULL,
 PRIMARY KEY(tenant_id,request_id,revision),
 UNIQUE KEY uq_c06_pre_event(tenant_id,event_id),
 UNIQUE KEY uq_c06_pre_exact(tenant_id,request_id,revision,event_id),
 UNIQUE KEY uq_c06_pre_intent(tenant_id,intent_hmac),
 CONSTRAINT fk_c06_pre_request FOREIGN KEY(tenant_id,request_id) REFERENCES c06_privacy_request(tenant_id,request_id),
 CONSTRAINT fk_c06_pre_basis FOREIGN KEY(tenant_id,request_id,basis_revision,basis_id)
    REFERENCES c06_privacy_review_basis(tenant_id,request_id,revision,basis_id),
 CONSTRAINT fk_c06_pre_policy FOREIGN KEY(tenant_id,policy_id,policy_revision)
    REFERENCES c06_privacy_review_policy(tenant_id,policy_id,revision),
 CONSTRAINT fk_c06_pre_authority FOREIGN KEY(tenant_id,authority_id,authority_revision)
    REFERENCES c06_privacy_review_authority(tenant_id,authority_id,revision),
 CONSTRAINT fk_c06_pre_previous FOREIGN KEY(tenant_id,request_id,previous_revision,previous_event_id)
    REFERENCES c06_privacy_review_event(tenant_id,request_id,revision,event_id),
 CONSTRAINT ck_c06_pre_state CHECK(command_code IN(1,2) AND outcome_code IN(1,2,3,4) AND revision>0 AND
    (command_code<>1 OR revision<9223372036854775807) AND basis_revision>0 AND policy_revision>0 AND
    authority_revision>0 AND account_revision>0 AND membership_revision>0 AND
    event_id<>UNHEX(REPEAT('00',16)) AND intent_hmac<>UNHEX(REPEAT('00',32))),
 CONSTRAINT ck_c06_pre_chain CHECK(
    (revision=1 AND previous_revision IS NULL AND previous_event_id IS NULL AND command_code=1) OR
    (revision>1 AND previous_revision IS NOT NULL AND previous_event_id IS NOT NULL AND
     previous_revision=revision-1 AND previous_event_id<>event_id))
) ENGINE=InnoDB;

DELIMITER $$
CREATE TRIGGER trg_c06_prp_insert BEFORE INSERT ON c06_privacy_review_policy FOR EACH ROW
BEGIN
 IF NEW.withdrawn_at_utc IS NOT NULL OR EXISTS(
    SELECT 1 FROM c06_privacy_review_policy p WHERE p.tenant_id=NEW.tenant_id
      AND p.right_code=NEW.right_code AND p.category_code=NEW.category_code AND p.revision>=NEW.revision)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 policy version not monotonic'; END IF;
END$$
CREATE TRIGGER trg_c06_prp_withdraw BEFORE UPDATE ON c06_privacy_review_policy FOR EACH ROW
BEGIN
 IF NEW.tenant_id<>OLD.tenant_id OR NEW.policy_id<>OLD.policy_id OR NEW.revision<>OLD.revision OR
    NEW.right_code<>OLD.right_code OR NEW.category_code<>OLD.category_code OR NEW.approval_ref<>OLD.approval_ref OR
    NEW.purpose_rule_ref<>OLD.purpose_rule_ref OR NEW.legal_basis_rule_ref<>OLD.legal_basis_rule_ref OR
    NEW.retention_rule_ref<>OLD.retention_rule_ref OR NEW.valid_from_utc<>OLD.valid_from_utc OR
    NEW.valid_until_utc<>OLD.valid_until_utc OR OLD.withdrawn_at_utc IS NOT NULL OR
    NEW.withdrawn_at_utc IS NULL OR NEW.withdrawn_at_utc>UTC_TIMESTAMP(6)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 policy version immutable except one-way withdrawal'; END IF;
END$$
CREATE TRIGGER trg_c06_prp_no_delete BEFORE DELETE ON c06_privacy_review_policy FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 policy history immutable'; END$$

CREATE TRIGGER trg_c06_prb_insert BEFORE INSERT ON c06_privacy_review_basis FOR EACH ROW
BEGIN
 IF NEW.evaluated_at_utc>UTC_TIMESTAMP(6) OR EXISTS(
    SELECT 1 FROM c06_privacy_review_basis b WHERE b.tenant_id=NEW.tenant_id
      AND b.request_id=NEW.request_id AND b.revision>=NEW.revision)
 OR NOT EXISTS(
    SELECT 1 FROM c06_privacy_request q
    JOIN c06_privacy_review_policy p ON p.tenant_id=q.tenant_id AND p.right_code=q.right_code
      AND p.category_code=q.category_code AND p.policy_id=NEW.policy_id AND p.revision=NEW.policy_revision
    WHERE q.tenant_id=NEW.tenant_id AND q.request_id=NEW.request_id AND q.identity_state='mfa-verified'
      AND q.submitted_at_utc<=NEW.evaluated_at_utc AND p.withdrawn_at_utc IS NULL
      AND p.valid_from_utc<=NEW.evaluated_at_utc AND p.valid_until_utc>UTC_TIMESTAMP(6)
      AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_policy latest
        WHERE latest.tenant_id=p.tenant_id AND latest.right_code=p.right_code
          AND latest.category_code=p.category_code AND latest.revision>p.revision))
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 assessment basis scope or policy denied'; END IF;
END$$
CREATE TRIGGER trg_c06_prb_no_update BEFORE UPDATE ON c06_privacy_review_basis FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 assessment basis immutable'; END$$
CREATE TRIGGER trg_c06_prb_no_delete BEFORE DELETE ON c06_privacy_review_basis FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 assessment basis history immutable'; END$$

CREATE TRIGGER trg_c06_pra_insert BEFORE INSERT ON c06_privacy_review_authority FOR EACH ROW
BEGIN
 IF NEW.revoked_at_utc IS NOT NULL OR EXISTS(
    SELECT 1 FROM c06_privacy_review_authority a WHERE a.tenant_id=NEW.tenant_id
      AND a.request_id=NEW.request_id AND a.reviewer_account_id=NEW.reviewer_account_id AND a.revision>=NEW.revision)
 OR NOT EXISTS(
    SELECT 1 FROM c06_privacy_request q
    JOIN c05_identity_membership m ON m.tenant_id=q.tenant_id AND m.membership_id=NEW.reviewer_membership_id
      AND m.account_id=NEW.reviewer_account_id
    JOIN c05_identity_account a ON a.account_id=m.account_id
    WHERE q.tenant_id=NEW.tenant_id AND q.request_id=NEW.request_id AND q.account_id<>NEW.reviewer_account_id
      AND m.membership_state=1 AND m.approval_revision=NEW.membership_revision
      AND m.granted_at_utc<=UTC_TIMESTAMP(6) AND m.expires_at_utc>=NEW.valid_until_utc
      AND a.account_state=1 AND a.security_revision=NEW.account_revision AND a.mailbox_verified_at_utc IS NOT NULL
      AND NEW.valid_until_utc>UTC_TIMESTAMP(6))
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 reviewer exact authority denied'; END IF;
END$$
CREATE TRIGGER trg_c06_pra_revoke BEFORE UPDATE ON c06_privacy_review_authority FOR EACH ROW
BEGIN
 IF NEW.tenant_id<>OLD.tenant_id OR NEW.request_id<>OLD.request_id OR NEW.authority_id<>OLD.authority_id OR
    NEW.revision<>OLD.revision OR NEW.reviewer_account_id<>OLD.reviewer_account_id OR
    NEW.reviewer_membership_id<>OLD.reviewer_membership_id OR NEW.account_revision<>OLD.account_revision OR
    NEW.membership_revision<>OLD.membership_revision OR NEW.authority_ref<>OLD.authority_ref OR
    NEW.may_assess<>OLD.may_assess OR NEW.may_attest<>OLD.may_attest OR
    NEW.valid_from_utc<>OLD.valid_from_utc OR NEW.valid_until_utc<>OLD.valid_until_utc OR
    OLD.revoked_at_utc IS NOT NULL OR NEW.revoked_at_utc IS NULL OR NEW.revoked_at_utc>UTC_TIMESTAMP(6)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 reviewer authority immutable except one-way revocation'; END IF;
END$$
CREATE TRIGGER trg_c06_pra_no_delete BEFORE DELETE ON c06_privacy_review_authority FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 reviewer authority history immutable'; END$$

CREATE TRIGGER trg_c06_pre_insert BEFORE INSERT ON c06_privacy_review_event FOR EACH ROW
BEGIN
 -- The future runtime must lock the exact request before resolving evidence,
 -- consume its own operation-bound proof, and commit audit with this append.
 -- These joins independently reject structural inconsistencies, not fake MFA.
 IF NEW.recorded_at_utc>UTC_TIMESTAMP(6) OR NOT EXISTS(
    SELECT 1 FROM c06_privacy_request q
    JOIN c06_privacy_review_basis b ON b.tenant_id=q.tenant_id AND b.request_id=q.request_id
      AND b.basis_id=NEW.basis_id AND b.revision=NEW.basis_revision
    JOIN c06_privacy_review_policy p ON p.tenant_id=b.tenant_id AND p.policy_id=b.policy_id
      AND p.revision=b.policy_revision AND p.right_code=q.right_code AND p.category_code=q.category_code
    JOIN c06_privacy_review_authority r ON r.tenant_id=q.tenant_id AND r.request_id=q.request_id
      AND r.authority_id=NEW.authority_id AND r.revision=NEW.authority_revision
    JOIN c05_identity_membership m ON m.tenant_id=r.tenant_id AND m.membership_id=r.reviewer_membership_id
      AND m.account_id=r.reviewer_account_id
    JOIN c05_identity_account a ON a.account_id=m.account_id
    WHERE q.tenant_id=NEW.tenant_id AND q.request_id=NEW.request_id AND q.identity_state='mfa-verified'
      AND q.account_id<>r.reviewer_account_id AND q.submitted_at_utc<=b.evaluated_at_utc
      AND b.evaluated_at_utc<=NEW.recorded_at_utc AND p.policy_id=NEW.policy_id AND p.revision=NEW.policy_revision
      AND p.withdrawn_at_utc IS NULL AND p.valid_from_utc<=NEW.recorded_at_utc AND p.valid_until_utc>UTC_TIMESTAMP(6)
      AND r.reviewer_account_id=NEW.reviewer_account_id AND r.reviewer_membership_id=NEW.reviewer_membership_id
      AND r.account_revision=NEW.account_revision AND r.membership_revision=NEW.membership_revision
      AND r.revoked_at_utc IS NULL AND r.valid_from_utc<=NEW.recorded_at_utc AND r.valid_until_utc>UTC_TIMESTAMP(6)
      AND ((NEW.command_code=1 AND r.may_assess=1) OR (NEW.command_code=2 AND r.may_attest=1))
      AND m.membership_state=1 AND m.approval_revision=r.membership_revision
      AND m.granted_at_utc<=NEW.recorded_at_utc AND m.expires_at_utc>UTC_TIMESTAMP(6)
      AND a.account_state=1 AND a.security_revision=r.account_revision AND a.mailbox_verified_at_utc IS NOT NULL
      AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_basis nb
        WHERE nb.tenant_id=b.tenant_id AND nb.request_id=b.request_id AND nb.revision>b.revision)
      AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_policy np WHERE np.tenant_id=p.tenant_id
        AND np.right_code=p.right_code AND np.category_code=p.category_code AND np.revision>p.revision)
      AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_authority nr WHERE nr.tenant_id=r.tenant_id
        AND nr.request_id=r.request_id AND nr.reviewer_account_id=r.reviewer_account_id AND nr.revision>r.revision)
      AND NEW.outcome_code=CASE
        WHEN b.identity_ref IS NULL OR b.purpose_ref IS NULL OR b.legal_ref IS NULL OR b.retention_ref IS NULL OR
          b.hold_ref IS NULL OR b.applicability=0 OR b.retention_state=0 OR b.hold_state=0 THEN 1
        WHEN q.right_code='erase' AND (b.hold_state=2 OR b.retention_state=3 OR
          (b.retention_state=2 AND b.retain_until_utc>UTC_TIMESTAMP(6))) THEN 2
        WHEN b.applicability=2 THEN 3 ELSE 4 END)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 review evidence or authority denied'; END IF;

 IF NEW.revision>1 AND NOT EXISTS(
    SELECT 1 FROM c06_privacy_review_event prev
    JOIN c06_privacy_review_basis b ON b.tenant_id=NEW.tenant_id AND b.request_id=NEW.request_id
      AND b.revision=NEW.basis_revision AND b.basis_id=NEW.basis_id
    WHERE prev.tenant_id=NEW.tenant_id AND prev.request_id=NEW.request_id
      AND prev.revision=NEW.previous_revision AND prev.event_id=NEW.previous_event_id
      AND prev.recorded_at_utc<=NEW.recorded_at_utc
      AND ((NEW.command_code=1 AND b.revision>prev.basis_revision AND b.basis_id<>prev.basis_id
             AND b.evaluated_at_utc>=prev.recorded_at_utc)
        OR (NEW.command_code=2 AND prev.command_code=1 AND prev.reviewer_account_id<>NEW.reviewer_account_id
             AND prev.reviewer_membership_id<>NEW.reviewer_membership_id AND prev.authority_id<>NEW.authority_id
             AND prev.basis_revision=NEW.basis_revision AND prev.basis_id=NEW.basis_id
             AND prev.policy_id=NEW.policy_id AND prev.policy_revision=NEW.policy_revision
             AND prev.outcome_code=NEW.outcome_code AND EXISTS(
               SELECT 1 FROM c06_privacy_review_authority pa
               JOIN c05_identity_membership pm ON pm.tenant_id=pa.tenant_id AND pm.membership_id=pa.reviewer_membership_id
                 AND pm.account_id=pa.reviewer_account_id
               JOIN c05_identity_account ac ON ac.account_id=pm.account_id
               WHERE pa.tenant_id=prev.tenant_id AND pa.request_id=prev.request_id
                 AND pa.authority_id=prev.authority_id AND pa.revision=prev.authority_revision
                 AND pa.reviewer_account_id=prev.reviewer_account_id AND pa.reviewer_membership_id=prev.reviewer_membership_id
                 AND pa.account_revision=prev.account_revision AND pa.membership_revision=prev.membership_revision
                 AND pa.may_assess=1 AND pa.revoked_at_utc IS NULL
                 AND pa.valid_from_utc<=prev.recorded_at_utc AND prev.recorded_at_utc<pa.valid_until_utc
                 AND pa.valid_from_utc<=NEW.recorded_at_utc AND pa.valid_until_utc>UTC_TIMESTAMP(6)
                 AND pm.membership_state=1 AND pm.approval_revision=pa.membership_revision
                 AND pm.granted_at_utc<=NEW.recorded_at_utc AND pm.expires_at_utc>UTC_TIMESTAMP(6)
                 AND ac.account_state=1 AND ac.security_revision=pa.account_revision AND ac.mailbox_verified_at_utc IS NOT NULL
                 AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_authority newer
                   WHERE newer.tenant_id=pa.tenant_id AND newer.request_id=pa.request_id
                     AND newer.reviewer_account_id=pa.reviewer_account_id AND newer.revision>pa.revision)))))
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 review predecessor or independence denied'; END IF;
END$$
CREATE TRIGGER trg_c06_pre_no_update BEFORE UPDATE ON c06_privacy_review_event FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 review event immutable'; END$$
CREATE TRIGGER trg_c06_pre_no_delete BEFORE DELETE ON c06_privacy_review_event FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 review event history immutable'; END$$
DELIMITER ;

-- No seed, GRANT or access to underlying records. An event is an assessed
-- recommendation/attestation only; no response, export or disposal is executed.

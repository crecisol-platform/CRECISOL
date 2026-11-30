-- Isolated C06-11 source metadata for a future resolution writer.
-- No data payload, recipient address, credentials, legal rule seeds, runtime
-- grants, resolution event, publication, category mutation or TOTP bypass.
-- Apply after 031. Only an independently trusted source can provision these
-- references. Structural integrity never proves the external evidence.
CREATE TABLE c06_privacy_resolution_recipient (
 tenant_id BINARY(16) NOT NULL,
 request_id BINARY(16) NOT NULL,
 recipient_id BINARY(16) NOT NULL,
 revision BIGINT NOT NULL,
 subject_account_id BINARY(16) NOT NULL,
 verification_ref BINARY(16) NOT NULL,
 valid_from_utc DATETIME(6) NOT NULL,
 valid_until_utc DATETIME(6) NOT NULL,
 withdrawn_at_utc DATETIME(6) NULL,
 PRIMARY KEY(tenant_id,request_id,revision),
 UNIQUE KEY uq_c06_prr_id(tenant_id,recipient_id,revision),
 CONSTRAINT fk_c06_prr_request FOREIGN KEY(tenant_id,request_id) REFERENCES c06_privacy_request(tenant_id,request_id),
 CONSTRAINT fk_c06_prr_subject FOREIGN KEY(subject_account_id) REFERENCES c05_identity_account(account_id),
 CONSTRAINT ck_c06_prr_refs CHECK(revision>0 AND recipient_id<>UNHEX(REPEAT('00',16)) AND verification_ref<>UNHEX(REPEAT('00',16))),
 CONSTRAINT ck_c06_prr_window CHECK(valid_until_utc>valid_from_utc)
) ENGINE=InnoDB;

CREATE TABLE c06_privacy_resolution_target (
 tenant_id BINARY(16) NOT NULL,
 request_id BINARY(16) NOT NULL,
 target_id BINARY(16) NOT NULL,
 revision BIGINT NOT NULL,
 subject_account_id BINARY(16) NOT NULL,
 handler_id BINARY(16) NOT NULL,
 handler_revision BIGINT NOT NULL,
 verification_ref BINARY(16) NOT NULL,
 protected_records_excluded TINYINT UNSIGNED NOT NULL,
 verified_at_utc DATETIME(6) NOT NULL,
 withdrawn_at_utc DATETIME(6) NULL,
 PRIMARY KEY(tenant_id,request_id,revision),
 UNIQUE KEY uq_c06_prt_id(tenant_id,target_id,revision),
 UNIQUE KEY uq_c06_prt_exact(tenant_id,request_id,revision,target_id),
 CONSTRAINT fk_c06_prt_request FOREIGN KEY(tenant_id,request_id) REFERENCES c06_privacy_request(tenant_id,request_id),
 CONSTRAINT fk_c06_prt_subject FOREIGN KEY(subject_account_id) REFERENCES c05_identity_account(account_id),
 CONSTRAINT ck_c06_prt_refs CHECK(revision>0 AND handler_revision>0 AND target_id<>UNHEX(REPEAT('00',16)) AND handler_id<>UNHEX(REPEAT('00',16)) AND verification_ref<>UNHEX(REPEAT('00',16))),
 CONSTRAINT ck_c06_prt_protected CHECK(protected_records_excluded=1)
) ENGINE=InnoDB;

CREATE TABLE c06_privacy_resolution_plan (
 tenant_id BINARY(16) NOT NULL,
 request_id BINARY(16) NOT NULL,
 plan_id BINARY(16) NOT NULL,
 revision BIGINT NOT NULL,
 attestation_id BINARY(16) NOT NULL,
 attestation_revision BIGINT NOT NULL,
 policy_id BINARY(16) NOT NULL,
 policy_revision BIGINT NOT NULL,
 basis_id BINARY(16) NOT NULL,
 basis_revision BIGINT NOT NULL,
 response_template_id BINARY(16) NOT NULL,
 response_template_revision BIGINT NOT NULL,
 handler_id BINARY(16) NULL,
 handler_revision BIGINT NULL,
 target_id BINARY(16) NULL,
 target_revision BIGINT NULL,
 effect_code TINYINT UNSIGNED NOT NULL,
 approval_ref BINARY(16) NOT NULL,
 protected_records_excluded TINYINT UNSIGNED NOT NULL,
 valid_from_utc DATETIME(6) NOT NULL,
 valid_until_utc DATETIME(6) NOT NULL,
 withdrawn_at_utc DATETIME(6) NULL,
 PRIMARY KEY(tenant_id,request_id,revision),
 UNIQUE KEY uq_c06_prl_id(tenant_id,plan_id,revision),
 UNIQUE KEY uq_c06_prl_exact(tenant_id,request_id,revision,plan_id),
 CONSTRAINT fk_c06_prl_attestation FOREIGN KEY(tenant_id,request_id,attestation_revision,attestation_id)
   REFERENCES c06_privacy_review_event(tenant_id,request_id,revision,event_id),
 CONSTRAINT fk_c06_prl_provenance FOREIGN KEY(tenant_id,request_id,attestation_revision)
   REFERENCES c06_privacy_review_provenance(tenant_id,request_id,event_revision),
 CONSTRAINT fk_c06_prl_policy FOREIGN KEY(tenant_id,policy_id,policy_revision)
   REFERENCES c06_privacy_review_policy(tenant_id,policy_id,revision),
 CONSTRAINT fk_c06_prl_basis FOREIGN KEY(tenant_id,request_id,basis_revision,basis_id)
   REFERENCES c06_privacy_review_basis(tenant_id,request_id,revision,basis_id),
 CONSTRAINT fk_c06_prl_target FOREIGN KEY(tenant_id,request_id,target_revision,target_id)
   REFERENCES c06_privacy_resolution_target(tenant_id,request_id,revision,target_id),
 CONSTRAINT ck_c06_prl_refs CHECK(revision>0 AND attestation_revision>1 AND policy_revision>0 AND basis_revision>0
   AND response_template_revision>0 AND plan_id<>UNHEX(REPEAT('00',16)) AND response_template_id<>UNHEX(REPEAT('00',16)) AND approval_ref<>UNHEX(REPEAT('00',16))),
 CONSTRAINT ck_c06_prl_effect CHECK(effect_code IN(1,2,3,4,5) AND
   ((effect_code=1 AND handler_id IS NULL AND handler_revision IS NULL AND target_id IS NULL AND target_revision IS NULL)
   OR (effect_code<>1 AND handler_id IS NOT NULL AND handler_revision IS NOT NULL AND handler_revision>0
       AND target_id IS NOT NULL AND target_revision IS NOT NULL AND target_revision>0
       AND handler_id<>UNHEX(REPEAT('00',16)) AND target_id<>UNHEX(REPEAT('00',16))))),
 CONSTRAINT ck_c06_prl_protected CHECK(protected_records_excluded=1),
 CONSTRAINT ck_c06_prl_window CHECK(valid_until_utc>valid_from_utc)
) ENGINE=InnoDB;

CREATE TABLE c06_privacy_resolution_authority (
 tenant_id BINARY(16) NOT NULL,
 request_id BINARY(16) NOT NULL,
 authority_id BINARY(16) NOT NULL,
 revision BIGINT NOT NULL,
 resolver_account_id BINARY(16) NOT NULL,
 resolver_membership_id BINARY(16) NOT NULL,
 account_revision BIGINT NOT NULL,
 membership_revision BIGINT NOT NULL,
 approval_ref BINARY(16) NOT NULL,
 effect_code TINYINT UNSIGNED NOT NULL,
 valid_from_utc DATETIME(6) NOT NULL,
 valid_until_utc DATETIME(6) NOT NULL,
 revoked_at_utc DATETIME(6) NULL,
 PRIMARY KEY(tenant_id,authority_id,revision),
 UNIQUE KEY uq_c06_pru_version(tenant_id,request_id,resolver_account_id,revision),
 CONSTRAINT fk_c06_pru_request FOREIGN KEY(tenant_id,request_id) REFERENCES c06_privacy_request(tenant_id,request_id),
 CONSTRAINT fk_c06_pru_account FOREIGN KEY(resolver_account_id) REFERENCES c05_identity_account(account_id),
 CONSTRAINT fk_c06_pru_member FOREIGN KEY(tenant_id,resolver_membership_id)
   REFERENCES c05_identity_membership(tenant_id,membership_id),
 CONSTRAINT ck_c06_pru_refs CHECK(revision>0 AND account_revision>0 AND membership_revision>0
   AND authority_id<>UNHEX(REPEAT('00',16)) AND approval_ref<>UNHEX(REPEAT('00',16))),
 CONSTRAINT ck_c06_pru_effect CHECK(effect_code IN(1,2,3,4,5)),
 CONSTRAINT ck_c06_pru_window CHECK(valid_until_utc>valid_from_utc)
) ENGINE=InnoDB;

DELIMITER $$
CREATE TRIGGER trg_c06_prr_insert BEFORE INSERT ON c06_privacy_resolution_recipient FOR EACH ROW
BEGIN
 IF NEW.withdrawn_at_utc IS NOT NULL OR NEW.valid_from_utc>UTC_TIMESTAMP(6)
 OR NEW.valid_until_utc<=UTC_TIMESTAMP(6)
 OR EXISTS(SELECT 1 FROM c06_privacy_resolution_recipient r WHERE r.tenant_id=NEW.tenant_id
   AND r.request_id=NEW.request_id AND r.revision>=NEW.revision)
 OR NOT EXISTS(SELECT 1 FROM c06_privacy_request q
   WHERE q.tenant_id=NEW.tenant_id AND q.request_id=NEW.request_id AND q.account_id=NEW.subject_account_id
     AND q.identity_state='mfa-verified' AND q.submitted_at_utc<=NEW.valid_from_utc)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 resolution recipient scope or version denied'; END IF;
END$$

CREATE TRIGGER trg_c06_prt_insert BEFORE INSERT ON c06_privacy_resolution_target FOR EACH ROW
BEGIN
 IF NEW.withdrawn_at_utc IS NOT NULL OR NEW.verified_at_utc>UTC_TIMESTAMP(6)
 OR EXISTS(SELECT 1 FROM c06_privacy_resolution_target t WHERE t.tenant_id=NEW.tenant_id
   AND t.request_id=NEW.request_id AND t.revision>=NEW.revision)
 OR NOT EXISTS(SELECT 1 FROM c06_privacy_request q
   WHERE q.tenant_id=NEW.tenant_id AND q.request_id=NEW.request_id AND q.account_id=NEW.subject_account_id
     AND q.identity_state='mfa-verified' AND q.submitted_at_utc<=NEW.verified_at_utc)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 resolution target scope or version denied'; END IF;
END$$

CREATE TRIGGER trg_c06_prl_insert BEFORE INSERT ON c06_privacy_resolution_plan FOR EACH ROW
BEGIN
 IF NEW.withdrawn_at_utc IS NOT NULL OR NEW.valid_from_utc>UTC_TIMESTAMP(6) OR NEW.valid_until_utc<=UTC_TIMESTAMP(6)
 OR EXISTS(SELECT 1 FROM c06_privacy_resolution_plan v WHERE v.tenant_id=NEW.tenant_id
   AND v.request_id=NEW.request_id AND v.revision>=NEW.revision)
 OR NOT EXISTS(
   SELECT 1 FROM c06_privacy_request q
   JOIN c06_privacy_review_event t ON t.tenant_id=q.tenant_id AND t.request_id=q.request_id
     AND t.event_id=NEW.attestation_id AND t.revision=NEW.attestation_revision AND t.command_code=2
   JOIN c06_privacy_review_provenance tp ON tp.tenant_id=t.tenant_id AND tp.request_id=t.request_id
     AND tp.event_revision=t.revision AND tp.event_id=t.event_id
   JOIN c06_privacy_review_event a ON a.tenant_id=t.tenant_id AND a.request_id=t.request_id
     AND a.revision=t.previous_revision AND a.event_id=t.previous_event_id AND a.command_code=1
   JOIN c06_privacy_review_provenance ap ON ap.tenant_id=a.tenant_id AND ap.request_id=a.request_id
     AND ap.event_revision=a.revision AND ap.event_id=a.event_id
   JOIN c06_privacy_review_basis b ON b.tenant_id=q.tenant_id AND b.request_id=q.request_id
     AND b.basis_id=NEW.basis_id AND b.revision=NEW.basis_revision
   JOIN c06_privacy_review_policy p ON p.tenant_id=b.tenant_id AND p.policy_id=b.policy_id
     AND p.revision=b.policy_revision AND p.right_code=q.right_code AND p.category_code=q.category_code
   WHERE q.tenant_id=NEW.tenant_id AND q.request_id=NEW.request_id AND q.identity_state='mfa-verified'
     AND t.recorded_at_utc<=NEW.valid_from_utc AND a.reviewer_account_id<>t.reviewer_account_id
     AND a.reviewer_membership_id<>t.reviewer_membership_id AND a.outcome_code=t.outcome_code
     AND a.basis_id=b.basis_id AND t.basis_id=b.basis_id AND a.basis_revision=b.revision AND t.basis_revision=b.revision
     AND a.policy_id=p.policy_id AND t.policy_id=p.policy_id AND a.policy_revision=p.revision AND t.policy_revision=p.revision
     AND p.policy_id=NEW.policy_id AND p.revision=NEW.policy_revision AND p.withdrawn_at_utc IS NULL
     AND p.valid_from_utc<=NEW.valid_from_utc AND p.valid_until_utc>=NEW.valid_until_utc
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_event ne WHERE ne.tenant_id=t.tenant_id
       AND ne.request_id=t.request_id AND ne.revision>t.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_basis nb WHERE nb.tenant_id=b.tenant_id
       AND nb.request_id=b.request_id AND nb.revision>b.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_policy np WHERE np.tenant_id=p.tenant_id
       AND np.right_code=p.right_code AND np.category_code=p.category_code AND np.revision>p.revision)
     AND t.outcome_code=CASE
       WHEN b.identity_ref IS NULL OR b.purpose_ref IS NULL OR b.legal_ref IS NULL OR b.retention_ref IS NULL OR
         b.hold_ref IS NULL OR b.applicability=0 OR b.retention_state=0 OR b.hold_state=0 THEN 1
       WHEN q.right_code='erase' AND (b.hold_state=2 OR b.retention_state=3 OR
         (b.retention_state=2 AND b.retain_until_utc>UTC_TIMESTAMP(6))) THEN 2
       WHEN b.applicability=2 THEN 3 ELSE 4 END
     AND NEW.effect_code=CASE WHEN t.outcome_code<>4 THEN 1
       WHEN q.right_code='access' THEN 2 WHEN q.right_code='rectify' THEN 3
       WHEN q.right_code='erase' THEN 4 WHEN q.right_code='object' THEN 5 ELSE 0 END
     AND (NEW.effect_code=1 OR EXISTS(SELECT 1 FROM c06_privacy_resolution_target x
       WHERE x.tenant_id=q.tenant_id AND x.request_id=q.request_id AND x.subject_account_id=q.account_id
         AND x.target_id=NEW.target_id AND x.revision=NEW.target_revision AND x.handler_id=NEW.handler_id
         AND x.handler_revision=NEW.handler_revision AND x.withdrawn_at_utc IS NULL
         AND x.verified_at_utc<=NEW.valid_from_utc AND x.protected_records_excluded=1
         AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_target nx WHERE nx.tenant_id=x.tenant_id
           AND nx.request_id=x.request_id AND nx.revision>x.revision)))
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_event e
       WHERE e.tenant_id=q.tenant_id AND e.request_id=q.request_id AND e.revision IN(a.revision,t.revision)
         AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_authority r
           JOIN c05_identity_membership m ON m.tenant_id=r.tenant_id AND m.membership_id=r.reviewer_membership_id
             AND m.account_id=r.reviewer_account_id
           JOIN c05_identity_account ac ON ac.account_id=r.reviewer_account_id
           WHERE r.tenant_id=e.tenant_id AND r.request_id=e.request_id AND r.authority_id=e.authority_id
             AND r.revision=e.authority_revision AND r.reviewer_account_id=e.reviewer_account_id
             AND r.reviewer_membership_id=e.reviewer_membership_id AND r.account_revision=e.account_revision
             AND r.membership_revision=e.membership_revision AND r.revoked_at_utc IS NULL
             AND r.valid_from_utc<=e.recorded_at_utc AND r.valid_until_utc>UTC_TIMESTAMP(6)
             AND ((e.command_code=1 AND r.may_assess=1) OR (e.command_code=2 AND r.may_attest=1))
             AND m.membership_state=1 AND m.approval_revision=r.membership_revision
             AND m.granted_at_utc<=UTC_TIMESTAMP(6) AND m.expires_at_utc>UTC_TIMESTAMP(6)
             AND ac.account_state=1 AND ac.security_revision=r.account_revision AND ac.mailbox_verified_at_utc IS NOT NULL
             AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_authority nr WHERE nr.tenant_id=r.tenant_id
               AND nr.request_id=r.request_id AND nr.reviewer_account_id=r.reviewer_account_id AND nr.revision>r.revision))))
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 resolution plan lacks current proven review or exact target'; END IF;
END$$

CREATE TRIGGER trg_c06_pru_insert BEFORE INSERT ON c06_privacy_resolution_authority FOR EACH ROW
BEGIN
 IF NEW.revoked_at_utc IS NOT NULL OR NEW.valid_from_utc>UTC_TIMESTAMP(6) OR NEW.valid_until_utc<=UTC_TIMESTAMP(6)
 OR EXISTS(SELECT 1 FROM c06_privacy_resolution_authority u WHERE u.tenant_id=NEW.tenant_id
   AND u.request_id=NEW.request_id AND u.resolver_account_id=NEW.resolver_account_id AND u.revision>=NEW.revision)
 OR NOT EXISTS(SELECT 1 FROM c06_privacy_request q
   JOIN c05_identity_membership m ON m.tenant_id=q.tenant_id AND m.membership_id=NEW.resolver_membership_id
     AND m.account_id=NEW.resolver_account_id
   JOIN c05_identity_account ac ON ac.account_id=m.account_id
   JOIN c06_privacy_resolution_plan p ON p.tenant_id=q.tenant_id AND p.request_id=q.request_id
     AND p.effect_code=NEW.effect_code AND p.withdrawn_at_utc IS NULL
   JOIN c06_privacy_review_event t ON t.tenant_id=p.tenant_id AND t.request_id=p.request_id
     AND t.revision=p.attestation_revision AND t.event_id=p.attestation_id
   JOIN c06_privacy_review_event a ON a.tenant_id=t.tenant_id AND a.request_id=t.request_id
     AND a.revision=t.previous_revision AND a.event_id=t.previous_event_id
   JOIN c06_privacy_review_basis b ON b.tenant_id=q.tenant_id AND b.request_id=q.request_id
     AND b.basis_id=p.basis_id AND b.revision=p.basis_revision
   JOIN c06_privacy_review_policy pol ON pol.tenant_id=b.tenant_id AND pol.policy_id=b.policy_id
     AND pol.revision=b.policy_revision AND pol.policy_id=p.policy_id AND pol.revision=p.policy_revision
     AND pol.right_code=q.right_code AND pol.category_code=q.category_code
   JOIN c06_privacy_resolution_recipient rcp ON rcp.tenant_id=q.tenant_id AND rcp.request_id=q.request_id
     AND rcp.subject_account_id=q.account_id AND rcp.withdrawn_at_utc IS NULL
   WHERE q.tenant_id=NEW.tenant_id AND q.request_id=NEW.request_id AND q.account_id<>NEW.resolver_account_id
     AND NEW.resolver_account_id NOT IN(a.reviewer_account_id,t.reviewer_account_id)
     AND NEW.resolver_membership_id NOT IN(a.reviewer_membership_id,t.reviewer_membership_id)
     AND m.membership_state=1 AND m.approval_revision=NEW.membership_revision AND m.granted_at_utc<=UTC_TIMESTAMP(6)
     AND m.expires_at_utc>=NEW.valid_until_utc AND ac.account_state=1
     AND ac.security_revision=NEW.account_revision AND ac.mailbox_verified_at_utc IS NOT NULL
     AND p.valid_from_utc<=NEW.valid_from_utc AND p.valid_until_utc>=NEW.valid_until_utc
     AND pol.withdrawn_at_utc IS NULL AND pol.valid_from_utc<=NEW.valid_from_utc
     AND pol.valid_until_utc>=NEW.valid_until_utc
     AND rcp.valid_from_utc<=NEW.valid_from_utc AND rcp.valid_until_utc>=NEW.valid_until_utc
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_recipient nc WHERE nc.tenant_id=rcp.tenant_id
       AND nc.request_id=rcp.request_id AND nc.revision>rcp.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_basis nb WHERE nb.tenant_id=b.tenant_id
       AND nb.request_id=b.request_id AND nb.revision>b.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_policy npo WHERE npo.tenant_id=pol.tenant_id
       AND npo.right_code=pol.right_code AND npo.category_code=pol.category_code AND npo.revision>pol.revision)
     AND (p.effect_code=1 OR EXISTS(SELECT 1 FROM c06_privacy_resolution_target x
       WHERE x.tenant_id=p.tenant_id AND x.request_id=p.request_id AND x.target_id=p.target_id
         AND x.revision=p.target_revision AND x.subject_account_id=q.account_id
         AND x.handler_id=p.handler_id AND x.handler_revision=p.handler_revision
         AND x.withdrawn_at_utc IS NULL AND x.protected_records_excluded=1
         AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_target nx WHERE nx.tenant_id=x.tenant_id
           AND nx.request_id=x.request_id AND nx.revision>x.revision)))
     AND t.outcome_code=CASE
       WHEN b.identity_ref IS NULL OR b.purpose_ref IS NULL OR b.legal_ref IS NULL OR b.retention_ref IS NULL OR
         b.hold_ref IS NULL OR b.applicability=0 OR b.retention_state=0 OR b.hold_state=0 THEN 1
       WHEN q.right_code='erase' AND (b.hold_state=2 OR b.retention_state=3 OR
         (b.retention_state=2 AND b.retain_until_utc>UTC_TIMESTAMP(6))) THEN 2
       WHEN b.applicability=2 THEN 3 ELSE 4 END
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_event e
       WHERE e.tenant_id=q.tenant_id AND e.request_id=q.request_id AND e.revision IN(a.revision,t.revision)
         AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_authority r
           JOIN c05_identity_membership rm ON rm.tenant_id=r.tenant_id AND rm.membership_id=r.reviewer_membership_id
             AND rm.account_id=r.reviewer_account_id
           JOIN c05_identity_account ra ON ra.account_id=r.reviewer_account_id
           WHERE r.tenant_id=e.tenant_id AND r.request_id=e.request_id AND r.authority_id=e.authority_id
             AND r.revision=e.authority_revision AND r.reviewer_account_id=e.reviewer_account_id
             AND r.reviewer_membership_id=e.reviewer_membership_id AND r.account_revision=e.account_revision
             AND r.membership_revision=e.membership_revision AND r.revoked_at_utc IS NULL
             AND r.valid_from_utc<=e.recorded_at_utc AND r.valid_until_utc>UTC_TIMESTAMP(6)
             AND ((e.command_code=1 AND r.may_assess=1) OR (e.command_code=2 AND r.may_attest=1))
             AND rm.membership_state=1 AND rm.approval_revision=r.membership_revision
             AND rm.granted_at_utc<=UTC_TIMESTAMP(6) AND rm.expires_at_utc>UTC_TIMESTAMP(6)
             AND ra.account_state=1 AND ra.security_revision=r.account_revision AND ra.mailbox_verified_at_utc IS NOT NULL
             AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_authority nr WHERE nr.tenant_id=r.tenant_id
               AND nr.request_id=r.request_id AND nr.reviewer_account_id=r.reviewer_account_id AND nr.revision>r.revision)))
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_plan np WHERE np.tenant_id=p.tenant_id
       AND np.request_id=p.request_id AND np.revision>p.revision)
     AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_event ne WHERE ne.tenant_id=t.tenant_id
       AND ne.request_id=t.request_id AND ne.revision>t.revision))
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 independent resolution authority denied'; END IF;
END$$

CREATE TRIGGER trg_c06_prr_withdraw BEFORE UPDATE ON c06_privacy_resolution_recipient FOR EACH ROW
BEGIN
 IF NOT(NEW.tenant_id<=>OLD.tenant_id)
 OR NOT(NEW.request_id<=>OLD.request_id)
 OR NOT(NEW.recipient_id<=>OLD.recipient_id)
 OR NOT(NEW.revision<=>OLD.revision)
 OR NOT(NEW.subject_account_id<=>OLD.subject_account_id)
 OR NOT(NEW.verification_ref<=>OLD.verification_ref)
 OR NOT(NEW.valid_from_utc<=>OLD.valid_from_utc)
 OR NOT(NEW.valid_until_utc<=>OLD.valid_until_utc)
 OR OLD.withdrawn_at_utc IS NOT NULL OR NEW.withdrawn_at_utc IS NULL OR NEW.withdrawn_at_utc>UTC_TIMESTAMP(6)
 OR NEW.withdrawn_at_utc<OLD.valid_from_utc
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 resolution recipient immutable except one-way withdrawal'; END IF;
END$$
CREATE TRIGGER trg_c06_prr_no_delete BEFORE DELETE ON c06_privacy_resolution_recipient FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 resolution recipient history immutable'; END$$

CREATE TRIGGER trg_c06_prt_withdraw BEFORE UPDATE ON c06_privacy_resolution_target FOR EACH ROW
BEGIN
 IF NOT(NEW.tenant_id<=>OLD.tenant_id)
 OR NOT(NEW.request_id<=>OLD.request_id)
 OR NOT(NEW.target_id<=>OLD.target_id)
 OR NOT(NEW.revision<=>OLD.revision)
 OR NOT(NEW.subject_account_id<=>OLD.subject_account_id)
 OR NOT(NEW.handler_id<=>OLD.handler_id)
 OR NOT(NEW.handler_revision<=>OLD.handler_revision)
 OR NOT(NEW.verification_ref<=>OLD.verification_ref)
 OR NOT(NEW.protected_records_excluded<=>OLD.protected_records_excluded)
 OR NOT(NEW.verified_at_utc<=>OLD.verified_at_utc)
 OR OLD.withdrawn_at_utc IS NOT NULL OR NEW.withdrawn_at_utc IS NULL OR NEW.withdrawn_at_utc>UTC_TIMESTAMP(6)
 OR NEW.withdrawn_at_utc<OLD.verified_at_utc
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 resolution target immutable except one-way withdrawal'; END IF;
END$$
CREATE TRIGGER trg_c06_prt_no_delete BEFORE DELETE ON c06_privacy_resolution_target FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 resolution target history immutable'; END$$

CREATE TRIGGER trg_c06_prl_withdraw BEFORE UPDATE ON c06_privacy_resolution_plan FOR EACH ROW
BEGIN
 IF NOT(NEW.tenant_id<=>OLD.tenant_id)
 OR NOT(NEW.request_id<=>OLD.request_id)
 OR NOT(NEW.plan_id<=>OLD.plan_id)
 OR NOT(NEW.revision<=>OLD.revision)
 OR NOT(NEW.attestation_id<=>OLD.attestation_id)
 OR NOT(NEW.attestation_revision<=>OLD.attestation_revision)
 OR NOT(NEW.policy_id<=>OLD.policy_id)
 OR NOT(NEW.policy_revision<=>OLD.policy_revision)
 OR NOT(NEW.basis_id<=>OLD.basis_id)
 OR NOT(NEW.basis_revision<=>OLD.basis_revision)
 OR NOT(NEW.response_template_id<=>OLD.response_template_id)
 OR NOT(NEW.response_template_revision<=>OLD.response_template_revision)
 OR NOT(NEW.handler_id<=>OLD.handler_id)
 OR NOT(NEW.handler_revision<=>OLD.handler_revision)
 OR NOT(NEW.target_id<=>OLD.target_id)
 OR NOT(NEW.target_revision<=>OLD.target_revision)
 OR NOT(NEW.effect_code<=>OLD.effect_code)
 OR NOT(NEW.approval_ref<=>OLD.approval_ref)
 OR NOT(NEW.protected_records_excluded<=>OLD.protected_records_excluded)
 OR NOT(NEW.valid_from_utc<=>OLD.valid_from_utc)
 OR NOT(NEW.valid_until_utc<=>OLD.valid_until_utc)
 OR OLD.withdrawn_at_utc IS NOT NULL OR NEW.withdrawn_at_utc IS NULL OR NEW.withdrawn_at_utc>UTC_TIMESTAMP(6)
 OR NEW.withdrawn_at_utc<OLD.valid_from_utc
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 resolution plan immutable except one-way withdrawal'; END IF;
END$$
CREATE TRIGGER trg_c06_prl_no_delete BEFORE DELETE ON c06_privacy_resolution_plan FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 resolution plan history immutable'; END$$

CREATE TRIGGER trg_c06_pru_withdraw BEFORE UPDATE ON c06_privacy_resolution_authority FOR EACH ROW
BEGIN
 IF NOT(NEW.tenant_id<=>OLD.tenant_id)
 OR NOT(NEW.request_id<=>OLD.request_id)
 OR NOT(NEW.authority_id<=>OLD.authority_id)
 OR NOT(NEW.revision<=>OLD.revision)
 OR NOT(NEW.resolver_account_id<=>OLD.resolver_account_id)
 OR NOT(NEW.resolver_membership_id<=>OLD.resolver_membership_id)
 OR NOT(NEW.account_revision<=>OLD.account_revision)
 OR NOT(NEW.membership_revision<=>OLD.membership_revision)
 OR NOT(NEW.approval_ref<=>OLD.approval_ref)
 OR NOT(NEW.effect_code<=>OLD.effect_code)
 OR NOT(NEW.valid_from_utc<=>OLD.valid_from_utc)
 OR NOT(NEW.valid_until_utc<=>OLD.valid_until_utc)
 OR OLD.revoked_at_utc IS NOT NULL OR NEW.revoked_at_utc IS NULL OR NEW.revoked_at_utc>UTC_TIMESTAMP(6)
 OR NEW.revoked_at_utc<OLD.valid_from_utc
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 resolution authority immutable except one-way withdrawal'; END IF;
END$$
CREATE TRIGGER trg_c06_pru_no_delete BEFORE DELETE ON c06_privacy_resolution_authority FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 resolution authority history immutable'; END$$
DELIMITER ;

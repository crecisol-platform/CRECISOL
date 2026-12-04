-- C06-11 candidate 040, requires 038 and 039. Empty, no grants or seeds.
-- A challenge records intent preparation, not an authorization or bearer.
-- A proof records a consumed TOTP step, not a root grant. Only the trusted
-- cryptographic adapter may verify the real code and advance C05's counter.
-- A ratification proof must ultimately be committed in the same transaction
-- as the exact root change and terminal event. No operational writer enabled.
CREATE TABLE c06_root_mfa_challenge (
 tenant_id BINARY(16) NOT NULL,
 request_id BINARY(16) NOT NULL,
 stage_code TINYINT UNSIGNED NOT NULL,
 challenge_id BINARY(16) NOT NULL,
 root_reference BINARY(16) NOT NULL,
 command_code TINYINT UNSIGNED NOT NULL,
 policy_revision BIGINT NOT NULL,
 intent_digest BINARY(32) NOT NULL,
 authority_id BINARY(16) NOT NULL,
 approval_ref BINARY(16) NOT NULL,
 authority_revision BIGINT NOT NULL,
 operator_id BINARY(16) NOT NULL,
 account_revision BIGINT UNSIGNED NOT NULL,
 factor_id BINARY(16) NOT NULL,
 factor_revision BIGINT NOT NULL,
 session_id BINARY(16) NOT NULL,
 issued_at_utc DATETIME(6) NOT NULL,
 deadline_utc DATETIME(6) NOT NULL,
 PRIMARY KEY(tenant_id,request_id,stage_code),
 UNIQUE KEY uq_c06_rmc_challenge(challenge_id),
 CONSTRAINT fk_c06_rmc_authority FOREIGN KEY(tenant_id,authority_id)
   REFERENCES c06_root_governance_authority(tenant_id,authority_id),
 CONSTRAINT fk_c06_rmc_policy FOREIGN KEY(tenant_id,policy_revision)
   REFERENCES c06_root_policy_revision(tenant_id,revision),
 CONSTRAINT fk_c06_rmc_binding FOREIGN KEY(operator_id,factor_id,factor_revision,account_revision)
   REFERENCES c06_root_actor_binding(operator_id,factor_id,factor_revision,account_revision),
 CONSTRAINT ck_c06_rmc_refs CHECK(request_id<>UNHEX(REPEAT('00',16))
   AND challenge_id<>UNHEX(REPEAT('00',16)) AND root_reference<>UNHEX(REPEAT('00',16))
   AND session_id<>UNHEX(REPEAT('00',16)) AND intent_digest<>UNHEX(REPEAT('00',32))
   AND authority_revision=1 AND policy_revision>0 AND account_revision>0 AND factor_revision>0
   AND stage_code IN(1,2) AND command_code IN(1,2)),
 CONSTRAINT ck_c06_rmc_window CHECK(issued_at_utc<deadline_utc
   AND deadline_utc<=issued_at_utc+INTERVAL 5 MINUTE)
) ENGINE=InnoDB;

-- No session FK: a historical proof must survive session retirement/cleanup.
-- The INSERT guard rechecks the actual C05 session at consumption.
CREATE TABLE c06_root_mfa_proof (
 tenant_id BINARY(16) NOT NULL,
 request_id BINARY(16) NOT NULL,
 stage_code TINYINT UNSIGNED NOT NULL,
 proof_id BINARY(16) NOT NULL,
 operator_id BINARY(16) NOT NULL,
 accepted_step BIGINT UNSIGNED NOT NULL,
 consumed_at_utc DATETIME(6) NOT NULL,
 session_authenticated_at_utc DATETIME(6) NOT NULL,
 session_expires_at_utc DATETIME(6) NOT NULL,
 PRIMARY KEY(tenant_id,request_id,stage_code),
 UNIQUE KEY uq_c06_rmp_proof(proof_id),
 UNIQUE KEY uq_c06_rmp_operator_step(operator_id,accepted_step),
 CONSTRAINT fk_c06_rmp_challenge FOREIGN KEY(tenant_id,request_id,stage_code)
   REFERENCES c06_root_mfa_challenge(tenant_id,request_id,stage_code),
 CONSTRAINT ck_c06_rmp_window CHECK(session_authenticated_at_utc<=consumed_at_utc
   AND consumed_at_utc<session_expires_at_utc),
 CONSTRAINT ck_c06_rmp_stage CHECK(stage_code IN(1,2) AND accepted_step>0)
) ENGINE=InnoDB;

DELIMITER $$
CREATE TRIGGER trg_c06_rmc_insert BEFORE INSERT ON c06_root_mfa_challenge FOR EACH ROW
BEGIN
 DECLARE locked_tenant_revision BIGINT UNSIGNED DEFAULT NULL;
 SELECT catalog_revision INTO locked_tenant_revision FROM c04_tenant_catalog
   WHERE tenant_id=NEW.tenant_id FOR SHARE;
 IF locked_tenant_revision IS NULL OR NEW.issued_at_utc>UTC_TIMESTAMP(6)
 OR NEW.deadline_utc<=UTC_TIMESTAMP(6)
 OR NOT EXISTS(
   SELECT 1 FROM c06_root_governance_authority au
   JOIN c06_root_policy_revision p ON p.tenant_id=au.tenant_id AND p.revision=au.policy_revision
   JOIN c06_root_actor_binding b ON b.operator_id=au.operator_id AND b.factor_id=au.factor_id
     AND b.factor_revision=au.factor_revision AND b.account_revision=au.account_revision
   JOIN c06_root_factor_identity f ON f.factor_id=b.factor_id AND f.operator_id=b.operator_id
   JOIN c05_platform_operator o ON o.operator_id=au.operator_id
   JOIN c05_platform_session s ON s.operator_id=o.operator_id AND s.session_id=NEW.session_id
   JOIN c05_session_idle_policy idle ON idle.policy_id=1
   JOIN c05_totp_sha1_policy alg ON alg.policy_id=1 AND alg.status=1
   WHERE au.tenant_id=NEW.tenant_id AND au.authority_id=NEW.authority_id
     AND au.approval_ref=NEW.approval_ref AND au.revision=NEW.authority_revision
     AND au.revision=1 AND au.withdrawn_at_utc IS NULL
     AND au.operator_id=NEW.operator_id AND au.account_revision=NEW.account_revision
     AND au.factor_id=NEW.factor_id AND au.factor_revision=NEW.factor_revision
     AND au.command_code=NEW.command_code AND au.stage_code=NEW.stage_code
     AND au.policy_revision=NEW.policy_revision
     AND p.revision=(SELECT MAX(latest.revision) FROM c06_root_policy_revision latest WHERE latest.tenant_id=NEW.tenant_id)
     AND ((NEW.command_code=1 AND p.issue_enabled=1) OR (NEW.command_code=2 AND p.withdrawal_enabled=1))
     AND p.recorded_at_utc<=au.recorded_at_utc AND au.valid_from_utc<=NEW.issued_at_utc
     AND NEW.deadline_utc<=au.valid_until_utc AND NEW.deadline_utc<=p.valid_until_utc
     AND b.withdrawn_at_utc IS NULL AND f.retired_at_utc IS NULL
     AND o.active=1 AND o.recovery_pending=0 AND o.security_revision=NEW.account_revision
     AND b.seed_cipher_sha256=UNHEX(SHA2(o.protected_seed,256))
     AND b.contact_cipher_sha256=UNHEX(SHA2(o.protected_contact,256))
     AND s.security_revision=NEW.account_revision AND s.revoked_at_utc IS NULL AND s.auth_method='TOTP'
     AND s.created_at_utc<=NEW.issued_at_utc AND s.mfa_at_utc<=NEW.issued_at_utc
     AND s.expires_at_utc>UTC_TIMESTAMP(6)
     AND s.last_seen_at_utc>UTC_TIMESTAMP(6)-INTERVAL idle.idle_minutes MINUTE)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root challenge source denied'; END IF;
 IF NEW.stage_code=2 AND NOT EXISTS(
   SELECT 1 FROM c06_root_mfa_challenge c JOIN c06_root_mfa_proof pr
     ON pr.tenant_id=c.tenant_id AND pr.request_id=c.request_id AND pr.stage_code=c.stage_code
   JOIN c06_root_governance_authority a ON a.tenant_id=c.tenant_id AND a.authority_id=c.authority_id
   JOIN c06_root_governance_authority z ON z.tenant_id=NEW.tenant_id AND z.authority_id=NEW.authority_id
   JOIN c06_root_actor_binding b ON b.operator_id=c.operator_id AND b.factor_id=c.factor_id
     AND b.factor_revision=c.factor_revision AND b.account_revision=c.account_revision
   JOIN c06_root_factor_identity f ON f.factor_id=c.factor_id
   JOIN c05_platform_operator o ON o.operator_id=c.operator_id
   JOIN c05_platform_operator ratifier ON ratifier.operator_id=z.operator_id
   WHERE c.tenant_id=NEW.tenant_id AND c.request_id=NEW.request_id AND c.stage_code=1
     AND c.root_reference=NEW.root_reference AND c.command_code=NEW.command_code
     AND c.policy_revision=NEW.policy_revision AND c.intent_digest=NEW.intent_digest
     AND c.deadline_utc=NEW.deadline_utc AND pr.consumed_at_utc<=NEW.issued_at_utc
     AND NEW.deadline_utc<=pr.consumed_at_utc+INTERVAL 5 MINUTE
     AND c.operator_id<>NEW.operator_id AND c.factor_id<>NEW.factor_id
     AND c.session_id<>NEW.session_id AND c.authority_id<>NEW.authority_id
     AND o.conflict_login_hmac<>ratifier.conflict_login_hmac
     AND a.approval_ref=c.approval_ref AND a.operator_id=c.operator_id
     AND a.account_revision=c.account_revision AND a.factor_id=c.factor_id
     AND a.factor_revision=c.factor_revision AND a.command_code=c.command_code
     AND a.stage_code=1 AND a.policy_revision=c.policy_revision
     AND a.owner_account_id=z.owner_account_id AND a.owner_membership_id=z.owner_membership_id
     AND a.branch_id=z.branch_id AND a.resource_id=z.resource_id AND a.action_id=z.action_id
     AND a.revision=1 AND a.withdrawn_at_utc IS NULL AND a.valid_until_utc>=NEW.deadline_utc
     AND b.withdrawn_at_utc IS NULL AND f.retired_at_utc IS NULL
     AND o.active=1 AND o.recovery_pending=0 AND o.security_revision=c.account_revision
     AND b.seed_cipher_sha256=UNHEX(SHA2(o.protected_seed,256))
     AND b.contact_cipher_sha256=UNHEX(SHA2(o.protected_contact,256)))
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root independent proposal required'; END IF;
END$$

CREATE TRIGGER trg_c06_rmp_insert BEFORE INSERT ON c06_root_mfa_proof FOR EACH ROW
BEGIN
 DECLARE locked_tenant_revision BIGINT UNSIGNED DEFAULT NULL;
 SELECT catalog_revision INTO locked_tenant_revision FROM c04_tenant_catalog
   WHERE tenant_id=NEW.tenant_id FOR SHARE;
 IF locked_tenant_revision IS NULL OR NEW.consumed_at_utc>UTC_TIMESTAMP(6)
 OR NEW.accepted_step NOT BETWEEN
     (TIMESTAMPDIFF(SECOND,'1970-01-01 00:00:00',NEW.consumed_at_utc) DIV 30)-1
      AND (TIMESTAMPDIFF(SECOND,'1970-01-01 00:00:00',NEW.consumed_at_utc) DIV 30)
 OR NOT EXISTS(
   SELECT 1 FROM c06_root_mfa_challenge c
   JOIN c06_root_governance_authority au ON au.tenant_id=c.tenant_id AND au.authority_id=c.authority_id
   JOIN c06_root_policy_revision p ON p.tenant_id=c.tenant_id AND p.revision=c.policy_revision
   JOIN c06_root_actor_binding b ON b.operator_id=c.operator_id AND b.factor_id=c.factor_id
     AND b.factor_revision=c.factor_revision AND b.account_revision=c.account_revision
   JOIN c06_root_factor_identity f ON f.factor_id=b.factor_id AND f.operator_id=b.operator_id
   JOIN c05_platform_operator o ON o.operator_id=c.operator_id
   JOIN c05_platform_session s ON s.operator_id=o.operator_id AND s.session_id=c.session_id
   JOIN c05_session_idle_policy idle ON idle.policy_id=1
   JOIN c05_totp_sha1_policy alg ON alg.policy_id=1 AND alg.status=1
   WHERE c.tenant_id=NEW.tenant_id AND c.request_id=NEW.request_id AND c.stage_code=NEW.stage_code
     AND c.challenge_id=NEW.proof_id AND c.operator_id=NEW.operator_id
     AND c.issued_at_utc<=NEW.consumed_at_utc AND NEW.consumed_at_utc<c.deadline_utc
     AND c.deadline_utc>UTC_TIMESTAMP(6)
     AND au.revision=1 AND au.withdrawn_at_utc IS NULL
     AND au.valid_until_utc>=c.deadline_utc
     AND p.revision=(SELECT MAX(latest.revision) FROM c06_root_policy_revision latest WHERE latest.tenant_id=c.tenant_id)
     AND ((c.command_code=1 AND p.issue_enabled=1) OR (c.command_code=2 AND p.withdrawal_enabled=1))
     AND p.valid_until_utc>=c.deadline_utc
     AND b.withdrawn_at_utc IS NULL AND f.retired_at_utc IS NULL
     AND o.active=1 AND o.recovery_pending=0 AND o.security_revision=c.account_revision
     AND o.last_totp_step=NEW.accepted_step
     AND b.seed_cipher_sha256=UNHEX(SHA2(o.protected_seed,256))
     AND b.contact_cipher_sha256=UNHEX(SHA2(o.protected_contact,256))
     AND s.security_revision=c.account_revision AND s.revoked_at_utc IS NULL AND s.auth_method='TOTP'
     AND s.created_at_utc=NEW.session_authenticated_at_utc
     AND s.created_at_utc<=c.issued_at_utc AND s.expires_at_utc=NEW.session_expires_at_utc
     AND s.expires_at_utc>UTC_TIMESTAMP(6)
     AND s.last_seen_at_utc>UTC_TIMESTAMP(6)-INTERVAL idle.idle_minutes MINUTE)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root proof source denied'; END IF;
 IF NEW.stage_code=2 AND NOT EXISTS(
   SELECT 1 FROM c06_root_mfa_proof prior
   JOIN c06_root_mfa_challenge pc ON pc.tenant_id=prior.tenant_id AND pc.request_id=prior.request_id
     AND pc.stage_code=1 AND pc.challenge_id=prior.proof_id AND pc.operator_id=prior.operator_id
   JOIN c06_root_mfa_challenge rc ON rc.tenant_id=pc.tenant_id AND rc.request_id=pc.request_id
     AND rc.stage_code=2 AND rc.challenge_id=NEW.proof_id AND rc.operator_id=NEW.operator_id
   JOIN c06_root_governance_authority pa ON pa.tenant_id=pc.tenant_id AND pa.authority_id=pc.authority_id
   JOIN c06_root_governance_authority ra ON ra.tenant_id=rc.tenant_id AND ra.authority_id=rc.authority_id
   JOIN c06_root_actor_binding pb ON pb.operator_id=pc.operator_id AND pb.factor_id=pc.factor_id
     AND pb.factor_revision=pc.factor_revision AND pb.account_revision=pc.account_revision
   JOIN c06_root_factor_identity pf ON pf.factor_id=pb.factor_id AND pf.operator_id=pb.operator_id
   JOIN c05_platform_operator proposer ON proposer.operator_id=pc.operator_id
   JOIN c05_platform_operator ratifier ON ratifier.operator_id=rc.operator_id
   WHERE prior.tenant_id=NEW.tenant_id AND prior.request_id=NEW.request_id AND prior.stage_code=1
     AND prior.operator_id<>NEW.operator_id AND prior.consumed_at_utc<NEW.consumed_at_utc
     AND NEW.consumed_at_utc<prior.consumed_at_utc+INTERVAL 5 MINUTE
     AND prior.consumed_at_utc<=rc.issued_at_utc AND pc.deadline_utc=rc.deadline_utc
     AND pc.root_reference=rc.root_reference AND pc.command_code=rc.command_code
     AND pc.policy_revision=rc.policy_revision AND pc.intent_digest=rc.intent_digest
     AND pc.factor_id<>rc.factor_id AND pc.authority_id<>rc.authority_id AND pc.session_id<>rc.session_id
     AND proposer.conflict_login_hmac<>ratifier.conflict_login_hmac
     AND pa.approval_ref=pc.approval_ref AND pa.operator_id=pc.operator_id
     AND pa.account_revision=pc.account_revision AND pa.factor_id=pc.factor_id
     AND pa.factor_revision=pc.factor_revision AND pa.command_code=pc.command_code
     AND pa.stage_code=1 AND pa.policy_revision=pc.policy_revision
     AND pa.owner_account_id=ra.owner_account_id AND pa.owner_membership_id=ra.owner_membership_id
     AND pa.branch_id=ra.branch_id AND pa.resource_id=ra.resource_id AND pa.action_id=ra.action_id
     AND pa.revision=pc.authority_revision AND pa.revision=1 AND pa.withdrawn_at_utc IS NULL
     AND pa.valid_from_utc<=prior.consumed_at_utc AND pa.valid_until_utc>=rc.deadline_utc
     AND pb.withdrawn_at_utc IS NULL AND pf.retired_at_utc IS NULL
     AND proposer.active=1 AND proposer.recovery_pending=0 AND proposer.security_revision=pc.account_revision
     AND pb.seed_cipher_sha256=UNHEX(SHA2(proposer.protected_seed,256))
     AND pb.contact_cipher_sha256=UNHEX(SHA2(proposer.protected_contact,256)))
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root ratification independence denied'; END IF;
END$$
CREATE TRIGGER trg_c06_rmc_no_update BEFORE UPDATE ON c06_root_mfa_challenge FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root challenge history immutable'; END$$
CREATE TRIGGER trg_c06_rmc_no_delete BEFORE DELETE ON c06_root_mfa_challenge FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root challenge history immutable'; END$$
CREATE TRIGGER trg_c06_rmp_no_update BEFORE UPDATE ON c06_root_mfa_proof FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root proof history immutable'; END$$
CREATE TRIGGER trg_c06_rmp_no_delete BEFORE DELETE ON c06_root_mfa_proof FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root proof history immutable'; END$$
DELIMITER ;

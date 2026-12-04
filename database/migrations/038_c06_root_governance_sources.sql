-- C06-11 isolated candidate 038: independent root governance sources.
-- Requires 001/011/014/015/024. No seeds, grants, existing auth changes,
-- operational registration, or root writer. SQL cannot verify TOTP/mailbox
-- possession or institutional approval. A separate future trusted registrar
-- must verify fresh TOTP and mailbox possession and bind the actual decrypted
-- factor using a dedicated stable HMAC key (not a browser-provided digest).
-- No source may be inferred from ordinary platform roles or break-glass.

CREATE TABLE c06_root_factor_identity (
 factor_id BINARY(16) NOT NULL,
 operator_id BINARY(16) NOT NULL,
 seed_commitment BINARY(32) NOT NULL,
 recorded_at_utc DATETIME(6) NOT NULL,
 retired_at_utc DATETIME(6) NULL,
 PRIMARY KEY(factor_id),
 UNIQUE KEY uq_c06_rfi_secret(seed_commitment),
 UNIQUE KEY uq_c06_rfi_actor(operator_id,factor_id),
 CONSTRAINT fk_c06_rfi_operator FOREIGN KEY(operator_id) REFERENCES c05_platform_operator(operator_id),
 CONSTRAINT ck_c06_rfi_refs CHECK(factor_id<>UNHEX(REPEAT('00',16)) AND
   operator_id<>UNHEX(REPEAT('00',16)) AND seed_commitment<>UNHEX(REPEAT('00',32))),
 CONSTRAINT ck_c06_rfi_window CHECK(retired_at_utc IS NULL OR retired_at_utc>=recorded_at_utc)
) ENGINE=InnoDB;

-- A factor identity is stable across account-revision changes when the real
-- seed is unchanged. A new verified registration is required for every new
-- account revision. A replacement seed uses a new factor identity. Global
-- commitment uniqueness rejects a shared secret across independent actors.
-- Only ciphertext fingerprints and opaque evidence references are persisted.
CREATE TABLE c06_root_actor_binding (
 factor_id BINARY(16) NOT NULL,
 factor_revision BIGINT NOT NULL,
 operator_id BINARY(16) NOT NULL,
 account_revision BIGINT UNSIGNED NOT NULL,
 seed_cipher_sha256 BINARY(32) NOT NULL,
 contact_cipher_sha256 BINARY(32) NOT NULL,
 mailbox_audit_id BINARY(16) NOT NULL,
 registration_ref BINARY(16) NOT NULL,
 recorded_at_utc DATETIME(6) NOT NULL,
 withdrawn_at_utc DATETIME(6) NULL,
 PRIMARY KEY(factor_id,factor_revision),
 UNIQUE KEY uq_c06_rab_current_account(operator_id,account_revision),
 UNIQUE KEY uq_c06_rab_registration(registration_ref),
 UNIQUE KEY uq_c06_rab_provenance(operator_id,factor_id,factor_revision,account_revision),
 CONSTRAINT fk_c06_rab_factor FOREIGN KEY(operator_id,factor_id)
   REFERENCES c06_root_factor_identity(operator_id,factor_id),
 CONSTRAINT fk_c06_rab_mailbox_audit FOREIGN KEY(mailbox_audit_id)
   REFERENCES c05_platform_identity_audit(audit_id),
 CONSTRAINT ck_c06_rab_refs CHECK(factor_revision>0 AND account_revision>0 AND
   seed_cipher_sha256<>UNHEX(REPEAT('00',32)) AND contact_cipher_sha256<>UNHEX(REPEAT('00',32))
   AND registration_ref<>UNHEX(REPEAT('00',16))),
 CONSTRAINT ck_c06_rab_window CHECK(withdrawn_at_utc IS NULL OR withdrawn_at_utc>=recorded_at_utc)
) ENGINE=InnoDB;

CREATE TABLE c06_root_governance_authority (
 tenant_id BINARY(16) NOT NULL,
 authority_id BINARY(16) NOT NULL,
 approval_ref BINARY(16) NOT NULL,
 operator_id BINARY(16) NOT NULL,
 account_revision BIGINT UNSIGNED NOT NULL,
 factor_id BINARY(16) NOT NULL,
 factor_revision BIGINT NOT NULL,
 owner_account_id BINARY(16) NOT NULL,
 owner_membership_id BINARY(16) NOT NULL,
 branch_id BINARY(16) NOT NULL,
 resource_id BINARY(16) NOT NULL,
 action_id VARCHAR(120) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
 command_code TINYINT UNSIGNED NOT NULL,
 stage_code TINYINT UNSIGNED NOT NULL,
 policy_revision BIGINT NOT NULL,
 may_assign BOOLEAN NOT NULL,
 may_revoke BOOLEAN NOT NULL,
 valid_from_utc DATETIME(6) NOT NULL,
 valid_until_utc DATETIME(6) NOT NULL,
 recorded_at_utc DATETIME(6) NOT NULL,
 revision BIGINT NOT NULL DEFAULT 1,
 withdrawn_at_utc DATETIME(6) NULL,
 PRIMARY KEY(tenant_id,authority_id),
 UNIQUE KEY uq_c06_rga_approval(tenant_id,approval_ref),
 KEY ix_c06_rga_lookup(tenant_id,operator_id,owner_membership_id,branch_id,resource_id,command_code,stage_code,revision),
 CONSTRAINT fk_c06_rga_binding FOREIGN KEY(operator_id,factor_id,factor_revision,account_revision)
   REFERENCES c06_root_actor_binding(operator_id,factor_id,factor_revision,account_revision),
 CONSTRAINT fk_c06_rga_owner FOREIGN KEY(owner_account_id) REFERENCES c05_identity_account(account_id),
 CONSTRAINT fk_c06_rga_scope FOREIGN KEY(tenant_id,owner_membership_id,branch_id,resource_id,action_id)
   REFERENCES c06_delegation_ceiling(tenant_id,actor_membership_id,branch_id,resource_id,action_id),
 CONSTRAINT ck_c06_rga_refs CHECK(authority_id<>UNHEX(REPEAT('00',16)) AND approval_ref<>UNHEX(REPEAT('00',16))
   AND authority_id<>approval_ref AND operator_id<>owner_account_id
   AND account_revision>0 AND factor_revision>0 AND policy_revision>0),
 CONSTRAINT ck_c06_rga_command CHECK(action_id='identity.private.read' AND command_code IN(1,2)
   AND stage_code IN(1,2) AND may_assign IN(0,1) AND may_revoke IN(0,1)
   AND ((command_code=1 AND (may_assign=1 OR may_revoke=1))
     OR (command_code=2 AND may_assign=0 AND may_revoke=0))),
 CONSTRAINT ck_c06_rga_window CHECK(valid_from_utc=recorded_at_utc AND recorded_at_utc<valid_until_utc),
 CONSTRAINT ck_c06_rga_lifecycle CHECK((revision=1 AND withdrawn_at_utc IS NULL)
   OR (revision=2 AND withdrawn_at_utc IS NOT NULL AND withdrawn_at_utc>=recorded_at_utc))
) ENGINE=InnoDB;

DELIMITER $$
CREATE TRIGGER trg_c06_rfi_insert BEFORE INSERT ON c06_root_factor_identity FOR EACH ROW
BEGIN
 IF NEW.retired_at_utc IS NOT NULL OR NEW.recorded_at_utc>UTC_TIMESTAMP(6)
 OR NOT EXISTS(SELECT 1 FROM c05_platform_operator o WHERE o.operator_id=NEW.operator_id
   AND o.active=1 AND o.recovery_pending=0)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root factor registration denied'; END IF;
END$$
CREATE TRIGGER trg_c06_rfi_retire BEFORE UPDATE ON c06_root_factor_identity FOR EACH ROW
BEGIN
 IF NOT(NEW.factor_id<=>OLD.factor_id) OR NOT(NEW.operator_id<=>OLD.operator_id)
 OR NOT(NEW.seed_commitment<=>OLD.seed_commitment) OR NOT(NEW.recorded_at_utc<=>OLD.recorded_at_utc)
 OR OLD.retired_at_utc IS NOT NULL OR NEW.retired_at_utc IS NULL OR NEW.retired_at_utc>UTC_TIMESTAMP(6)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root factor immutable except terminal retirement'; END IF;
END$$
CREATE TRIGGER trg_c06_rfi_no_delete BEFORE DELETE ON c06_root_factor_identity FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root factor history immutable'; END$$

CREATE TRIGGER trg_c06_rab_insert BEFORE INSERT ON c06_root_actor_binding FOR EACH ROW
BEGIN
 IF NEW.withdrawn_at_utc IS NOT NULL OR NEW.recorded_at_utc>UTC_TIMESTAMP(6)
 OR NOT EXISTS(
   SELECT 1 FROM c06_root_factor_identity f
   JOIN c05_platform_operator o ON o.operator_id=f.operator_id
   JOIN c05_platform_identity_audit a ON a.audit_id=NEW.mailbox_audit_id
   WHERE f.factor_id=NEW.factor_id AND f.operator_id=NEW.operator_id AND f.retired_at_utc IS NULL
     AND f.recorded_at_utc<=NEW.recorded_at_utc
     AND o.active=1 AND o.recovery_pending=0 AND o.security_revision=NEW.account_revision
     AND o.protected_contact IS NOT NULL AND a.operator_id=o.operator_id
     AND a.action_code='platform/mailbox/confirm' AND a.allowed=1
     AND a.created_at_utc>=o.contact_changed_at_utc AND a.created_at_utc<=NEW.recorded_at_utc
     AND NEW.seed_cipher_sha256=UNHEX(SHA2(o.protected_seed,256))
     AND NEW.contact_cipher_sha256=UNHEX(SHA2(o.protected_contact,256)))
 OR NEW.factor_revision<>(SELECT COALESCE(MAX(b.factor_revision),0)+1 FROM c06_root_actor_binding b
   WHERE b.factor_id=NEW.factor_id)
 OR EXISTS(SELECT 1 FROM c06_root_actor_binding b WHERE b.factor_id=NEW.factor_id
   AND b.account_revision>=NEW.account_revision)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root actor provenance denied'; END IF;
END$$
CREATE TRIGGER trg_c06_rab_withdraw BEFORE UPDATE ON c06_root_actor_binding FOR EACH ROW
BEGIN
 IF NOT(NEW.factor_id<=>OLD.factor_id) OR NOT(NEW.factor_revision<=>OLD.factor_revision)
 OR NOT(NEW.operator_id<=>OLD.operator_id) OR NOT(NEW.account_revision<=>OLD.account_revision)
 OR NOT(NEW.seed_cipher_sha256<=>OLD.seed_cipher_sha256) OR NOT(NEW.contact_cipher_sha256<=>OLD.contact_cipher_sha256)
 OR NOT(NEW.mailbox_audit_id<=>OLD.mailbox_audit_id) OR NOT(NEW.registration_ref<=>OLD.registration_ref)
 OR NOT(NEW.recorded_at_utc<=>OLD.recorded_at_utc)
 OR OLD.withdrawn_at_utc IS NOT NULL OR NEW.withdrawn_at_utc IS NULL OR NEW.withdrawn_at_utc>UTC_TIMESTAMP(6)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root actor binding immutable except terminal withdrawal'; END IF;
END$$
CREATE TRIGGER trg_c06_rab_no_delete BEFORE DELETE ON c06_root_actor_binding FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root actor binding history immutable'; END$$

CREATE TRIGGER trg_c06_rga_insert BEFORE INSERT ON c06_root_governance_authority FOR EACH ROW
BEGIN
 IF NEW.revision<>1 OR NEW.withdrawn_at_utc IS NOT NULL OR NEW.recorded_at_utc>UTC_TIMESTAMP(6)
 OR NEW.valid_until_utc<=UTC_TIMESTAMP(6)
 OR NOT EXISTS(
   SELECT 1 FROM c06_root_actor_binding b
   JOIN c06_root_factor_identity f ON f.factor_id=b.factor_id AND f.operator_id=b.operator_id
   JOIN c05_platform_operator o ON o.operator_id=b.operator_id
   JOIN c05_platform_identity_audit a ON a.audit_id=b.mailbox_audit_id
   JOIN c05_identity_membership m ON m.tenant_id=NEW.tenant_id AND m.membership_id=NEW.owner_membership_id
   JOIN c05_identity_account owner ON owner.account_id=m.account_id
   JOIN c05_identity_private_resource r ON r.tenant_id=NEW.tenant_id AND r.branch_id=NEW.branch_id AND r.resource_id=NEW.resource_id
   JOIN c05_identity_account subject ON subject.account_id=r.owner_account_id
   WHERE b.operator_id=NEW.operator_id AND b.factor_id=NEW.factor_id
     AND b.factor_revision=NEW.factor_revision AND b.account_revision=NEW.account_revision
     AND b.recorded_at_utc<=NEW.recorded_at_utc AND b.withdrawn_at_utc IS NULL AND f.retired_at_utc IS NULL
     AND o.active=1 AND o.recovery_pending=0 AND o.security_revision=b.account_revision
     AND o.protected_contact IS NOT NULL AND a.operator_id=o.operator_id
     AND a.action_code='platform/mailbox/confirm' AND a.allowed=1
     AND a.created_at_utc>=o.contact_changed_at_utc AND a.created_at_utc<=NEW.recorded_at_utc
     AND b.seed_cipher_sha256=UNHEX(SHA2(o.protected_seed,256))
     AND b.contact_cipher_sha256=UNHEX(SHA2(o.protected_contact,256))
     AND m.account_id=NEW.owner_account_id AND o.operator_id<>owner.account_id AND o.operator_id<>subject.account_id
     AND o.conflict_login_hmac<>owner.login_lookup_hmac AND o.conflict_login_hmac<>subject.login_lookup_hmac)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root authority provenance denied'; END IF;
END$$
CREATE TRIGGER trg_c06_rga_withdraw BEFORE UPDATE ON c06_root_governance_authority FOR EACH ROW
BEGIN
 IF NOT(NEW.tenant_id<=>OLD.tenant_id) OR NOT(NEW.authority_id<=>OLD.authority_id)
 OR NOT(NEW.approval_ref<=>OLD.approval_ref) OR NOT(NEW.operator_id<=>OLD.operator_id)
 OR NOT(NEW.account_revision<=>OLD.account_revision) OR NOT(NEW.factor_id<=>OLD.factor_id)
 OR NOT(NEW.factor_revision<=>OLD.factor_revision) OR NOT(NEW.owner_account_id<=>OLD.owner_account_id)
 OR NOT(NEW.owner_membership_id<=>OLD.owner_membership_id) OR NOT(NEW.branch_id<=>OLD.branch_id)
 OR NOT(NEW.resource_id<=>OLD.resource_id) OR NOT(NEW.action_id<=>OLD.action_id)
 OR NOT(NEW.command_code<=>OLD.command_code) OR NOT(NEW.stage_code<=>OLD.stage_code)
 OR NOT(NEW.policy_revision<=>OLD.policy_revision) OR NOT(NEW.may_assign<=>OLD.may_assign)
 OR NOT(NEW.may_revoke<=>OLD.may_revoke) OR NOT(NEW.valid_from_utc<=>OLD.valid_from_utc)
 OR NOT(NEW.valid_until_utc<=>OLD.valid_until_utc) OR NOT(NEW.recorded_at_utc<=>OLD.recorded_at_utc)
 OR OLD.revision<>1 OR NEW.revision<>2 OR OLD.withdrawn_at_utc IS NOT NULL
 OR NEW.withdrawn_at_utc IS NULL OR NEW.withdrawn_at_utc>UTC_TIMESTAMP(6)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root authority immutable except terminal withdrawal'; END IF;
END$$
CREATE TRIGGER trg_c06_rga_no_delete BEFORE DELETE ON c06_root_governance_authority FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root authority history immutable'; END$$
DELIMITER ;
-- No runtime grants. A future reader MUST recheck these sources under locks
-- including real seed commitment, account revision, audit, current policy,
-- historical and current ownership, conflict HMACs, and factor/session state.

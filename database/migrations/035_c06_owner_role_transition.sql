-- C06-11 isolated owner role transition candidate, requires 034.
-- No seed, operational grants, public routes or actual commercial approval.
-- The backend MUST authenticate, lock sources, verify real TOTP and consume it
-- in the same transaction as the confirmation, event, role and audit.
-- SQL provenance is not a cryptographic verifier. The event is the ONLY
-- candidate writer surface; do not grant direct role writes to its principal.
CREATE TABLE c06_owner_role_confirmation (
 tenant_id BINARY(16) NOT NULL,
 challenge_hmac BINARY(32) NOT NULL,
 owner_account_id BINARY(16) NOT NULL,
 owner_membership_id BINARY(16) NOT NULL,
 session_id BINARY(16) NOT NULL,
 session_revision BIGINT NOT NULL,
 account_revision BIGINT NOT NULL,
 membership_revision BIGINT NOT NULL,
 factor_id BINARY(16) NOT NULL,
 factor_revision BIGINT NOT NULL,
 host_revision BIGINT NOT NULL,
 catalog_revision BIGINT NOT NULL,
 authority_id BINARY(16) NOT NULL,
 approval_ref BINARY(16) NOT NULL,
 authority_revision BIGINT NOT NULL,
 entitlement_revision BIGINT NOT NULL,
 role_id BINARY(16) NOT NULL,
 role_code VARCHAR(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
 command_code TINYINT UNSIGNED NOT NULL,
 expected_revision BIGINT NOT NULL,
 binding_hmac BINARY(32) NOT NULL,
 issued_at_utc DATETIME(6) NOT NULL,
 expires_at_utc DATETIME(6) NOT NULL,
 consumed_at_utc DATETIME(6) NULL,
 accepted_step BIGINT NULL,
 PRIMARY KEY(tenant_id,challenge_hmac),
 UNIQUE KEY uq_c06_ourc_token(challenge_hmac),
 UNIQUE KEY uq_c06_ourc_step(owner_account_id,factor_id,accepted_step),
 KEY ix_c06_ourc_pending(tenant_id,session_id,consumed_at_utc,expires_at_utc),
 CONSTRAINT fk_c06_ourc_member FOREIGN KEY(tenant_id,owner_membership_id)
   REFERENCES c05_identity_membership(tenant_id,membership_id),
 CONSTRAINT fk_c06_ourc_account FOREIGN KEY(owner_account_id) REFERENCES c05_identity_account(account_id),
 CONSTRAINT fk_c06_ourc_session FOREIGN KEY(tenant_id,session_id) REFERENCES c05_identity_session(tenant_id,session_id),
 CONSTRAINT fk_c06_ourc_authority FOREIGN KEY(tenant_id,authority_id) REFERENCES c06_owner_admin_authority(tenant_id,authority_id),
 CONSTRAINT ck_c06_ourc_refs CHECK(challenge_hmac<>UNHEX(REPEAT('00',32)) AND binding_hmac<>UNHEX(REPEAT('00',32))
   AND role_id<>UNHEX(REPEAT('00',16)) AND factor_id<>UNHEX(REPEAT('00',16)) AND approval_ref<>UNHEX(REPEAT('00',16))),
 CONSTRAINT ck_c06_ourc_revision CHECK(session_revision>0 AND account_revision>0 AND membership_revision>0
   AND factor_revision>0 AND host_revision>0 AND catalog_revision>0 AND authority_revision=1 AND entitlement_revision>0),
 CONSTRAINT ck_c06_ourc_intent CHECK(role_code IN('tenant-staff','tenant-viewer','tenant-branch-manager')
   AND ((command_code=1 AND expected_revision=0) OR (command_code=2 AND expected_revision=1))),
 CONSTRAINT ck_c06_ourc_window CHECK(expires_at_utc>issued_at_utc AND TIMESTAMPDIFF(MICROSECOND,issued_at_utc,expires_at_utc)<=300000000),
 CONSTRAINT ck_c06_ourc_consumption CHECK((consumed_at_utc IS NULL AND accepted_step IS NULL) OR
   (consumed_at_utc IS NOT NULL AND accepted_step IS NOT NULL AND accepted_step>0
    AND consumed_at_utc>=issued_at_utc AND consumed_at_utc<expires_at_utc))
) ENGINE=InnoDB;

-- Inserting the event performs the exact role CAS in a trigger. The writer
-- cannot directly create/retire a role; failure of the event statement
-- also reverts its trigger's role mutation. Caller rolls back on ANY error.
CREATE TABLE c06_owner_role_event (
 tenant_id BINARY(16) NOT NULL,
 event_id BINARY(16) NOT NULL,
 challenge_hmac BINARY(32) NOT NULL,
 role_id BINARY(16) NOT NULL,
 revision BIGINT NOT NULL,
 recorded_at_utc DATETIME(6) NOT NULL,
 PRIMARY KEY(tenant_id,event_id),
 UNIQUE KEY uq_c06_oure_confirmation(tenant_id,challenge_hmac),
 UNIQUE KEY uq_c06_oure_transition(tenant_id,role_id,revision),
 CONSTRAINT fk_c06_oure_confirmation FOREIGN KEY(tenant_id,challenge_hmac)
   REFERENCES c06_owner_role_confirmation(tenant_id,challenge_hmac),
 CONSTRAINT fk_c06_oure_role FOREIGN KEY(tenant_id,role_id) REFERENCES c06_delegation_role(tenant_id,role_id),
 CONSTRAINT ck_c06_oure_refs CHECK(event_id<>UNHEX(REPEAT('00',16)) AND revision IN(1,2))
) ENGINE=InnoDB;

DELIMITER $$
CREATE TRIGGER trg_c06_ourc_insert BEFORE INSERT ON c06_owner_role_confirmation FOR EACH ROW
BEGIN
 IF NEW.consumed_at_utc IS NOT NULL OR NEW.accepted_step IS NOT NULL
 OR NEW.issued_at_utc>UTC_TIMESTAMP(6) OR NEW.expires_at_utc<=UTC_TIMESTAMP(6)
 OR NOT EXISTS(SELECT 1 FROM c06_owner_admin_authority au
   JOIN c06_delegation_lab_entitlement e ON e.tenant_id=au.tenant_id
   JOIN c05_identity_membership m ON m.tenant_id=au.tenant_id AND m.membership_id=au.owner_membership_id
     AND m.account_id=au.owner_account_id
   JOIN c05_identity_account a ON a.account_id=m.account_id
   JOIN c05_identity_session s ON s.tenant_id=m.tenant_id AND s.membership_id=m.membership_id AND s.account_id=a.account_id
   JOIN c05_identity_mfa_factor f ON f.account_id=a.account_id AND f.factor_id=NEW.factor_id
   JOIN c04_tenant_catalog t ON t.tenant_id=m.tenant_id
   WHERE au.tenant_id=NEW.tenant_id AND au.authority_id=NEW.authority_id
     AND au.approval_ref=NEW.approval_ref AND au.revision=NEW.authority_revision AND au.revision=1
     AND au.revoked_at_utc IS NULL AND au.recorded_at_utc<=NEW.issued_at_utc
     AND au.valid_from_utc<=NEW.issued_at_utc AND au.valid_until_utc>=NEW.expires_at_utc
     AND au.valid_until_utc>UTC_TIMESTAMP(6)
     AND au.action_mask IN(1,2,3) AND (au.action_mask & NEW.command_code)=NEW.command_code
     AND au.branch_id IS NULL AND au.resource_id IS NULL AND au.action_id IS NULL
     AND au.may_assign=0 AND au.may_revoke=0
     AND au.owner_account_id=NEW.owner_account_id AND au.owner_membership_id=NEW.owner_membership_id
     AND au.account_revision=NEW.account_revision AND au.membership_revision=NEW.membership_revision
     AND au.entitlement_revision=NEW.entitlement_revision AND e.revision=au.entitlement_revision AND e.enabled=1
     AND e.valid_from_utc<=NEW.issued_at_utc AND e.valid_until_utc>=NEW.expires_at_utc
     AND e.valid_until_utc>UTC_TIMESTAMP(6)
     AND m.membership_state=1 AND m.role_code IN('OWNER','tenant-owner') AND m.approval_revision=NEW.membership_revision
     AND m.granted_at_utc<=NEW.issued_at_utc AND m.expires_at_utc>=NEW.expires_at_utc
     AND m.expires_at_utc>UTC_TIMESTAMP(6) AND a.account_state=1 AND a.security_revision=NEW.account_revision
     AND a.mailbox_verified_at_utc IS NOT NULL AND s.session_id=NEW.session_id
     AND s.session_revision=NEW.session_revision AND s.account_revision=NEW.account_revision
     AND s.membership_revision=NEW.membership_revision AND s.revoked_at_utc IS NULL
     AND s.expires_at_utc>=NEW.expires_at_utc AND s.expires_at_utc>UTC_TIMESTAMP(6)
     AND f.factor_kind=1 AND f.factor_state=1 AND f.revoked_at_utc IS NULL AND f.factor_revision=NEW.factor_revision
     AND t.lifecycle_state=3 AND t.catalog_revision=NEW.catalog_revision)
 OR NOT ((NEW.command_code=1 AND NOT EXISTS(SELECT 1 FROM c06_delegation_role r
     WHERE r.tenant_id=NEW.tenant_id AND (r.role_id=NEW.role_id OR r.role_code=NEW.role_code)))
 OR (NEW.command_code=2 AND EXISTS(SELECT 1 FROM c06_delegation_role r
     WHERE r.tenant_id=NEW.tenant_id AND r.role_id=NEW.role_id AND r.role_code=NEW.role_code
       AND r.revision=1 AND r.retired_at_utc IS NULL AND r.created_at_utc<=NEW.issued_at_utc)))
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 owner role preparation denied'; END IF;
END$$
CREATE TRIGGER trg_c06_ourc_consume BEFORE UPDATE ON c06_owner_role_confirmation FOR EACH ROW
BEGIN
 IF NOT(NEW.tenant_id<=>OLD.tenant_id)
 OR NOT(NEW.challenge_hmac<=>OLD.challenge_hmac)
 OR NOT(NEW.owner_account_id<=>OLD.owner_account_id)
 OR NOT(NEW.owner_membership_id<=>OLD.owner_membership_id)
 OR NOT(NEW.session_id<=>OLD.session_id)
 OR NOT(NEW.session_revision<=>OLD.session_revision)
 OR NOT(NEW.account_revision<=>OLD.account_revision)
 OR NOT(NEW.membership_revision<=>OLD.membership_revision)
 OR NOT(NEW.factor_id<=>OLD.factor_id)
 OR NOT(NEW.factor_revision<=>OLD.factor_revision)
 OR NOT(NEW.host_revision<=>OLD.host_revision)
 OR NOT(NEW.catalog_revision<=>OLD.catalog_revision)
 OR NOT(NEW.authority_id<=>OLD.authority_id)
 OR NOT(NEW.approval_ref<=>OLD.approval_ref)
 OR NOT(NEW.authority_revision<=>OLD.authority_revision)
 OR NOT(NEW.entitlement_revision<=>OLD.entitlement_revision)
 OR NOT(NEW.role_id<=>OLD.role_id)
 OR NOT(NEW.role_code<=>OLD.role_code)
 OR NOT(NEW.command_code<=>OLD.command_code)
 OR NOT(NEW.expected_revision<=>OLD.expected_revision)
 OR NOT(NEW.binding_hmac<=>OLD.binding_hmac)
 OR NOT(NEW.issued_at_utc<=>OLD.issued_at_utc)
 OR NOT(NEW.expires_at_utc<=>OLD.expires_at_utc)
 OR OLD.consumed_at_utc IS NOT NULL OR OLD.accepted_step IS NOT NULL
 OR NEW.consumed_at_utc IS NULL OR NEW.accepted_step IS NULL OR NEW.accepted_step<=0
 OR NEW.consumed_at_utc>UTC_TIMESTAMP(6) OR OLD.expires_at_utc<=UTC_TIMESTAMP(6)
 OR NOT EXISTS(SELECT 1 FROM c06_owner_admin_authority au
   JOIN c06_delegation_lab_entitlement e ON e.tenant_id=au.tenant_id
   JOIN c05_identity_membership m ON m.tenant_id=au.tenant_id AND m.membership_id=au.owner_membership_id
     AND m.account_id=au.owner_account_id
   JOIN c05_identity_account a ON a.account_id=m.account_id
   JOIN c05_identity_session s ON s.tenant_id=m.tenant_id AND s.membership_id=m.membership_id AND s.account_id=a.account_id
   JOIN c05_identity_mfa_factor f ON f.account_id=a.account_id AND f.factor_id=NEW.factor_id
   JOIN c04_tenant_catalog t ON t.tenant_id=m.tenant_id
   WHERE au.tenant_id=NEW.tenant_id AND au.authority_id=NEW.authority_id
     AND au.approval_ref=NEW.approval_ref AND au.revision=NEW.authority_revision AND au.revision=1
     AND au.revoked_at_utc IS NULL AND au.recorded_at_utc<=NEW.issued_at_utc
     AND au.valid_from_utc<=NEW.issued_at_utc AND au.valid_until_utc>=NEW.expires_at_utc
     AND au.valid_until_utc>UTC_TIMESTAMP(6)
     AND au.action_mask IN(1,2,3) AND (au.action_mask & NEW.command_code)=NEW.command_code
     AND au.branch_id IS NULL AND au.resource_id IS NULL AND au.action_id IS NULL
     AND au.may_assign=0 AND au.may_revoke=0
     AND au.owner_account_id=NEW.owner_account_id AND au.owner_membership_id=NEW.owner_membership_id
     AND au.account_revision=NEW.account_revision AND au.membership_revision=NEW.membership_revision
     AND au.entitlement_revision=NEW.entitlement_revision AND e.revision=au.entitlement_revision AND e.enabled=1
     AND e.valid_from_utc<=NEW.issued_at_utc AND e.valid_until_utc>=NEW.expires_at_utc
     AND e.valid_until_utc>UTC_TIMESTAMP(6)
     AND m.membership_state=1 AND m.role_code IN('OWNER','tenant-owner') AND m.approval_revision=NEW.membership_revision
     AND m.granted_at_utc<=NEW.issued_at_utc AND m.expires_at_utc>=NEW.expires_at_utc
     AND m.expires_at_utc>UTC_TIMESTAMP(6) AND a.account_state=1 AND a.security_revision=NEW.account_revision
     AND a.mailbox_verified_at_utc IS NOT NULL AND s.session_id=NEW.session_id
     AND s.session_revision=NEW.session_revision AND s.account_revision=NEW.account_revision
     AND s.membership_revision=NEW.membership_revision AND s.revoked_at_utc IS NULL
     AND s.expires_at_utc>=NEW.expires_at_utc AND s.expires_at_utc>UTC_TIMESTAMP(6)
     AND f.factor_kind=1 AND f.factor_state=1 AND f.revoked_at_utc IS NULL AND f.factor_revision=NEW.factor_revision
     AND t.lifecycle_state=3 AND t.catalog_revision=NEW.catalog_revision
     AND f.last_accepted_step=NEW.accepted_step)
 OR NOT ((NEW.command_code=1 AND NOT EXISTS(SELECT 1 FROM c06_delegation_role r
     WHERE r.tenant_id=NEW.tenant_id AND (r.role_id=NEW.role_id OR r.role_code=NEW.role_code)))
 OR (NEW.command_code=2 AND EXISTS(SELECT 1 FROM c06_delegation_role r
     WHERE r.tenant_id=NEW.tenant_id AND r.role_id=NEW.role_id AND r.role_code=NEW.role_code
       AND r.revision=1 AND r.retired_at_utc IS NULL AND r.created_at_utc<=NEW.issued_at_utc)))
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 owner role confirmation denied'; END IF;
END$$
CREATE TRIGGER trg_c06_ourc_no_delete BEFORE DELETE ON c06_owner_role_confirmation FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 owner role confirmation history immutable'; END$$
CREATE TRIGGER trg_c06_oure_insert BEFORE INSERT ON c06_owner_role_event FOR EACH ROW
BEGIN
 DECLARE selected_command INT DEFAULT 0;
 DECLARE selected_code VARCHAR(64) CHARACTER SET ascii COLLATE ascii_bin;
 IF NEW.recorded_at_utc>UTC_TIMESTAMP(6) OR NOT EXISTS(
   SELECT 1 FROM c06_owner_role_confirmation p
   WHERE p.tenant_id=NEW.tenant_id AND p.challenge_hmac=NEW.challenge_hmac AND p.role_id=NEW.role_id
     AND p.expected_revision+1=NEW.revision AND p.consumed_at_utc=NEW.recorded_at_utc
     AND p.accepted_step IS NOT NULL AND p.expires_at_utc>UTC_TIMESTAMP(6)
     AND NOT EXISTS(SELECT 1 FROM c06_owner_role_event old_event
       WHERE old_event.tenant_id=p.tenant_id AND old_event.challenge_hmac=p.challenge_hmac)
     AND EXISTS(SELECT 1 FROM c06_owner_admin_authority au
   JOIN c06_delegation_lab_entitlement e ON e.tenant_id=au.tenant_id
   JOIN c05_identity_membership m ON m.tenant_id=au.tenant_id AND m.membership_id=au.owner_membership_id
     AND m.account_id=au.owner_account_id
   JOIN c05_identity_account a ON a.account_id=m.account_id
   JOIN c05_identity_session s ON s.tenant_id=m.tenant_id AND s.membership_id=m.membership_id AND s.account_id=a.account_id
   JOIN c05_identity_mfa_factor f ON f.account_id=a.account_id AND f.factor_id=p.factor_id
   JOIN c04_tenant_catalog t ON t.tenant_id=m.tenant_id
   WHERE au.tenant_id=p.tenant_id AND au.authority_id=p.authority_id
     AND au.approval_ref=p.approval_ref AND au.revision=p.authority_revision AND au.revision=1
     AND au.revoked_at_utc IS NULL AND au.recorded_at_utc<=p.issued_at_utc
     AND au.valid_from_utc<=p.issued_at_utc AND au.valid_until_utc>=p.expires_at_utc
     AND au.valid_until_utc>UTC_TIMESTAMP(6)
     AND au.action_mask IN(1,2,3) AND (au.action_mask & p.command_code)=p.command_code
     AND au.branch_id IS NULL AND au.resource_id IS NULL AND au.action_id IS NULL
     AND au.may_assign=0 AND au.may_revoke=0
     AND au.owner_account_id=p.owner_account_id AND au.owner_membership_id=p.owner_membership_id
     AND au.account_revision=p.account_revision AND au.membership_revision=p.membership_revision
     AND au.entitlement_revision=p.entitlement_revision AND e.revision=au.entitlement_revision AND e.enabled=1
     AND e.valid_from_utc<=p.issued_at_utc AND e.valid_until_utc>=p.expires_at_utc
     AND e.valid_until_utc>UTC_TIMESTAMP(6)
     AND m.membership_state=1 AND m.role_code IN('OWNER','tenant-owner') AND m.approval_revision=p.membership_revision
     AND m.granted_at_utc<=p.issued_at_utc AND m.expires_at_utc>=p.expires_at_utc
     AND m.expires_at_utc>UTC_TIMESTAMP(6) AND a.account_state=1 AND a.security_revision=p.account_revision
     AND a.mailbox_verified_at_utc IS NOT NULL AND s.session_id=p.session_id
     AND s.session_revision=p.session_revision AND s.account_revision=p.account_revision
     AND s.membership_revision=p.membership_revision AND s.revoked_at_utc IS NULL
     AND s.expires_at_utc>=p.expires_at_utc AND s.expires_at_utc>UTC_TIMESTAMP(6)
     AND f.factor_kind=1 AND f.factor_state=1 AND f.revoked_at_utc IS NULL AND f.factor_revision=p.factor_revision
     AND t.lifecycle_state=3 AND t.catalog_revision=p.catalog_revision
     AND f.last_accepted_step=p.accepted_step)
     AND ((p.command_code=1 AND NOT EXISTS(SELECT 1 FROM c06_delegation_role r
     WHERE r.tenant_id=p.tenant_id AND (r.role_id=p.role_id OR r.role_code=p.role_code)))
 OR (p.command_code=2 AND EXISTS(SELECT 1 FROM c06_delegation_role r
     WHERE r.tenant_id=p.tenant_id AND r.role_id=p.role_id AND r.role_code=p.role_code
       AND r.revision=1 AND r.retired_at_utc IS NULL AND r.created_at_utc<=p.issued_at_utc))))
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 owner role event denied'; END IF;
 SELECT command_code,role_code INTO selected_command,selected_code FROM c06_owner_role_confirmation
 WHERE tenant_id=NEW.tenant_id AND challenge_hmac=NEW.challenge_hmac;
 IF selected_command=1 THEN
   INSERT INTO c06_delegation_role(tenant_id,role_id,role_code,revision,created_at_utc,retired_at_utc)
   VALUES(NEW.tenant_id,NEW.role_id,selected_code,1,NEW.recorded_at_utc,NULL);
 ELSEIF selected_command=2 THEN
   UPDATE c06_delegation_role SET revision=2,retired_at_utc=NEW.recorded_at_utc
   WHERE tenant_id=NEW.tenant_id AND role_id=NEW.role_id AND role_code=selected_code
     AND revision=1 AND retired_at_utc IS NULL;
   IF ROW_COUNT()<>1 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 owner role retirement CAS denied'; END IF;
 ELSE SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 owner role command denied'; END IF;
END$$
CREATE TRIGGER trg_c06_oure_no_update BEFORE UPDATE ON c06_owner_role_event FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 owner role event immutable'; END$$
CREATE TRIGGER trg_c06_oure_no_delete BEFORE DELETE ON c06_owner_role_event FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 owner role event immutable'; END$$
DELIMITER ;
-- No new privilege or automatic activation.

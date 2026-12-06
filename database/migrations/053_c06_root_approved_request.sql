-- C06-11: independently approved root request, not a grant.
-- Requires 038-041. Empty schema; no seeds or GRANT statements.
-- Only a separately authorized registrar may record institutional approval.
-- Operational readers must use the same transaction for this source, live
-- policy/authority, real MFA, terminal event and exact root change.
CREATE TABLE c06_root_approved_request (
 request_id BINARY(16) NOT NULL,
 tenant_id BINARY(16) NOT NULL,
 approval_ref BINARY(16) NOT NULL,
 root_reference BINARY(16) NOT NULL,
 command_code TINYINT UNSIGNED NOT NULL,
 policy_revision BIGINT NOT NULL,
 owner_account_id BINARY(16) NOT NULL,
 owner_membership_id BINARY(16) NOT NULL,
 branch_id BINARY(16) NOT NULL,
 resource_id BINARY(16) NOT NULL,
 action_id VARCHAR(120) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
 expected_revision BIGINT NOT NULL,
 account_revision BIGINT NOT NULL,
 membership_revision BIGINT NOT NULL,
 entitlement_revision BIGINT NOT NULL,
 ceiling_revision BIGINT NOT NULL,
 catalog_revision BIGINT NULL,
 source_grant_id BINARY(16) NOT NULL,
 source_revision BIGINT NOT NULL,
 resource_owner_account_id BINARY(16) NOT NULL,
 may_assign BOOLEAN NOT NULL,
 may_revoke BOOLEAN NOT NULL,
 root_valid_from_utc DATETIME(6) NULL,
 root_valid_until_utc DATETIME(6) NOT NULL,
 root_recorded_at_utc DATETIME(6) NULL,
 recorded_at_utc DATETIME(6) NOT NULL,
 deadline_utc DATETIME(6) NOT NULL,
 PRIMARY KEY(request_id),
 UNIQUE KEY uq_c06_rar_tenant_request(tenant_id,request_id),
 UNIQUE KEY uq_c06_rar_approval(tenant_id,approval_ref),
 CONSTRAINT fk_c06_rar_policy FOREIGN KEY(tenant_id,policy_revision)
   REFERENCES c06_root_policy_revision(tenant_id,revision),
 CONSTRAINT fk_c06_rar_scope FOREIGN KEY(tenant_id,owner_membership_id,branch_id,resource_id,action_id)
   REFERENCES c06_delegation_ceiling(tenant_id,actor_membership_id,branch_id,resource_id,action_id),
 CONSTRAINT ck_c06_rar_refs CHECK(request_id<>UNHEX(REPEAT('00',16))
   AND approval_ref<>UNHEX(REPEAT('00',16)) AND approval_ref<>request_id
   AND root_reference<>UNHEX(REPEAT('00',16)) AND owner_account_id<>UNHEX(REPEAT('00',16))
   AND source_grant_id<>UNHEX(REPEAT('00',16)) AND resource_owner_account_id<>UNHEX(REPEAT('00',16))
   AND action_id='identity.private.read' AND policy_revision>0 AND account_revision>0
   AND membership_revision>0 AND entitlement_revision>0 AND ceiling_revision=1 AND source_revision>0),
 CONSTRAINT ck_c06_rar_faculties CHECK(may_assign IN(0,1) AND may_revoke IN(0,1)
   AND (may_assign=1 OR may_revoke=1)),
 CONSTRAINT ck_c06_rar_command CHECK(
   (command_code=1 AND expected_revision=0 AND catalog_revision IS NOT NULL AND catalog_revision>0
    AND root_valid_from_utc IS NULL AND root_recorded_at_utc IS NULL AND root_valid_until_utc>deadline_utc)
   OR (command_code=2 AND expected_revision=1 AND catalog_revision IS NULL
    AND root_valid_from_utc IS NOT NULL AND root_recorded_at_utc IS NOT NULL
    AND root_valid_from_utc<=root_recorded_at_utc AND root_recorded_at_utc<root_valid_until_utc
    AND root_recorded_at_utc<=recorded_at_utc)),
 CONSTRAINT ck_c06_rar_window CHECK(recorded_at_utc<deadline_utc
   AND deadline_utc<=recorded_at_utc+INTERVAL 5 MINUTE)
) ENGINE=InnoDB;

CREATE TABLE c06_root_approved_request_cancellation (
 tenant_id BINARY(16) NOT NULL,
 request_id BINARY(16) NOT NULL,
 approval_ref BINARY(16) NOT NULL,
 recorded_at_utc DATETIME(6) NOT NULL,
 PRIMARY KEY(tenant_id,request_id),
 UNIQUE KEY uq_c06_rac_approval(tenant_id,approval_ref),
 CONSTRAINT fk_c06_rac_request FOREIGN KEY(tenant_id,request_id)
   REFERENCES c06_root_approved_request(tenant_id,request_id),
 CONSTRAINT ck_c06_rac_ref CHECK(approval_ref<>UNHEX(REPEAT('00',16)) AND approval_ref<>request_id)
) ENGINE=InnoDB;

DELIMITER $$
CREATE TRIGGER trg_c06_rar_insert BEFORE INSERT ON c06_root_approved_request FOR EACH ROW
BEGIN
 DECLARE current_policy BIGINT DEFAULT NULL;
 DECLARE policy_until DATETIME(6) DEFAULT NULL;
 DECLARE policy_enabled BOOLEAN DEFAULT NULL;
 DECLARE locked_tenant BINARY(16) DEFAULT NULL;
 -- Align the registrar with the protected policy epoch lock.
 SELECT tenant_id INTO locked_tenant FROM c04_tenant_catalog
   WHERE tenant_id=NEW.tenant_id FOR UPDATE;
 SELECT revision,valid_until_utc,IF(NEW.command_code=1,issue_enabled,withdrawal_enabled)
 INTO current_policy,policy_until,policy_enabled FROM c06_root_policy_revision
 WHERE tenant_id=NEW.tenant_id ORDER BY revision DESC LIMIT 1 FOR SHARE;
 IF locked_tenant IS NULL OR current_policy IS NULL OR current_policy<>NEW.policy_revision
 OR policy_enabled<>1 OR NEW.recorded_at_utc>UTC_TIMESTAMP(6)
 OR NEW.deadline_utc<=UTC_TIMESTAMP(6) OR NEW.deadline_utc>policy_until
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root approved request policy denied'; END IF;
END$$
CREATE TRIGGER trg_c06_rar_no_update BEFORE UPDATE ON c06_root_approved_request FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root approved request immutable'; END$$
CREATE TRIGGER trg_c06_rar_no_delete BEFORE DELETE ON c06_root_approved_request FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root approved request immutable'; END$$
CREATE TRIGGER trg_c06_rac_insert BEFORE INSERT ON c06_root_approved_request_cancellation FOR EACH ROW
BEGIN
 DECLARE approved_at DATETIME(6) DEFAULT NULL;
 DECLARE source_approval BINARY(16) DEFAULT NULL;
 -- Lock the exact request before cancellation. A resolver holds its shared
 -- lock through terminal commit; an accepted cancellation cannot race it.
 SELECT recorded_at_utc,approval_ref INTO approved_at,source_approval
 FROM c06_root_approved_request WHERE tenant_id=NEW.tenant_id AND request_id=NEW.request_id FOR UPDATE;
 IF approved_at IS NULL OR NEW.approval_ref=source_approval OR NEW.recorded_at_utc<approved_at
 OR NEW.recorded_at_utc>UTC_TIMESTAMP(6)
 OR EXISTS(SELECT 1 FROM c06_root_governance_event WHERE tenant_id=NEW.tenant_id AND request_id=NEW.request_id)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root approved request cancellation denied'; END IF;
END$$
CREATE TRIGGER trg_c06_rac_no_update BEFORE UPDATE ON c06_root_approved_request_cancellation FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root request cancellation immutable'; END$$
CREATE TRIGGER trg_c06_rac_no_delete BEFORE DELETE ON c06_root_approved_request_cancellation FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root request cancellation immutable'; END$$
DELIMITER ;

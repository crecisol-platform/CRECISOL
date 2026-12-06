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
-- Independent SQL approval/cancellation guards; original guards still apply.
CREATE TRIGGER trg_c06_rmc_approved BEFORE INSERT ON c06_root_mfa_challenge
FOR EACH ROW PRECEDES trg_c06_rmc_insert
BEGIN
 DECLARE approved_request BINARY(16) DEFAULT NULL;
 DECLARE cancelled_request BINARY(16) DEFAULT NULL;
 SELECT r.request_id INTO approved_request FROM c06_root_approved_request r
 WHERE r.tenant_id=NEW.tenant_id AND r.request_id=NEW.request_id
 AND r.root_reference=NEW.root_reference AND r.command_code=NEW.command_code
 AND r.policy_revision=NEW.policy_revision AND r.deadline_utc=NEW.deadline_utc
 AND r.recorded_at_utc<=NEW.issued_at_utc AND NEW.issued_at_utc<r.deadline_utc
 AND r.deadline_utc>UTC_TIMESTAMP(6) FOR SHARE;
 SELECT c.request_id INTO cancelled_request FROM c06_root_approved_request_cancellation c
 WHERE c.tenant_id=NEW.tenant_id AND c.request_id=NEW.request_id FOR SHARE;
 IF approved_request IS NULL OR cancelled_request IS NOT NULL
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root approved request required'; END IF;
END$$
CREATE TRIGGER trg_c06_rmp_approved BEFORE INSERT ON c06_root_mfa_proof
FOR EACH ROW PRECEDES trg_c06_rmp_insert
BEGIN
 DECLARE approved_request BINARY(16) DEFAULT NULL;
 DECLARE cancelled_request BINARY(16) DEFAULT NULL;
 SELECT r.request_id INTO approved_request FROM c06_root_approved_request r
 WHERE r.tenant_id=NEW.tenant_id AND r.request_id=NEW.request_id
 AND EXISTS(SELECT 1 FROM c06_root_mfa_challenge c
 WHERE c.tenant_id=r.tenant_id AND c.request_id=r.request_id AND c.stage_code=NEW.stage_code
 AND c.challenge_id=NEW.proof_id AND c.operator_id=NEW.operator_id
 AND c.root_reference=r.root_reference AND c.command_code=r.command_code
 AND c.policy_revision=r.policy_revision AND c.deadline_utc=r.deadline_utc)
 AND r.recorded_at_utc<=NEW.consumed_at_utc AND NEW.consumed_at_utc<r.deadline_utc
 AND r.deadline_utc>UTC_TIMESTAMP(6) FOR SHARE;
 SELECT c.request_id INTO cancelled_request FROM c06_root_approved_request_cancellation c
 WHERE c.tenant_id=NEW.tenant_id AND c.request_id=NEW.request_id FOR SHARE;
 IF approved_request IS NULL OR cancelled_request IS NOT NULL
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root approved request required'; END IF;
END$$
CREATE TRIGGER trg_c06_rge_approved BEFORE INSERT ON c06_root_governance_event
FOR EACH ROW PRECEDES trg_c06_rge_apply
BEGIN
 DECLARE approved_request BINARY(16) DEFAULT NULL;
 DECLARE cancelled_request BINARY(16) DEFAULT NULL;
 SELECT r.request_id INTO approved_request FROM c06_root_approved_request r
 WHERE r.tenant_id=NEW.tenant_id AND r.request_id=NEW.request_id
 AND r.root_reference=NEW.root_approval_ref AND r.command_code=NEW.command_code
 AND r.policy_revision=NEW.policy_revision AND r.expected_revision+1=NEW.root_revision
 AND r.owner_account_id=NEW.owner_account_id AND r.owner_membership_id=NEW.owner_membership_id
 AND r.branch_id=NEW.branch_id AND r.resource_id=NEW.resource_id AND r.action_id=NEW.action_id
 AND r.account_revision=NEW.account_revision AND r.membership_revision=NEW.membership_revision
 AND r.entitlement_revision=NEW.entitlement_revision AND r.ceiling_revision=NEW.ceiling_revision
 AND (r.catalog_revision<=>NEW.catalog_revision)
 AND r.source_grant_id=NEW.source_grant_id AND r.source_revision=NEW.source_revision
 AND r.resource_owner_account_id=NEW.resource_owner_account_id
 AND r.may_assign=NEW.may_assign AND r.may_revoke=NEW.may_revoke
 AND r.root_valid_until_utc=NEW.root_valid_until_utc
 AND (r.command_code=1 OR (r.root_valid_from_utc=NEW.root_valid_from_utc
 AND r.root_recorded_at_utc=NEW.root_recorded_at_utc))
 AND r.recorded_at_utc<=NEW.recorded_at_utc AND NEW.recorded_at_utc<r.deadline_utc
 AND r.deadline_utc>UTC_TIMESTAMP(6) FOR SHARE;
 SELECT c.request_id INTO cancelled_request FROM c06_root_approved_request_cancellation c
 WHERE c.tenant_id=NEW.tenant_id AND c.request_id=NEW.request_id FOR SHARE;
 IF approved_request IS NULL OR cancelled_request IS NOT NULL
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root approved request required'; END IF;
END$$
DELIMITER ;

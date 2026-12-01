-- C06-11 candidate: protected out-of-band approval sources only.
-- Requires 024 and 025. Empty tables; no bootstrap, no backfill, no grants.
-- A database maintenance approval is not a verified MFA operation or a
-- commercial entitlement. Future adapters MUST revalidate all current
-- sources under lock and fail closed on absent/revoked/stale evidence.
-- No existing delegation reader or writer is enabled by these tables.
CREATE TABLE c06_owner_admin_authority (
 tenant_id BINARY(16) NOT NULL,
 authority_id BINARY(16) NOT NULL,
 approval_ref BINARY(16) NOT NULL,
 owner_account_id BINARY(16) NOT NULL,
 owner_membership_id BINARY(16) NOT NULL,
 account_revision BIGINT NOT NULL,
 membership_revision BIGINT NOT NULL,
 entitlement_revision BIGINT NOT NULL,
 revision BIGINT NOT NULL DEFAULT 1,
 action_mask TINYINT UNSIGNED NOT NULL,
 branch_id BINARY(16) NULL,
 resource_id BINARY(16) NULL,
 action_id VARCHAR(120) CHARACTER SET ascii COLLATE ascii_bin NULL,
 may_assign BOOLEAN NOT NULL,
 may_revoke BOOLEAN NOT NULL,
 valid_from_utc DATETIME(6) NOT NULL,
 valid_until_utc DATETIME(6) NOT NULL,
 recorded_at_utc DATETIME(6) NOT NULL,
 revoked_at_utc DATETIME(6) NULL,
 PRIMARY KEY(tenant_id,authority_id),
 UNIQUE KEY uq_c06_oaa_approval(tenant_id,approval_ref),
 KEY ix_c06_oaa_owner(tenant_id,owner_membership_id,revision,valid_until_utc),
 CONSTRAINT fk_c06_oaa_member FOREIGN KEY(tenant_id,owner_membership_id)
   REFERENCES c05_identity_membership(tenant_id,membership_id),
 CONSTRAINT fk_c06_oaa_account FOREIGN KEY(owner_account_id)
   REFERENCES c05_identity_account(account_id),
 CONSTRAINT fk_c06_oaa_entitlement FOREIGN KEY(tenant_id)
   REFERENCES c06_delegation_lab_entitlement(tenant_id),
 CONSTRAINT fk_c06_oaa_resource FOREIGN KEY(tenant_id,branch_id,resource_id)
   REFERENCES c05_identity_private_resource(tenant_id,branch_id,resource_id),
 CONSTRAINT ck_c06_oaa_refs CHECK(authority_id<>UNHEX(REPEAT('00',16))
   AND approval_ref<>UNHEX(REPEAT('00',16)) AND authority_id<>approval_ref
   AND account_revision>0 AND membership_revision>0 AND entitlement_revision>0),
 CONSTRAINT ck_c06_oaa_scope CHECK(
   (action_mask IN(1,2,3) AND branch_id IS NULL AND resource_id IS NULL AND action_id IS NULL
     AND may_assign=0 AND may_revoke=0)
   OR (action_mask IN(4,8,12) AND branch_id IS NOT NULL AND resource_id IS NOT NULL
     AND action_id IS NOT NULL AND action_id='identity.private.read'
     AND may_assign IN(0,1) AND may_revoke IN(0,1)
     AND ((action_mask IN(4,12) AND (may_assign=1 OR may_revoke=1))
       OR (action_mask=8 AND may_assign=0 AND may_revoke=0)))),
 CONSTRAINT ck_c06_oaa_window CHECK(valid_from_utc<=recorded_at_utc AND recorded_at_utc<valid_until_utc),
 CONSTRAINT ck_c06_oaa_lifecycle CHECK((revision=1 AND revoked_at_utc IS NULL)
   OR (revision=2 AND revoked_at_utc IS NOT NULL AND revoked_at_utc>=recorded_at_utc))
) ENGINE=InnoDB;

-- A root approval is independently recorded for one exact pre-existing
-- owner ceiling. An administrator ceiling can never be a root approval.
-- Record the source grant/ownership and revisions, not private content.
-- The future reader must recheck the live ceiling, source, owner and
-- entitlement; an old approval row is not a standing authorization.
CREATE TABLE c06_owner_root_ceiling (
 tenant_id BINARY(16) NOT NULL,
 root_approval_ref BINARY(16) NOT NULL,
 owner_account_id BINARY(16) NOT NULL,
 owner_membership_id BINARY(16) NOT NULL,
 branch_id BINARY(16) NOT NULL,
 resource_id BINARY(16) NOT NULL,
 action_id VARCHAR(120) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
 account_revision BIGINT NOT NULL,
 membership_revision BIGINT NOT NULL,
 entitlement_revision BIGINT NOT NULL,
 ceiling_revision BIGINT NOT NULL,
 source_grant_id BINARY(16) NOT NULL,
 source_revision BIGINT NOT NULL,
 resource_owner_account_id BINARY(16) NOT NULL,
 may_assign BOOLEAN NOT NULL,
 may_revoke BOOLEAN NOT NULL,
 valid_from_utc DATETIME(6) NOT NULL,
 valid_until_utc DATETIME(6) NOT NULL,
 recorded_at_utc DATETIME(6) NOT NULL,
 revision BIGINT NOT NULL DEFAULT 1,
 revoked_at_utc DATETIME(6) NULL,
 PRIMARY KEY(tenant_id,root_approval_ref),
 UNIQUE KEY uq_c06_orc_exact(tenant_id,owner_membership_id,branch_id,resource_id,action_id),
 CONSTRAINT fk_c06_orc_ceiling FOREIGN KEY(tenant_id,owner_membership_id,branch_id,resource_id,action_id)
   REFERENCES c06_delegation_ceiling(tenant_id,actor_membership_id,branch_id,resource_id,action_id),
 CONSTRAINT fk_c06_orc_owner FOREIGN KEY(owner_account_id) REFERENCES c05_identity_account(account_id),
 CONSTRAINT fk_c06_orc_resource_owner FOREIGN KEY(resource_owner_account_id) REFERENCES c05_identity_account(account_id),
 CONSTRAINT fk_c06_orc_entitlement FOREIGN KEY(tenant_id)
   REFERENCES c06_delegation_lab_entitlement(tenant_id),
 CONSTRAINT fk_c06_orc_source FOREIGN KEY(tenant_id,source_grant_id)
   REFERENCES c05_identity_resource_grant(tenant_id,grant_id),
 CONSTRAINT ck_c06_orc_refs CHECK(root_approval_ref<>UNHEX(REPEAT('00',16))
   AND source_grant_id<>UNHEX(REPEAT('00',16)) AND account_revision>0
   AND membership_revision>0 AND entitlement_revision>0 AND ceiling_revision=1 AND source_revision>0),
 CONSTRAINT ck_c06_orc_flags CHECK(action_id='identity.private.read' AND may_assign IN(0,1)
   AND may_revoke IN(0,1) AND (may_assign=1 OR may_revoke=1)),
 CONSTRAINT ck_c06_orc_window CHECK(valid_from_utc<=recorded_at_utc AND recorded_at_utc<valid_until_utc),
 CONSTRAINT ck_c06_orc_lifecycle CHECK((revision=1 AND revoked_at_utc IS NULL)
   OR (revision=2 AND revoked_at_utc IS NOT NULL AND revoked_at_utc>=recorded_at_utc))
) ENGINE=InnoDB;

DELIMITER $$
CREATE TRIGGER trg_c06_oaa_insert BEFORE INSERT ON c06_owner_admin_authority FOR EACH ROW
BEGIN
 IF NEW.revision<>1 OR NEW.revoked_at_utc IS NOT NULL OR NEW.recorded_at_utc>UTC_TIMESTAMP(6)
 OR NEW.valid_until_utc<=UTC_TIMESTAMP(6)
 OR NOT EXISTS(
   SELECT 1 FROM c05_identity_membership m
   JOIN c05_identity_account a ON a.account_id=m.account_id
   JOIN c04_tenant_catalog t ON t.tenant_id=m.tenant_id
   JOIN c06_delegation_lab_entitlement e ON e.tenant_id=m.tenant_id
   WHERE m.tenant_id=NEW.tenant_id AND m.membership_id=NEW.owner_membership_id
     AND m.account_id=NEW.owner_account_id AND m.membership_state=1
     AND m.role_code IN('OWNER','tenant-owner') AND m.approval_revision=NEW.membership_revision
     AND m.granted_at_utc<=NEW.valid_from_utc AND m.expires_at_utc>=NEW.valid_until_utc
     AND a.account_state=1 AND a.mailbox_verified_at_utc IS NOT NULL
     AND a.security_revision=NEW.account_revision AND t.lifecycle_state=3
     AND e.enabled=1 AND e.revision=NEW.entitlement_revision
     AND e.valid_from_utc<=NEW.valid_from_utc AND e.valid_until_utc>=NEW.valid_until_utc)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 owner approval context denied'; END IF;
 IF NEW.action_mask IN(4,8,12) AND NOT EXISTS(
   SELECT 1 FROM c05_identity_private_resource r
   JOIN c05_identity_branch b ON b.tenant_id=r.tenant_id AND b.branch_id=r.branch_id
   WHERE r.tenant_id=NEW.tenant_id AND r.branch_id=NEW.branch_id AND r.resource_id=NEW.resource_id)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 owner approval scope denied'; END IF;
END$$
CREATE TRIGGER trg_c06_oaa_revoke BEFORE UPDATE ON c06_owner_admin_authority FOR EACH ROW
BEGIN
 IF NOT (NEW.tenant_id<=>OLD.tenant_id) OR NOT (NEW.authority_id<=>OLD.authority_id)
 OR NOT (NEW.approval_ref<=>OLD.approval_ref) OR NOT (NEW.owner_account_id<=>OLD.owner_account_id)
 OR NOT (NEW.owner_membership_id<=>OLD.owner_membership_id)
 OR NOT (NEW.account_revision<=>OLD.account_revision) OR NOT (NEW.membership_revision<=>OLD.membership_revision)
 OR NOT (NEW.entitlement_revision<=>OLD.entitlement_revision) OR NOT (NEW.action_mask<=>OLD.action_mask)
 OR NOT (NEW.branch_id<=>OLD.branch_id) OR NOT (NEW.resource_id<=>OLD.resource_id)
 OR NOT (NEW.action_id<=>OLD.action_id) OR NOT (NEW.may_assign<=>OLD.may_assign)
 OR NOT (NEW.may_revoke<=>OLD.may_revoke) OR NOT (NEW.valid_from_utc<=>OLD.valid_from_utc)
 OR NOT (NEW.valid_until_utc<=>OLD.valid_until_utc) OR NOT (NEW.recorded_at_utc<=>OLD.recorded_at_utc)
 OR OLD.revision<>1 OR NEW.revision<>2 OR OLD.revoked_at_utc IS NOT NULL
 OR NEW.revoked_at_utc IS NULL OR NEW.revoked_at_utc>UTC_TIMESTAMP(6)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 owner approval immutable except terminal withdrawal'; END IF;
END$$
CREATE TRIGGER trg_c06_oaa_no_delete BEFORE DELETE ON c06_owner_admin_authority FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 owner approval history immutable'; END$$

CREATE TRIGGER trg_c06_orc_insert BEFORE INSERT ON c06_owner_root_ceiling FOR EACH ROW
BEGIN
 IF NEW.revision<>1 OR NEW.revoked_at_utc IS NOT NULL OR NEW.recorded_at_utc>UTC_TIMESTAMP(6)
 OR NEW.valid_until_utc<=UTC_TIMESTAMP(6)
 OR NOT EXISTS(
   SELECT 1 FROM c06_delegation_ceiling c
   JOIN c05_identity_membership m ON m.tenant_id=c.tenant_id AND m.membership_id=c.actor_membership_id
   JOIN c05_identity_account a ON a.account_id=m.account_id
   JOIN c04_tenant_catalog t ON t.tenant_id=c.tenant_id
   JOIN c06_delegation_lab_entitlement e ON e.tenant_id=c.tenant_id
   JOIN c05_identity_private_resource r ON r.tenant_id=c.tenant_id AND r.branch_id=c.branch_id AND r.resource_id=c.resource_id
   JOIN c05_identity_branch b ON b.tenant_id=r.tenant_id AND b.branch_id=r.branch_id
   JOIN c05_identity_resource_grant g ON g.tenant_id=c.tenant_id AND g.grant_id=NEW.source_grant_id
   WHERE c.tenant_id=NEW.tenant_id AND c.actor_membership_id=NEW.owner_membership_id
     AND c.branch_id=NEW.branch_id AND c.resource_id=NEW.resource_id AND c.action_id=NEW.action_id
     AND c.revision=NEW.ceiling_revision AND c.revoked_at_utc IS NULL
     AND c.valid_from_utc<=NEW.valid_from_utc AND c.valid_until_utc>=NEW.valid_until_utc
     AND c.may_assign>=NEW.may_assign AND c.may_revoke>=NEW.may_revoke
     AND m.account_id=NEW.owner_account_id AND m.role_code IN('OWNER','tenant-owner')
     AND m.membership_state=1 AND m.approval_revision=NEW.membership_revision
     AND m.granted_at_utc<=NEW.valid_from_utc AND m.expires_at_utc>=NEW.valid_until_utc
     AND a.account_state=1 AND a.mailbox_verified_at_utc IS NOT NULL AND a.security_revision=NEW.account_revision
     AND t.lifecycle_state=3 AND e.enabled=1 AND e.revision=NEW.entitlement_revision
     AND e.valid_from_utc<=NEW.valid_from_utc AND e.valid_until_utc>=NEW.valid_until_utc
     AND b.active=1 AND r.resource_state=1 AND r.owner_account_id=NEW.resource_owner_account_id
     AND g.account_id=m.account_id AND g.branch_id=c.branch_id AND g.permission_code='RESOURCE_READ'
     AND g.grant_revision=NEW.source_revision AND g.revoked_at_utc IS NULL
     AND g.granted_at_utc<=NEW.valid_from_utc AND g.expires_at_utc>=NEW.valid_until_utc
     AND ((g.scope_kind=2 AND g.resource_id IS NULL) OR
          (g.scope_kind=1 AND g.resource_id=c.resource_id AND r.owner_account_id=m.account_id))
     AND NOT EXISTS(
       SELECT 1 FROM c05_identity_resource_grant other
       WHERE other.tenant_id=g.tenant_id AND other.account_id=g.account_id
         AND other.branch_id=g.branch_id AND other.permission_code='RESOURCE_READ'
         AND other.grant_id<>g.grant_id AND other.revoked_at_utc IS NULL
         AND other.granted_at_utc<=NEW.recorded_at_utc AND other.expires_at_utc>NEW.recorded_at_utc
         AND ((other.scope_kind=1 AND other.resource_id=c.resource_id)
           OR (other.scope_kind=2 AND other.resource_id IS NULL))))
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root ceiling provenance denied'; END IF;
END$$
CREATE TRIGGER trg_c06_orc_revoke BEFORE UPDATE ON c06_owner_root_ceiling FOR EACH ROW
BEGIN
 IF NOT (NEW.tenant_id<=>OLD.tenant_id) OR NOT (NEW.root_approval_ref<=>OLD.root_approval_ref)
 OR NOT (NEW.owner_account_id<=>OLD.owner_account_id) OR NOT (NEW.owner_membership_id<=>OLD.owner_membership_id)
 OR NOT (NEW.branch_id<=>OLD.branch_id) OR NOT (NEW.resource_id<=>OLD.resource_id) OR NOT (NEW.action_id<=>OLD.action_id)
 OR NOT (NEW.account_revision<=>OLD.account_revision) OR NOT (NEW.membership_revision<=>OLD.membership_revision)
 OR NOT (NEW.entitlement_revision<=>OLD.entitlement_revision) OR NOT (NEW.ceiling_revision<=>OLD.ceiling_revision)
 OR NOT (NEW.source_grant_id<=>OLD.source_grant_id) OR NOT (NEW.source_revision<=>OLD.source_revision)
 OR NOT (NEW.resource_owner_account_id<=>OLD.resource_owner_account_id)
 OR NOT (NEW.may_assign<=>OLD.may_assign) OR NOT (NEW.may_revoke<=>OLD.may_revoke)
 OR NOT (NEW.valid_from_utc<=>OLD.valid_from_utc) OR NOT (NEW.valid_until_utc<=>OLD.valid_until_utc)
 OR NOT (NEW.recorded_at_utc<=>OLD.recorded_at_utc)
 OR OLD.revision<>1 OR NEW.revision<>2 OR OLD.revoked_at_utc IS NOT NULL
 OR NEW.revoked_at_utc IS NULL OR NEW.revoked_at_utc>UTC_TIMESTAMP(6)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root ceiling approval immutable except terminal withdrawal'; END IF;
END$$
CREATE TRIGGER trg_c06_orc_no_delete BEFORE DELETE ON c06_owner_root_ceiling FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root ceiling approval history immutable'; END$$
DELIMITER ;
-- No product user can provision these sources. No new runtime grants.
-- A future reader must compare root flags and windows as well as IDs.

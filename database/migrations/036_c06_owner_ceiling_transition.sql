-- C06-11 candidate 036: exact owner ceiling transitions, isolated only.
-- Requires 024/025/034. No seeds, grants or production activation.
-- Do NOT provision a writer until every effective delegation read and write
-- revalidates the persisted root and issuance. SQL metadata does not verify TOTP;
-- the future authenticated backend must verify it and atomically commit audit.
CREATE TABLE c06_owner_ceiling_confirmation (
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
 recipient_account_id BINARY(16) NOT NULL,
 recipient_membership_id BINARY(16) NOT NULL,
 recipient_account_revision BIGINT NOT NULL,
 recipient_membership_revision BIGINT NOT NULL,
 branch_id BINARY(16) NOT NULL,
 resource_id BINARY(16) NOT NULL,
 action_id VARCHAR(120) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
 command_code TINYINT UNSIGNED NOT NULL,
 expected_revision BIGINT NOT NULL,
 prior_issue_event_id BINARY(16) NULL,
 parent_revision BIGINT NOT NULL,
 root_approval_ref BINARY(16) NULL,
 source_grant_id BINARY(16) NULL,
 source_revision BIGINT NOT NULL,
 resource_owner_account_id BINARY(16) NULL,
 may_assign BOOLEAN NOT NULL,
 may_revoke BOOLEAN NOT NULL,
 ceiling_until_utc DATETIME(6) NULL,
 binding_hmac BINARY(32) NOT NULL,
 issued_at_utc DATETIME(6) NOT NULL,
 expires_at_utc DATETIME(6) NOT NULL,
 consumed_at_utc DATETIME(6) NULL,
 accepted_step BIGINT NULL,
 PRIMARY KEY(tenant_id,challenge_hmac),
 UNIQUE KEY uq_c06_oucc_token(challenge_hmac),
 UNIQUE KEY uq_c06_oucc_step(owner_account_id,factor_id,accepted_step),
 KEY ix_c06_oucc_pending(tenant_id,session_id,consumed_at_utc,expires_at_utc),
 CONSTRAINT fk_c06_oucc_owner FOREIGN KEY(tenant_id,owner_membership_id) REFERENCES c05_identity_membership(tenant_id,membership_id),
 CONSTRAINT fk_c06_oucc_recipient FOREIGN KEY(tenant_id,recipient_membership_id) REFERENCES c05_identity_membership(tenant_id,membership_id),
 CONSTRAINT fk_c06_oucc_owner_account FOREIGN KEY(owner_account_id) REFERENCES c05_identity_account(account_id),
 CONSTRAINT fk_c06_oucc_rec_account FOREIGN KEY(recipient_account_id) REFERENCES c05_identity_account(account_id),
 CONSTRAINT fk_c06_oucc_resource_owner FOREIGN KEY(resource_owner_account_id) REFERENCES c05_identity_account(account_id),
 CONSTRAINT fk_c06_oucc_session FOREIGN KEY(tenant_id,session_id) REFERENCES c05_identity_session(tenant_id,session_id),
 CONSTRAINT fk_c06_oucc_authority FOREIGN KEY(tenant_id,authority_id) REFERENCES c06_owner_admin_authority(tenant_id,authority_id),
 CONSTRAINT fk_c06_oucc_resource FOREIGN KEY(tenant_id,branch_id,resource_id) REFERENCES c05_identity_private_resource(tenant_id,branch_id,resource_id),
 CONSTRAINT fk_c06_oucc_root FOREIGN KEY(tenant_id,root_approval_ref) REFERENCES c06_owner_root_ceiling(tenant_id,root_approval_ref),
 CONSTRAINT fk_c06_oucc_source FOREIGN KEY(tenant_id,source_grant_id) REFERENCES c05_identity_resource_grant(tenant_id,grant_id),
 CONSTRAINT ck_c06_oucc_identity CHECK(owner_account_id<>recipient_account_id AND owner_membership_id<>recipient_membership_id
   AND challenge_hmac<>UNHEX(REPEAT('00',32)) AND binding_hmac<>UNHEX(REPEAT('00',32))
   AND factor_id<>UNHEX(REPEAT('00',16)) AND approval_ref<>UNHEX(REPEAT('00',16))),
 CONSTRAINT ck_c06_oucc_revision CHECK(session_revision>0 AND account_revision>0 AND membership_revision>0
   AND factor_revision>0 AND host_revision>0 AND catalog_revision>0 AND authority_revision=1 AND entitlement_revision>0
   AND recipient_account_revision>0 AND recipient_membership_revision>0),
 CONSTRAINT ck_c06_oucc_action CHECK(action_id='identity.private.read' AND may_assign IN(0,1) AND may_revoke IN(0,1)),
 CONSTRAINT ck_c06_oucc_command CHECK(
   (command_code=1 AND expected_revision=0 AND prior_issue_event_id IS NULL AND parent_revision=1
     AND root_approval_ref IS NOT NULL AND source_grant_id IS NOT NULL AND source_revision>0
     AND resource_owner_account_id IS NOT NULL AND (may_assign=1 OR may_revoke=1)
     AND ceiling_until_utc IS NOT NULL AND ceiling_until_utc>=expires_at_utc)
   OR (command_code=2 AND expected_revision=1 AND prior_issue_event_id IS NOT NULL AND parent_revision=0
     AND root_approval_ref IS NULL AND source_grant_id IS NULL AND source_revision=0
     AND resource_owner_account_id IS NULL AND may_assign=0 AND may_revoke=0 AND ceiling_until_utc IS NULL)),
 CONSTRAINT ck_c06_oucc_window CHECK(expires_at_utc>issued_at_utc AND TIMESTAMPDIFF(MICROSECOND,issued_at_utc,expires_at_utc)<=300000000),
 CONSTRAINT ck_c06_oucc_consumption CHECK((consumed_at_utc IS NULL AND accepted_step IS NULL) OR
   (consumed_at_utc IS NOT NULL AND accepted_step IS NOT NULL AND accepted_step>0
    AND consumed_at_utc>=issued_at_utc AND consumed_at_utc<expires_at_utc))
) ENGINE=InnoDB;

CREATE TABLE c06_owner_ceiling_event (
 tenant_id BINARY(16) NOT NULL,
 event_id BINARY(16) NOT NULL,
 challenge_hmac BINARY(32) NOT NULL,
 recipient_membership_id BINARY(16) NOT NULL,
 branch_id BINARY(16) NOT NULL,
 resource_id BINARY(16) NOT NULL,
 action_id VARCHAR(120) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
 revision BIGINT NOT NULL,
 recorded_at_utc DATETIME(6) NOT NULL,
 PRIMARY KEY(tenant_id,event_id),
 UNIQUE KEY uq_c06_ouce_confirmation(tenant_id,challenge_hmac),
 UNIQUE KEY uq_c06_ouce_transition(tenant_id,recipient_membership_id,branch_id,resource_id,action_id,revision),
 CONSTRAINT fk_c06_ouce_confirmation FOREIGN KEY(tenant_id,challenge_hmac) REFERENCES c06_owner_ceiling_confirmation(tenant_id,challenge_hmac),
 CONSTRAINT fk_c06_ouce_ceiling FOREIGN KEY(tenant_id,recipient_membership_id,branch_id,resource_id,action_id)
   REFERENCES c06_delegation_ceiling(tenant_id,actor_membership_id,branch_id,resource_id,action_id),
 CONSTRAINT ck_c06_ouce_event CHECK(event_id<>UNHEX(REPEAT('00',16)) AND revision IN(1,2) AND action_id='identity.private.read')
) ENGINE=InnoDB;

DELIMITER $$
CREATE TRIGGER trg_c06_oucc_insert BEFORE INSERT ON c06_owner_ceiling_confirmation FOR EACH ROW
BEGIN
 IF NEW.consumed_at_utc IS NOT NULL OR NEW.accepted_step IS NOT NULL
 OR NEW.issued_at_utc>UTC_TIMESTAMP(6) OR NEW.expires_at_utc<=UTC_TIMESTAMP(6)
 OR NOT EXISTS(SELECT 1 FROM c06_owner_admin_authority au
   JOIN c06_delegation_lab_entitlement e ON e.tenant_id=au.tenant_id
   JOIN c05_identity_membership m ON m.tenant_id=au.tenant_id AND m.membership_id=au.owner_membership_id AND m.account_id=au.owner_account_id
   JOIN c05_identity_account a ON a.account_id=m.account_id
   JOIN c05_identity_session s ON s.tenant_id=m.tenant_id AND s.membership_id=m.membership_id AND s.account_id=a.account_id
   JOIN c05_identity_mfa_factor f ON f.account_id=a.account_id AND f.factor_id=NEW.factor_id
   JOIN c04_tenant_catalog t ON t.tenant_id=m.tenant_id
   JOIN c05_identity_membership rm ON rm.tenant_id=au.tenant_id AND rm.membership_id=NEW.recipient_membership_id
   JOIN c05_identity_account ra ON ra.account_id=rm.account_id
   WHERE au.tenant_id=NEW.tenant_id AND au.authority_id=NEW.authority_id AND au.approval_ref=NEW.approval_ref
     AND au.revision=NEW.authority_revision AND au.revision=1 AND au.revoked_at_utc IS NULL
     AND au.recorded_at_utc<=NEW.issued_at_utc AND au.valid_from_utc<=NEW.issued_at_utc AND au.valid_until_utc>=NEW.expires_at_utc
     AND au.valid_until_utc>UTC_TIMESTAMP(6)
     AND au.action_mask IN(4,8,12) AND (au.action_mask & (4*NEW.command_code))=4*NEW.command_code
     AND au.branch_id=NEW.branch_id AND au.resource_id=NEW.resource_id AND au.action_id=NEW.action_id
     AND au.owner_account_id=NEW.owner_account_id AND au.owner_membership_id=NEW.owner_membership_id
     AND au.account_revision=NEW.account_revision AND au.membership_revision=NEW.membership_revision
     AND au.entitlement_revision=NEW.entitlement_revision AND e.revision=au.entitlement_revision AND e.enabled=1
     AND e.valid_from_utc<=NEW.issued_at_utc AND e.valid_until_utc>=NEW.expires_at_utc AND e.valid_until_utc>UTC_TIMESTAMP(6)
     AND m.membership_state=1 AND m.role_code IN('OWNER','tenant-owner') AND m.approval_revision=NEW.membership_revision
     AND m.granted_at_utc<=NEW.issued_at_utc AND m.expires_at_utc>=NEW.expires_at_utc AND m.expires_at_utc>UTC_TIMESTAMP(6)
     AND a.account_state=1 AND a.security_revision=NEW.account_revision AND a.mailbox_verified_at_utc IS NOT NULL
     AND s.session_id=NEW.session_id AND s.session_revision=NEW.session_revision
     AND s.account_revision=NEW.account_revision AND s.membership_revision=NEW.membership_revision
     AND s.revoked_at_utc IS NULL AND s.expires_at_utc>=NEW.expires_at_utc AND s.expires_at_utc>UTC_TIMESTAMP(6)
     AND f.factor_kind=1 AND f.factor_state=1 AND f.revoked_at_utc IS NULL AND f.factor_revision=NEW.factor_revision
     AND t.lifecycle_state=3 AND t.catalog_revision=NEW.catalog_revision
     AND rm.account_id=NEW.recipient_account_id AND rm.approval_revision=NEW.recipient_membership_revision
     AND ra.security_revision=NEW.recipient_account_revision
     AND rm.membership_id<>m.membership_id AND rm.account_id<>m.account_id)
 OR NOT ((NEW.command_code=1 AND NEW.ceiling_until_utc>UTC_TIMESTAMP(6) AND EXISTS(SELECT 1 FROM c06_owner_root_ceiling root
   JOIN c06_delegation_ceiling parent ON parent.tenant_id=root.tenant_id AND parent.actor_membership_id=root.owner_membership_id
     AND parent.branch_id=root.branch_id AND parent.resource_id=root.resource_id AND parent.action_id=root.action_id
   JOIN c06_owner_admin_authority au ON au.tenant_id=root.tenant_id AND au.authority_id=NEW.authority_id
   JOIN c06_delegation_lab_entitlement e ON e.tenant_id=root.tenant_id
   JOIN c05_identity_membership m ON m.tenant_id=root.tenant_id AND m.membership_id=root.owner_membership_id
   JOIN c05_identity_membership rm ON rm.tenant_id=root.tenant_id AND rm.membership_id=NEW.recipient_membership_id
   JOIN c05_identity_account ra ON ra.account_id=rm.account_id
   JOIN c05_identity_private_resource r ON r.tenant_id=root.tenant_id AND r.branch_id=root.branch_id AND r.resource_id=root.resource_id
   JOIN c05_identity_branch b ON b.tenant_id=r.tenant_id AND b.branch_id=r.branch_id
   JOIN c05_identity_resource_grant g ON g.tenant_id=root.tenant_id AND g.grant_id=root.source_grant_id
   WHERE root.tenant_id=NEW.tenant_id AND root.root_approval_ref=NEW.root_approval_ref AND root.revision=1 AND root.revoked_at_utc IS NULL
     AND root.owner_account_id=NEW.owner_account_id AND root.owner_membership_id=NEW.owner_membership_id
     AND root.account_revision=NEW.account_revision AND root.membership_revision=NEW.membership_revision
     AND root.entitlement_revision=NEW.entitlement_revision AND root.ceiling_revision=NEW.parent_revision
     AND root.branch_id=NEW.branch_id AND root.resource_id=NEW.resource_id AND root.action_id=NEW.action_id
     AND root.source_grant_id=NEW.source_grant_id AND root.source_revision=NEW.source_revision
     AND root.resource_owner_account_id=NEW.resource_owner_account_id AND r.owner_account_id=root.resource_owner_account_id
     AND root.recorded_at_utc<=NEW.issued_at_utc AND root.valid_from_utc<=NEW.issued_at_utc
     AND root.valid_until_utc>=NEW.ceiling_until_utc AND root.valid_until_utc>UTC_TIMESTAMP(6)
     AND parent.revision=root.ceiling_revision AND parent.revoked_at_utc IS NULL
     AND parent.valid_from_utc<=root.valid_from_utc AND parent.valid_until_utc>=root.valid_until_utc
     AND parent.may_assign>=root.may_assign AND parent.may_revoke>=root.may_revoke
     AND root.may_assign>=NEW.may_assign AND root.may_revoke>=NEW.may_revoke
     AND au.may_assign>=NEW.may_assign AND au.may_revoke>=NEW.may_revoke AND au.valid_until_utc>=NEW.ceiling_until_utc
     AND e.revision=root.entitlement_revision AND e.enabled=1
     AND e.valid_from_utc<=root.valid_from_utc AND e.valid_until_utc>=root.valid_until_utc
     AND m.account_id=root.owner_account_id AND m.granted_at_utc<=root.valid_from_utc AND m.expires_at_utc>=root.valid_until_utc
     AND rm.account_id=NEW.recipient_account_id AND rm.role_code IN('ADMIN','tenant-admin') AND rm.membership_state=1
     AND rm.granted_at_utc<=NEW.issued_at_utc AND rm.expires_at_utc>=NEW.ceiling_until_utc
     AND ra.account_state=1 AND ra.mailbox_verified_at_utc IS NOT NULL
     AND b.active=1 AND r.resource_state=1
     AND g.account_id=root.owner_account_id AND g.branch_id=root.branch_id AND g.permission_code='RESOURCE_READ'
     AND g.grant_revision=root.source_revision AND g.revoked_at_utc IS NULL
     AND g.granted_at_utc<=root.valid_from_utc AND g.expires_at_utc>=root.valid_until_utc
     AND ((g.scope_kind=2 AND g.resource_id IS NULL) OR (g.scope_kind=1 AND g.resource_id=root.resource_id AND r.owner_account_id=root.owner_account_id))
     AND NOT EXISTS(SELECT 1 FROM c05_identity_resource_grant other
       WHERE other.tenant_id=g.tenant_id AND other.account_id=g.account_id AND other.branch_id=g.branch_id
         AND other.permission_code='RESOURCE_READ' AND other.grant_id<>g.grant_id AND other.revoked_at_utc IS NULL
         AND other.granted_at_utc<=UTC_TIMESTAMP(6) AND other.expires_at_utc>UTC_TIMESTAMP(6)
         AND ((other.scope_kind=1 AND other.resource_id=root.resource_id) OR (other.scope_kind=2 AND other.resource_id IS NULL)))
     AND NOT EXISTS(SELECT 1 FROM c06_delegation_ceiling child
       WHERE child.tenant_id=NEW.tenant_id AND child.actor_membership_id=NEW.recipient_membership_id
         AND child.branch_id=NEW.branch_id AND child.resource_id=NEW.resource_id AND child.action_id=NEW.action_id)))
 OR (NEW.command_code=2 AND EXISTS(SELECT 1 FROM c06_owner_ceiling_event old_event
   JOIN c06_owner_ceiling_confirmation old_proof ON old_proof.tenant_id=old_event.tenant_id AND old_proof.challenge_hmac=old_event.challenge_hmac
   JOIN c06_delegation_ceiling child ON child.tenant_id=old_event.tenant_id AND child.actor_membership_id=old_event.recipient_membership_id
     AND child.branch_id=old_event.branch_id AND child.resource_id=old_event.resource_id AND child.action_id=old_event.action_id
   WHERE old_event.tenant_id=NEW.tenant_id AND old_event.event_id=NEW.prior_issue_event_id AND old_event.revision=1
     AND old_event.recipient_membership_id=NEW.recipient_membership_id
     AND old_event.branch_id=NEW.branch_id AND old_event.resource_id=NEW.resource_id AND old_event.action_id=NEW.action_id
     AND old_proof.command_code=1 AND old_proof.recipient_account_id=NEW.recipient_account_id
     AND old_proof.consumed_at_utc=old_event.recorded_at_utc AND old_proof.accepted_step IS NOT NULL
     AND child.revision=1 AND child.revoked_at_utc IS NULL AND child.valid_from_utc=old_event.recorded_at_utc
     AND child.valid_from_utc<=NEW.issued_at_utc AND child.valid_until_utc=old_proof.ceiling_until_utc
     AND child.may_assign=old_proof.may_assign AND child.may_revoke=old_proof.may_revoke)))
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 owner ceiling preparation denied'; END IF;
END$$
CREATE TRIGGER trg_c06_oucc_consume BEFORE UPDATE ON c06_owner_ceiling_confirmation FOR EACH ROW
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
 OR NOT(NEW.recipient_account_id<=>OLD.recipient_account_id)
 OR NOT(NEW.recipient_membership_id<=>OLD.recipient_membership_id)
 OR NOT(NEW.recipient_account_revision<=>OLD.recipient_account_revision)
 OR NOT(NEW.recipient_membership_revision<=>OLD.recipient_membership_revision)
 OR NOT(NEW.branch_id<=>OLD.branch_id)
 OR NOT(NEW.resource_id<=>OLD.resource_id)
 OR NOT(NEW.action_id<=>OLD.action_id)
 OR NOT(NEW.command_code<=>OLD.command_code)
 OR NOT(NEW.expected_revision<=>OLD.expected_revision)
 OR NOT(NEW.prior_issue_event_id<=>OLD.prior_issue_event_id)
 OR NOT(NEW.parent_revision<=>OLD.parent_revision)
 OR NOT(NEW.root_approval_ref<=>OLD.root_approval_ref)
 OR NOT(NEW.source_grant_id<=>OLD.source_grant_id)
 OR NOT(NEW.source_revision<=>OLD.source_revision)
 OR NOT(NEW.resource_owner_account_id<=>OLD.resource_owner_account_id)
 OR NOT(NEW.may_assign<=>OLD.may_assign)
 OR NOT(NEW.may_revoke<=>OLD.may_revoke)
 OR NOT(NEW.ceiling_until_utc<=>OLD.ceiling_until_utc)
 OR NOT(NEW.binding_hmac<=>OLD.binding_hmac)
 OR NOT(NEW.issued_at_utc<=>OLD.issued_at_utc)
 OR NOT(NEW.expires_at_utc<=>OLD.expires_at_utc)
 OR OLD.consumed_at_utc IS NOT NULL OR OLD.accepted_step IS NOT NULL
 OR NEW.consumed_at_utc IS NULL OR NEW.accepted_step IS NULL OR NEW.accepted_step<=0
 OR NEW.consumed_at_utc>UTC_TIMESTAMP(6) OR OLD.expires_at_utc<=UTC_TIMESTAMP(6)
 OR NOT EXISTS(SELECT 1 FROM c06_owner_admin_authority au
   JOIN c06_delegation_lab_entitlement e ON e.tenant_id=au.tenant_id
   JOIN c05_identity_membership m ON m.tenant_id=au.tenant_id AND m.membership_id=au.owner_membership_id AND m.account_id=au.owner_account_id
   JOIN c05_identity_account a ON a.account_id=m.account_id
   JOIN c05_identity_session s ON s.tenant_id=m.tenant_id AND s.membership_id=m.membership_id AND s.account_id=a.account_id
   JOIN c05_identity_mfa_factor f ON f.account_id=a.account_id AND f.factor_id=NEW.factor_id
   JOIN c04_tenant_catalog t ON t.tenant_id=m.tenant_id
   JOIN c05_identity_membership rm ON rm.tenant_id=au.tenant_id AND rm.membership_id=NEW.recipient_membership_id
   JOIN c05_identity_account ra ON ra.account_id=rm.account_id
   WHERE au.tenant_id=NEW.tenant_id AND au.authority_id=NEW.authority_id AND au.approval_ref=NEW.approval_ref
     AND au.revision=NEW.authority_revision AND au.revision=1 AND au.revoked_at_utc IS NULL
     AND au.recorded_at_utc<=NEW.issued_at_utc AND au.valid_from_utc<=NEW.issued_at_utc AND au.valid_until_utc>=NEW.expires_at_utc
     AND au.valid_until_utc>UTC_TIMESTAMP(6)
     AND au.action_mask IN(4,8,12) AND (au.action_mask & (4*NEW.command_code))=4*NEW.command_code
     AND au.branch_id=NEW.branch_id AND au.resource_id=NEW.resource_id AND au.action_id=NEW.action_id
     AND au.owner_account_id=NEW.owner_account_id AND au.owner_membership_id=NEW.owner_membership_id
     AND au.account_revision=NEW.account_revision AND au.membership_revision=NEW.membership_revision
     AND au.entitlement_revision=NEW.entitlement_revision AND e.revision=au.entitlement_revision AND e.enabled=1
     AND e.valid_from_utc<=NEW.issued_at_utc AND e.valid_until_utc>=NEW.expires_at_utc AND e.valid_until_utc>UTC_TIMESTAMP(6)
     AND m.membership_state=1 AND m.role_code IN('OWNER','tenant-owner') AND m.approval_revision=NEW.membership_revision
     AND m.granted_at_utc<=NEW.issued_at_utc AND m.expires_at_utc>=NEW.expires_at_utc AND m.expires_at_utc>UTC_TIMESTAMP(6)
     AND a.account_state=1 AND a.security_revision=NEW.account_revision AND a.mailbox_verified_at_utc IS NOT NULL
     AND s.session_id=NEW.session_id AND s.session_revision=NEW.session_revision
     AND s.account_revision=NEW.account_revision AND s.membership_revision=NEW.membership_revision
     AND s.revoked_at_utc IS NULL AND s.expires_at_utc>=NEW.expires_at_utc AND s.expires_at_utc>UTC_TIMESTAMP(6)
     AND f.factor_kind=1 AND f.factor_state=1 AND f.revoked_at_utc IS NULL AND f.factor_revision=NEW.factor_revision
     AND t.lifecycle_state=3 AND t.catalog_revision=NEW.catalog_revision
     AND rm.account_id=NEW.recipient_account_id AND rm.approval_revision=NEW.recipient_membership_revision
     AND ra.security_revision=NEW.recipient_account_revision
     AND rm.membership_id<>m.membership_id AND rm.account_id<>m.account_id
     AND f.last_accepted_step=NEW.accepted_step)
 OR NOT ((NEW.command_code=1 AND NEW.ceiling_until_utc>UTC_TIMESTAMP(6) AND EXISTS(SELECT 1 FROM c06_owner_root_ceiling root
   JOIN c06_delegation_ceiling parent ON parent.tenant_id=root.tenant_id AND parent.actor_membership_id=root.owner_membership_id
     AND parent.branch_id=root.branch_id AND parent.resource_id=root.resource_id AND parent.action_id=root.action_id
   JOIN c06_owner_admin_authority au ON au.tenant_id=root.tenant_id AND au.authority_id=NEW.authority_id
   JOIN c06_delegation_lab_entitlement e ON e.tenant_id=root.tenant_id
   JOIN c05_identity_membership m ON m.tenant_id=root.tenant_id AND m.membership_id=root.owner_membership_id
   JOIN c05_identity_membership rm ON rm.tenant_id=root.tenant_id AND rm.membership_id=NEW.recipient_membership_id
   JOIN c05_identity_account ra ON ra.account_id=rm.account_id
   JOIN c05_identity_private_resource r ON r.tenant_id=root.tenant_id AND r.branch_id=root.branch_id AND r.resource_id=root.resource_id
   JOIN c05_identity_branch b ON b.tenant_id=r.tenant_id AND b.branch_id=r.branch_id
   JOIN c05_identity_resource_grant g ON g.tenant_id=root.tenant_id AND g.grant_id=root.source_grant_id
   WHERE root.tenant_id=NEW.tenant_id AND root.root_approval_ref=NEW.root_approval_ref AND root.revision=1 AND root.revoked_at_utc IS NULL
     AND root.owner_account_id=NEW.owner_account_id AND root.owner_membership_id=NEW.owner_membership_id
     AND root.account_revision=NEW.account_revision AND root.membership_revision=NEW.membership_revision
     AND root.entitlement_revision=NEW.entitlement_revision AND root.ceiling_revision=NEW.parent_revision
     AND root.branch_id=NEW.branch_id AND root.resource_id=NEW.resource_id AND root.action_id=NEW.action_id
     AND root.source_grant_id=NEW.source_grant_id AND root.source_revision=NEW.source_revision
     AND root.resource_owner_account_id=NEW.resource_owner_account_id AND r.owner_account_id=root.resource_owner_account_id
     AND root.recorded_at_utc<=NEW.issued_at_utc AND root.valid_from_utc<=NEW.issued_at_utc
     AND root.valid_until_utc>=NEW.ceiling_until_utc AND root.valid_until_utc>UTC_TIMESTAMP(6)
     AND parent.revision=root.ceiling_revision AND parent.revoked_at_utc IS NULL
     AND parent.valid_from_utc<=root.valid_from_utc AND parent.valid_until_utc>=root.valid_until_utc
     AND parent.may_assign>=root.may_assign AND parent.may_revoke>=root.may_revoke
     AND root.may_assign>=NEW.may_assign AND root.may_revoke>=NEW.may_revoke
     AND au.may_assign>=NEW.may_assign AND au.may_revoke>=NEW.may_revoke AND au.valid_until_utc>=NEW.ceiling_until_utc
     AND e.revision=root.entitlement_revision AND e.enabled=1
     AND e.valid_from_utc<=root.valid_from_utc AND e.valid_until_utc>=root.valid_until_utc
     AND m.account_id=root.owner_account_id AND m.granted_at_utc<=root.valid_from_utc AND m.expires_at_utc>=root.valid_until_utc
     AND rm.account_id=NEW.recipient_account_id AND rm.role_code IN('ADMIN','tenant-admin') AND rm.membership_state=1
     AND rm.granted_at_utc<=NEW.issued_at_utc AND rm.expires_at_utc>=NEW.ceiling_until_utc
     AND ra.account_state=1 AND ra.mailbox_verified_at_utc IS NOT NULL
     AND b.active=1 AND r.resource_state=1
     AND g.account_id=root.owner_account_id AND g.branch_id=root.branch_id AND g.permission_code='RESOURCE_READ'
     AND g.grant_revision=root.source_revision AND g.revoked_at_utc IS NULL
     AND g.granted_at_utc<=root.valid_from_utc AND g.expires_at_utc>=root.valid_until_utc
     AND ((g.scope_kind=2 AND g.resource_id IS NULL) OR (g.scope_kind=1 AND g.resource_id=root.resource_id AND r.owner_account_id=root.owner_account_id))
     AND NOT EXISTS(SELECT 1 FROM c05_identity_resource_grant other
       WHERE other.tenant_id=g.tenant_id AND other.account_id=g.account_id AND other.branch_id=g.branch_id
         AND other.permission_code='RESOURCE_READ' AND other.grant_id<>g.grant_id AND other.revoked_at_utc IS NULL
         AND other.granted_at_utc<=UTC_TIMESTAMP(6) AND other.expires_at_utc>UTC_TIMESTAMP(6)
         AND ((other.scope_kind=1 AND other.resource_id=root.resource_id) OR (other.scope_kind=2 AND other.resource_id IS NULL)))
     AND NOT EXISTS(SELECT 1 FROM c06_delegation_ceiling child
       WHERE child.tenant_id=NEW.tenant_id AND child.actor_membership_id=NEW.recipient_membership_id
         AND child.branch_id=NEW.branch_id AND child.resource_id=NEW.resource_id AND child.action_id=NEW.action_id)))
 OR (NEW.command_code=2 AND EXISTS(SELECT 1 FROM c06_owner_ceiling_event old_event
   JOIN c06_owner_ceiling_confirmation old_proof ON old_proof.tenant_id=old_event.tenant_id AND old_proof.challenge_hmac=old_event.challenge_hmac
   JOIN c06_delegation_ceiling child ON child.tenant_id=old_event.tenant_id AND child.actor_membership_id=old_event.recipient_membership_id
     AND child.branch_id=old_event.branch_id AND child.resource_id=old_event.resource_id AND child.action_id=old_event.action_id
   WHERE old_event.tenant_id=NEW.tenant_id AND old_event.event_id=NEW.prior_issue_event_id AND old_event.revision=1
     AND old_event.recipient_membership_id=NEW.recipient_membership_id
     AND old_event.branch_id=NEW.branch_id AND old_event.resource_id=NEW.resource_id AND old_event.action_id=NEW.action_id
     AND old_proof.command_code=1 AND old_proof.recipient_account_id=NEW.recipient_account_id
     AND old_proof.consumed_at_utc=old_event.recorded_at_utc AND old_proof.accepted_step IS NOT NULL
     AND child.revision=1 AND child.revoked_at_utc IS NULL AND child.valid_from_utc=old_event.recorded_at_utc
     AND child.valid_from_utc<=NEW.issued_at_utc AND child.valid_until_utc=old_proof.ceiling_until_utc
     AND child.may_assign=old_proof.may_assign AND child.may_revoke=old_proof.may_revoke)))
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 owner ceiling confirmation denied'; END IF;
END$$
CREATE TRIGGER trg_c06_oucc_no_delete BEFORE DELETE ON c06_owner_ceiling_confirmation FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 owner ceiling proof immutable'; END$$
CREATE TRIGGER trg_c06_ouce_insert BEFORE INSERT ON c06_owner_ceiling_event FOR EACH ROW
BEGIN
 DECLARE selected_command INT DEFAULT 0;
 DECLARE selected_assign BOOLEAN;
 DECLARE selected_revoke BOOLEAN;
 DECLARE selected_until DATETIME(6);
 IF NEW.recorded_at_utc>UTC_TIMESTAMP(6) OR NOT EXISTS(
   SELECT 1 FROM c06_owner_ceiling_confirmation p
   WHERE p.tenant_id=NEW.tenant_id AND p.challenge_hmac=NEW.challenge_hmac
     AND p.recipient_membership_id=NEW.recipient_membership_id AND p.branch_id=NEW.branch_id
     AND p.resource_id=NEW.resource_id AND p.action_id=NEW.action_id
     AND p.expected_revision+1=NEW.revision AND p.consumed_at_utc=NEW.recorded_at_utc
     AND p.accepted_step IS NOT NULL AND p.expires_at_utc>UTC_TIMESTAMP(6)
     AND NOT EXISTS(SELECT 1 FROM c06_owner_ceiling_event old_event
       WHERE old_event.tenant_id=p.tenant_id AND old_event.challenge_hmac=p.challenge_hmac)
     AND EXISTS(SELECT 1 FROM c06_owner_admin_authority au
   JOIN c06_delegation_lab_entitlement e ON e.tenant_id=au.tenant_id
   JOIN c05_identity_membership m ON m.tenant_id=au.tenant_id AND m.membership_id=au.owner_membership_id AND m.account_id=au.owner_account_id
   JOIN c05_identity_account a ON a.account_id=m.account_id
   JOIN c05_identity_session s ON s.tenant_id=m.tenant_id AND s.membership_id=m.membership_id AND s.account_id=a.account_id
   JOIN c05_identity_mfa_factor f ON f.account_id=a.account_id AND f.factor_id=p.factor_id
   JOIN c04_tenant_catalog t ON t.tenant_id=m.tenant_id
   JOIN c05_identity_membership rm ON rm.tenant_id=au.tenant_id AND rm.membership_id=p.recipient_membership_id
   JOIN c05_identity_account ra ON ra.account_id=rm.account_id
   WHERE au.tenant_id=p.tenant_id AND au.authority_id=p.authority_id AND au.approval_ref=p.approval_ref
     AND au.revision=p.authority_revision AND au.revision=1 AND au.revoked_at_utc IS NULL
     AND au.recorded_at_utc<=p.issued_at_utc AND au.valid_from_utc<=p.issued_at_utc AND au.valid_until_utc>=p.expires_at_utc
     AND au.valid_until_utc>UTC_TIMESTAMP(6)
     AND au.action_mask IN(4,8,12) AND (au.action_mask & (4*p.command_code))=4*p.command_code
     AND au.branch_id=p.branch_id AND au.resource_id=p.resource_id AND au.action_id=p.action_id
     AND au.owner_account_id=p.owner_account_id AND au.owner_membership_id=p.owner_membership_id
     AND au.account_revision=p.account_revision AND au.membership_revision=p.membership_revision
     AND au.entitlement_revision=p.entitlement_revision AND e.revision=au.entitlement_revision AND e.enabled=1
     AND e.valid_from_utc<=p.issued_at_utc AND e.valid_until_utc>=p.expires_at_utc AND e.valid_until_utc>UTC_TIMESTAMP(6)
     AND m.membership_state=1 AND m.role_code IN('OWNER','tenant-owner') AND m.approval_revision=p.membership_revision
     AND m.granted_at_utc<=p.issued_at_utc AND m.expires_at_utc>=p.expires_at_utc AND m.expires_at_utc>UTC_TIMESTAMP(6)
     AND a.account_state=1 AND a.security_revision=p.account_revision AND a.mailbox_verified_at_utc IS NOT NULL
     AND s.session_id=p.session_id AND s.session_revision=p.session_revision
     AND s.account_revision=p.account_revision AND s.membership_revision=p.membership_revision
     AND s.revoked_at_utc IS NULL AND s.expires_at_utc>=p.expires_at_utc AND s.expires_at_utc>UTC_TIMESTAMP(6)
     AND f.factor_kind=1 AND f.factor_state=1 AND f.revoked_at_utc IS NULL AND f.factor_revision=p.factor_revision
     AND t.lifecycle_state=3 AND t.catalog_revision=p.catalog_revision
     AND rm.account_id=p.recipient_account_id AND rm.approval_revision=p.recipient_membership_revision
     AND ra.security_revision=p.recipient_account_revision
     AND rm.membership_id<>m.membership_id AND rm.account_id<>m.account_id
     AND f.last_accepted_step=p.accepted_step)
     AND ((p.command_code=1 AND p.ceiling_until_utc>UTC_TIMESTAMP(6) AND EXISTS(SELECT 1 FROM c06_owner_root_ceiling root
   JOIN c06_delegation_ceiling parent ON parent.tenant_id=root.tenant_id AND parent.actor_membership_id=root.owner_membership_id
     AND parent.branch_id=root.branch_id AND parent.resource_id=root.resource_id AND parent.action_id=root.action_id
   JOIN c06_owner_admin_authority au ON au.tenant_id=root.tenant_id AND au.authority_id=p.authority_id
   JOIN c06_delegation_lab_entitlement e ON e.tenant_id=root.tenant_id
   JOIN c05_identity_membership m ON m.tenant_id=root.tenant_id AND m.membership_id=root.owner_membership_id
   JOIN c05_identity_membership rm ON rm.tenant_id=root.tenant_id AND rm.membership_id=p.recipient_membership_id
   JOIN c05_identity_account ra ON ra.account_id=rm.account_id
   JOIN c05_identity_private_resource r ON r.tenant_id=root.tenant_id AND r.branch_id=root.branch_id AND r.resource_id=root.resource_id
   JOIN c05_identity_branch b ON b.tenant_id=r.tenant_id AND b.branch_id=r.branch_id
   JOIN c05_identity_resource_grant g ON g.tenant_id=root.tenant_id AND g.grant_id=root.source_grant_id
   WHERE root.tenant_id=p.tenant_id AND root.root_approval_ref=p.root_approval_ref AND root.revision=1 AND root.revoked_at_utc IS NULL
     AND root.owner_account_id=p.owner_account_id AND root.owner_membership_id=p.owner_membership_id
     AND root.account_revision=p.account_revision AND root.membership_revision=p.membership_revision
     AND root.entitlement_revision=p.entitlement_revision AND root.ceiling_revision=p.parent_revision
     AND root.branch_id=p.branch_id AND root.resource_id=p.resource_id AND root.action_id=p.action_id
     AND root.source_grant_id=p.source_grant_id AND root.source_revision=p.source_revision
     AND root.resource_owner_account_id=p.resource_owner_account_id AND r.owner_account_id=root.resource_owner_account_id
     AND root.recorded_at_utc<=p.issued_at_utc AND root.valid_from_utc<=p.issued_at_utc
     AND root.valid_until_utc>=p.ceiling_until_utc AND root.valid_until_utc>UTC_TIMESTAMP(6)
     AND parent.revision=root.ceiling_revision AND parent.revoked_at_utc IS NULL
     AND parent.valid_from_utc<=root.valid_from_utc AND parent.valid_until_utc>=root.valid_until_utc
     AND parent.may_assign>=root.may_assign AND parent.may_revoke>=root.may_revoke
     AND root.may_assign>=p.may_assign AND root.may_revoke>=p.may_revoke
     AND au.may_assign>=p.may_assign AND au.may_revoke>=p.may_revoke AND au.valid_until_utc>=p.ceiling_until_utc
     AND e.revision=root.entitlement_revision AND e.enabled=1
     AND e.valid_from_utc<=root.valid_from_utc AND e.valid_until_utc>=root.valid_until_utc
     AND m.account_id=root.owner_account_id AND m.granted_at_utc<=root.valid_from_utc AND m.expires_at_utc>=root.valid_until_utc
     AND rm.account_id=p.recipient_account_id AND rm.role_code IN('ADMIN','tenant-admin') AND rm.membership_state=1
     AND rm.granted_at_utc<=p.issued_at_utc AND rm.expires_at_utc>=p.ceiling_until_utc
     AND ra.account_state=1 AND ra.mailbox_verified_at_utc IS NOT NULL
     AND b.active=1 AND r.resource_state=1
     AND g.account_id=root.owner_account_id AND g.branch_id=root.branch_id AND g.permission_code='RESOURCE_READ'
     AND g.grant_revision=root.source_revision AND g.revoked_at_utc IS NULL
     AND g.granted_at_utc<=root.valid_from_utc AND g.expires_at_utc>=root.valid_until_utc
     AND ((g.scope_kind=2 AND g.resource_id IS NULL) OR (g.scope_kind=1 AND g.resource_id=root.resource_id AND r.owner_account_id=root.owner_account_id))
     AND NOT EXISTS(SELECT 1 FROM c05_identity_resource_grant other
       WHERE other.tenant_id=g.tenant_id AND other.account_id=g.account_id AND other.branch_id=g.branch_id
         AND other.permission_code='RESOURCE_READ' AND other.grant_id<>g.grant_id AND other.revoked_at_utc IS NULL
         AND other.granted_at_utc<=UTC_TIMESTAMP(6) AND other.expires_at_utc>UTC_TIMESTAMP(6)
         AND ((other.scope_kind=1 AND other.resource_id=root.resource_id) OR (other.scope_kind=2 AND other.resource_id IS NULL)))
     AND NOT EXISTS(SELECT 1 FROM c06_delegation_ceiling child
       WHERE child.tenant_id=p.tenant_id AND child.actor_membership_id=p.recipient_membership_id
         AND child.branch_id=p.branch_id AND child.resource_id=p.resource_id AND child.action_id=p.action_id)))
 OR (p.command_code=2 AND EXISTS(SELECT 1 FROM c06_owner_ceiling_event old_event
   JOIN c06_owner_ceiling_confirmation old_proof ON old_proof.tenant_id=old_event.tenant_id AND old_proof.challenge_hmac=old_event.challenge_hmac
   JOIN c06_delegation_ceiling child ON child.tenant_id=old_event.tenant_id AND child.actor_membership_id=old_event.recipient_membership_id
     AND child.branch_id=old_event.branch_id AND child.resource_id=old_event.resource_id AND child.action_id=old_event.action_id
   WHERE old_event.tenant_id=p.tenant_id AND old_event.event_id=p.prior_issue_event_id AND old_event.revision=1
     AND old_event.recipient_membership_id=p.recipient_membership_id
     AND old_event.branch_id=p.branch_id AND old_event.resource_id=p.resource_id AND old_event.action_id=p.action_id
     AND old_proof.command_code=1 AND old_proof.recipient_account_id=p.recipient_account_id
     AND old_proof.consumed_at_utc=old_event.recorded_at_utc AND old_proof.accepted_step IS NOT NULL
     AND child.revision=1 AND child.revoked_at_utc IS NULL AND child.valid_from_utc=old_event.recorded_at_utc
     AND child.valid_from_utc<=p.issued_at_utc AND child.valid_until_utc=old_proof.ceiling_until_utc
     AND child.may_assign=old_proof.may_assign AND child.may_revoke=old_proof.may_revoke))))
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 owner ceiling event denied'; END IF;
 SELECT command_code,may_assign,may_revoke,ceiling_until_utc
 INTO selected_command,selected_assign,selected_revoke,selected_until
 FROM c06_owner_ceiling_confirmation WHERE tenant_id=NEW.tenant_id AND challenge_hmac=NEW.challenge_hmac;
 IF selected_command=1 THEN
   INSERT INTO c06_delegation_ceiling(tenant_id,actor_membership_id,branch_id,resource_id,action_id,
     revision,may_assign,may_revoke,valid_from_utc,valid_until_utc,revoked_at_utc)
   VALUES(NEW.tenant_id,NEW.recipient_membership_id,NEW.branch_id,NEW.resource_id,NEW.action_id,
     1,selected_assign,selected_revoke,NEW.recorded_at_utc,selected_until,NULL);
 ELSEIF selected_command=2 THEN
   UPDATE c06_delegation_ceiling SET revision=2,revoked_at_utc=NEW.recorded_at_utc
   WHERE tenant_id=NEW.tenant_id AND actor_membership_id=NEW.recipient_membership_id
     AND branch_id=NEW.branch_id AND resource_id=NEW.resource_id AND action_id=NEW.action_id
     AND revision=1 AND revoked_at_utc IS NULL;
   IF ROW_COUNT()<>1 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 owner ceiling revocation CAS denied'; END IF;
 ELSE SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 owner ceiling command denied'; END IF;
END$$
CREATE TRIGGER trg_c06_ouce_no_update BEFORE UPDATE ON c06_owner_ceiling_event FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 owner ceiling event immutable'; END$$
CREATE TRIGGER trg_c06_ouce_no_delete BEFORE DELETE ON c06_owner_ceiling_event FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 owner ceiling event immutable'; END$$
DELIMITER ;
-- No new runtime privileges. Do not activate without exact current provenance
-- reconstruction, cryptographic MFA, audit and effective-reader gates.

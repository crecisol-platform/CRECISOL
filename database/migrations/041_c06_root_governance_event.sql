-- C06-11 candidate 041: one immutable terminal event drives the exact 034
-- root mutation in the same statement and caller transaction as MFA 040.
-- No grants, seeds, routes or registrar. The trusted .NET writer must verify
-- the intent HMAC, real TOTP, domain decision and exact locked source data.
CREATE TABLE c06_root_governance_event (
 tenant_id BINARY(16) NOT NULL,
 request_id BINARY(16) NOT NULL,
 root_approval_ref BINARY(16) NOT NULL,
 command_code TINYINT UNSIGNED NOT NULL,
 root_revision BIGINT NOT NULL,
 policy_revision BIGINT NOT NULL,
 proposal_stage TINYINT UNSIGNED NOT NULL DEFAULT 1,
 ratification_stage TINYINT UNSIGNED NOT NULL DEFAULT 2,
 proposal_proof_id BINARY(16) NOT NULL,
 ratification_proof_id BINARY(16) NOT NULL,
 owner_account_id BINARY(16) NOT NULL,
 owner_membership_id BINARY(16) NOT NULL,
 branch_id BINARY(16) NOT NULL,
 resource_id BINARY(16) NOT NULL,
 action_id VARCHAR(120) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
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
 root_valid_from_utc DATETIME(6) NOT NULL,
 root_valid_until_utc DATETIME(6) NOT NULL,
 root_recorded_at_utc DATETIME(6) NOT NULL,
 recorded_at_utc DATETIME(6) NOT NULL,
 PRIMARY KEY(tenant_id,request_id),
 UNIQUE KEY uq_c06_rge_transition(tenant_id,root_approval_ref,root_revision),
 UNIQUE KEY uq_c06_rge_proposal(proposal_proof_id),
 UNIQUE KEY uq_c06_rge_ratification(ratification_proof_id),
 CONSTRAINT fk_c06_rge_root FOREIGN KEY(tenant_id,root_approval_ref)
   REFERENCES c06_owner_root_ceiling(tenant_id,root_approval_ref),
 CONSTRAINT fk_c06_rge_policy FOREIGN KEY(tenant_id,policy_revision)
   REFERENCES c06_root_policy_revision(tenant_id,revision),
 CONSTRAINT fk_c06_rge_proposal FOREIGN KEY(tenant_id,request_id,proposal_stage)
   REFERENCES c06_root_mfa_proof(tenant_id,request_id,stage_code),
 CONSTRAINT fk_c06_rge_ratification FOREIGN KEY(tenant_id,request_id,ratification_stage)
   REFERENCES c06_root_mfa_proof(tenant_id,request_id,stage_code),
 CONSTRAINT ck_c06_rge_stages CHECK(proposal_stage=1 AND ratification_stage=2
   AND proposal_proof_id<>ratification_proof_id),
 CONSTRAINT ck_c06_rge_revision CHECK(
   (command_code=1 AND root_revision=1 AND catalog_revision IS NOT NULL AND catalog_revision>0
     AND root_recorded_at_utc=recorded_at_utc AND root_valid_from_utc=recorded_at_utc)
   OR (command_code=2 AND root_revision=2 AND catalog_revision IS NULL
     AND root_recorded_at_utc<recorded_at_utc)),
 CONSTRAINT ck_c06_rge_scope CHECK(action_id='identity.private.read'
   AND account_revision>0 AND membership_revision>0 AND entitlement_revision>0
   AND ceiling_revision=1 AND source_revision>0 AND policy_revision>0
   AND may_assign IN(0,1) AND may_revoke IN(0,1) AND (may_assign=1 OR may_revoke=1)),
 CONSTRAINT ck_c06_rge_window CHECK(root_valid_from_utc<=root_recorded_at_utc
   AND root_recorded_at_utc<root_valid_until_utc)
) ENGINE=InnoDB;

DELIMITER $$
CREATE TRIGGER trg_c06_rge_apply BEFORE INSERT ON c06_root_governance_event FOR EACH ROW
BEGIN
 DECLARE locked_catalog_revision BIGINT UNSIGNED DEFAULT NULL;
 SELECT catalog_revision INTO locked_catalog_revision FROM c04_tenant_catalog
   WHERE tenant_id=NEW.tenant_id FOR SHARE;
 IF locked_catalog_revision IS NULL OR NEW.recorded_at_utc>UTC_TIMESTAMP(6)
 OR NOT EXISTS(
   SELECT 1 FROM c06_root_mfa_challenge pc
   JOIN c06_root_mfa_proof pp ON pp.tenant_id=pc.tenant_id AND pp.request_id=pc.request_id
     AND pp.stage_code=pc.stage_code AND pp.proof_id=pc.challenge_id AND pp.operator_id=pc.operator_id
   JOIN c06_root_mfa_challenge rc ON rc.tenant_id=pc.tenant_id AND rc.request_id=pc.request_id AND rc.stage_code=2
   JOIN c06_root_mfa_proof rp ON rp.tenant_id=rc.tenant_id AND rp.request_id=rc.request_id
     AND rp.stage_code=rc.stage_code AND rp.proof_id=rc.challenge_id AND rp.operator_id=rc.operator_id
   JOIN c06_root_governance_authority pa ON pa.tenant_id=pc.tenant_id AND pa.authority_id=pc.authority_id
   JOIN c06_root_governance_authority ra ON ra.tenant_id=rc.tenant_id AND ra.authority_id=rc.authority_id
   JOIN c06_root_policy_revision p ON p.tenant_id=pc.tenant_id AND p.revision=pc.policy_revision
   JOIN c05_platform_operator proposer ON proposer.operator_id=pc.operator_id
   JOIN c05_platform_operator ratifier ON ratifier.operator_id=rc.operator_id
   JOIN c06_root_actor_binding pb ON pb.operator_id=pc.operator_id AND pb.factor_id=pc.factor_id
     AND pb.factor_revision=pc.factor_revision AND pb.account_revision=pc.account_revision
   JOIN c06_root_actor_binding rb ON rb.operator_id=rc.operator_id AND rb.factor_id=rc.factor_id
     AND rb.factor_revision=rc.factor_revision AND rb.account_revision=rc.account_revision
   JOIN c06_root_factor_identity pf ON pf.operator_id=pb.operator_id AND pf.factor_id=pb.factor_id
   JOIN c06_root_factor_identity rf ON rf.operator_id=rb.operator_id AND rf.factor_id=rb.factor_id
   JOIN c05_platform_identity_audit pm ON pm.audit_id=pb.mailbox_audit_id
   JOIN c05_platform_identity_audit rm ON rm.audit_id=rb.mailbox_audit_id
   JOIN c05_platform_session rs ON rs.operator_id=rc.operator_id AND rs.session_id=rc.session_id
   JOIN c05_session_idle_policy idle ON idle.policy_id=1
   JOIN c05_totp_sha1_policy alg ON alg.policy_id=1 AND alg.status=1
   JOIN c05_identity_membership om ON om.tenant_id=NEW.tenant_id AND om.membership_id=NEW.owner_membership_id
     AND om.account_id=NEW.owner_account_id
   JOIN c05_identity_account owner ON owner.account_id=om.account_id
   JOIN c05_identity_private_resource res ON res.tenant_id=NEW.tenant_id
     AND res.branch_id=NEW.branch_id AND res.resource_id=NEW.resource_id
   JOIN c05_identity_account subject ON subject.account_id=res.owner_account_id
   JOIN c05_identity_account historical ON historical.account_id=NEW.resource_owner_account_id
   WHERE pc.tenant_id=NEW.tenant_id AND pc.request_id=NEW.request_id AND pc.stage_code=1
     AND pp.proof_id=NEW.proposal_proof_id AND rp.proof_id=NEW.ratification_proof_id
     AND pc.root_reference=NEW.root_approval_ref AND rc.root_reference=pc.root_reference
     AND pc.command_code=NEW.command_code AND rc.command_code=pc.command_code
     AND pc.policy_revision=NEW.policy_revision AND rc.policy_revision=pc.policy_revision
     AND pc.intent_digest=rc.intent_digest AND pc.deadline_utc=rc.deadline_utc
     AND pc.operator_id<>rc.operator_id AND pc.factor_id<>rc.factor_id
     AND pc.session_id<>rc.session_id AND pc.authority_id<>rc.authority_id
     AND proposer.conflict_login_hmac<>ratifier.conflict_login_hmac
     -- Revalidate both exact current identities at the terminal mutation.
     -- Only the ratifier's current session must still be live. The proposer
     -- proof is historical, but its account, factor and authority are not.
     AND proposer.active=1 AND ratifier.active=1
     AND proposer.recovery_pending=0 AND ratifier.recovery_pending=0
     AND proposer.security_revision=pc.account_revision AND ratifier.security_revision=rc.account_revision
     AND proposer.last_totp_step>=pp.accepted_step AND ratifier.last_totp_step=rp.accepted_step
     AND pb.withdrawn_at_utc IS NULL AND rb.withdrawn_at_utc IS NULL
     AND pf.retired_at_utc IS NULL AND rf.retired_at_utc IS NULL
     AND pb.recorded_at_utc<=pp.consumed_at_utc AND rb.recorded_at_utc<=rp.consumed_at_utc
     AND pf.recorded_at_utc<=pb.recorded_at_utc AND rf.recorded_at_utc<=rb.recorded_at_utc
     AND pb.seed_cipher_sha256=UNHEX(SHA2(proposer.protected_seed,256))
     AND rb.seed_cipher_sha256=UNHEX(SHA2(ratifier.protected_seed,256))
     AND pb.contact_cipher_sha256=UNHEX(SHA2(proposer.protected_contact,256))
     AND rb.contact_cipher_sha256=UNHEX(SHA2(ratifier.protected_contact,256))
     AND pm.operator_id=proposer.operator_id AND rm.operator_id=ratifier.operator_id
     AND pm.action_code='platform/mailbox/confirm' AND rm.action_code='platform/mailbox/confirm'
     AND pm.allowed=1 AND rm.allowed=1
     AND pm.created_at_utc>=proposer.contact_changed_at_utc AND pm.created_at_utc<=pb.recorded_at_utc
     AND rm.created_at_utc>=ratifier.contact_changed_at_utc AND rm.created_at_utc<=rb.recorded_at_utc
     AND proposer.operator_id NOT IN(owner.account_id,subject.account_id,historical.account_id)
     AND ratifier.operator_id NOT IN(owner.account_id,subject.account_id,historical.account_id)
     AND proposer.conflict_login_hmac NOT IN(owner.login_lookup_hmac,subject.login_lookup_hmac,historical.login_lookup_hmac)
     AND ratifier.conflict_login_hmac NOT IN(owner.login_lookup_hmac,subject.login_lookup_hmac,historical.login_lookup_hmac)
     AND (NEW.command_code=2 OR res.owner_account_id=NEW.resource_owner_account_id)
     AND rs.security_revision=rc.account_revision AND rs.revoked_at_utc IS NULL AND rs.auth_method='TOTP'
     AND rs.created_at_utc=rp.session_authenticated_at_utc AND rs.expires_at_utc=rp.session_expires_at_utc
     AND rs.created_at_utc<=rc.issued_at_utc AND rs.mfa_at_utc<=rp.consumed_at_utc
     AND rs.expires_at_utc>UTC_TIMESTAMP(6)
     AND rs.last_seen_at_utc<=UTC_TIMESTAMP(6)
     AND rs.last_seen_at_utc>UTC_TIMESTAMP(6)-INTERVAL idle.idle_minutes MINUTE
     AND pp.consumed_at_utc<rp.consumed_at_utc AND rp.consumed_at_utc=NEW.recorded_at_utc
     AND rp.consumed_at_utc<rc.deadline_utc AND rc.deadline_utc>UTC_TIMESTAMP(6)
     AND p.revision=(SELECT MAX(latest.revision) FROM c06_root_policy_revision latest WHERE latest.tenant_id=NEW.tenant_id)
     AND p.policy_schema=1 AND p.valid_until_utc>=rc.deadline_utc
     AND p.recorded_at_utc<=pa.recorded_at_utc AND p.recorded_at_utc<=ra.recorded_at_utc
     AND pa.approval_ref=pc.approval_ref AND ra.approval_ref=rc.approval_ref
     AND pa.operator_id=pc.operator_id AND ra.operator_id=rc.operator_id
     AND pa.account_revision=pc.account_revision AND ra.account_revision=rc.account_revision
     AND pa.factor_id=pc.factor_id AND ra.factor_id=rc.factor_id
     AND pa.factor_revision=pc.factor_revision AND ra.factor_revision=rc.factor_revision
     AND pa.revision=pc.authority_revision AND ra.revision=rc.authority_revision
     AND pa.valid_from_utc<=pp.consumed_at_utc AND ra.valid_from_utc<=rp.consumed_at_utc
     AND pa.revision=1 AND ra.revision=1 AND pa.withdrawn_at_utc IS NULL AND ra.withdrawn_at_utc IS NULL
     AND pa.stage_code=1 AND ra.stage_code=2 AND pa.command_code=NEW.command_code AND ra.command_code=NEW.command_code
     AND pa.policy_revision=NEW.policy_revision AND ra.policy_revision=NEW.policy_revision
     AND pa.owner_account_id=NEW.owner_account_id AND ra.owner_account_id=NEW.owner_account_id
     AND pa.owner_membership_id=NEW.owner_membership_id AND ra.owner_membership_id=NEW.owner_membership_id
     AND pa.branch_id=NEW.branch_id AND ra.branch_id=NEW.branch_id
     AND pa.resource_id=NEW.resource_id AND ra.resource_id=NEW.resource_id
     AND pa.action_id=NEW.action_id AND ra.action_id=NEW.action_id
     AND pa.valid_until_utc>=pc.deadline_utc AND ra.valid_until_utc>=rc.deadline_utc
     AND ((NEW.command_code=1 AND p.issue_enabled=1
         AND pa.may_assign>=NEW.may_assign AND ra.may_assign>=NEW.may_assign
         AND pa.may_revoke>=NEW.may_revoke AND ra.may_revoke>=NEW.may_revoke
         AND NEW.root_valid_until_utc<=pa.valid_until_utc AND NEW.root_valid_until_utc<=ra.valid_until_utc)
       OR (NEW.command_code=2 AND p.withdrawal_enabled=1
         AND pa.may_assign=0 AND pa.may_revoke=0 AND ra.may_assign=0 AND ra.may_revoke=0)))
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root terminal evidence denied'; END IF;

 IF NEW.command_code=1 THEN
   IF NEW.root_revision<>1 OR NEW.catalog_revision IS NULL OR NEW.catalog_revision<>locked_catalog_revision
      OR NEW.root_recorded_at_utc<>NEW.recorded_at_utc OR NEW.root_valid_from_utc<>NEW.recorded_at_utc
   THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root terminal issue denied'; END IF;
   -- Existing 034 guard revalidates the pre-existing raw ceiling, owner,
   -- entitlement, exact direct grant, resource owner and ambiguity.
   INSERT INTO c06_owner_root_ceiling(tenant_id,root_approval_ref,owner_account_id,owner_membership_id,
     branch_id,resource_id,action_id,account_revision,membership_revision,entitlement_revision,ceiling_revision,
     source_grant_id,source_revision,resource_owner_account_id,may_assign,may_revoke,valid_from_utc,
     valid_until_utc,recorded_at_utc,revision,revoked_at_utc)
   VALUES(NEW.tenant_id,NEW.root_approval_ref,NEW.owner_account_id,NEW.owner_membership_id,
     NEW.branch_id,NEW.resource_id,NEW.action_id,NEW.account_revision,NEW.membership_revision,NEW.entitlement_revision,
     NEW.ceiling_revision,NEW.source_grant_id,NEW.source_revision,NEW.resource_owner_account_id,
     NEW.may_assign,NEW.may_revoke,NEW.root_valid_from_utc,NEW.root_valid_until_utc,NEW.root_recorded_at_utc,1,NULL);
 ELSEIF NEW.command_code=2 THEN
   -- A terminal withdrawal never requires a current private read or active
   -- entitlement. Match the whole immutable historical snapshot and CAS 1->2.
   IF NEW.root_revision<>2 OR NEW.catalog_revision IS NOT NULL
   THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root terminal withdrawal denied'; END IF;
   UPDATE c06_owner_root_ceiling SET revision=2,revoked_at_utc=NEW.recorded_at_utc
    WHERE tenant_id=NEW.tenant_id AND root_approval_ref=NEW.root_approval_ref
      AND owner_account_id=NEW.owner_account_id AND owner_membership_id=NEW.owner_membership_id
      AND branch_id=NEW.branch_id AND resource_id=NEW.resource_id AND action_id=NEW.action_id
      AND account_revision=NEW.account_revision AND membership_revision=NEW.membership_revision
      AND entitlement_revision=NEW.entitlement_revision AND ceiling_revision=NEW.ceiling_revision
      AND source_grant_id=NEW.source_grant_id AND source_revision=NEW.source_revision
      AND resource_owner_account_id=NEW.resource_owner_account_id
      AND may_assign=NEW.may_assign AND may_revoke=NEW.may_revoke
      AND valid_from_utc=NEW.root_valid_from_utc AND valid_until_utc=NEW.root_valid_until_utc
      AND recorded_at_utc=NEW.root_recorded_at_utc AND revision=1 AND revoked_at_utc IS NULL;
   IF ROW_COUNT()<>1
   THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root terminal CAS denied'; END IF;
 ELSE
   SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root terminal command denied';
 END IF;
END$$
CREATE TRIGGER trg_c06_rge_no_update BEFORE UPDATE ON c06_root_governance_event FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root terminal event immutable'; END$$
CREATE TRIGGER trg_c06_rge_no_delete BEFORE DELETE ON c06_root_governance_event FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root terminal event immutable'; END$$
DELIMITER ;

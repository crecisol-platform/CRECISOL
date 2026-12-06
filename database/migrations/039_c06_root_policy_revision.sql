-- C06-11 isolated policy revision source. No provisioning, seeds or grants.
-- Institutional approval must be verified by a separate trusted registrar;
-- an opaque approval reference is not independent institutional proof.
-- Every new epoch supersedes the previous one, even if disabled or expired.
CREATE TABLE c06_root_policy_revision (
 tenant_id BINARY(16) NOT NULL,
 revision BIGINT NOT NULL,
 approval_ref BINARY(16) NOT NULL,
 policy_schema TINYINT UNSIGNED NOT NULL,
 issue_enabled BOOLEAN NOT NULL,
 withdrawal_enabled BOOLEAN NOT NULL,
 recorded_at_utc DATETIME(6) NOT NULL,
 valid_until_utc DATETIME(6) NOT NULL,
 PRIMARY KEY(tenant_id,revision),
 UNIQUE KEY uq_c06_rpr_approval(tenant_id,approval_ref),
 CONSTRAINT fk_c06_rpr_tenant FOREIGN KEY(tenant_id) REFERENCES c04_tenant_catalog(tenant_id),
 CONSTRAINT ck_c06_rpr_identity CHECK(tenant_id<>UNHEX(REPEAT('00',16)) AND revision>0
   AND approval_ref<>UNHEX(REPEAT('00',16)) AND policy_schema=1),
 CONSTRAINT ck_c06_rpr_flags CHECK(issue_enabled IN(0,1) AND withdrawal_enabled IN(0,1)),
 CONSTRAINT ck_c06_rpr_window CHECK(recorded_at_utc<valid_until_utc)
) ENGINE=InnoDB;

DELIMITER $$
CREATE TRIGGER trg_c06_rpr_insert BEFORE INSERT ON c06_root_policy_revision FOR EACH ROW
BEGIN
 DECLARE locked_tenant_revision BIGINT UNSIGNED DEFAULT NULL;
 DECLARE prior_revision BIGINT DEFAULT 0;
 DECLARE prior_recorded DATETIME(6) DEFAULT NULL;
 -- Stable per-tenant lock shared by the reader and the future registrar.
 -- Do not require an active subscription or active tenant to withdraw a root.
 SELECT catalog_revision INTO locked_tenant_revision
   FROM c04_tenant_catalog WHERE tenant_id=NEW.tenant_id FOR UPDATE;
 IF locked_tenant_revision IS NULL
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root policy tenant missing'; END IF;
 SELECT COALESCE(MAX(revision),0),MAX(recorded_at_utc)
   INTO prior_revision,prior_recorded FROM c06_root_policy_revision WHERE tenant_id=NEW.tenant_id;
 IF NEW.revision<>prior_revision+1 OR NEW.recorded_at_utc>UTC_TIMESTAMP(6)
 OR NEW.valid_until_utc<=UTC_TIMESTAMP(6)
 OR (prior_recorded IS NOT NULL AND NEW.recorded_at_utc<prior_recorded)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root policy sequence or time denied'; END IF;
END$$
CREATE TRIGGER trg_c06_rpr_no_update BEFORE UPDATE ON c06_root_policy_revision FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root policy history immutable'; END$$
CREATE TRIGGER trg_c06_rpr_no_delete BEFORE DELETE ON c06_root_policy_revision FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root policy history immutable'; END$$
DELIMITER ;
-- No runtime composition. The final writer must use the same serializable
-- transaction to lock this source, both authorities, proofs and exact root.

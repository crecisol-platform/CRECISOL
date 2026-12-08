-- C07-03 I02: disposable fixture schema ONLY. No product migration or grants.
-- Scope includes realm and two non-null opaque keys. All-zero sentinel is
-- legal only for platform (never a wildcard or a tenant fallback).
CREATE TABLE c07_fixture_incident_head (
 realm TINYINT UNSIGNED NOT NULL,
 tenant_id BINARY(16) NOT NULL,
 branch_id BINARY(16) NOT NULL,
 incident_id BINARY(16) NOT NULL,
 state TINYINT UNSIGNED NOT NULL,
 revision BIGINT NOT NULL,
 PRIMARY KEY(realm,tenant_id,branch_id,incident_id),
 CONSTRAINT ck_c07_fixture_scope CHECK (
  (realm=1 AND tenant_id<>X'00000000000000000000000000000000'
           AND branch_id<>X'00000000000000000000000000000000')
  OR (realm=2 AND tenant_id=X'00000000000000000000000000000000'
              AND branch_id=X'00000000000000000000000000000000')),
 CONSTRAINT ck_c07_fixture_id CHECK (incident_id<>X'00000000000000000000000000000000'),
 CONSTRAINT ck_c07_fixture_state CHECK (state BETWEEN 1 AND 7 AND revision>0)
) ENGINE=InnoDB;
CREATE TABLE c07_fixture_incident_event (
 realm TINYINT UNSIGNED NOT NULL,
 tenant_id BINARY(16) NOT NULL,
 branch_id BINARY(16) NOT NULL,
 incident_id BINARY(16) NOT NULL,
 revision BIGINT NOT NULL,
 from_state TINYINT UNSIGNED NOT NULL,
 to_state TINYINT UNSIGNED NOT NULL,
 request_key BINARY(16) NOT NULL,
 intent_digest BINARY(32) NOT NULL,
 actor_id BINARY(16) NOT NULL,
 reviewer_id BINARY(16) NULL,
 approval_id BINARY(16) NULL,
 evidence_id BINARY(16) NOT NULL,
 manifest_sha256 BINARY(32) NOT NULL,
 reason_code TINYINT UNSIGNED NOT NULL,
 recorded_at_utc DATETIME(6) NOT NULL,
 PRIMARY KEY(realm,tenant_id,branch_id,incident_id,revision),
 UNIQUE KEY uq_c07_fixture_receipt(realm,tenant_id,branch_id,incident_id,request_key),
 UNIQUE KEY uq_c07_fixture_approval(approval_id),
 CONSTRAINT fk_c07_fixture_event_head FOREIGN KEY(realm,tenant_id,branch_id,incident_id)
  REFERENCES c07_fixture_incident_head(realm,tenant_id,branch_id,incident_id),
 CONSTRAINT ck_c07_fixture_transition CHECK (from_state BETWEEN 1 AND 6 AND to_state=from_state+1 AND revision>1),
 CONSTRAINT ck_c07_fixture_review CHECK (
  (to_state IN (3,5,7) AND reviewer_id IS NOT NULL AND approval_id IS NOT NULL AND reviewer_id<>actor_id)
  OR (to_state IN (2,4,6) AND reviewer_id IS NULL AND approval_id IS NULL)),
 CONSTRAINT ck_c07_fixture_evidence CHECK (
  actor_id<>X'00000000000000000000000000000000' AND request_key<>X'00000000000000000000000000000000'
  AND evidence_id<>X'00000000000000000000000000000000'
  AND intent_digest<>X'0000000000000000000000000000000000000000000000000000000000000000'
  AND manifest_sha256<>X'0000000000000000000000000000000000000000000000000000000000000000'
  AND reason_code BETWEEN 1 AND 5)
) ENGINE=InnoDB;
CREATE TABLE c07_fixture_consumed_proof (
 proof_id BINARY(16) NOT NULL,
 realm TINYINT UNSIGNED NOT NULL,
 tenant_id BINARY(16) NOT NULL,
 branch_id BINARY(16) NOT NULL,
 incident_id BINARY(16) NOT NULL,
 revision BIGINT NOT NULL,
 duty TINYINT UNSIGNED NOT NULL,
 PRIMARY KEY(proof_id),
 UNIQUE KEY uq_c07_fixture_proof_duty(realm,tenant_id,branch_id,incident_id,revision,duty),
 CONSTRAINT fk_c07_fixture_proof_event FOREIGN KEY(realm,tenant_id,branch_id,incident_id,revision)
  REFERENCES c07_fixture_incident_event(realm,tenant_id,branch_id,incident_id,revision),
 CONSTRAINT ck_c07_fixture_proof CHECK (proof_id<>X'00000000000000000000000000000000' AND duty IN (1,2))
) ENGINE=InnoDB;
DELIMITER $$
CREATE TRIGGER trg_c07_fixture_head_step BEFORE UPDATE ON c07_fixture_incident_head
FOR EACH ROW BEGIN
 IF OLD.realm<>NEW.realm OR OLD.tenant_id<>NEW.tenant_id OR OLD.branch_id<>NEW.branch_id
 OR OLD.incident_id<>NEW.incident_id OR OLD.state>=7 OR NEW.state<>OLD.state+1 OR NEW.revision<>OLD.revision+1 THEN
  SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C07_FIXTURE_INVALID_STEP';
 END IF;
END$$
CREATE TRIGGER trg_c07_fixture_event_no_update BEFORE UPDATE ON c07_fixture_incident_event
FOR EACH ROW BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C07_FIXTURE_EVENT_IMMUTABLE'; END$$
CREATE TRIGGER trg_c07_fixture_event_no_delete BEFORE DELETE ON c07_fixture_incident_event
FOR EACH ROW BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C07_FIXTURE_EVENT_IMMUTABLE'; END$$
CREATE TRIGGER trg_c07_fixture_proof_no_update BEFORE UPDATE ON c07_fixture_consumed_proof
FOR EACH ROW BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C07_FIXTURE_PROOF_IMMUTABLE'; END$$
CREATE TRIGGER trg_c07_fixture_proof_no_delete BEFORE DELETE ON c07_fixture_consumed_proof
FOR EACH ROW BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C07_FIXTURE_PROOF_IMMUTABLE'; END$$
DELIMITER ;
-- Same incident id in three isolated scopes; exact keys distinguish them.
INSERT INTO c07_fixture_incident_head(realm,tenant_id,branch_id,incident_id,state,revision)
VALUES
 (1,X'00000001000000000000000000000000',X'00000002000000000000000000000000',X'00000003000000000000000000000000',1,1),
 (1,X'00000004000000000000000000000000',X'00000002000000000000000000000000',X'00000003000000000000000000000000',1,1),
 (1,X'00000001000000000000000000000000',X'00000005000000000000000000000000',X'00000003000000000000000000000000',1,1),
 (2,X'00000000000000000000000000000000',X'00000000000000000000000000000000',X'00000003000000000000000000000000',1,1);

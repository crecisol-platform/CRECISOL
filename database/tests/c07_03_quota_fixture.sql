-- Disposable C07 I04 quota fixture, not a product migration.
CREATE TABLE c07_quota_scope (
 realm TINYINT UNSIGNED NOT NULL,
 tenant_id BINARY(16) NOT NULL,
 window_revision BIGINT NOT NULL DEFAULT 0,
 window_started_utc DATETIME(6) NULL,
 window_seconds INT NOT NULL,
 tenant_limit INT NOT NULL,
 operation_limit INT NOT NULL,
 actor_limit INT NOT NULL,
 peer_limit INT NOT NULL,
 PRIMARY KEY(realm,tenant_id),
 CONSTRAINT ck_c07_quota_realm CHECK (
  (realm=1 AND tenant_id<>X'00000000000000000000000000000000')
  OR (realm=2 AND tenant_id=X'00000000000000000000000000000000')),
 CONSTRAINT ck_c07_quota_window CHECK (window_seconds BETWEEN 1 AND 3600 AND
  ((window_revision=0 AND window_started_utc IS NULL)
    OR (window_revision>0 AND window_started_utc IS NOT NULL))),
 CONSTRAINT ck_c07_quota_limit CHECK (tenant_limit BETWEEN 1 AND 1000
  AND operation_limit BETWEEN 1 AND 1000 AND actor_limit BETWEEN 1 AND 1000 AND peer_limit BETWEEN 1 AND 1000)
) ENGINE=InnoDB;
CREATE TABLE c07_quota_counter (
 realm TINYINT UNSIGNED NOT NULL,
 tenant_id BINARY(16) NOT NULL,
 window_revision BIGINT NOT NULL,
 bucket_kind TINYINT UNSIGNED NOT NULL,
 bucket_digest BINARY(32) NOT NULL,
 attempts INT NOT NULL,
 PRIMARY KEY(realm,tenant_id,window_revision,bucket_kind,bucket_digest),
 CONSTRAINT fk_c07_quota_counter_scope FOREIGN KEY(realm,tenant_id) REFERENCES c07_quota_scope(realm,tenant_id),
 CONSTRAINT ck_c07_quota_counter CHECK (window_revision>0 AND bucket_kind BETWEEN 1 AND 4
  AND attempts BETWEEN 1 AND 1001 AND bucket_digest<>X'0000000000000000000000000000000000000000000000000000000000000000')
) ENGINE=InnoDB;
CREATE TABLE c07_quota_signal (
 realm TINYINT UNSIGNED NOT NULL,
 tenant_id BINARY(16) NOT NULL,
 window_revision BIGINT NOT NULL,
 bucket_kind TINYINT UNSIGNED NOT NULL,
 bucket_digest BINARY(32) NOT NULL,
 observed_utc DATETIME(6) NOT NULL,
 PRIMARY KEY(realm,tenant_id,window_revision,bucket_kind,bucket_digest),
 CONSTRAINT fk_c07_quota_signal_counter FOREIGN KEY(realm,tenant_id,window_revision,bucket_kind,bucket_digest)
  REFERENCES c07_quota_counter(realm,tenant_id,window_revision,bucket_kind,bucket_digest)
) ENGINE=InnoDB;
CREATE TABLE c07_quota_receipt (
 realm TINYINT UNSIGNED NOT NULL,
 tenant_id BINARY(16) NOT NULL,
 request_digest BINARY(32) NOT NULL,
 window_revision BIGINT NOT NULL,
 allowed TINYINT UNSIGNED NOT NULL,
 recorded_utc DATETIME(6) NOT NULL,
 PRIMARY KEY(realm,tenant_id,request_digest),
 CONSTRAINT fk_c07_quota_receipt_scope FOREIGN KEY(realm,tenant_id) REFERENCES c07_quota_scope(realm,tenant_id),
 CONSTRAINT ck_c07_quota_receipt CHECK (allowed IN (0,1) AND window_revision>0
   AND request_digest<>X'0000000000000000000000000000000000000000000000000000000000000000')
) ENGINE=InnoDB;
DELIMITER $$
CREATE TRIGGER trg_c07_quota_window BEFORE UPDATE ON c07_quota_scope
FOR EACH ROW BEGIN
 IF NEW.realm<>OLD.realm OR NEW.tenant_id<>OLD.tenant_id
 OR NEW.window_revision<>OLD.window_revision+1 OR NEW.window_started_utc IS NULL
 OR (OLD.window_started_utc IS NOT NULL AND
     TIMESTAMPDIFF(MICROSECOND,OLD.window_started_utc,NEW.window_started_utc)<OLD.window_seconds*1000000)
 OR NEW.window_seconds<>OLD.window_seconds OR NEW.tenant_limit<>OLD.tenant_limit
 OR NEW.operation_limit<>OLD.operation_limit OR NEW.actor_limit<>OLD.actor_limit OR NEW.peer_limit<>OLD.peer_limit THEN
  SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C07_QUOTA_INVALID_WINDOW';
 END IF;
END$$
CREATE TRIGGER trg_c07_quota_counter_step BEFORE UPDATE ON c07_quota_counter
FOR EACH ROW BEGIN
 IF NEW.realm<>OLD.realm OR NEW.tenant_id<>OLD.tenant_id OR NEW.window_revision<>OLD.window_revision
 OR NEW.bucket_kind<>OLD.bucket_kind OR NEW.bucket_digest<>OLD.bucket_digest
 OR NEW.attempts<>LEAST(OLD.attempts+1,1001) THEN
  SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C07_QUOTA_INVALID_COUNTER_STEP';
 END IF;
END$$
CREATE TRIGGER trg_c07_quota_counter_no_delete BEFORE DELETE ON c07_quota_counter
FOR EACH ROW BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C07_QUOTA_COUNTER_DELETE'; END$$
CREATE TRIGGER trg_c07_quota_signal_no_delete BEFORE DELETE ON c07_quota_signal
FOR EACH ROW BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C07_QUOTA_SIGNAL_DELETE'; END$$
CREATE TRIGGER trg_c07_quota_signal_immutable BEFORE UPDATE ON c07_quota_signal
FOR EACH ROW BEGIN
 IF NEW.realm<>OLD.realm OR NEW.tenant_id<>OLD.tenant_id OR NEW.window_revision<>OLD.window_revision
 OR NEW.bucket_kind<>OLD.bucket_kind OR NEW.bucket_digest<>OLD.bucket_digest OR NEW.observed_utc<>OLD.observed_utc THEN
  SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C07_QUOTA_IMMUTABLE_SIGNAL';
 END IF;
END$$
CREATE TRIGGER trg_c07_quota_receipt_no_update BEFORE UPDATE ON c07_quota_receipt
FOR EACH ROW BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C07_QUOTA_IMMUTABLE_RECEIPT'; END$$
CREATE TRIGGER trg_c07_quota_receipt_no_delete BEFORE DELETE ON c07_quota_receipt
FOR EACH ROW BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C07_QUOTA_IMMUTABLE_RECEIPT'; END$$
DELIMITER ;
INSERT INTO c07_quota_scope(realm,tenant_id,window_seconds,tenant_limit,operation_limit,actor_limit,peer_limit)
VALUES
 (1,X'00000001000000000000000000000000',600,10,10,10,10),
 (1,X'00000002000000000000000000000000',600,10,10,10,10),
 (1,X'00000003000000000000000000000000',600,100,20,2,3),
 (1,X'00000004000000000000000000000000',5,1,1,1,1),
 (1,X'00000005000000000000000000000000',600,10,10,10,10),
 (2,X'00000000000000000000000000000000',600,3,3,3,3);

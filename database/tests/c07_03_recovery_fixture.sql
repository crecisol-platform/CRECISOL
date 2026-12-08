-- Disposable two-schema recovery fixture; NOT a migration.
USE crecisol_c07_recovery_source;
CREATE TABLE recovery_fixture_identity(instance_id BINARY(16) PRIMARY KEY) ENGINE=InnoDB;
INSERT INTO recovery_fixture_identity VALUES (X'00000064000000000000000000000000');
CREATE TABLE recovery_fixture_tenant(tenant_id BINARY(16) PRIMARY KEY) ENGINE=InnoDB;
INSERT INTO recovery_fixture_tenant VALUES
 (X'00000001000000000000000000000000'),(X'00000002000000000000000000000000');
CREATE TABLE recovery_fixture_event(
 tenant_id BINARY(16) NOT NULL,sequence_no BIGINT NOT NULL,
 occurred_utc DATETIME(6) NOT NULL,event_digest BINARY(32) NOT NULL,
 PRIMARY KEY(tenant_id,sequence_no),
 CONSTRAINT fk_rec_source_tenant FOREIGN KEY(tenant_id) REFERENCES recovery_fixture_tenant(tenant_id),
 CHECK(sequence_no>0 AND event_digest<>X'0000000000000000000000000000000000000000000000000000000000000000')
) ENGINE=InnoDB;
SET SESSION cte_max_recursion_depth=1100;
INSERT INTO recovery_fixture_event(tenant_id,sequence_no,occurred_utc,event_digest)
WITH RECURSIVE numbers(n) AS (SELECT 1 UNION ALL SELECT n+1 FROM numbers WHERE n<1001)
SELECT X'00000001000000000000000000000000',n,
 TIMESTAMPADD(SECOND,n,'2026-01-01 00:00:00.000000'),
 UNHEX(SHA2(CONCAT('synthetic-event:',n),256)) FROM numbers;
INSERT INTO recovery_fixture_event VALUES
 (X'00000002000000000000000000000000',1,'2026-01-01 00:00:01.000000',UNHEX(SHA2('source-B-sentinel',256)));

CREATE DATABASE crecisol_c07_recovery_target;
USE crecisol_c07_recovery_target;
CREATE TABLE recovery_fixture_identity(instance_id BINARY(16) PRIMARY KEY) ENGINE=InnoDB;
INSERT INTO recovery_fixture_identity VALUES (X'000000C8000000000000000000000000');
CREATE TABLE recovery_fixture_tenant(tenant_id BINARY(16) PRIMARY KEY) ENGINE=InnoDB;
INSERT INTO recovery_fixture_tenant VALUES
 (X'00000001000000000000000000000000'),(X'00000002000000000000000000000000');
CREATE TABLE recovery_fixture_event(
 tenant_id BINARY(16) NOT NULL,sequence_no BIGINT NOT NULL,
 occurred_utc DATETIME(6) NOT NULL,event_digest BINARY(32) NOT NULL,
 PRIMARY KEY(tenant_id,sequence_no),
 CONSTRAINT fk_rec_target_tenant FOREIGN KEY(tenant_id) REFERENCES recovery_fixture_tenant(tenant_id),
 CHECK(sequence_no>0 AND event_digest<>X'0000000000000000000000000000000000000000000000000000000000000000')
) ENGINE=InnoDB;
CREATE TABLE recovery_fixture_receipt(
 tenant_id BINARY(16) PRIMARY KEY,
 source_id BINARY(16) NOT NULL,backup_hash BINARY(32) NOT NULL,event_count INT NOT NULL,
 CONSTRAINT fk_rec_receipt_tenant FOREIGN KEY(tenant_id) REFERENCES recovery_fixture_tenant(tenant_id),
 CHECK(event_count BETWEEN 1 AND 1000 AND
       source_id=X'00000064000000000000000000000000' AND
       backup_hash<>X'0000000000000000000000000000000000000000000000000000000000000000')
) ENGINE=InnoDB;
INSERT INTO recovery_fixture_event VALUES
 (X'00000002000000000000000000000000',1,'2026-01-01 00:00:01.000000',UNHEX(SHA2('target-B-sentinel',256)));

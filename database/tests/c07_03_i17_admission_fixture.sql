-- I17 fixed-capacity synthetic admission fixture. Not product DDL.
-- This bounds a window's admitted work, not the network/connection ingress.
CREATE TABLE i17_window (
 singleton TINYINT UNSIGNED NOT NULL PRIMARY KEY,
 epoch BIGINT NOT NULL, started_utc DATETIME(6) NOT NULL, deadline_utc DATETIME(6) NOT NULL,
 used INT NOT NULL, shared_used INT NOT NULL,
 CHECK(singleton=1 AND epoch>0 AND deadline_utc=started_utc+INTERVAL 60 SECOND),
 CHECK(used BETWEEN 0 AND 16 AND shared_used BETWEEN 0 AND 4 AND shared_used<=used)
) ENGINE=InnoDB;
CREATE TABLE i17_scope (
 scope_id TINYINT UNSIGNED NOT NULL PRIMARY KEY, realm TINYINT UNSIGNED NOT NULL,
 tenant_id BINARY(16) NOT NULL, used INT NOT NULL,
 UNIQUE KEY uq_i17_scope(realm,tenant_id),
 CHECK((scope_id=1 AND realm=1 AND tenant_id=0x00000001000000000000000000000000)
 OR (scope_id=2 AND realm=1 AND tenant_id=0x00000002000000000000000000000000)
 OR (scope_id=3 AND realm=2 AND tenant_id=0x00000000000000000000000000000000)),
 CHECK(used BETWEEN 0 AND 8)
) ENGINE=InnoDB;
CREATE TABLE i17_slot (
 scope_id TINYINT UNSIGNED NOT NULL, slot_no INT NOT NULL, epoch BIGINT NOT NULL,
 ticket_digest BINARY(32) NULL, outcome TINYINT UNSIGNED NOT NULL,
 PRIMARY KEY(scope_id,slot_no),
 UNIQUE KEY uq_i17_digest(ticket_digest),
 FOREIGN KEY(scope_id) REFERENCES i17_scope(scope_id),
 CHECK(slot_no BETWEEN 1 AND 16 AND epoch>0 AND outcome IN(0,1,2)),
 CHECK(ticket_digest IS NOT NULL OR outcome=0),
 CHECK(ticket_digest IS NULL OR ticket_digest<>UNHEX(REPEAT('00',32)))
) ENGINE=InnoDB;
INSERT INTO i17_window VALUES(1,1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 60 SECOND,0,0);
INSERT INTO i17_scope VALUES
 (1,1,0x00000001000000000000000000000000,0),
 (2,1,0x00000002000000000000000000000000,0),
 (3,2,0x00000000000000000000000000000000,0);
INSERT INTO i17_slot(scope_id,slot_no,epoch,ticket_digest,outcome)
 SELECT s.scope_id,n.slot_no,1,NULL,0 FROM i17_scope s CROSS JOIN
 (SELECT 1 AS slot_no UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4
 UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7 UNION ALL SELECT 8
 UNION ALL SELECT 9 UNION ALL SELECT 10 UNION ALL SELECT 11 UNION ALL SELECT 12
 UNION ALL SELECT 13 UNION ALL SELECT 14 UNION ALL SELECT 15 UNION ALL SELECT 16) n;
DELIMITER $$
-- Inject a deterministic SQL error after budget UPDATE, before receipt UPDATE.
-- Only this synthetic slot is affected; a limited result remains testable.
CREATE TRIGGER i17_rollback_probe BEFORE UPDATE ON i17_slot FOR EACH ROW BEGIN
 IF NEW.scope_id=1 AND NEW.slot_no=16 AND NEW.outcome=1 THEN
  SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='I17_ROLLBACK_PROBE';
 END IF;
END$$
-- Issuer, admission caller, janitor and independent reader are distinct.
-- No EXECUTE grantee can change a table directly.
CREATE PROCEDURE i17_issue(IN p_realm TINYINT UNSIGNED, IN p_tenant BINARY(16),
 IN p_epoch BIGINT, IN p_slot INT, IN p_token BINARY(32))
SQL SECURITY DEFINER
body: BEGIN
 DECLARE e BIGINT DEFAULT NULL; DECLARE ends DATETIME(6);
 DECLARE s TINYINT UNSIGNED DEFAULT NULL; DECLARE slot_epoch BIGINT DEFAULT NULL;
 DECLARE EXIT HANDLER FOR SQLEXCEPTION BEGIN ROLLBACK; RESIGNAL; END;
 IF @@session.time_zone<>'+00:00' OR p_epoch IS NULL OR p_slot IS NULL OR p_slot NOT BETWEEN 1 AND 16
  OR p_token IS NULL OR p_token=UNHEX(REPEAT('00',32)) THEN SELECT 'DENIED'; LEAVE body; END IF;
 START TRANSACTION;
 SELECT epoch,deadline_utc INTO e,ends FROM i17_window WHERE singleton=1 FOR UPDATE;
 IF e IS NULL OR p_epoch<>e OR SYSDATE(6)>=ends THEN ROLLBACK; SELECT 'DENIED'; LEAVE body; END IF;
 SELECT scope_id INTO s FROM i17_scope WHERE realm=p_realm AND tenant_id=p_tenant FOR UPDATE;
 IF s IS NULL THEN ROLLBACK; SELECT 'DENIED'; LEAVE body; END IF;
 SELECT epoch INTO slot_epoch FROM i17_slot WHERE scope_id=s AND slot_no=p_slot FOR UPDATE;
 IF slot_epoch IS NULL OR slot_epoch<>e OR SYSDATE(6)>=ends THEN ROLLBACK; SELECT 'DENIED'; LEAVE body; END IF;
 UPDATE i17_slot SET ticket_digest=UNHEX(SHA2(p_token,256))
 WHERE scope_id=s AND slot_no=p_slot AND epoch=e AND ticket_digest IS NULL AND outcome=0;
 IF ROW_COUNT()<>1 THEN ROLLBACK; SELECT 'DENIED'; LEAVE body; END IF;
 COMMIT; SELECT 'ISSUED';
END$$

CREATE PROCEDURE i17_admit(IN p_realm TINYINT UNSIGNED, IN p_tenant BINARY(16),
 IN p_epoch BIGINT, IN p_slot INT, IN p_token BINARY(32))
SQL SECURITY DEFINER
body: BEGIN
 DECLARE e BIGINT DEFAULT NULL; DECLARE ends DATETIME(6);
 DECLARE g INT; DECLARE burst INT; DECLARE own INT;
 DECLARE s TINYINT UNSIGNED DEFAULT NULL; DECLARE seen BINARY(32) DEFAULT NULL;
 DECLARE prior TINYINT UNSIGNED DEFAULT NULL; DECLARE verdict TINYINT UNSIGNED DEFAULT 2;
 DECLARE EXIT HANDLER FOR SQLEXCEPTION BEGIN ROLLBACK; RESIGNAL; END;
 IF @@session.time_zone<>'+00:00' OR p_epoch IS NULL OR p_slot IS NULL OR p_slot NOT BETWEEN 1 AND 16
  OR p_token IS NULL OR p_token=UNHEX(REPEAT('00',32)) THEN SELECT 'DENIED'; LEAVE body; END IF;
 START TRANSACTION;
 -- One fixed lock order: global -> scope -> slot. DB UTC after lock.
 SELECT epoch,deadline_utc,used,shared_used INTO e,ends,g,burst
 FROM i17_window WHERE singleton=1 FOR UPDATE;
 IF e IS NULL OR p_epoch<>e OR SYSDATE(6)>=ends THEN ROLLBACK; SELECT 'DENIED'; LEAVE body; END IF;
 SELECT scope_id,used INTO s,own FROM i17_scope WHERE realm=p_realm AND tenant_id=p_tenant FOR UPDATE;
 IF s IS NULL THEN ROLLBACK; SELECT 'DENIED'; LEAVE body; END IF;
 SELECT ticket_digest,outcome INTO seen,prior FROM i17_slot
 WHERE scope_id=s AND slot_no=p_slot AND epoch=e FOR UPDATE;
 IF seen IS NULL OR seen<>UNHEX(SHA2(p_token,256)) OR prior IS NULL OR SYSDATE(6)>=ends THEN ROLLBACK; SELECT 'DENIED'; LEAVE body; END IF;
 IF prior<>0 THEN ROLLBACK; SELECT 'DUPLICATE'; LEAVE body; END IF;
 -- Four guaranteed reservations per registered scope. Four burst permits
 -- shared between the three scopes. A flood cannot take another's guarantee.
 IF g<16 AND (own<4 OR (own<8 AND burst<4)) THEN
  UPDATE i17_window SET used=used+1,shared_used=shared_used+IF(own>=4,1,0) WHERE singleton=1 AND epoch=e;
  IF ROW_COUNT()<>1 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='I17_GLOBAL_WRITE'; END IF;
  UPDATE i17_scope SET used=used+1 WHERE scope_id=s;
  IF ROW_COUNT()<>1 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='I17_SCOPE_WRITE'; END IF;
  SET verdict=1;
 END IF;
 UPDATE i17_slot SET outcome=verdict WHERE scope_id=s AND slot_no=p_slot AND epoch=e AND outcome=0;
 IF ROW_COUNT()<>1 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='I17_RECEIPT_WRITE'; END IF;
 COMMIT;
 SELECT IF(verdict=1,'ADMITTED','LIMITED');
END$$

CREATE PROCEDURE i17_rotate(IN p_epoch BIGINT)
SQL SECURITY DEFINER
body: BEGIN
 DECLARE e BIGINT DEFAULT NULL; DECLARE ends DATETIME(6); DECLARE now_utc DATETIME(6);
 DECLARE EXIT HANDLER FOR SQLEXCEPTION BEGIN ROLLBACK; RESIGNAL; END;
 START TRANSACTION;
 SELECT epoch,deadline_utc INTO e,ends FROM i17_window WHERE singleton=1 FOR UPDATE;
 SET now_utc=SYSDATE(6);
 IF @@session.time_zone<>'+00:00' OR e IS NULL OR p_epoch IS NULL OR p_epoch<>e OR now_utc<ends OR e=9223372036854775807 THEN
  ROLLBACK; SELECT 'DENIED'; LEAVE body;
 END IF;
 -- Recycle only a wholly expired generation; no active ticket can be
 -- resurrected because both issuance and admission require current epoch.
 UPDATE i17_slot SET epoch=e+1,ticket_digest=NULL,outcome=0 WHERE epoch=e;
 IF ROW_COUNT()<>48 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='I17_SLOT_BOUND'; END IF;
 UPDATE i17_scope SET used=0;
 SET now_utc=SYSDATE(6);
 UPDATE i17_window SET epoch=e+1,started_utc=now_utc,deadline_utc=now_utc+INTERVAL 60 SECOND,used=0,shared_used=0
 WHERE singleton=1 AND epoch=e;
 IF ROW_COUNT()<>1 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='I17_EPOCH_WRITE'; END IF;
 COMMIT; SELECT 'ROTATED';
END$$
DELIMITER ;

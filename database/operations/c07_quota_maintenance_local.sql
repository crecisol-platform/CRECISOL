-- Explicit installation in the disposable C05 laboratory only. Never a runtime
-- migration or an automatic scheduler. Assign the executor role offline.
USE crecisol_c05;
ALTER TABLE c05_identity_attempt_quota
 ADD INDEX ix_c07_tenant_quota_expiry(tenant_id,window_utc,bucket_hmac);
ALTER TABLE c05_platform_attempt_quota
 ADD INDEX ix_c07_platform_quota_expiry(window_utc,bucket_hmac);

-- Locked definer has only the privileges needed by these two fixed statements.
-- The executor cannot read or mutate the tables directly.
CREATE USER 'c07_quota_maintenance_definer'@'localhost' ACCOUNT LOCK;
GRANT SELECT,DELETE ON crecisol_c05.c05_identity_attempt_quota TO 'c07_quota_maintenance_definer'@'localhost';
GRANT SELECT,DELETE ON crecisol_c05.c05_platform_attempt_quota TO 'c07_quota_maintenance_definer'@'localhost';
GRANT SELECT ON crecisol_c05.c05_identity_abuse_signal TO 'c07_quota_maintenance_definer'@'localhost';
CREATE ROLE 'c07_quota_local_maintenance';

DELIMITER $$
CREATE DEFINER='c07_quota_maintenance_definer'@'localhost' PROCEDURE c07_prune_tenant_quota(
 IN p_tenant VARBINARY(255), IN p_before BIGINT)
SQL SECURITY DEFINER MODIFIES SQL DATA
BEGIN
 DECLARE v_now BIGINT;
 SET v_now=TIMESTAMPDIFF(SECOND,'1970-01-01 00:00:00',SYSDATE(6)) DIV 60;
 IF @@session.time_zone<>'+00:00' OR p_tenant IS NULL OR OCTET_LENGTH(p_tenant)<>16 OR p_tenant=UNHEX(REPEAT('00',16))
    OR p_before IS NULL OR p_before<=0 OR v_now IS NULL OR p_before>v_now-1440 THEN
  SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C07_QUOTA_INVALID_CUTOFF_OR_SCOPE';
 END IF;
 -- Strict cutoff; preserve every counter with a matching abuse signal.
 DELETE FROM c05_identity_attempt_quota
 WHERE tenant_id=p_tenant AND window_utc<p_before
   AND window_utc<TIMESTAMPDIFF(SECOND,'1970-01-01 00:00:00',SYSDATE(6)) DIV 60-1440
   AND NOT EXISTS (SELECT 1 FROM c05_identity_abuse_signal s
     WHERE s.tenant_id=c05_identity_attempt_quota.tenant_id
       AND s.bucket_hmac=c05_identity_attempt_quota.bucket_hmac
       AND s.window_utc=c05_identity_attempt_quota.window_utc)
 ORDER BY window_utc,bucket_hmac LIMIT 500;
 SELECT ROW_COUNT() AS deleted_rows;
END$$
CREATE DEFINER='c07_quota_maintenance_definer'@'localhost' PROCEDURE c07_prune_platform_quota(
 IN p_before BIGINT)
SQL SECURITY DEFINER MODIFIES SQL DATA
BEGIN
 DECLARE v_now BIGINT;
 SET v_now=TIMESTAMPDIFF(SECOND,'1970-01-01 00:00:00',SYSDATE(6)) DIV 60;
 IF @@session.time_zone<>'+00:00' OR p_before IS NULL OR p_before<=0 OR v_now IS NULL OR p_before>v_now-1440 THEN
  SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C07_QUOTA_INVALID_CUTOFF_OR_SCOPE';
 END IF;
 -- Platform quota metadata is separate from its immutable audit table.
 DELETE FROM c05_platform_attempt_quota
 WHERE window_utc<p_before
   AND window_utc<TIMESTAMPDIFF(SECOND,'1970-01-01 00:00:00',SYSDATE(6)) DIV 60-1440
 ORDER BY window_utc,bucket_hmac LIMIT 500;
 SELECT ROW_COUNT() AS deleted_rows;
END$$
DELIMITER ;
GRANT EXECUTE ON PROCEDURE crecisol_c05.c07_prune_tenant_quota TO 'c07_quota_maintenance_definer'@'localhost';
GRANT EXECUTE ON PROCEDURE crecisol_c05.c07_prune_platform_quota TO 'c07_quota_maintenance_definer'@'localhost';
GRANT EXECUTE ON PROCEDURE crecisol_c05.c07_prune_tenant_quota TO 'c07_quota_local_maintenance';
GRANT EXECUTE ON PROCEDURE crecisol_c05.c07_prune_platform_quota TO 'c07_quota_local_maintenance';

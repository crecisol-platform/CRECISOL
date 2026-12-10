-- Remove the optional laboratory maintenance interface. This does not restore
-- expired counters already removed by an authorized committed call.
USE crecisol_c05;
DROP PROCEDURE c07_prune_tenant_quota;
DROP PROCEDURE c07_prune_platform_quota;
DROP ROLE 'c07_quota_local_maintenance';
DROP USER 'c07_quota_maintenance_definer'@'localhost';
ALTER TABLE c05_identity_attempt_quota DROP INDEX ix_c07_tenant_quota_expiry;
ALTER TABLE c05_platform_attempt_quota DROP INDEX ix_c07_platform_quota_expiry;

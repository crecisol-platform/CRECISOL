-- Refuse destructive rollback if any custom registration (including retired) exists.
DROP PROCEDURE IF EXISTS c06_custom_role_registry_revert;
DELIMITER $$
CREATE PROCEDURE c06_custom_role_registry_revert()
BEGIN
 IF EXISTS(SELECT 1 FROM c06_delegation_role WHERE role_code NOT IN ('tenant-staff','tenant-viewer','tenant-branch-manager'))
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 custom role history must be preserved'; END IF;
 ALTER TABLE c06_delegation_role
  DROP CHECK ck_c06_dr_custom_code,
  ADD CONSTRAINT ck_c06_dr_code CHECK(role_code IN ('tenant-staff','tenant-viewer','tenant-branch-manager'));
END$$
DELIMITER ;
CALL c06_custom_role_registry_revert();
DROP PROCEDURE c06_custom_role_registry_revert;

-- A recorded custom challenge is history, consumed or not.
DROP PROCEDURE IF EXISTS c06_custom_role_confirmation_revert;
DELIMITER $$
CREATE PROCEDURE c06_custom_role_confirmation_revert()
BEGIN
 IF EXISTS(SELECT 1 FROM c06_owner_role_confirmation WHERE role_code NOT IN ('tenant-staff','tenant-viewer','tenant-branch-manager'))
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 custom role confirmation history must be preserved'; END IF;
 ALTER TABLE c06_owner_role_confirmation
  DROP CHECK ck_c06_ourc_custom_intent,
  ADD CONSTRAINT ck_c06_ourc_intent CHECK(role_code IN('tenant-staff','tenant-viewer','tenant-branch-manager')
   AND ((command_code=1 AND expected_revision=0) OR (command_code=2 AND expected_revision=1)));
END$$
DELIMITER ;
CALL c06_custom_role_confirmation_revert();
DROP PROCEDURE c06_custom_role_confirmation_revert;

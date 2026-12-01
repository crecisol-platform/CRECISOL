-- Only empty disposable laboratory schema can be reversed.
DROP PROCEDURE IF EXISTS c06_owner_ceiling_drop_empty;
DELIMITER $$
CREATE PROCEDURE c06_owner_ceiling_drop_empty()
BEGIN
 IF EXISTS(SELECT 1 FROM c06_owner_ceiling_event) OR EXISTS(SELECT 1 FROM c06_owner_ceiling_confirmation)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 owner ceiling history must be preserved'; END IF;
 DROP TABLE c06_owner_ceiling_event;
 DROP TABLE c06_owner_ceiling_confirmation;
END$$
DELIMITER ;
CALL c06_owner_ceiling_drop_empty();
DROP PROCEDURE c06_owner_ceiling_drop_empty;

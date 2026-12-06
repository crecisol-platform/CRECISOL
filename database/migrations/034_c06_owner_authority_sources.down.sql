-- Empty candidate only, exclusive maintenance; DDL is not atomic.
DROP PROCEDURE IF EXISTS c06_owner_sources_drop_empty;
DELIMITER $$
CREATE PROCEDURE c06_owner_sources_drop_empty()
BEGIN
 IF EXISTS(SELECT 1 FROM c06_owner_root_ceiling)
 OR EXISTS(SELECT 1 FROM c06_owner_admin_authority)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 owner approval sources not empty; preserve history'; END IF;
 DROP TABLE c06_owner_root_ceiling;
 DROP TABLE c06_owner_admin_authority;
END$$
DELIMITER ;
CALL c06_owner_sources_drop_empty();
DROP PROCEDURE c06_owner_sources_drop_empty;

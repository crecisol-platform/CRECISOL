-- Empty candidate only; never erase registered factor/authority history.
DROP PROCEDURE IF EXISTS c06_root_sources_drop_empty;
DELIMITER $$
CREATE PROCEDURE c06_root_sources_drop_empty()
BEGIN
 IF EXISTS(SELECT 1 FROM c06_root_governance_authority)
 OR EXISTS(SELECT 1 FROM c06_root_actor_binding)
 OR EXISTS(SELECT 1 FROM c06_root_factor_identity)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root governance history not empty; preserve evidence'; END IF;
 DROP TABLE c06_root_governance_authority;
 DROP TABLE c06_root_actor_binding;
 DROP TABLE c06_root_factor_identity;
END$$
DELIMITER ;
CALL c06_root_sources_drop_empty();
DROP PROCEDURE c06_root_sources_drop_empty;

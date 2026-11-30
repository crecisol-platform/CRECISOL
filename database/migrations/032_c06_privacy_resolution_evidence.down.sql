-- Exclusive maintenance on the isolated schema. Never delete populated
-- approved source history, including withdrawn or revoked versions.
DELIMITER $$
CREATE PROCEDURE c06_privacy_resolution_sources_assert_empty()
BEGIN
 IF EXISTS(SELECT 1 FROM c06_privacy_resolution_authority)
 OR EXISTS(SELECT 1 FROM c06_privacy_resolution_plan)
 OR EXISTS(SELECT 1 FROM c06_privacy_resolution_target)
 OR EXISTS(SELECT 1 FROM c06_privacy_resolution_recipient)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 resolution source history must be preserved'; END IF;
END$$
DELIMITER ;
CALL c06_privacy_resolution_sources_assert_empty();
DROP PROCEDURE c06_privacy_resolution_sources_assert_empty;
DROP TABLE c06_privacy_resolution_authority;
DROP TABLE c06_privacy_resolution_plan;
DROP TABLE c06_privacy_resolution_target;
DROP TABLE c06_privacy_resolution_recipient;
-- Do not use --force on refused reversal; preserve the diagnostic procedure.

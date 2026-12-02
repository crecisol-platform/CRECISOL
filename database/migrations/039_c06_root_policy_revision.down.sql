-- Only remove an empty isolated candidate; never erase policy history.
DROP PROCEDURE IF EXISTS c06_root_policy_drop_empty;
DELIMITER $$
CREATE PROCEDURE c06_root_policy_drop_empty()
BEGIN
 IF EXISTS(SELECT 1 FROM c06_root_policy_revision)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root policy history not empty; preserve evidence'; END IF;
 DROP TABLE c06_root_policy_revision;
END$$
DELIMITER ;
CALL c06_root_policy_drop_empty();
DROP PROCEDURE c06_root_policy_drop_empty;

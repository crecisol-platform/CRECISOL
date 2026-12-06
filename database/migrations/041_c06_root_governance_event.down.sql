-- Empty isolated candidate only. Never remove a committed terminal event.
DROP PROCEDURE IF EXISTS c06_root_event_drop_empty;
DELIMITER $$
CREATE PROCEDURE c06_root_event_drop_empty()
BEGIN
 IF EXISTS(SELECT 1 FROM c06_root_governance_event)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root terminal history not empty; preserve evidence'; END IF;
 DROP TABLE c06_root_governance_event;
END$$
DELIMITER ;
CALL c06_root_event_drop_empty();
DROP PROCEDURE c06_root_event_drop_empty;

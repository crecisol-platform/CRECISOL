-- Empty disposable candidate only. Preserve approved and cancelled history.
DROP PROCEDURE IF EXISTS c06_root_approved_request_drop_empty;
DELIMITER $$
CREATE PROCEDURE c06_root_approved_request_drop_empty()
BEGIN
 IF EXISTS(SELECT 1 FROM c06_root_approved_request)
 OR EXISTS(SELECT 1 FROM c06_root_approved_request_cancellation)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root approved request history not empty; preserve evidence'; END IF;
 DROP TABLE c06_root_approved_request_cancellation;
 DROP TABLE c06_root_approved_request;
END$$
DELIMITER ;
CALL c06_root_approved_request_drop_empty();
DROP PROCEDURE c06_root_approved_request_drop_empty;

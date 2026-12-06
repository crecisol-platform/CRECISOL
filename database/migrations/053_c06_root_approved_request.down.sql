-- Empty disposable candidate only. Preserve approved and cancelled history.
DROP PROCEDURE IF EXISTS c06_root_approved_request_drop_empty;
DELIMITER $$
CREATE PROCEDURE c06_root_approved_request_drop_empty()
BEGIN
 IF EXISTS(SELECT 1 FROM c06_root_approved_request)
 OR EXISTS(SELECT 1 FROM c06_root_approved_request_cancellation)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root approved request history not empty; preserve evidence'; END IF;
END$$
DELIMITER ;
CALL c06_root_approved_request_drop_empty();
DROP PROCEDURE c06_root_approved_request_drop_empty;
DROP TRIGGER trg_c06_rge_approved;
DROP TRIGGER trg_c06_rmp_approved;
DROP TRIGGER trg_c06_rmc_approved;
DROP TABLE c06_root_approved_request_cancellation;
DROP TABLE c06_root_approved_request;

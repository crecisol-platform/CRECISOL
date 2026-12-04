-- Empty candidate only. Preserve prepared and consumed evidence.
DROP PROCEDURE IF EXISTS c06_root_mfa_drop_empty;
DELIMITER $$
CREATE PROCEDURE c06_root_mfa_drop_empty()
BEGIN
 IF EXISTS(SELECT 1 FROM c06_root_mfa_challenge) OR EXISTS(SELECT 1 FROM c06_root_mfa_proof)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 root MFA history not empty; preserve evidence'; END IF;
 DROP TABLE c06_root_mfa_proof;
 DROP TABLE c06_root_mfa_challenge;
END$$
DELIMITER ;
CALL c06_root_mfa_drop_empty();
DROP PROCEDURE c06_root_mfa_drop_empty;

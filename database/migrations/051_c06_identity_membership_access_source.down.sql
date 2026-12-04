-- Exclusive maintenance. Do not discard populated verification evidence.
DELIMITER $$
CREATE PROCEDURE c06_identity_member_assert_empty()
BEGIN
 IF EXISTS(SELECT 1 FROM c06_privacy_identity_member_target)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 identity membership source history must be preserved'; END IF;
END$$
DELIMITER ;
CALL c06_identity_member_assert_empty();
DROP PROCEDURE c06_identity_member_assert_empty;
DROP TABLE c06_privacy_identity_member_target;

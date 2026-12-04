-- Exclusive maintenance, empty candidate only. Do not erase evidence.
DELIMITER $$
CREATE PROCEDURE c06_rectification_replacement_assert_empty()
BEGIN
 IF EXISTS(SELECT 1 FROM c06_privacy_profile_rectification_replacement)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 rectification replacement history must be preserved'; END IF;
END$$
DELIMITER ;
CALL c06_rectification_replacement_assert_empty();
DROP PROCEDURE c06_rectification_replacement_assert_empty;
DROP TABLE c06_privacy_profile_rectification_replacement;

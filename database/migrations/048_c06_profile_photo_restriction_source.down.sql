-- Exclusive maintenance: a populated source ledger is never discarded.
DELIMITER $$
CREATE PROCEDURE c06_photo_restr_source_assert_empty()
BEGIN
 IF EXISTS(SELECT 1 FROM c06_privacy_profile_photo_restriction_source)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 photo restriction source history must be preserved'; END IF;
END$$
DELIMITER ;
CALL c06_photo_restr_source_assert_empty();
DROP PROCEDURE c06_photo_restr_source_assert_empty;
DROP TABLE c06_privacy_profile_photo_restriction_source;

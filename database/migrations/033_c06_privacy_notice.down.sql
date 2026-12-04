-- Exclusive isolated maintenance. Preserve every pending/consumed
-- challenge and every published notice; never silently discard history.
DELIMITER $$
CREATE PROCEDURE c06_privacy_notice_assert_empty()
BEGIN
 IF EXISTS(SELECT 1 FROM c06_privacy_notice_event)
 OR EXISTS(SELECT 1 FROM c06_privacy_notice_confirmation)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 notice history must be preserved'; END IF;
END$$
DELIMITER ;
CALL c06_privacy_notice_assert_empty();
DROP PROCEDURE c06_privacy_notice_assert_empty;
DROP TABLE c06_privacy_notice_event;
DROP TABLE c06_privacy_notice_confirmation;
-- Do not use --force on a refused reversal.

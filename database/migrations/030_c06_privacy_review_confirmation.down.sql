-- Exclusive disposable maintenance only. Preserve all consumed and pending
-- review proof evidence, not just successful events.
DELIMITER $$
CREATE PROCEDURE c06_privacy_review_proof_assert_empty()
BEGIN
 IF EXISTS(SELECT 1 FROM c06_privacy_review_provenance)
 OR EXISTS(SELECT 1 FROM c06_privacy_review_confirmation)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 review proof history must be preserved'; END IF;
END$$
DELIMITER ;
CALL c06_privacy_review_proof_assert_empty();
DROP PROCEDURE c06_privacy_review_proof_assert_empty;
DROP TABLE c06_privacy_review_provenance;
DROP TABLE c06_privacy_review_confirmation;
-- Do not use --force; a populated ledger refuses before any DROP TABLE.

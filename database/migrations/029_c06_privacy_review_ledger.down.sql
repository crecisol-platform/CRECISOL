-- Exclusive isolated maintenance only. Never remove a populated policy,
-- evidence, authority or assessment history to restore an earlier schema.
DELIMITER $$
CREATE PROCEDURE c06_privacy_review_assert_empty()
BEGIN
 IF EXISTS(SELECT 1 FROM c06_privacy_review_event)
 OR EXISTS(SELECT 1 FROM c06_privacy_review_authority)
 OR EXISTS(SELECT 1 FROM c06_privacy_review_basis)
 OR EXISTS(SELECT 1 FROM c06_privacy_review_policy)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 privacy review ledger populated; preserve history';
 END IF;
END$$
DELIMITER ;
CALL c06_privacy_review_assert_empty();
DROP PROCEDURE c06_privacy_review_assert_empty;
DROP TABLE c06_privacy_review_event;
DROP TABLE c06_privacy_review_authority;
DROP TABLE c06_privacy_review_basis;
DROP TABLE c06_privacy_review_policy;
-- On refused CALL do not retry with --force. Keep the helper procedure and
-- all evidence for controlled diagnosis; no partial destructive DDL follows.

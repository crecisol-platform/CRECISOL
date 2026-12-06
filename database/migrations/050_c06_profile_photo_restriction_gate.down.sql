-- Exclusive maintenance with no concurrent backend transactions.
-- Never disable enforcement after restriction proof or execution exists.
DROP PROCEDURE IF EXISTS c06_photo_restriction_gate_assert_empty;
DELIMITER $$
CREATE PROCEDURE c06_photo_restriction_gate_assert_empty()
BEGIN
 IF EXISTS(SELECT 1 FROM c06_privacy_profile_photo_restriction_execution)
 OR EXISTS(SELECT 1 FROM c06_privacy_notice_confirmation c
   JOIN c06_privacy_resolution_plan p ON p.tenant_id=c.tenant_id AND p.request_id=c.request_id
     AND p.revision=c.plan_revision AND p.plan_id=c.plan_id WHERE p.effect_code=5)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 photo restriction gate history must be preserved'; END IF;
END$$
DELIMITER ;
CALL c06_photo_restriction_gate_assert_empty();
DROP PROCEDURE c06_photo_restriction_gate_assert_empty;
ALTER TABLE c05_identity_scoped_profile DROP COLUMN c06_photo_restriction_gate_version;

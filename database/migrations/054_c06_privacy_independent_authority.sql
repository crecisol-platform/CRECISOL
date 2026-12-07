-- C06-11 additive independent provenance guard. Does not change historical migrations.
-- No grant, seed, data rewrite or new runtime authority.
DELIMITER $$
CREATE TRIGGER trg_c06_pru_independent_id BEFORE INSERT ON c06_privacy_resolution_authority FOR EACH ROW
BEGIN
 IF EXISTS(
    SELECT 1 FROM c06_privacy_review_event e
    WHERE e.tenant_id=NEW.tenant_id AND e.request_id=NEW.request_id
      AND e.authority_id=NEW.authority_id
 ) THEN
   SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 independent resolution authority denied';
 END IF;
END$$
DELIMITER ;

-- C06-11 candidate only. Exclusive disposable maintenance after 032.
-- Derived latest-authority queue, never a new source of permission.
-- MySQL DDL is not transactional; stop on error, no production rollout.
CREATE TABLE c06_privacy_resolution_authority_head (
 tenant_id BINARY(16) NOT NULL,
 request_id BINARY(16) NOT NULL,
 resolver_account_id BINARY(16) NOT NULL,
 revision BIGINT NOT NULL,
 resolver_membership_id BINARY(16) NOT NULL,
 account_revision BIGINT NOT NULL,
 membership_revision BIGINT NOT NULL,
 effect_code TINYINT UNSIGNED NOT NULL,
 valid_from_utc DATETIME(6) NOT NULL,
 valid_until_utc DATETIME(6) NOT NULL,
 revoked_at_utc DATETIME(6) NULL,
 PRIMARY KEY(tenant_id,request_id,resolver_account_id),
 KEY ix_c06_prh_resolver_queue
 (tenant_id,resolver_account_id,resolver_membership_id,account_revision,membership_revision,
  effect_code,revoked_at_utc,request_id,valid_until_utc,valid_from_utc),
 CONSTRAINT fk_c06_prh_exact FOREIGN KEY(tenant_id,request_id,resolver_account_id,revision)
 REFERENCES c06_privacy_resolution_authority(tenant_id,request_id,resolver_account_id,revision),
 CONSTRAINT ck_c06_prh_revisions CHECK(revision>0 AND account_revision>0 AND membership_revision>0),
 CONSTRAINT ck_c06_prh_effect CHECK(effect_code IN(1,2,3,4,5)),
 CONSTRAINT ck_c06_prh_window CHECK(valid_until_utc>valid_from_utc)
) ENGINE=InnoDB;

-- Backfill exact canonical head, including revoked and expired latest rows.
-- Do not prefer an older active source. Original evidence is untouched.
INSERT INTO c06_privacy_resolution_authority_head
 (tenant_id,request_id,resolver_account_id,revision,resolver_membership_id,account_revision,membership_revision,
  effect_code,valid_from_utc,valid_until_utc,revoked_at_utc)
SELECT a.tenant_id,a.request_id,a.resolver_account_id,a.revision,a.resolver_membership_id,a.account_revision,
       a.membership_revision,a.effect_code,a.valid_from_utc,a.valid_until_utc,a.revoked_at_utc
FROM c06_privacy_resolution_authority a
WHERE NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_authority n
 WHERE n.tenant_id=a.tenant_id AND n.request_id=a.request_id
   AND n.resolver_account_id=a.resolver_account_id AND n.revision>a.revision);

DELIMITER $$
-- Existing BEFORE INSERT/UPDATE guards remain untouched.
-- Source and head changes are one statement/transaction. On inconsistency,
-- SIGNAL rolls back the source change; no direct writer grants.
CREATE TRIGGER trg_c06_pru_queue_insert AFTER INSERT ON c06_privacy_resolution_authority FOR EACH ROW
BEGIN
 IF EXISTS(SELECT 1 FROM c06_privacy_resolution_authority_head
   WHERE tenant_id=NEW.tenant_id AND request_id=NEW.request_id AND resolver_account_id=NEW.resolver_account_id) THEN
  UPDATE c06_privacy_resolution_authority_head SET revision=NEW.revision,
    resolver_membership_id=NEW.resolver_membership_id,account_revision=NEW.account_revision,
    membership_revision=NEW.membership_revision,effect_code=NEW.effect_code,
    valid_from_utc=NEW.valid_from_utc,valid_until_utc=NEW.valid_until_utc,revoked_at_utc=NEW.revoked_at_utc
   WHERE tenant_id=NEW.tenant_id AND request_id=NEW.request_id AND resolver_account_id=NEW.resolver_account_id
     AND revision<NEW.revision;
  IF ROW_COUNT()<>1 THEN
   SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 notice queue head supersession denied';
  END IF;
 ELSE
  INSERT INTO c06_privacy_resolution_authority_head
   (tenant_id,request_id,resolver_account_id,revision,resolver_membership_id,account_revision,membership_revision,
    effect_code,valid_from_utc,valid_until_utc,revoked_at_utc)
  VALUES(NEW.tenant_id,NEW.request_id,NEW.resolver_account_id,NEW.revision,NEW.resolver_membership_id,
    NEW.account_revision,NEW.membership_revision,NEW.effect_code,NEW.valid_from_utc,NEW.valid_until_utc,NEW.revoked_at_utc);
 END IF;
END$$
CREATE TRIGGER trg_c06_pru_queue_revoke AFTER UPDATE ON c06_privacy_resolution_authority FOR EACH ROW
BEGIN
 -- Revoking historical evidence never moves the head backwards.
 IF EXISTS(SELECT 1 FROM c06_privacy_resolution_authority_head
   WHERE tenant_id=NEW.tenant_id AND request_id=NEW.request_id AND resolver_account_id=NEW.resolver_account_id
     AND revision=NEW.revision) THEN
  UPDATE c06_privacy_resolution_authority_head SET revoked_at_utc=NEW.revoked_at_utc
   WHERE tenant_id=NEW.tenant_id AND request_id=NEW.request_id AND resolver_account_id=NEW.resolver_account_id
     AND revision=NEW.revision AND revoked_at_utc IS NULL;
  IF ROW_COUNT()<>1 THEN
   SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 notice queue head revocation denied';
  END IF;
 ELSEIF NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_authority_head
   WHERE tenant_id=NEW.tenant_id AND request_id=NEW.request_id AND resolver_account_id=NEW.resolver_account_id
     AND revision>NEW.revision) THEN
  SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 notice queue head missing';
 END IF;
END$$
DELIMITER ;

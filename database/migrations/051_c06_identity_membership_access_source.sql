-- C06-11 isolated, immutable own-membership access target. No grants or publication.
CREATE TABLE c06_privacy_identity_member_target (
 tenant_id BINARY(16) NOT NULL,
 request_id BINARY(16) NOT NULL,
 target_revision BIGINT NOT NULL,
 target_id BINARY(16) NOT NULL,
 subject_account_id BINARY(16) NOT NULL,
 membership_id BINARY(16) NOT NULL,
 verification_ref BINARY(16) NOT NULL,
 account_revision BIGINT UNSIGNED NOT NULL,
 membership_revision BIGINT UNSIGNED NOT NULL,
 key_version BIGINT NOT NULL,
 identity_commitment BINARY(32) NOT NULL,
 recorded_at_utc DATETIME(6) NOT NULL,
 PRIMARY KEY(tenant_id,request_id,target_revision),
 CONSTRAINT fk_c06_pimt_target FOREIGN KEY(tenant_id,request_id,target_revision,target_id)
  REFERENCES c06_privacy_resolution_target(tenant_id,request_id,revision,target_id),
 CONSTRAINT fk_c06_pimt_member FOREIGN KEY(tenant_id,membership_id)
  REFERENCES c05_identity_membership(tenant_id,membership_id),
 CONSTRAINT fk_c06_pimt_subject FOREIGN KEY(tenant_id,subject_account_id)
  REFERENCES c05_identity_membership(tenant_id,account_id),
 CONSTRAINT ck_c06_pimt_values CHECK(target_revision>0 AND key_version>0
  AND account_revision BETWEEN 1 AND 9223372036854775807
  AND membership_revision BETWEEN 1 AND 9223372036854775807
  AND verification_ref<>UNHEX(REPEAT('00',16)) AND identity_commitment<>UNHEX(REPEAT('00',32)))
) ENGINE=InnoDB;
DELIMITER $$
CREATE TRIGGER trg_c06_pimt_insert BEFORE INSERT ON c06_privacy_identity_member_target FOR EACH ROW
BEGIN
 IF NEW.recorded_at_utc>UTC_TIMESTAMP(6) OR NOT EXISTS(
  SELECT 1 FROM c06_privacy_request q
  JOIN c06_privacy_resolution_target t ON t.tenant_id=q.tenant_id AND t.request_id=q.request_id
  JOIN c05_identity_membership m ON m.tenant_id=q.tenant_id AND m.membership_id=q.membership_id AND m.account_id=q.account_id
  JOIN c05_identity_account a ON a.account_id=q.account_id
  WHERE q.tenant_id=NEW.tenant_id AND q.request_id=NEW.request_id
   AND q.account_id=NEW.subject_account_id AND m.membership_id=NEW.membership_id
   AND q.right_code='access' AND q.category_code='identity' AND q.identity_state='mfa-verified'
   AND t.subject_account_id=q.account_id AND t.target_id=NEW.target_id AND t.revision=NEW.target_revision
   AND t.verification_ref=NEW.verification_ref AND t.withdrawn_at_utc IS NULL
   AND t.protected_records_excluded=1 AND t.handler_id=UNHEX('7F060011B10140008000000000000001')
   AND t.handler_revision=1 AND t.verified_at_utc<=NEW.recorded_at_utc
   AND a.account_state=1 AND a.mailbox_verified_at_utc IS NOT NULL
   AND a.security_revision=NEW.account_revision AND m.membership_state=1
   AND m.approval_revision=NEW.membership_revision
   AND m.granted_at_utc<=NEW.recorded_at_utc AND m.expires_at_utc>UTC_TIMESTAMP(6)
   AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_target n
    WHERE n.tenant_id=t.tenant_id AND n.request_id=t.request_id AND n.revision>t.revision))
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 identity membership access source denied'; END IF;
END$$
CREATE TRIGGER trg_c06_pimt_no_update BEFORE UPDATE ON c06_privacy_identity_member_target FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 identity membership source immutable'; END$$
CREATE TRIGGER trg_c06_pimt_no_delete BEFORE DELETE ON c06_privacy_identity_member_target FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 identity membership source immutable'; END$$
DELIMITER ;

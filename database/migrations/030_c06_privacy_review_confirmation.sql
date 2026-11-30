-- C06-11 isolated review confirmation/provenance. No seed, runtime grant,
-- approval of legal policy or disposition. Requires 029. Actual TOTP must
-- be verified by the trusted application; SQL checks structural consistency.
CREATE TABLE c06_privacy_review_confirmation (
 tenant_id BINARY(16) NOT NULL,
 challenge_hmac BINARY(32) NOT NULL,
 request_id BINARY(16) NOT NULL,
 reviewer_account_id BINARY(16) NOT NULL,
 reviewer_membership_id BINARY(16) NOT NULL,
 session_id BINARY(16) NOT NULL,
 session_revision BIGINT NOT NULL,
 account_revision BIGINT NOT NULL,
 membership_revision BIGINT NOT NULL,
 factor_id BINARY(16) NOT NULL,
 factor_revision BIGINT NOT NULL,
 intent_hmac BINARY(32) NOT NULL,
 binding_hmac BINARY(32) NOT NULL,
 issued_at_utc DATETIME(6) NOT NULL,
 expires_at_utc DATETIME(6) NOT NULL,
 consumed_at_utc DATETIME(6) NULL,
 accepted_step BIGINT NULL,
 PRIMARY KEY(tenant_id,challenge_hmac),
 UNIQUE KEY uq_c06_prc_token(challenge_hmac),
 UNIQUE KEY uq_c06_prc_factor_step(reviewer_account_id,factor_id,accepted_step),
 KEY ix_c06_prc_pending(tenant_id,session_id,consumed_at_utc,expires_at_utc),
 CONSTRAINT fk_c06_prc_request FOREIGN KEY(tenant_id,request_id)
   REFERENCES c06_privacy_request(tenant_id,request_id),
 CONSTRAINT fk_c06_prc_session FOREIGN KEY(tenant_id,session_id)
   REFERENCES c05_identity_session(tenant_id,session_id),
 CONSTRAINT fk_c06_prc_member FOREIGN KEY(tenant_id,reviewer_membership_id)
   REFERENCES c05_identity_membership(tenant_id,membership_id),
 CONSTRAINT fk_c06_prc_account FOREIGN KEY(reviewer_account_id)
   REFERENCES c05_identity_account(account_id),
 CONSTRAINT ck_c06_prc_revisions CHECK(session_revision>0 AND account_revision>0 AND membership_revision>0 AND factor_revision>0),
 CONSTRAINT ck_c06_prc_refs CHECK(factor_id<>UNHEX(REPEAT('00',16)) AND challenge_hmac<>UNHEX(REPEAT('00',32))
   AND intent_hmac<>UNHEX(REPEAT('00',32)) AND binding_hmac<>UNHEX(REPEAT('00',32))),
 CONSTRAINT ck_c06_prc_window CHECK(expires_at_utc>issued_at_utc
   AND TIMESTAMPDIFF(MICROSECOND,issued_at_utc,expires_at_utc)<=300000000),
 CONSTRAINT ck_c06_prc_consumption CHECK((consumed_at_utc IS NULL AND accepted_step IS NULL) OR
   (consumed_at_utc IS NOT NULL AND accepted_step IS NOT NULL AND accepted_step>0
    AND consumed_at_utc>=issued_at_utc AND consumed_at_utc<expires_at_utc))
) ENGINE=InnoDB;
CREATE TABLE c06_privacy_review_provenance (
 tenant_id BINARY(16) NOT NULL,
 request_id BINARY(16) NOT NULL,
 event_revision BIGINT NOT NULL,
 event_id BINARY(16) NOT NULL,
 challenge_hmac BINARY(32) NOT NULL,
 PRIMARY KEY(tenant_id,request_id,event_revision),
 UNIQUE KEY uq_c06_prv_event(tenant_id,event_id),
 UNIQUE KEY uq_c06_prv_confirmation(tenant_id,challenge_hmac),
 CONSTRAINT fk_c06_prv_event FOREIGN KEY(tenant_id,request_id,event_revision,event_id)
   REFERENCES c06_privacy_review_event(tenant_id,request_id,revision,event_id),
 CONSTRAINT fk_c06_prv_confirmation FOREIGN KEY(tenant_id,challenge_hmac)
   REFERENCES c06_privacy_review_confirmation(tenant_id,challenge_hmac)
) ENGINE=InnoDB;
DELIMITER $$
CREATE TRIGGER trg_c06_prc_insert BEFORE INSERT ON c06_privacy_review_confirmation FOR EACH ROW
BEGIN
 IF NEW.consumed_at_utc IS NOT NULL OR NEW.accepted_step IS NOT NULL
 OR NEW.issued_at_utc>UTC_TIMESTAMP(6) OR NEW.expires_at_utc<=UTC_TIMESTAMP(6)
 OR NOT EXISTS(
   SELECT 1 FROM c06_privacy_request q
   JOIN c05_identity_session s ON s.tenant_id=q.tenant_id AND s.session_id=NEW.session_id
   JOIN c05_identity_membership m ON m.tenant_id=s.tenant_id AND m.membership_id=s.membership_id
     AND m.account_id=s.account_id
   JOIN c05_identity_account a ON a.account_id=s.account_id
   JOIN c05_identity_mfa_factor f ON f.account_id=a.account_id AND f.factor_id=NEW.factor_id
   WHERE q.tenant_id=NEW.tenant_id AND q.request_id=NEW.request_id
     AND q.account_id<>NEW.reviewer_account_id AND q.identity_state='mfa-verified'
     AND s.account_id=NEW.reviewer_account_id AND s.membership_id=NEW.reviewer_membership_id
     AND s.session_revision=NEW.session_revision AND s.account_revision=NEW.account_revision
     AND s.membership_revision=NEW.membership_revision AND s.revoked_at_utc IS NULL
     AND s.expires_at_utc>=NEW.expires_at_utc
     AND m.membership_state=1 AND m.approval_revision=NEW.membership_revision
     AND m.granted_at_utc<=NEW.issued_at_utc AND m.expires_at_utc>=NEW.expires_at_utc
     AND a.account_state=1 AND a.security_revision=NEW.account_revision AND a.mailbox_verified_at_utc IS NOT NULL
     AND f.factor_kind=1 AND f.factor_state=1 AND f.revoked_at_utc IS NULL AND f.factor_revision=NEW.factor_revision)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 review confirmation context denied'; END IF;
END$$
CREATE TRIGGER trg_c06_prc_consume BEFORE UPDATE ON c06_privacy_review_confirmation FOR EACH ROW
BEGIN
 IF NEW.tenant_id<>OLD.tenant_id OR NEW.challenge_hmac<>OLD.challenge_hmac OR NEW.request_id<>OLD.request_id
 OR NEW.reviewer_account_id<>OLD.reviewer_account_id OR NEW.reviewer_membership_id<>OLD.reviewer_membership_id
 OR NEW.session_id<>OLD.session_id OR NEW.session_revision<>OLD.session_revision
 OR NEW.account_revision<>OLD.account_revision OR NEW.membership_revision<>OLD.membership_revision
 OR NEW.factor_id<>OLD.factor_id OR NEW.factor_revision<>OLD.factor_revision
 OR NEW.intent_hmac<>OLD.intent_hmac OR NEW.binding_hmac<>OLD.binding_hmac
 OR NEW.issued_at_utc<>OLD.issued_at_utc OR NEW.expires_at_utc<>OLD.expires_at_utc
 OR OLD.consumed_at_utc IS NOT NULL OR OLD.accepted_step IS NOT NULL
 OR NEW.consumed_at_utc IS NULL OR NEW.accepted_step IS NULL OR NEW.accepted_step<=0
 OR NEW.consumed_at_utc>UTC_TIMESTAMP(6) OR OLD.expires_at_utc<=UTC_TIMESTAMP(6)
 OR NOT EXISTS(
   SELECT 1 FROM c05_identity_session s
   JOIN c05_identity_membership m ON m.tenant_id=s.tenant_id AND m.membership_id=s.membership_id
     AND m.account_id=s.account_id
   JOIN c05_identity_account a ON a.account_id=s.account_id
   JOIN c05_identity_mfa_factor f ON f.account_id=a.account_id AND f.factor_id=NEW.factor_id
   WHERE s.tenant_id=NEW.tenant_id AND s.session_id=NEW.session_id
     AND s.account_id=NEW.reviewer_account_id AND s.membership_id=NEW.reviewer_membership_id
     AND s.session_revision=NEW.session_revision AND s.account_revision=NEW.account_revision
     AND s.membership_revision=NEW.membership_revision AND s.revoked_at_utc IS NULL
     AND s.expires_at_utc>UTC_TIMESTAMP(6)
     AND m.membership_state=1 AND m.approval_revision=NEW.membership_revision
     AND m.granted_at_utc<=NEW.consumed_at_utc AND m.expires_at_utc>UTC_TIMESTAMP(6)
     AND a.account_state=1 AND a.security_revision=NEW.account_revision AND a.mailbox_verified_at_utc IS NOT NULL
     AND f.factor_kind=1 AND f.factor_state=1 AND f.revoked_at_utc IS NULL AND f.factor_revision=NEW.factor_revision
     AND f.last_accepted_step=NEW.accepted_step)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 review confirmation immutable or consumption denied'; END IF;
END$$
CREATE TRIGGER trg_c06_prc_no_delete BEFORE DELETE ON c06_privacy_review_confirmation FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 review confirmation history immutable'; END$$
CREATE TRIGGER trg_c06_prv_insert BEFORE INSERT ON c06_privacy_review_provenance FOR EACH ROW
BEGIN
 IF NOT EXISTS(
   SELECT 1 FROM c06_privacy_review_event e
   JOIN c06_privacy_review_confirmation c ON c.tenant_id=e.tenant_id AND c.request_id=e.request_id
     AND c.challenge_hmac=NEW.challenge_hmac
   WHERE e.tenant_id=NEW.tenant_id AND e.request_id=NEW.request_id
     AND e.revision=NEW.event_revision AND e.event_id=NEW.event_id
     AND c.reviewer_account_id=e.reviewer_account_id AND c.reviewer_membership_id=e.reviewer_membership_id
     AND c.account_revision=e.account_revision AND c.membership_revision=e.membership_revision
     AND c.intent_hmac=e.intent_hmac AND c.consumed_at_utc=e.recorded_at_utc
     AND c.accepted_step IS NOT NULL)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 review confirmation provenance denied'; END IF;
 -- No unproved structural fixture event may become an operational chain.
 IF NEW.event_revision>1 AND NOT EXISTS(
   SELECT 1 FROM c06_privacy_review_event e
   JOIN c06_privacy_review_provenance p ON p.tenant_id=e.tenant_id AND p.request_id=e.request_id
     AND p.event_revision=e.previous_revision AND p.event_id=e.previous_event_id
   WHERE e.tenant_id=NEW.tenant_id AND e.request_id=NEW.request_id AND e.revision=NEW.event_revision)
 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 previous review provenance missing'; END IF;
END$$
CREATE TRIGGER trg_c06_prv_no_update BEFORE UPDATE ON c06_privacy_review_provenance FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 review provenance immutable'; END$$
CREATE TRIGGER trg_c06_prv_no_delete BEFORE DELETE ON c06_privacy_review_provenance FOR EACH ROW
BEGIN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 review provenance history immutable'; END$$
DELIMITER ;
-- No raw OTP, token, legal content, new role, or automatic disposition.

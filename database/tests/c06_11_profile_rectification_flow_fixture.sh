#!/usr/bin/env bash
# Sourced only after all original held-source and reversal assertions.
# Separate synthetic identities; no changes to the default runtime role.
[[ "${C06_DELEGATION_FLOW_TESTS:-0}" == 1 && "$NAME" == crecisol-c06-delegation-* ]]
rect_preference="${C06_RECT_PREFERENCE:-name}"
case "$rect_preference" in
  name) apply "$ROOT/database/migrations/045_c06_profile_rectification_execution.sql" ;;
  language|timezone) ;;
  *) echo "FAIL unknown rectification fixture preference" >&2; exit 1 ;;
esac
rect_effects_before="$(sql "SELECT COUNT(*) FROM c06_privacy_profile_rectification_execution")"
rect_events_before="$(sql "SELECT COUNT(*) FROM c06_privacy_notice_event")"
rect_proofs_before="$(sql "SELECT COUNT(*) FROM c06_privacy_notice_confirmation WHERE consumed_at_utc IS NOT NULL")"
rect_reviews_before="$(sql "SELECT COUNT(*) FROM c06_privacy_review_provenance")"
rect_accounts=()
rect_members=()
for i in 0 1 2 3; do
  rect_actor="$(openssl rand -hex 16)"
  rect_member="$(openssl rand -hex 16)"
  rect_login="$(openssl rand -hex 32)"
  rect_accounts+=("$rect_actor")
  rect_members+=("$rect_member")
  sql "START TRANSACTION;
   INSERT INTO c05_identity_account(account_id,login_lookup_hmac,mailbox_ciphertext,mailbox_nonce,mailbox_tag,mailbox_key_version,password_phc,mailbox_verified_at_utc,account_state,created_at_utc,updated_at_utc)
   VALUES(UNHEX('$rect_actor'),UNHEX('$rect_login'),X'00',REPEAT(X'00',12),REPEAT(X'00',16),1,'synthetic',UTC_TIMESTAMP(6),1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6));
   INSERT INTO c05_identity_membership(tenant_id,membership_id,account_id,membership_state,role_code,granted_at_utc,expires_at_utc,created_at_utc)
   VALUES($T,UNHEX('$rect_member'),UNHEX('$rect_actor'),1,'MEMBER',UTC_TIMESTAMP(6)-INTERVAL 1 MINUTE,UTC_TIMESTAMP(6)+INTERVAL 1 DAY,UTC_TIMESTAMP(6));
   COMMIT;"
  assert "SELECT COUNT(*) FROM c05_identity_account a JOIN c05_identity_membership m ON m.account_id=a.account_id WHERE a.account_id=UNHEX('$rect_actor') AND m.tenant_id=$T AND m.membership_id=UNHEX('$rect_member') AND a.created_at_utc=a.updated_at_utc AND a.account_state=1 AND m.membership_state=1 AND m.expires_at_utc>UTC_TIMESTAMP(6)" "1" "rectification synthetic identity and membership committed $i"
done
# Existing disposable notice principals previously proved unable to read
# these tables. Grant only the exact new privileges now, in the isolated DB.
# The rollback principal still cannot insert the final publication.
# Preference fixtures run AFTER the ordinary-photo gate (050). Its exact
# read-only ledger access was deliberately revoked by the restriction fixture.
# Restore only SELECT to the disposable principals, not the shared runtime role.
if [[ "$rect_preference" != name ]]; then
  for principal in c06_privacy_notice_test c06_privacy_notice_rollback_test; do
    sql "GRANT SELECT ON crecisol_c05.c06_privacy_profile_photo_restriction_source TO '$principal'@'%';
         GRANT SELECT ON crecisol_c05.c06_privacy_profile_photo_restriction_execution TO '$principal'@'%';"
  done
fi
for principal in c06_privacy_notice_test c06_privacy_notice_rollback_test; do
  sql "GRANT SELECT ON crecisol_c05.c06_privacy_profile_rectification_source TO '$principal'@'%';
       GRANT SELECT ON crecisol_c05.c06_privacy_profile_rectification_replacement TO '$principal'@'%';
       GRANT SELECT,INSERT ON crecisol_c05.c06_privacy_profile_rectification_execution TO '$principal'@'%';
       GRANT SELECT ON crecisol_c05.c05_identity_audit TO '$principal'@'%';"
done
sql "GRANT INSERT ON crecisol_c05.c06_privacy_profile_rectification_source TO 'c06_delegation_fixture_test'@'%';
     GRANT INSERT ON crecisol_c05.c06_privacy_profile_rectification_replacement TO 'c06_delegation_fixture_test'@'%';
     GRANT SELECT ON crecisol_c05.c06_privacy_profile_rectification_execution TO 'c06_delegation_fixture_test'@'%';"
C06_PROFILE_RECTIFICATION_FLOW_TESTS=1 \
C06_RECT_PREFERENCE="$rect_preference" \
C06_RECT_ACCOUNTS="$(IFS=:; echo "${rect_accounts[*]}")" \
C06_RECT_MEMBERS="$(IFS=:; echo "${rect_members[*]}")" \
C06_PRIVACY_NOTICE_INTAKE_DSN="Server=127.0.0.1;Port=$flow_port;Database=crecisol_c05;User ID=c06_delegation_flow_test;Password=$runtime_password;SslMode=None;Pooling=False" \
C06_DELEGATION_FIXTURE_DSN="Server=127.0.0.1;Port=$flow_port;Database=crecisol_c05;User ID=c06_delegation_fixture_test;Password=$fixture_password;SslMode=None;Pooling=False" \
C06_PRIVACY_NOTICE_DSN="Server=127.0.0.1;Port=$flow_port;Database=crecisol_c05;User ID=c06_privacy_notice_test;Password=$notice_runtime_password;SslMode=None;Pooling=False" \
C06_PRIVACY_NOTICE_ROLLBACK_DSN="Server=127.0.0.1;Port=$flow_port;Database=crecisol_c05;User ID=c06_privacy_notice_rollback_test;Password=$notice_rollback_password;SslMode=None;Pooling=False" \
  dotnet run -c Release --project "$ROOT/backend/tests/Crecisol.C06Delegation.FlowTests/Crecisol.C06Delegation.FlowTests.csproj"
if [[ "$rect_preference" == name ]]; then
  assert "SELECT COUNT(*) FROM c06_privacy_profile_rectification_execution" "1" "one real rectification effect"
  assert "SELECT COUNT(*) FROM c06_privacy_notice_event" "3" "one additional protected rectification publication"
  assert "SELECT COUNT(*) FROM c06_privacy_notice_confirmation WHERE consumed_at_utc IS NOT NULL" "3" "one additional consumed MFA proof"
  assert "SELECT COUNT(*) FROM c06_privacy_review_provenance" "16" "two additional independently verified reviews"
  assert "SELECT COUNT(*) FROM c06_privacy_profile_rectification_execution x JOIN c05_identity_scoped_profile p ON p.tenant_id=x.tenant_id AND p.account_id=x.subject_account_id WHERE x.after_cipher_sha256=UNHEX(SHA2(p.protected_profile,256)) AND x.recorded_at_utc=p.updated_at_utc" "1" "committed rectification ciphertext readback"
else
  assert "SELECT COUNT(*) FROM c06_privacy_profile_rectification_execution" "$((rect_effects_before+1))" "one additional preference effect"
  assert "SELECT COUNT(*) FROM c06_privacy_notice_event" "$((rect_events_before+1))" "one additional preference publication"
  assert "SELECT COUNT(*) FROM c06_privacy_notice_confirmation WHERE consumed_at_utc IS NOT NULL" "$((rect_proofs_before+1))" "one additional preference MFA proof"
  assert "SELECT COUNT(*) FROM c06_privacy_review_provenance" "$((rect_reviews_before+2))" "two additional preference independent reviews"
  assert "SELECT COUNT(*) FROM c06_privacy_profile_rectification_execution x JOIN c05_identity_scoped_profile p ON p.tenant_id=x.tenant_id AND p.account_id=x.subject_account_id WHERE x.after_cipher_sha256=UNHEX(SHA2(p.protected_profile,256)) AND x.recorded_at_utc=p.updated_at_utc AND x.subject_account_id=UNHEX('${rect_accounts[3]}')" "1" "exact preference ciphertext readback"
fi
reject "UPDATE c06_privacy_profile_rectification_execution SET after_cipher_sha256=after_cipher_sha256" "rectification effect immutable" 1644
reject "DELETE FROM c06_privacy_profile_rectification_execution" "rectification effect deletion denied" 1644
if error="$(apply "$ROOT/database/migrations/045_c06_profile_rectification_execution.down.sql" 2>&1)"; then echo "FAIL populated rectification execution reversal" >&2; exit 1; fi
[[ "$error" == *"ERROR 1644 "* && "$error" == *"C06 rectification execution history must be preserved"* ]]
assert "SELECT COUNT(*) FROM c06_privacy_profile_rectification_execution" "$((rect_effects_before+1))" "populated rectification execution reversal denied"
# CALL deliberately fails before the DROP in 045-down; remove only the
# disposable helper so the next independent preference can test refusal too.
sql "DROP PROCEDURE c06_rectification_execution_assert_empty"
sql "REVOKE INSERT ON crecisol_c05.c06_privacy_profile_rectification_source FROM 'c06_delegation_fixture_test'@'%';
     REVOKE INSERT ON crecisol_c05.c06_privacy_profile_rectification_replacement FROM 'c06_delegation_fixture_test'@'%';
     REVOKE SELECT ON crecisol_c05.c06_privacy_profile_rectification_execution FROM 'c06_delegation_fixture_test'@'%';"
if [[ "$rect_preference" != name ]]; then
  for principal in c06_privacy_notice_test c06_privacy_notice_rollback_test; do
    sql "REVOKE SELECT ON crecisol_c05.c06_privacy_profile_photo_restriction_source FROM '$principal'@'%';
         REVOKE SELECT ON crecisol_c05.c06_privacy_profile_photo_restriction_execution FROM '$principal'@'%';"
  done
fi
[[ "$(sql "SHOW GRANTS FOR 'c05_identity_local_runtime'")" == "$before_grants" ]]
unset rect_accounts rect_members rect_actor rect_member rect_login principal i
if [[ "$rect_preference" == name ]]; then
  echo "PASS C06-11 RECTIFICATION FLOW SQL: actual isolated MFA effect, rollback, replay and preserved history"
else
  echo "PASS C06-11 RECTIFICATION PREFERENCE FLOW SQL: $rect_preference"
fi
unset rect_preference rect_effects_before rect_events_before rect_proofs_before rect_reviews_before

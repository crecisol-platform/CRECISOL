#!/usr/bin/env bash
# Disposable laboratory only; source 048 and execution 049 already installed.
[[ "${C06_DELEGATION_FLOW_TESTS:-0}" == 1 && "$NAME" == crecisol-c06-delegation-* ]]
assert "SELECT COUNT(*) FROM c06_privacy_profile_photo_restriction_execution" "0" "restriction positive fixture starts empty"
gate_up="$ROOT/database/migrations/050_c06_profile_photo_restriction_gate.sql"
gate_down="$ROOT/database/migrations/050_c06_profile_photo_restriction_gate.down.sql"
gate_column="SELECT COUNT(*) FROM information_schema.columns WHERE table_schema=DATABASE() AND table_name='c05_identity_scoped_profile' AND column_name='c06_photo_restriction_gate_version' AND extra='VIRTUAL GENERATED'"
assert "$gate_column" "0" "restriction gate absent before migration"
# Prove the exclusive maintenance protocol on this disposable database.
# A pre-050 process using the OLD principal must be unable to read, even
# with a previously authenticated connection. Do not reuse its credentials
# for the upgraded runtime. This is a test, not production provisioning.
legacy_photo_password="$(openssl rand -hex 24)"
sql "CREATE USER 'c06_photo_legacy_cutover_test'@'localhost' IDENTIFIED BY '$legacy_photo_password';
     GRANT 'c05_identity_local_runtime' TO 'c06_photo_legacy_cutover_test'@'localhost';
     SET DEFAULT ROLE 'c05_identity_local_runtime' TO 'c06_photo_legacy_cutover_test'@'localhost';"
legacy_photo_sql() {
  docker exec -e "MYSQL_PWD=$legacy_photo_password" "$NAME" mysql --protocol=SOCKET --skip-reconnect --connect-timeout=5 \
    -uc06_photo_legacy_cutover_test -N -B -D crecisol_c05 -e "$1"
}
legacy_count="$(legacy_photo_sql "SELECT COUNT(*) FROM c05_identity_scoped_profile")"
[[ "$legacy_count" =~ ^[0-9]+$ ]]
echo "PASS C06-11 D legacy principal has ordinary profile access before fence"
legacy_photo_sql "START TRANSACTION; SELECT COUNT(*) FROM c05_identity_scoped_profile; SELECT SLEEP(45); SELECT COUNT(*) FROM c05_identity_scoped_profile; COMMIT" >/dev/null 2>&1 &
legacy_photo_pid=$!
legacy_photo_connection=""
for _ in $(seq 1 100); do
  legacy_photo_connection="$(sql "SELECT ID FROM information_schema.PROCESSLIST WHERE USER='c06_photo_legacy_cutover_test' AND INFO LIKE 'SELECT SLEEP(%'")"
  [[ "$legacy_photo_connection" =~ ^[0-9]+$ ]] && break
  sleep 0.1
done
[[ "$legacy_photo_connection" =~ ^[0-9]+$ ]]
# Lock first: no new connection may race the drain of existing sessions.
sql "ALTER USER 'c06_photo_legacy_cutover_test'@'localhost' ACCOUNT LOCK"
assert "SELECT account_locked FROM mysql.user WHERE User='c06_photo_legacy_cutover_test' AND Host='localhost'" "Y" "legacy principal locked before cutover"
assert_legacy_photo_locked() {
  local error
  if error="$(legacy_photo_sql "SELECT COUNT(*) FROM c05_identity_scoped_profile" 2>&1)"; then
    echo "FAIL C06-11 D legacy connection reopened after fence" >&2; exit 1
  fi
  [[ "$error" == *"ERROR 3118 "* ]] || { echo "FAIL C06-11 D unexpected legacy account lock error" >&2; exit 1; }
  echo "PASS C06-11 D legacy reconnect denied by locked principal"
}
assert_legacy_photo_locked
sql "KILL CONNECTION $legacy_photo_connection"
if wait "$legacy_photo_pid"; then echo "FAIL C06-11 D legacy transaction survived connection drain" >&2; exit 1; fi
assert "SELECT COUNT(*) FROM information_schema.PROCESSLIST WHERE USER='c06_photo_legacy_cutover_test'" "0" "legacy sessions drained before schema change"
assert "SELECT COUNT(*) FROM c06_privacy_notice_confirmation c JOIN c06_privacy_resolution_plan p ON p.tenant_id=c.tenant_id AND p.request_id=c.request_id AND p.revision=c.plan_revision AND p.plan_id=c.plan_id WHERE p.effect_code=5" "0" "no restriction proof before cutover"
assert_legacy_photo_locked
apply "$gate_up"
assert "$gate_column" "1" "restriction gate schema capability installed"
apply "$gate_down"
assert "$gate_column" "0" "empty restriction gate reversible"
apply "$gate_up"
assert "$gate_column" "1" "restriction gate restored before genuine proof"
object_accounts=()
object_members=()
for i in 0 1 2 3; do
  object_actor="$(openssl rand -hex 16)"
  object_member="$(openssl rand -hex 16)"
  object_login="$(openssl rand -hex 32)"
  object_accounts+=("$object_actor")
  object_members+=("$object_member")
  sql "START TRANSACTION;
   INSERT INTO c05_identity_account(account_id,login_lookup_hmac,mailbox_ciphertext,mailbox_nonce,mailbox_tag,mailbox_key_version,password_phc,mailbox_verified_at_utc,account_state,created_at_utc,updated_at_utc)
   VALUES(UNHEX('$object_actor'),UNHEX('$object_login'),X'00',REPEAT(X'00',12),REPEAT(X'00',16),1,'synthetic',UTC_TIMESTAMP(6),1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6));
   INSERT INTO c05_identity_membership(tenant_id,membership_id,account_id,membership_state,role_code,granted_at_utc,expires_at_utc,created_at_utc)
   VALUES($T,UNHEX('$object_member'),UNHEX('$object_actor'),1,'MEMBER',UTC_TIMESTAMP(6)-INTERVAL 1 MINUTE,UTC_TIMESTAMP(6)+INTERVAL 1 DAY,UTC_TIMESTAMP(6));
   COMMIT;"
  assert "SELECT COUNT(*) FROM c05_identity_account a JOIN c05_identity_membership m ON m.account_id=a.account_id WHERE a.account_id=UNHEX('$object_actor') AND m.tenant_id=$T AND m.membership_id=UNHEX('$object_member') AND a.account_state=1 AND m.membership_state=1 AND m.expires_at_utc>UTC_TIMESTAMP(6)" "1" "photo restriction fresh identity and membership committed $i"
done
for principal in c06_privacy_notice_test c06_privacy_notice_rollback_test; do
  sql "GRANT SELECT ON crecisol_c05.c06_privacy_profile_photo_restriction_source TO '$principal'@'%';
       GRANT SELECT,INSERT ON crecisol_c05.c06_privacy_profile_photo_restriction_execution TO '$principal'@'%';"
done
sql "GRANT INSERT ON crecisol_c05.c06_privacy_profile_photo_restriction_source TO 'c06_delegation_fixture_test'@'%';
     GRANT SELECT ON crecisol_c05.c06_privacy_profile_photo_restriction_execution TO 'c06_delegation_fixture_test'@'%';"
C06_PROFILE_PHOTO_RESTRICTION_FLOW_TESTS=1 \
C06_RECT_ACCOUNTS="$(IFS=:; echo "${object_accounts[*]}")" \
C06_RECT_MEMBERS="$(IFS=:; echo "${object_members[*]}")" \
C06_PRIVACY_NOTICE_INTAKE_DSN="Server=127.0.0.1;Port=$flow_port;Database=crecisol_c05;User ID=c06_delegation_flow_test;Password=$runtime_password;SslMode=None;Pooling=False" \
C06_DELEGATION_FIXTURE_DSN="Server=127.0.0.1;Port=$flow_port;Database=crecisol_c05;User ID=c06_delegation_fixture_test;Password=$fixture_password;SslMode=None;Pooling=False" \
C06_PRIVACY_NOTICE_DSN="Server=127.0.0.1;Port=$flow_port;Database=crecisol_c05;User ID=c06_privacy_notice_test;Password=$notice_runtime_password;SslMode=None;Pooling=False" \
C06_PRIVACY_NOTICE_ROLLBACK_DSN="Server=127.0.0.1;Port=$flow_port;Database=crecisol_c05;User ID=c06_privacy_notice_rollback_test;Password=$notice_rollback_password;SslMode=None;Pooling=False" \
  dotnet run -c Release --project "$ROOT/backend/tests/Crecisol.C06Delegation.FlowTests/Crecisol.C06Delegation.FlowTests.csproj"
assert "SELECT COUNT(*) FROM c06_privacy_profile_photo_restriction_execution" "1" "one genuine restriction ledger execution"
# The existing MFA/HTTP fixture above is the positive upgraded runtime control.
assert_legacy_photo_locked
assert "SELECT COUNT(*) FROM information_schema.PROCESSLIST WHERE USER='c06_photo_legacy_cutover_test'" "0" "legacy sessions absent after genuine restriction"
assert "SELECT account_locked FROM mysql.user WHERE User='c06_photo_legacy_cutover_test' AND Host='localhost'" "Y" "legacy principal remains fenced"
sql "DROP USER 'c06_photo_legacy_cutover_test'@'localhost'"
unset legacy_photo_password legacy_photo_connection legacy_photo_pid legacy_count
unset -f legacy_photo_sql assert_legacy_photo_locked
assert "SELECT COUNT(*) FROM c06_privacy_notice_event" "5" "one additional restriction publication"
assert "SELECT COUNT(*) FROM c06_privacy_notice_confirmation WHERE consumed_at_utc IS NOT NULL" "5" "one additional restriction MFA proof"
assert "SELECT COUNT(*) FROM c06_privacy_review_provenance" "20" "two additional genuine restriction reviews"
assert "SELECT COUNT(*) FROM c06_privacy_profile_photo_restriction_execution x JOIN c06_privacy_profile_photo_restriction_source s ON s.tenant_id=x.tenant_id AND s.request_id=x.request_id AND s.plan_revision=x.plan_revision JOIN c05_identity_scoped_profile p ON p.tenant_id=x.tenant_id AND p.account_id=x.subject_account_id WHERE x.restriction_revision=1 AND p.photo_state=0 AND p.photo_png IS NULL" "1" "restriction survives deliberate subject photo removal after exact retention check"
if error="$(apply "$gate_down" 2>&1)"; then echo "FAIL populated restriction gate reversal" >&2; exit 1; fi
[[ "$error" == *"ERROR 1644 "* && "$error" == *"C06 photo restriction gate history must be preserved"* ]]
assert "$gate_column" "1" "populated restriction gate reversal denied"
sql "DROP PROCEDURE c06_photo_restriction_gate_assert_empty"
reject "UPDATE c06_privacy_profile_photo_restriction_execution SET restriction_revision=restriction_revision" "restriction execution immutable" 1644
reject "DELETE FROM c06_privacy_profile_photo_restriction_execution" "restriction execution deletion denied" 1644
reject "UPDATE c06_privacy_profile_photo_restriction_source SET source_commitment=source_commitment" "restriction source immutable" 1644
reject "DELETE FROM c06_privacy_profile_photo_restriction_source" "restriction source deletion denied" 1644
if error="$(apply "$restriction_execution_down" 2>&1)"; then echo "FAIL populated restriction execution reversal" >&2; exit 1; fi
[[ "$error" == *"ERROR 1644 "* && "$error" == *"history must be preserved"* ]]
assert "SELECT COUNT(*) FROM c06_privacy_profile_photo_restriction_execution" "1" "populated restriction reversal denied"
[[ "$(sql "$restriction_shared_guards")" == "$restriction_new_shared" ]]
for principal in c06_privacy_notice_test c06_privacy_notice_rollback_test; do
  sql "REVOKE SELECT ON crecisol_c05.c06_privacy_profile_photo_restriction_source FROM '$principal'@'%';
       REVOKE SELECT,INSERT ON crecisol_c05.c06_privacy_profile_photo_restriction_execution FROM '$principal'@'%';"
done
sql "REVOKE INSERT ON crecisol_c05.c06_privacy_profile_photo_restriction_source FROM 'c06_delegation_fixture_test'@'%';
     REVOKE SELECT ON crecisol_c05.c06_privacy_profile_photo_restriction_execution FROM 'c06_delegation_fixture_test'@'%';"
[[ "$(sql "SHOW GRANTS FOR 'c05_identity_local_runtime'")" == "$before_grants" ]]
unset object_accounts object_members object_actor object_member object_login principal i
echo "PASS C06-11 PHOTO RESTRICTION FLOW SQL real isolated MFA, rollback, replay, durable register, ordinary photo gate and immutable history"

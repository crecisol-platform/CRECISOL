#!/usr/bin/env bash
# 052 runs only after 051 and the 049/050 isolated fixtures.
[[ "$C06_DELEGATION_FLOW_TESTS" == 1 && "$NAME" == crecisol-c06-delegation-* ]]
im_access_up="$ROOT/database/migrations/052_c06_identity_membership_access_publication.sql"
im_access_down="$ROOT/database/migrations/052_c06_identity_membership_access_publication.down.sql"
im_access_triggers="SELECT CONCAT(TRIGGER_NAME,':',SHA2(ACTION_STATEMENT,256)) FROM information_schema.triggers WHERE trigger_schema=DATABASE() AND TRIGGER_NAME IN('trg_c06_pnc_insert','trg_c06_pnc_consume','trg_c06_pne_insert') ORDER BY TRIGGER_NAME"
im_access_old="$(sql "$im_access_triggers")"
apply "$im_access_up"
[[ "$(sql "$im_access_triggers")" != "$im_access_old" ]]
apply "$im_access_down"
[[ "$(sql "$im_access_triggers")" == "$im_access_old" ]]
apply "$im_access_up"
im_access_accounts=()
im_access_members=()
for i in 0 1 2 3; do
  im_access_actor="$(openssl rand -hex 16)"
  im_access_member="$(openssl rand -hex 16)"
  im_access_login="$(openssl rand -hex 32)"
  im_access_accounts+=("$im_access_actor")
  im_access_members+=("$im_access_member")
  sql "START TRANSACTION;
   INSERT INTO c05_identity_account(account_id,login_lookup_hmac,mailbox_ciphertext,mailbox_nonce,mailbox_tag,mailbox_key_version,password_phc,mailbox_verified_at_utc,account_state,created_at_utc,updated_at_utc)
   VALUES(UNHEX('$im_access_actor'),UNHEX('$im_access_login'),X'00',REPEAT(X'00',12),REPEAT(X'00',16),1,'synthetic',UTC_TIMESTAMP(6),1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6));
   INSERT INTO c05_identity_membership(tenant_id,membership_id,account_id,membership_state,role_code,granted_at_utc,expires_at_utc,created_at_utc)
   VALUES($T,UNHEX('$im_access_member'),UNHEX('$im_access_actor'),1,'MEMBER',UTC_TIMESTAMP(6)-INTERVAL 1 MINUTE,UTC_TIMESTAMP(6)+INTERVAL 1 DAY,UTC_TIMESTAMP(6));
   COMMIT;"
  assert "SELECT COUNT(*) FROM c05_identity_account a JOIN c05_identity_membership m ON m.account_id=a.account_id WHERE a.account_id=UNHEX('$im_access_actor') AND m.tenant_id=$T AND m.membership_id=UNHEX('$im_access_member') AND a.account_state=1 AND m.membership_state=1 AND m.expires_at_utc>UTC_TIMESTAMP(6)" "1" "identity access fresh identity and membership committed $i"
done

for principal in c06_privacy_notice_test c06_privacy_notice_rollback_test; do
  sql "GRANT SELECT ON crecisol_c05.c06_privacy_identity_member_target TO '$principal'@'%';
       GRANT SELECT(membership_id) ON crecisol_c05.c06_privacy_request TO '$principal'@'%';"
done
sql "GRANT SELECT,INSERT ON crecisol_c05.c06_privacy_identity_member_target TO 'c06_delegation_fixture_test'@'%';"
C06_IDENTITY_MEMBERSHIP_ACCESS_FLOW_TESTS=1 \
C06_RECT_ACCOUNTS="$(IFS=:; echo "${im_access_accounts[*]}")" \
C06_RECT_MEMBERS="$(IFS=:; echo "${im_access_members[*]}")" \
C06_PRIVACY_NOTICE_INTAKE_DSN="Server=127.0.0.1;Port=$flow_port;Database=crecisol_c05;User ID=c06_delegation_flow_test;Password=$runtime_password;SslMode=None;Pooling=False" \
C06_DELEGATION_FIXTURE_DSN="Server=127.0.0.1;Port=$flow_port;Database=crecisol_c05;User ID=c06_delegation_fixture_test;Password=$fixture_password;SslMode=None;Pooling=False" \
C06_PRIVACY_NOTICE_DSN="Server=127.0.0.1;Port=$flow_port;Database=crecisol_c05;User ID=c06_privacy_notice_test;Password=$notice_runtime_password;SslMode=None;Pooling=False" \
C06_PRIVACY_NOTICE_ROLLBACK_DSN="Server=127.0.0.1;Port=$flow_port;Database=crecisol_c05;User ID=c06_privacy_notice_rollback_test;Password=$notice_rollback_password;SslMode=None;Pooling=False" \
  dotnet run -c Release --project "$ROOT/backend/tests/Crecisol.C06Delegation.FlowTests/Crecisol.C06Delegation.FlowTests.csproj"
assert "SELECT COUNT(*) FROM c06_privacy_notice_event n JOIN c06_privacy_request q ON q.tenant_id=n.tenant_id AND q.request_id=n.request_id WHERE q.right_code='access' AND q.category_code='identity' AND n.status_code=4" "1" "identity membership exactly one genuine publication"
if im_access_error="$(apply "$im_access_down" 2>&1)"; then echo "FAIL populated identity access publication reversal" >&2; exit 1; fi
[[ "$im_access_error" == *"ERROR 1644 "* && "$im_access_error" == *"C06 identity access publication history must be preserved"* ]]
assert "SELECT COUNT(*) FROM c06_privacy_notice_event n JOIN c06_privacy_request q ON q.tenant_id=n.tenant_id AND q.request_id=n.request_id WHERE q.right_code='access' AND q.category_code='identity' AND n.status_code=4" "1" "identity access reversal preserves publication"
[[ "$(sql "SHOW GRANTS FOR 'c05_identity_local_runtime'")" == "$before_grants" ]]
echo "PASS C06-11 IDENTITY MEMBERSHIP ACCESS PUBLICATION SQL"

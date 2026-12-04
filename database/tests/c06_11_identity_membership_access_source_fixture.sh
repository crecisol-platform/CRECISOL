#!/usr/bin/env bash
# Disposable C06 flow; use an existing genuine identity access intake, never production.
[[ "$C06_DELEGATION_FLOW_TESTS" == 1 && "$NAME" == crecisol-c06-delegation-* ]]
im_up="$ROOT/database/migrations/051_c06_identity_membership_access_source.sql"
im_down="$ROOT/database/migrations/051_c06_identity_membership_access_source.down.sql"
im_table=c06_privacy_identity_member_target
im_guard_query="SELECT CONCAT(TRIGGER_NAME,':',SHA2(ACTION_STATEMENT,256)) FROM information_schema.triggers WHERE trigger_schema=DATABASE() AND event_object_table<>'$im_table' ORDER BY trigger_name"
im_guards="$(sql "$im_guard_query")"
apply "$im_up"
assert "SELECT COUNT(*) FROM $im_table" "0" "identity member source no seed"
assert "SELECT COUNT(*) FROM information_schema.triggers WHERE trigger_schema=DATABASE() AND event_object_table='$im_table'" "3" "identity member source three guards"
apply "$im_down"
assert "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE() AND table_name='$im_table'" "0" "identity member source empty reversal"
apply "$im_up"
[[ "$(sql "$im_guard_query")" == "$im_guards" ]]
IFS=$'\t' read -r im_t im_q im_a im_m <<< "$(sql "SELECT HEX(q.tenant_id),HEX(q.request_id),HEX(q.account_id),HEX(q.membership_id)
 FROM c06_privacy_request q JOIN c05_identity_membership m ON m.tenant_id=q.tenant_id AND m.membership_id=q.membership_id AND m.account_id=q.account_id
 JOIN c05_identity_account a ON a.account_id=q.account_id
 WHERE q.right_code='access' AND q.category_code='identity' AND q.identity_state='mfa-verified'
 AND m.membership_state=1 AND m.granted_at_utc<=UTC_TIMESTAMP(6) AND m.expires_at_utc>UTC_TIMESTAMP(6)
 AND a.account_state=1 AND a.mailbox_verified_at_utc IS NOT NULL
 AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_target t WHERE t.tenant_id=q.tenant_id AND t.request_id=q.request_id)
 AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_plan p WHERE p.tenant_id=q.tenant_id AND p.request_id=q.request_id AND p.effect_code<>1)
 AND NOT EXISTS(SELECT 1 FROM c06_privacy_notice_event e WHERE e.tenant_id=q.tenant_id AND e.request_id=q.request_id)
 ORDER BY q.tenant_id,q.request_id LIMIT 1")"
for im_id in "$im_t" "$im_q" "$im_a" "$im_m"; do [[ "$im_id" =~ ^[0-9A-F]{32}$ ]]; done
# Existing catalog intakes may already have a notice-only plan. Do not
# rewrite it or use a request with any data effect or published receipt.
im_plan_scope="tenant_id=UNHEX('$im_t') AND request_id=UNHEX('$im_q')"
im_old_plans="$(sql "SELECT COUNT(*) FROM c06_privacy_resolution_plan WHERE $im_plan_scope")"
im_target="$(sql "SELECT HEX(UUID_TO_BIN(UUID()))")"
im_verify="$(sql "SELECT HEX(UUID_TO_BIN(UUID()))")"
[[ "$im_target" =~ ^[0-9A-F]{32}$ && "$im_verify" =~ ^[0-9A-F]{32}$ ]]
sql "INSERT INTO c06_privacy_resolution_target(tenant_id,request_id,target_id,revision,subject_account_id,handler_id,handler_revision,verification_ref,protected_records_excluded,verified_at_utc)
 VALUES(UNHEX('$im_t'),UNHEX('$im_q'),UNHEX('$im_target'),1,UNHEX('$im_a'),UNHEX('7F060011B10140008000000000000001'),1,UNHEX('$im_verify'),1,UTC_TIMESTAMP(6));"
sql "CREATE USER 'c06_identity_member_test'@'%' IDENTIFIED BY '$notice_runtime_password';
 GRANT SELECT(tenant_id,request_id,account_id,membership_id,right_code,category_code,identity_state) ON crecisol_c05.c06_privacy_request TO 'c06_identity_member_test'@'%';
 GRANT SELECT ON crecisol_c05.c06_privacy_resolution_target TO 'c06_identity_member_test'@'%';
 GRANT SELECT ON crecisol_c05.$im_table TO 'c06_identity_member_test'@'%';
 GRANT SELECT(tenant_id,membership_id,account_id,membership_state,approval_revision,role_code,profile_kind,changed_at_utc,granted_at_utc,expires_at_utc) ON crecisol_c05.c05_identity_membership TO 'c06_identity_member_test'@'%';
 GRANT SELECT(account_id,account_state,security_revision,created_at_utc,mailbox_verified_at_utc) ON crecisol_c05.c05_identity_account TO 'c06_identity_member_test'@'%';"
im_key="$(openssl rand -hex 32)"
identity_member_test() {
 C06_IDENTITY_MEMBER_PHASE="$1" C06_IM_T="$im_t" C06_IM_Q="$im_q" C06_IM_A="$im_a" \
 C06_IM_TARGET="$im_target" C06_IM_VERIFY="$im_verify" C06_IM_KEY="$im_key" \
 C06_IDENTITY_MEMBER_DSN="Server=127.0.0.1;Port=$flow_port;Database=crecisol_c05;User ID=c06_identity_member_test;Password=$notice_runtime_password;SslMode=None;Pooling=False" \
 dotnet run -c Release --project "$ROOT/backend/tests/Crecisol.C06Delegation.MySqlTests/Crecisol.C06Delegation.MySqlTests.csproj"
}
im_commit="$(identity_member_test seal | tail -n 1)"
[[ "$im_commit" =~ ^[0-9A-F]{64}$ ]]
im_insert="INSERT INTO $im_table(tenant_id,request_id,target_revision,target_id,subject_account_id,membership_id,verification_ref,account_revision,membership_revision,key_version,identity_commitment,recorded_at_utc)
 SELECT m.tenant_id,UNHEX('$im_q'),1,UNHEX('$im_target'),m.account_id,m.membership_id,UNHEX('$im_verify'),a.security_revision,m.approval_revision,1,UNHEX('$im_commit'),UTC_TIMESTAMP(6)
 FROM c05_identity_membership m JOIN c05_identity_account a ON a.account_id=m.account_id WHERE m.tenant_id=UNHEX('$im_t') AND m.membership_id=UNHEX('$im_m')"
im_wrong="$(printf '%s' "$im_insert" | sed "s/UNHEX('$im_verify')/UNHEX(REPEAT('fe',16))/")"
reject "$im_wrong" "identity membership wrong verification" 1644
sql "$im_insert"
assert "SELECT COUNT(*) FROM $im_table" "1" "identity membership exact source"
identity_member_test current
reject "UPDATE $im_table SET key_version=2" "identity membership immutable update" 1644
reject "DELETE FROM $im_table" "identity membership immutable delete" 1644
sql "INSERT INTO c06_privacy_resolution_target(tenant_id,request_id,target_id,revision,subject_account_id,handler_id,handler_revision,verification_ref,protected_records_excluded,verified_at_utc)
 VALUES(UNHEX('$im_t'),UNHEX('$im_q'),UUID_TO_BIN(UUID()),2,UNHEX('$im_a'),UNHEX('7F060011B10140008000000000000001'),1,UUID_TO_BIN(UUID()),1,UTC_TIMESTAMP(6));"
identity_member_test stale
if im_error="$(apply "$im_down" 2>&1)"; then echo "FAIL populated source reversal" >&2; exit 1; fi
[[ "$im_error" == *"ERROR 1644 "* && "$im_error" == *"C06 identity membership source history must be preserved"* ]]
assert "SELECT COUNT(*) FROM $im_table" "1" "identity member populated reversal denied"
assert "SELECT COUNT(*) FROM c06_privacy_resolution_plan WHERE $im_plan_scope" "$im_old_plans" "identity member source preserves prior notice plans"
assert "SELECT COUNT(*) FROM c06_privacy_notice_event WHERE $im_plan_scope" "0" "identity member source does not manufacture a publication"
[[ "$(sql "$im_guard_query")" == "$im_guards" ]]
sql "DROP USER 'c06_identity_member_test'@'%';"
unset im_key im_commit
[[ "$(sql "SHOW GRANTS FOR 'c05_identity_local_runtime'")" == "$before_grants" ]]
echo "PASS C06-11 IDENTITY MEMBERSHIP SOURCE SQL; no publication"

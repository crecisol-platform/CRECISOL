#!/usr/bin/env bash
# Test only the new terminal schema and real locked absence. No fabricated
# object proof, committed restriction, audit or legal disposition.
[[ "${C06_DELEGATION_FLOW_TESTS:-0}" == 1 && "$NAME" == crecisol-c06-delegation-* ]]
restriction_execution_up="$ROOT/database/migrations/049_c06_profile_photo_restriction_execution.sql"
restriction_execution_down="$ROOT/database/migrations/049_c06_profile_photo_restriction_execution.down.sql"
restriction_execution_table="c06_privacy_profile_photo_restriction_execution"
restriction_other_guards="SELECT CONCAT(TRIGGER_NAME,':',EVENT_OBJECT_TABLE,':',ACTION_TIMING,':',EVENT_MANIPULATION,':',SHA2(ACTION_STATEMENT,256)) FROM information_schema.triggers WHERE trigger_schema=DATABASE() AND event_object_table<>'$restriction_execution_table' AND trigger_name NOT IN('trg_c06_pnc_insert','trg_c06_pnc_consume','trg_c06_pne_insert') ORDER BY trigger_name"
restriction_shared_guards="SELECT CONCAT(TRIGGER_NAME,':',SHA2(ACTION_STATEMENT,256)) FROM information_schema.triggers WHERE trigger_schema=DATABASE() AND trigger_name IN('trg_c06_pnc_insert','trg_c06_pnc_consume','trg_c06_pne_insert') ORDER BY trigger_name"
restriction_old_other="$(sql "$restriction_other_guards")"
restriction_old_shared="$(sql "$restriction_shared_guards")"
[[ "$(sql "SELECT COUNT(*) FROM information_schema.triggers WHERE trigger_schema=DATABASE() AND trigger_name IN('trg_c06_pnc_insert','trg_c06_pnc_consume','trg_c06_pne_insert')")" == 3 ]]
apply "$restriction_execution_up"
assert "SELECT COUNT(*) FROM $restriction_execution_table" "0" "photo restriction execution has no seed"
assert "SELECT COUNT(*) FROM information_schema.triggers WHERE trigger_schema=DATABASE() AND event_object_table='$restriction_execution_table'" "3" "photo restriction execution three guards"
assert "SELECT GROUP_CONCAT(column_name ORDER BY seq_in_index) FROM information_schema.statistics WHERE table_schema=DATABASE() AND table_name='$restriction_execution_table' AND index_name='PRIMARY'" "tenant_id,subject_account_id" "photo restriction unique durable tenant subject key"
restriction_new_shared="$(sql "$restriction_shared_guards")"
[[ "$restriction_new_shared" != "$restriction_old_shared" && "$(sql "$restriction_other_guards")" == "$restriction_old_other" ]]
apply "$restriction_execution_down"
assert "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE() AND table_name='$restriction_execution_table'" "0" "photo restriction execution empty reversal"
[[ "$(sql "$restriction_shared_guards")" == "$restriction_old_shared" && "$(sql "$restriction_other_guards")" == "$restriction_old_other" ]]
apply "$restriction_execution_up"
[[ "$(sql "$restriction_shared_guards")" == "$restriction_new_shared" && "$(sql "$restriction_other_guards")" == "$restriction_old_other" ]]
assert "SELECT COUNT(*) FROM c06_privacy_profile_photo_minimization_execution" "1" "photo restriction execution cross-effect witness"
restriction_wrong_effect="INSERT INTO $restriction_execution_table(tenant_id,request_id,plan_revision,subject_account_id,restriction_approval_id,challenge_hmac,execution_id,publication_id,audit_id,restriction_revision,recorded_at_utc)
 SELECT x.tenant_id,x.request_id,x.plan_revision,x.subject_account_id,UNHEX(REPEAT('ed',16)),x.challenge_hmac,UNHEX(REPEAT('dc',16)),UNHEX(REPEAT('dd',16)),x.audit_id,1,x.recorded_at_utc FROM c06_privacy_profile_photo_minimization_execution x"
reject "$restriction_wrong_effect" "photo restriction execution cannot reuse actual erase proof" 1644
assert "SELECT COUNT(*) FROM $restriction_execution_table" "0" "photo restriction execution rejected remains empty"
assert "SELECT COUNT(*) FROM c06_privacy_profile_photo_minimization_execution" "1" "photo restriction execution preserves earlier erase"
restriction_tenant="$(sql "SELECT HEX(tenant_id) FROM c06_privacy_profile_photo_minimization_execution")"
restriction_subject="$(sql "SELECT HEX(subject_account_id) FROM c06_privacy_profile_photo_minimization_execution")"
[[ "$restriction_tenant" =~ ^[0-9A-F]{32}$ && "$restriction_subject" =~ ^[0-9A-F]{32}$ ]]
# Disposable, read-only grant. Rollback principal must remain unable to read
# the restriction ledger. Existing normal identity runtime is untouched.
sql "GRANT SELECT ON crecisol_c05.$restriction_execution_table TO 'c06_privacy_notice_test'@'%';
     GRANT SELECT ON crecisol_c05.c06_privacy_profile_photo_restriction_source TO 'c06_privacy_notice_test'@'%';"
C06_PROFILE_PHOTO_RESTRICTION_STATE_TESTS=1 \
C06_RESTRICTION_STATE_TENANT="$restriction_tenant" \
C06_RESTRICTION_STATE_SUBJECT="$restriction_subject" \
C06_RESTRICTION_STATE_DSN="Server=127.0.0.1;Port=$flow_port;Database=crecisol_c05;User ID=c06_privacy_notice_test;Password=$notice_runtime_password;SslMode=None;Pooling=False" \
C06_RESTRICTION_STATE_DENIED_DSN="Server=127.0.0.1;Port=$flow_port;Database=crecisol_c05;User ID=c06_privacy_notice_rollback_test;Password=$notice_rollback_password;SslMode=None;Pooling=False" \
  dotnet run -c Release --project "$ROOT/backend/tests/Crecisol.C06Delegation.MySqlTests/Crecisol.C06Delegation.MySqlTests.csproj"
sql "REVOKE SELECT ON crecisol_c05.$restriction_execution_table FROM 'c06_privacy_notice_test'@'%';
     REVOKE SELECT ON crecisol_c05.c06_privacy_profile_photo_restriction_source FROM 'c06_privacy_notice_test'@'%';"
[[ "$(sql "SHOW GRANTS FOR 'c05_identity_local_runtime'")" == "$before_grants" ]]
echo "PASS C06-11 PHOTO RESTRICTION EXECUTION SQL empty migration, exact rollback, cross-effect denial and locked absence; no applied restriction"

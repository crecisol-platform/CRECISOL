#!/usr/bin/env bash
# Sourced after the established notice/profile assertions in a disposable DB.
# Metadata and authenticated replacement fixture, NOT permission to rectify
# or execution of a profile change. It uses the actual two independently
# MFA-confirmed reviews of Q2 (with an active hold).
[[ "${C06_DELEGATION_FLOW_TESTS:-0}" == 1 && "$NAME" == crecisol-c06-delegation-* ]]
rect_up="$ROOT/database/migrations/043_c06_profile_rectification_source.sql"
rect_down="$ROOT/database/migrations/043_c06_profile_rectification_source.down.sql"
rect_table="c06_privacy_profile_rectification_source"
apply "$rect_up"
assert "SELECT COUNT(*) FROM $rect_table" "0" "rectification source has no seed"
apply "$rect_down"
assert "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE() AND table_name='$rect_table'" "0" "rectification source empty reversal"
apply "$rect_up"
rect_replacement_up="$ROOT/database/migrations/044_c06_profile_rectification_replacement.sql"
rect_replacement_down="$ROOT/database/migrations/044_c06_profile_rectification_replacement.down.sql"
rect_replacement_table="c06_privacy_profile_rectification_replacement"
# Trigger identifiers are unique across the MySQL schema, not only a table.
# Preserve all prior trigger definitions, including the recipient ledger's
# trg_c06_prr_insert and trg_c06_prr_no_delete, during apply/down/reapply.
rect_old_triggers_sql="SELECT CONCAT(TRIGGER_NAME,':',EVENT_OBJECT_TABLE,':',ACTION_TIMING,':',EVENT_MANIPULATION,':',SHA2(ACTION_STATEMENT,256)) FROM information_schema.triggers WHERE trigger_schema=DATABASE() AND event_object_table<>'$rect_replacement_table' ORDER BY trigger_name"
rect_replacement_triggers_sql="SELECT COUNT(*) FROM information_schema.triggers WHERE trigger_schema=DATABASE() AND event_object_table='$rect_replacement_table' AND ((trigger_name='trg_c06_prreplace_insert' AND event_manipulation='INSERT') OR (trigger_name='trg_c06_prreplace_no_update' AND event_manipulation='UPDATE') OR (trigger_name='trg_c06_prreplace_no_delete' AND event_manipulation='DELETE')) AND action_timing='BEFORE'"
rect_old_triggers="$(sql "$rect_old_triggers_sql")"
[[ "$rect_old_triggers" == *"trg_c06_prr_insert:c06_privacy_resolution_recipient:BEFORE:INSERT:"* &&
   "$rect_old_triggers" == *"trg_c06_prr_no_delete:c06_privacy_resolution_recipient:BEFORE:DELETE:"* ]]
apply "$rect_replacement_up"
assert "SELECT COUNT(*) FROM $rect_replacement_table" "0" "replacement has no seed"
assert "$rect_replacement_triggers_sql" "3" "replacement exact distinct triggers installed"
[[ "$(sql "$rect_old_triggers_sql")" == "$rect_old_triggers" ]]
apply "$rect_replacement_down"
assert "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE() AND table_name='$rect_replacement_table'" "0" "replacement empty reversal"
assert "$rect_replacement_triggers_sql" "0" "replacement reversal removes only its triggers"
[[ "$(sql "$rect_old_triggers_sql")" == "$rect_old_triggers" ]]
apply "$rect_replacement_up"
assert "$rect_replacement_triggers_sql" "3" "replacement exact distinct triggers restored"
[[ "$(sql "$rect_old_triggers_sql")" == "$rect_old_triggers" ]]
echo "PASS C06-11 replacement preserves all prior trigger definitions across apply/down/reapply"
assert "SELECT COUNT(*) FROM c06_privacy_review_provenance WHERE tenant_id=$T AND request_id=$Q2" "2" "rectification source uses genuine review MFA provenance"
assert "SELECT COUNT(*) FROM c06_privacy_review_basis WHERE tenant_id=$T AND request_id=$Q2 AND hold_state=2 AND retention_state=3" "1" "rectification fixture preserves active hold and mandatory retention"

# This earlier rectification intake did not require a profile to exist.
# If absent, create an opaque disposable structural row. Do not describe
# synthetic bytes as authenticated encryption or modify an existing profile.
sql "INSERT INTO c05_identity_scoped_profile(tenant_id,account_id,protected_profile,photo_state,updated_at_utc)
 SELECT $T,$A,UNHEX(REPEAT('9a',64)),0,UTC_TIMESTAMP(6)-INTERVAL 1 SECOND
 WHERE NOT EXISTS(SELECT 1 FROM c05_identity_scoped_profile WHERE tenant_id=$T AND account_id=$A)"
rect_profile_hash_sql="SELECT SHA2(CONCAT(HEX(protected_profile),':',photo_state,':',COALESCE(HEX(photo_png),''),':',updated_at_utc),256) FROM c05_identity_scoped_profile WHERE tenant_id=$T AND account_id=$A"
rect_before="$(sql "$rect_profile_hash_sql")"
[[ "$rect_before" =~ ^[0-9a-fA-F]{64}$ ]]
rect_handler="UNHEX('7F060011A00140008000000000000002')"
rect_target="UNHEX(REPEAT('d6',16))"
rect_plan="UNHEX(REPEAT('d7',16))"
rect_approval="UNHEX(REPEAT('d8',16))"
rect_verification="UNHEX(REPEAT('d9',16))"
rect_replacement="UNHEX(REPEAT('da',16))"
# Independent canonical Python HMAC over synthetic fixture bytes. The
# separate reader gets only metadata privileges; test inputs are supplied
# independently in its disposable process, never selected by that reader.
rect_key_hex="$(openssl rand -hex 32)"
rect_profile_hex="$(sql "SELECT HEX(protected_profile) FROM c05_identity_scoped_profile WHERE tenant_id=$T AND account_id=$A")"
rect_photo_hex="$(sql "SELECT COALESCE(HEX(photo_png),'') FROM c05_identity_scoped_profile WHERE tenant_id=$T AND account_id=$A")"
rect_photo_code="$(sql "SELECT photo_state FROM c05_identity_scoped_profile WHERE tenant_id=$T AND account_id=$A")"
rect_updated_text="$(sql "SELECT DATE_FORMAT(updated_at_utc,'%Y-%m-%dT%H:%i:%s.%fZ') FROM c05_identity_scoped_profile WHERE tenant_id=$T AND account_id=$A")"
# Seal a synthetic, canonical name using the exact infrastructure source.
# The independent Python HMAC below then commits that exact randomized envelope.
rect_encryption_key_hex="$(openssl rand -hex 32)"
rect_replacement_hex="$(
 C06_RECTIFICATION_SEAL_FIXTURE=synthetic-only \
 C06_RECT_SEAL_TENANT="$(sql "SELECT HEX($T)")" \
 C06_RECT_SEAL_SUBJECT="$(sql "SELECT HEX($A)")" \
 C06_RECT_SEAL_REQUEST="$(sql "SELECT HEX($Q2)")" \
 C06_RECT_SEAL_PLAN="$(sql "SELECT HEX($rect_plan)")" \
 C06_RECT_SEAL_TARGET="$(sql "SELECT HEX($rect_target)")" \
 C06_RECT_SEAL_APPROVAL="$(sql "SELECT HEX($rect_approval)")" \
 C06_RECT_SEAL_VERIFICATION="$(sql "SELECT HEX($rect_verification)")" \
 C06_RECT_SEAL_REPLACEMENT="$(sql "SELECT HEX($rect_replacement)")" \
 C06_RECT_SEAL_UPDATED="$rect_updated_text" C06_RECT_SEAL_PHOTO="$rect_photo_code" \
 C06_RECT_SEAL_KEY="$rect_encryption_key_hex" \
 dotnet "$ROOT/backend/tests/Crecisol.C06Delegation.MySqlTests/bin/Release/net10.0/Crecisol.C06Delegation.MySqlTests.dll"
)"
[[ "$rect_replacement_hex" =~ ^01[0-9A-F]{568}$ ]]
rect_commit_hex="$(python3 - "$rect_key_hex" "$(sql "SELECT HEX($T)")" "$(sql "SELECT HEX($A)")" "$(sql "SELECT HEX($Q2)")" \
  "$(sql "SELECT HEX($rect_plan)")" "$(sql "SELECT HEX($rect_target)")" "$(sql "SELECT HEX($rect_approval)")" \
  "$(sql "SELECT HEX($rect_verification)")" "$(sql "SELECT HEX($rect_replacement)")" "$rect_updated_text" \
  "$rect_photo_code" "$rect_profile_hex" "$rect_photo_hex" "$rect_replacement_hex" <<'PY'
import datetime, hashlib, hmac, struct, sys, uuid
key, tenant, subject, request, plan, target, approval, verification, replacement = map(bytes.fromhex, sys.argv[1:10])
updated = datetime.datetime.strptime(sys.argv[10], "%Y-%m-%dT%H:%M:%S.%fZ").replace(tzinfo=datetime.timezone.utc)
delta = updated - datetime.datetime(1, 1, 1, tzinfo=datetime.timezone.utc)
ticks = (delta.days * 86400 + delta.seconds) * 10**7 + delta.microseconds * 10
photo_state = int(sys.argv[11])
old, photo, new = map(bytes.fromhex, sys.argv[12:15])
assert len(key) == 32 and len(old) in range(29, 2049) and photo_state in (0, 2)
assert (photo_state == 0 and not photo) or (photo_state == 2 and 1 <= len(photo) <= 24576)
def ver(identifier, revision): return identifier + struct.pack("<q", revision)
def blob(value): return struct.pack("<i", len(value)) + value
raw = (b"CRECISOL/C06/profile-rectification-source/v1\x00" + tenant + subject + request
       + b"rectify\x00profile\x00" + ver(plan, 3) + ver(target, 3)
       + ver(uuid.UUID("7f060011-a001-4000-8000-000000000002").bytes, 1)
       + approval + verification + replacement + struct.pack("<qB", ticks, photo_state)
       + blob(old) + blob(photo) + blob(new))
print(hmac.new(key, raw, hashlib.sha256).hexdigest())
PY
)"
[[ "$rect_commit_hex" =~ ^[0-9a-f]{64}$ ]]
rect_commitment="UNHEX('$rect_commit_hex')"
rect_updated="(SELECT updated_at_utc FROM c05_identity_scoped_profile WHERE tenant_id=$T AND account_id=$A)"
rect_photo="(SELECT photo_state FROM c05_identity_scoped_profile WHERE tenant_id=$T AND account_id=$A)"

# Original generic plans are withdrawn. Stage a new specific target and
# plan from the original genuine review; no review or proof is fabricated.
sql "INSERT INTO c06_privacy_resolution_target
 (tenant_id,request_id,target_id,revision,subject_account_id,handler_id,handler_revision,verification_ref,protected_records_excluded,verified_at_utc)
 VALUES($T,$Q2,$rect_target,3,$A,$rect_handler,1,$rect_verification,1,UTC_TIMESTAMP(6));
 INSERT INTO c06_privacy_resolution_plan
 (tenant_id,request_id,plan_id,revision,attestation_id,attestation_revision,policy_id,policy_revision,basis_id,basis_revision,
 response_template_id,response_template_revision,handler_id,handler_revision,target_id,target_revision,effect_code,approval_ref,
 protected_records_excluded,valid_from_utc,valid_until_utc)
 VALUES($T,$Q2,$rect_plan,3,$attestation,2,$review_policy,1,$review_basis,1,$template,1,$rect_handler,1,$rect_target,3,3,
 $rect_approval,1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 5 MINUTE)"
rect_source_insert() {
  local tt="$T" qq="$Q2" pr=3 pi="$rect_plan" tr=3 ti="$rect_target" ss="$A" pa="$rect_approval" tv="$rect_verification"
  local rr="$rect_replacement" uu="$rect_updated" ps="$rect_photo" kv=1 cc="$rect_commitment" at="UTC_TIMESTAMP(6)"
  case "$1" in
    valid) ;;
    foreign_tenant) tt="$U" ;;
    foreign_request) qq="$Q_access" ;;
    foreign_subject) ss="$B" ;;
    wrong_plan) pi="$REF5" ;;
    stale_plan) pr=2 ;;
    wrong_target) ti="$REF5" ;;
    stale_target) tr=2 ;;
    wrong_approval) pa="$REF5" ;;
    wrong_verification) tv="$REF5" ;;
    stale_profile) uu="DATE_SUB($rect_updated,INTERVAL 1 SECOND)" ;;
    wrong_photo) ps=1 ;;
    future_recorded) at="UTC_TIMESTAMP(6)+INTERVAL 1 DAY" ;;
    zero_reference) rr="UNHEX(REPEAT('00',16))" ;;
    zero_key) kv=0 ;;
    zero_commitment) cc="UNHEX(REPEAT('00',32))" ;;
    *) return 1 ;;
  esac
  printf "INSERT INTO %s(tenant_id,request_id,plan_revision,plan_id,target_revision,target_id,subject_account_id,plan_approval_ref,target_verification_ref,replacement_evidence_id,profile_updated_at_utc,photo_state,commitment_key_version,source_commitment,recorded_at_utc) VALUES(%s,%s,%s,%s,%s,%s,%s,%s,%s,%s,%s,%s,%s,%s,%s)" \
    "$rect_table" "$tt" "$qq" "$pr" "$pi" "$tr" "$ti" "$ss" "$pa" "$tv" "$rr" "$uu" "$ps" "$kv" "$cc" "$at"
}
for invalid in foreign_tenant foreign_request foreign_subject wrong_plan stale_plan wrong_target stale_target wrong_approval wrong_verification stale_profile wrong_photo future_recorded; do
  rdeny "$(rect_source_insert "$invalid")" "rectification source $invalid" "C06 rectification source scope or version denied"
done
for invalid in zero_reference zero_key zero_commitment; do
  reject "$(rect_source_insert "$invalid")" "rectification source $invalid" 3819
done
sql "START TRANSACTION; $(rect_source_insert valid); ROLLBACK"
assert "SELECT COUNT(*) FROM $rect_table" "0" "rectification source rollback leaves no row"
sql "$(rect_source_insert valid)"
assert "SELECT COUNT(*) FROM $rect_table WHERE tenant_id=$T AND request_id=$Q2 AND subject_account_id=$A AND plan_revision=3 AND target_revision=3 AND commitment_key_version=1 AND replacement_evidence_id=$rect_replacement" "1" "rectification source exact immutable metadata"
rdeny "$(rect_source_insert valid)" "rectification source duplicate plan" "C06 rectification source scope or version denied"
rdeny "UPDATE $rect_table SET source_commitment=source_commitment" "rectification source update" "C06 rectification source immutable"
rdeny "DELETE FROM $rect_table" "rectification source delete" "C06 rectification source history immutable"

# No runtime/fixture principal has access to the new source. Only the
# disposable schema owner above can stage metadata for this structural test.
for pair in "c06_privacy_notice_test:$notice_runtime_password" "c06_privacy_notice_rollback_test:$notice_rollback_password" "c06_delegation_fixture_test:$fixture_password" "c06_delegation_flow_test:$runtime_password"; do
  principal="${pair%%:*}"
  principal_password="${pair#*:}"
  for statement in "SELECT COUNT(*) FROM $rect_table" "$(rect_source_insert valid)" "UPDATE $rect_table SET source_commitment=source_commitment" "DELETE FROM $rect_table"; do
    if error="$(docker exec -e "MYSQL_PWD=$principal_password" "$NAME" mysql --protocol=TCP -h127.0.0.1 -u"$principal" -N -B -D crecisol_c05 -e "$statement" 2>&1)"; then
      echo "FAIL C06-11 rectification source runtime access" >&2; exit 1
    fi
    [[ "$error" == *"ERROR 1142 "* && "$error" == *"${statement%% *} command denied"* ]]
  done
done
unset principal_password pair statement
echo "PASS C06-11 rectification source denies all existing runtime access"
# A separate disposable read-only principal exercises the exact C# reader
# and commitment implementation. No content, grant, production or writer role.
rect_reader_password="$(openssl rand -hex 24)"
sql "CREATE USER 'c06_rectification_source_test'@'%' IDENTIFIED BY '$rect_reader_password';
 GRANT SELECT(tenant_id,request_id,account_id,right_code,category_code,identity_state)
   ON crecisol_c05.c06_privacy_request TO 'c06_rectification_source_test'@'%';
 GRANT SELECT(tenant_id,account_id,updated_at_utc,photo_state)
   ON crecisol_c05.c05_identity_scoped_profile TO 'c06_rectification_source_test'@'%';"
for table in c06_privacy_profile_rectification_source c06_privacy_resolution_plan c06_privacy_resolution_target c06_privacy_review_policy c06_privacy_review_basis c06_privacy_review_event c06_privacy_review_provenance; do
  sql "GRANT SELECT ON crecisol_c05.$table TO 'c06_rectification_source_test'@'%'"
done
run_rectification_sources() {
  C06_PROFILE_RECTIFICATION_SOURCE_PHASE="$1" \
  C06_RECTIFICATION_SOURCE_DSN="Server=127.0.0.1;Port=$flow_port;Database=crecisol_c05;User ID=c06_rectification_source_test;Password=$rect_reader_password;SslMode=None;Pooling=False" \
  C06_RECTIFICATION_VECTOR_KEY="$rect_key_hex" \
  C06_RECTIFICATION_VECTOR_PROFILE="$rect_profile_hex" \
  C06_RECTIFICATION_VECTOR_PHOTO="$rect_photo_hex" \
  C06_RECTIFICATION_VECTOR_REPLACEMENT="$rect_replacement_hex" \
    dotnet run -c Release --project "$ROOT/backend/tests/Crecisol.C06Delegation.MySqlTests/Crecisol.C06Delegation.MySqlTests.csproj"
}
run_rectification_sources current
# The metadata-only principal remains unable to read the encrypted
# replacement. A second disposable principal has SELECT-only envelope access.
rect_replacement_password="$(openssl rand -hex 24)"
sql "CREATE USER 'c06_rectification_replacement_test'@'%' IDENTIFIED BY '$rect_replacement_password';
 GRANT SELECT(tenant_id,request_id,account_id,right_code,category_code,identity_state)
   ON crecisol_c05.c06_privacy_request TO 'c06_rectification_replacement_test'@'%';
 GRANT SELECT(tenant_id,account_id,updated_at_utc,photo_state)
   ON crecisol_c05.c05_identity_scoped_profile TO 'c06_rectification_replacement_test'@'%';"
for table in c06_privacy_profile_rectification_source c06_privacy_resolution_plan c06_privacy_resolution_target c06_privacy_review_policy c06_privacy_review_basis c06_privacy_review_event c06_privacy_review_provenance "$rect_replacement_table"; do
  sql "GRANT SELECT ON crecisol_c05.$table TO 'c06_rectification_replacement_test'@'%'"
done
run_rectification_replacement() {
  C06_PROFILE_RECTIFICATION_SOURCE_PHASE="replacement-$1" \
  C06_RECTIFICATION_SOURCE_DSN="Server=127.0.0.1;Port=$flow_port;Database=crecisol_c05;User ID=c06_rectification_replacement_test;Password=$rect_replacement_password;SslMode=None;Pooling=False" \
  C06_RECTIFICATION_VECTOR_KEY="$rect_key_hex" \
  C06_RECTIFICATION_VECTOR_PROFILE="$rect_profile_hex" \
  C06_RECTIFICATION_VECTOR_PHOTO="$rect_photo_hex" \
  C06_RECTIFICATION_VECTOR_REPLACEMENT="$rect_replacement_hex" \
  C06_RECTIFICATION_VECTOR_ENCRYPTION_KEY="$rect_encryption_key_hex" \
    dotnet run -c Release --no-build --project "$ROOT/backend/tests/Crecisol.C06Delegation.MySqlTests/Crecisol.C06Delegation.MySqlTests.csproj"
}
run_rectification_replacement missing
rect_payload_insert() {
  local tt="$T" qq="$Q2" pr=3 rr="$rect_replacement" kv=4 ee="UNHEX('$rect_replacement_hex')" at="UTC_TIMESTAMP(6)"
  case "$1" in
    valid) ;;
    foreign_tenant) tt="$U" ;;
    foreign_request) qq="$Q_access" ;;
    stale_plan) pr=2 ;;
    wrong_reference) rr="$REF5" ;;
    future_recorded) at="UTC_TIMESTAMP(6)+INTERVAL 1 DAY" ;;
    zero_key) kv=0 ;;
    short_envelope) ee="X'01'" ;;
    wrong_format) ee="UNHEX(CONCAT('02',SUBSTRING('$rect_replacement_hex',3)))" ;;
    *) return 1 ;;
  esac
  printf "INSERT INTO %s(tenant_id,request_id,plan_revision,replacement_evidence_id,encryption_key_version,replacement_envelope,recorded_at_utc) VALUES(%s,%s,%s,%s,%s,%s,%s)" \
    "$rect_replacement_table" "$tt" "$qq" "$pr" "$rr" "$kv" "$ee" "$at"
}
for invalid in foreign_tenant foreign_request stale_plan wrong_reference future_recorded; do
  rdeny "$(rect_payload_insert "$invalid")" "replacement $invalid" "C06 rectification replacement scope or version denied"
done
for invalid in zero_key short_envelope wrong_format; do
  reject "$(rect_payload_insert "$invalid")" "replacement $invalid" 3819
done
sql "START TRANSACTION; $(rect_payload_insert valid); ROLLBACK"
assert "SELECT COUNT(*) FROM $rect_replacement_table" "0" "replacement rollback leaves no payload"
sql "$(rect_payload_insert valid)"
assert "SELECT COUNT(*) FROM $rect_replacement_table WHERE tenant_id=$T AND request_id=$Q2 AND plan_revision=3 AND replacement_evidence_id=$rect_replacement AND encryption_key_version=4 AND OCTET_LENGTH(replacement_envelope)=285" "1" "replacement exact immutable envelope"
rdeny "$(rect_payload_insert valid)" "replacement duplicate plan" "C06 rectification replacement scope or version denied"
rdeny "UPDATE $rect_replacement_table SET encryption_key_version=4" "replacement update" "C06 rectification replacement immutable"
rdeny "DELETE FROM $rect_replacement_table" "replacement delete" "C06 rectification replacement history requires approved retention"
for pair in "c06_privacy_notice_test:$notice_runtime_password" "c06_privacy_notice_rollback_test:$notice_rollback_password" "c06_delegation_fixture_test:$fixture_password" "c06_delegation_flow_test:$runtime_password" "c06_rectification_source_test:$rect_reader_password"; do
  principal="${pair%%:*}"
  principal_password="${pair#*:}"
  if error="$(docker exec -e "MYSQL_PWD=$principal_password" "$NAME" mysql --protocol=TCP -h127.0.0.1 -u"$principal" -N -B -D crecisol_c05 -e "SELECT replacement_envelope FROM $rect_replacement_table" 2>&1)"; then
    echo "FAIL C06-11 replacement payload disclosed to existing principal" >&2; exit 1
  fi
  [[ "$error" == *"ERROR 1142 "* && "$error" == *"SELECT command denied"* ]]
done
unset principal_password pair
echo "PASS C06-11 replacement denies all existing principals"
run_rectification_replacement current
# Validate the terminal schema on the existing held request. Do not create
# fake consumed MFA or change the hold to get a positive result.
rect_execution_up="$ROOT/database/migrations/045_c06_profile_rectification_execution.sql"
rect_execution_down="$ROOT/database/migrations/045_c06_profile_rectification_execution.down.sql"
rect_execution_table="c06_privacy_profile_rectification_execution"
rect_all_triggers_sql="SELECT CONCAT(TRIGGER_NAME,':',EVENT_OBJECT_TABLE,':',SHA2(ACTION_STATEMENT,256)) FROM information_schema.triggers WHERE trigger_schema=DATABASE() ORDER BY trigger_name"
rect_other_triggers_sql="SELECT CONCAT(TRIGGER_NAME,':',EVENT_OBJECT_TABLE,':',SHA2(ACTION_STATEMENT,256)) FROM information_schema.triggers WHERE trigger_schema=DATABASE() AND trigger_name NOT IN('trg_c06_pnc_insert','trg_c06_pnc_consume','trg_c06_pne_insert','trg_c06_preffect_insert','trg_c06_preffect_no_update','trg_c06_preffect_no_delete') ORDER BY trigger_name"
rect_prior_triggers="$(sql "$rect_all_triggers_sql")"
rect_other_triggers="$(sql "$rect_other_triggers_sql")"
apply "$rect_execution_up"
assert "SELECT COUNT(*) FROM $rect_execution_table" "0" "rectification execution has no seed"
assert "SELECT COUNT(*) FROM information_schema.triggers WHERE trigger_schema=DATABASE() AND event_object_table='$rect_execution_table' AND trigger_name IN('trg_c06_preffect_insert','trg_c06_preffect_no_update','trg_c06_preffect_no_delete')" "3" "rectification execution has three distinct guards"
[[ "$(sql "$rect_other_triggers_sql")" == "$rect_other_triggers" ]]
apply "$rect_execution_down"
assert "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE() AND table_name='$rect_execution_table'" "0" "rectification execution empty reversal"
[[ "$(sql "$rect_all_triggers_sql")" == "$rect_prior_triggers" ]]
apply "$rect_execution_up"
[[ "$(sql "$rect_other_triggers_sql")" == "$rect_other_triggers" ]]
echo "PASS C06-11 rectification execution restores exact historical guards on reversal"
# Missing, wrong-category and unrelated consumed confirmation cannot
# manufacture an effect. Use real historical proof only for negative tests.
rect_fake_execution="UNHEX(REPEAT('e7',16))"
rect_fake_publication="UNHEX(REPEAT('e8',16))"
rect_fake_audit="UNHEX(REPEAT('e6',16))"
rect_existing_proof="$(sql "SELECT HEX(challenge_hmac) FROM c06_privacy_notice_confirmation WHERE consumed_at_utc IS NOT NULL ORDER BY issued_at_utc LIMIT 1")"
[[ "$rect_existing_proof" =~ ^[0-9A-F]{64}$ ]]
rect_execution_attempt() {
  printf "INSERT INTO %s(tenant_id,request_id,plan_revision,subject_account_id,replacement_evidence_id,challenge_hmac,execution_id,publication_id,audit_id,after_cipher_sha256,recorded_at_utc) VALUES(%s,%s,3,%s,%s,%s,%s,%s,%s,UNHEX(SHA2(UNHEX('%s'),256)),UTC_TIMESTAMP(6))" \
    "$rect_execution_table" "$T" "$Q2" "$A" "$rect_replacement" "$1" "$rect_fake_execution" "$rect_fake_publication" "$rect_fake_audit" "$rect_profile_hex"
}
rdeny "$(rect_execution_attempt "UNHEX(REPEAT('e9',32))")" "rectification execution missing proof" "C06 rectification execution lacks exact consumed proof or readback"
rdeny "$(rect_execution_attempt "UNHEX('$rect_existing_proof')")" "rectification execution unrelated consumed proof" "C06 rectification execution lacks exact consumed proof or readback"
run_rectification_replacement terminal
assert "SELECT COUNT(*) FROM $rect_execution_table" "0" "rectification execution no forged receipt"
assert "$rect_profile_hash_sql" "$rect_before" "rectification execution guards preserve profile"
assert "SELECT COUNT(*) FROM c06_privacy_notice_event" "2" "rectification execution no forged publication"
assert "SELECT COUNT(*) FROM c06_privacy_notice_confirmation WHERE consumed_at_utc IS NOT NULL" "2" "rectification execution no forged MFA"
apply "$rect_execution_down"
[[ "$(sql "$rect_all_triggers_sql")" == "$rect_prior_triggers" ]]
echo "PASS C06-11 RECTIFICATION EXECUTION SQL: isolated schema/reversal and negative provenance; no positive effect claimed"
sql "UPDATE c06_privacy_resolution_plan SET withdrawn_at_utc=UTC_TIMESTAMP(6) WHERE tenant_id=$T AND request_id=$Q2 AND revision=3"
assert "SELECT COUNT(*) FROM $rect_table" "1" "rectification source withdrawal preserves history"
run_rectification_sources withdrawn
run_rectification_replacement withdrawn
assert "SELECT COUNT(*) FROM $rect_replacement_table" "1" "withdrawn replacement preserves protected history"
if error="$(apply "$rect_replacement_down" 2>&1)"; then echo "FAIL populated replacement reversal" >&2; exit 1; fi
[[ "$error" == *"ERROR 1644 "* && "$error" == *"C06 rectification replacement history must be preserved"* ]]
assert "SELECT COUNT(*) FROM $rect_replacement_table" "1" "replacement populated reversal preserves envelope"
sql "DROP USER 'c06_rectification_source_test'@'%','c06_rectification_replacement_test'@'%'"
unset rect_reader_password rect_replacement_password rect_key_hex rect_encryption_key_hex rect_profile_hex rect_photo_hex rect_replacement_hex
assert "$rect_profile_hash_sql" "$rect_before" "rectification source never changes profile"

# Exercise the writer's exact parameterized CAS statement in the existing
# disposable schema. No actual privacy right or MFA is consumed by this
# low-level oracle; all successful SQL mutations are rolled back.
rect_cas_sql="$(python3 - "$ROOT/backend/src/Crecisol.Infrastructure/Authorization/MySqlC06ProfileRectificationWriter.cs" <<'PY'
import pathlib,re,sys
text=pathlib.Path(sys.argv[1]).read_text(encoding="utf-8")
queries=re.findall(r'Command\("""\s*(UPDATE c05_identity_scoped_profile.*?)\s*""",',text,re.S)
assert len(queries)==1, "exact rectification CAS extraction failed"
query=queries[0]
assert set(re.findall(r"@([a-zA-Z]+)",query))=={"new","now","t","a","oldtime","old","state","photo"}
assert "photo_png <=> @photo" in query
print(query)
PY
)"
rect_cas_vars="SET @t=$T,@a=$A; SET @old=(SELECT protected_profile FROM c05_identity_scoped_profile WHERE tenant_id=@t AND account_id=@a),@oldtime=(SELECT updated_at_utc FROM c05_identity_scoped_profile WHERE tenant_id=@t AND account_id=@a),@state=(SELECT photo_state FROM c05_identity_scoped_profile WHERE tenant_id=@t AND account_id=@a),@photo=(SELECT photo_png FROM c05_identity_scoped_profile WHERE tenant_id=@t AND account_id=@a); SET @new=UNHEX(REPEAT('ac',64)),@now=DATE_ADD(@oldtime,INTERVAL 1 MICROSECOND);"
for variant in stale_time stale_cipher stale_photo stale_state foreign_tenant foreign_subject; do
  case "$variant" in
    stale_time) substitution="SET @oldtime=DATE_SUB(@oldtime,INTERVAL 1 MICROSECOND);" ;;
    stale_cipher) substitution="SET @old=CONCAT(@old,X'01');" ;;
    stale_photo) substitution="SET @photo=IF(@photo IS NULL,X'01',NULL);" ;;
    stale_state) substitution="SET @state=1;" ;;
    foreign_tenant) substitution="SET @t=$U;" ;;
    foreign_subject) substitution="SET @a=$B;" ;;
  esac
  result="$(sql "START TRANSACTION; $rect_cas_vars $substitution $rect_cas_sql; SELECT ROW_COUNT(); ROLLBACK;")"
  [[ "$result" == 0 ]] || { echo "FAIL C06-11 exact rectification CAS $variant" >&2; exit 1; }
  echo "PASS C06-11 exact rectification CAS $variant denied"
done
# A concurrent replay using the exact old version/ciphertext in the same
# transaction must affect zero rows after the first write.
result="$(sql "START TRANSACTION; $rect_cas_vars $rect_cas_sql; SELECT ROW_COUNT();
 SELECT COUNT(*) FROM c05_identity_scoped_profile WHERE tenant_id=@t AND account_id=@a
 AND protected_profile=@new AND updated_at_utc=@now AND photo_state=@state AND (photo_png <=> @photo);
 $rect_cas_sql; SELECT ROW_COUNT(); ROLLBACK;")"
expected_cas="$(printf '1\n1\n0')"
[[ "$result" == "$expected_cas" ]] || { echo "FAIL C06-11 exact rectification CAS write/readback/replay" >&2; exit 1; }
assert "$rect_profile_hash_sql" "$rect_before" "rectification exact CAS rollback restores prior profile"
echo "PASS C06-11 EXACT RECTIFICATION CAS SQL: six negative selectors, write/readback/replay and rollback; no authorized effect"

assert "SELECT COUNT(*) FROM c06_privacy_notice_event" "2" "rectification source never publishes"
assert "SELECT COUNT(*) FROM c06_privacy_notice_confirmation WHERE consumed_at_utc IS NOT NULL" "2" "rectification source never consumes resolution MFA"
assert "SELECT COUNT(*) FROM c06_privacy_request WHERE tenant_id=$T AND request_id=$Q2 AND disposition_state='pending'" "1" "rectification source is not legal disposition"
if error="$(apply "$rect_down" 2>&1)"; then echo "FAIL populated rectification source reversal" >&2; exit 1; fi
[[ "$error" == *"ERROR 1644 "* && "$error" == *"C06 rectification source history must be preserved"* ]]
assert "SELECT COUNT(*) FROM $rect_table" "1" "rectification populated reversal preserves source"
[[ "$(sql "SHOW GRANTS FOR 'c05_identity_local_runtime'")" == "$before_grants" ]]
echo "PASS C06-11 RECTIFICATION SOURCE SQL: structural metadata only; no effect or grant"

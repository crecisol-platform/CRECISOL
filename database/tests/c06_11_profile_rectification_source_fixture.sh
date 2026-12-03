#!/usr/bin/env bash
# Sourced after the established notice/profile assertions in a disposable DB.
# This is a structural source test, NOT authentication of an opaque payload,
# permission to rectify, or execution of a profile change. It uses the actual
# two independently MFA-confirmed reviews of Q2 (with an active hold).
[[ "${C06_DELEGATION_FLOW_TESTS:-0}" == 1 && "$NAME" == crecisol-c06-delegation-* ]]
rect_up="$ROOT/database/migrations/043_c06_profile_rectification_source.sql"
rect_down="$ROOT/database/migrations/043_c06_profile_rectification_source.down.sql"
rect_table="c06_privacy_profile_rectification_source"
apply "$rect_up"
assert "SELECT COUNT(*) FROM $rect_table" "0" "rectification source has no seed"
apply "$rect_down"
assert "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE() AND table_name='$rect_table'" "0" "rectification source empty reversal"
apply "$rect_up"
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
rect_commitment="UNHEX(REPEAT('db',32))"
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
sql "UPDATE c06_privacy_resolution_plan SET withdrawn_at_utc=UTC_TIMESTAMP(6) WHERE tenant_id=$T AND request_id=$Q2 AND revision=3"
assert "SELECT COUNT(*) FROM $rect_table" "1" "rectification source withdrawal preserves history"
assert "$rect_profile_hash_sql" "$rect_before" "rectification source never changes profile"
assert "SELECT COUNT(*) FROM c06_privacy_notice_event" "2" "rectification source never publishes"
assert "SELECT COUNT(*) FROM c06_privacy_notice_confirmation WHERE consumed_at_utc IS NOT NULL" "2" "rectification source never consumes resolution MFA"
assert "SELECT COUNT(*) FROM c06_privacy_request WHERE tenant_id=$T AND request_id=$Q2 AND disposition_state='pending'" "1" "rectification source is not legal disposition"
if error="$(apply "$rect_down" 2>&1)"; then echo "FAIL populated rectification source reversal" >&2; exit 1; fi
[[ "$error" == *"ERROR 1644 "* && "$error" == *"C06 rectification source history must be preserved"* ]]
assert "SELECT COUNT(*) FROM $rect_table" "1" "rectification populated reversal preserves source"
[[ "$(sql "SHOW GRANTS FOR 'c05_identity_local_runtime'")" == "$before_grants" ]]
echo "PASS C06-11 RECTIFICATION SOURCE SQL: structural metadata only; no effect or grant"

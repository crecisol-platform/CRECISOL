#!/usr/bin/env bash
# Structural and negative tests after genuine erase flow; no fabricated positive
# source, MFA consumption, restriction effect, or runtime grants.
[[ "${C06_DELEGATION_FLOW_TESTS:-0}" == 1 && "$NAME" == crecisol-c06-delegation-* ]]
restriction_up="$ROOT/database/migrations/048_c06_profile_photo_restriction_source.sql"
restriction_down="$ROOT/database/migrations/048_c06_profile_photo_restriction_source.down.sql"
restriction_table="c06_privacy_profile_photo_restriction_source"
restriction_prior="SELECT CONCAT(TRIGGER_NAME,':',EVENT_OBJECT_TABLE,':',ACTION_TIMING,':',EVENT_MANIPULATION,':',SHA2(ACTION_STATEMENT,256)) FROM information_schema.triggers WHERE trigger_schema=DATABASE() AND event_object_table<>'$restriction_table' ORDER BY trigger_name"
restriction_original="$(sql "$restriction_prior")"
apply "$restriction_up"
assert "SELECT COUNT(*) FROM $restriction_table" "0" "photo restriction source has no seed"
assert "SELECT COUNT(*) FROM information_schema.triggers WHERE trigger_schema=DATABASE() AND event_object_table='$restriction_table' AND trigger_name IN('trg_c06_pprs_insert','trg_c06_pprs_no_update','trg_c06_pprs_no_delete')" "3" "photo restriction source three immutable guards"
[[ "$(sql "$restriction_prior")" == "$restriction_original" ]]
apply "$restriction_down"
assert "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE() AND table_name='$restriction_table'" "0" "photo restriction source empty reversal"
[[ "$(sql "$restriction_prior")" == "$restriction_original" ]]
apply "$restriction_up"
assert "SELECT COUNT(*) FROM information_schema.triggers WHERE trigger_schema=DATABASE() AND event_object_table='$restriction_table'" "3" "photo restriction source guards restored"
[[ "$(sql "$restriction_prior")" == "$restriction_original" ]]
restriction_witness="FROM c06_privacy_profile_photo_minimization_execution x
 JOIN c06_privacy_profile_photo_minimization_source s ON s.tenant_id=x.tenant_id AND s.request_id=x.request_id AND s.plan_revision=x.plan_revision
 JOIN c06_privacy_resolution_plan p ON p.tenant_id=s.tenant_id AND p.request_id=s.request_id AND p.revision=s.plan_revision
 JOIN c06_privacy_request q ON q.tenant_id=x.tenant_id AND q.request_id=x.request_id
 JOIN c06_privacy_review_policy pol ON pol.tenant_id=p.tenant_id AND pol.policy_id=p.policy_id AND pol.revision=p.policy_revision
 JOIN c06_privacy_review_basis b ON b.tenant_id=p.tenant_id AND b.request_id=p.request_id AND b.basis_id=p.basis_id AND b.revision=p.basis_revision
 WHERE p.effect_code=4 AND q.right_code='erase' AND q.category_code='profile' AND b.purpose_ref IS NOT NULL"
assert "SELECT COUNT(*) $restriction_witness" "1" "photo restriction cross-effect witness is real committed minimization"
restriction_cross="INSERT INTO $restriction_table(tenant_id,request_id,plan_revision,plan_id,target_revision,target_id,subject_account_id,plan_approval_ref,target_verification_ref,restriction_approval_id,purpose_rule_ref,purpose_evidence_ref,commitment_key_version,source_commitment,recorded_at_utc)
 SELECT s.tenant_id,s.request_id,s.plan_revision,s.plan_id,s.target_revision,s.target_id,s.subject_account_id,s.plan_approval_ref,s.target_verification_ref,UNHEX(REPEAT('ed',16)),pol.purpose_rule_ref,b.purpose_ref,1,UNHEX(REPEAT('e1',32)),UTC_TIMESTAMP(6)
 $restriction_witness"
reject "$restriction_cross" "photo restriction cannot reuse real minimization source" 1644
assert "SELECT COUNT(*) FROM $restriction_table" "0" "photo restriction rejected source remains empty"
assert "SELECT COUNT(*) FROM c06_privacy_profile_photo_minimization_execution" "1" "photo restriction preserves committed minimization"
[[ "$(sql "SHOW GRANTS FOR 'c05_identity_local_runtime'")" == "$before_grants" ]]
echo "PASS C06-11 PHOTO RESTRICTION SOURCE SQL empty migration and reversal, cross-effect rejection; no treatment effect"

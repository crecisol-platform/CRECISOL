#!/usr/bin/env bash
# Empty migration and cross-effect structural negatives after the real
# rectification flow. No synthetic provenance and no claimed erase effect.
[[ "${C06_DELEGATION_FLOW_TESTS:-0}" == 1 && "$NAME" == crecisol-c06-delegation-* ]]
photo_min_up="$ROOT/database/migrations/046_c06_profile_photo_minimization_source.sql"
photo_min_down="$ROOT/database/migrations/046_c06_profile_photo_minimization_source.down.sql"
photo_min_table="c06_privacy_profile_photo_minimization_source"
photo_min_prior="SELECT CONCAT(TRIGGER_NAME,':',EVENT_OBJECT_TABLE,':',ACTION_TIMING,':',EVENT_MANIPULATION,':',SHA2(ACTION_STATEMENT,256)) FROM information_schema.triggers WHERE trigger_schema=DATABASE() AND event_object_table<>'$photo_min_table' ORDER BY trigger_name"
photo_min_original="$(sql "$photo_min_prior")"
apply "$photo_min_up"
assert "SELECT COUNT(*) FROM $photo_min_table" "0" "photo minimization source has no seed"
assert "SELECT COUNT(*) FROM information_schema.triggers WHERE trigger_schema=DATABASE() AND event_object_table='$photo_min_table' AND trigger_name IN('trg_c06_ppms_insert','trg_c06_ppms_no_update','trg_c06_ppms_no_delete')" "3" "photo minimization exact distinct triggers"
[[ "$(sql "$photo_min_prior")" == "$photo_min_original" ]]
apply "$photo_min_down"
assert "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE() AND table_name='$photo_min_table'" "0" "photo minimization empty reversal"
[[ "$(sql "$photo_min_prior")" == "$photo_min_original" ]]
apply "$photo_min_up"
assert "SELECT COUNT(*) FROM information_schema.triggers WHERE trigger_schema=DATABASE() AND event_object_table='$photo_min_table'" "3" "photo minimization triggers restored"
[[ "$(sql "$photo_min_prior")" == "$photo_min_original" ]]
# A proven rectification plan/source can NEVER authorize the erase effect.
# Synthetic digest bytes are deliberately not called authenticated HMACs.
photo_min_cross="INSERT INTO $photo_min_table(tenant_id,request_id,plan_revision,plan_id,target_revision,target_id,subject_account_id,plan_approval_ref,target_verification_ref,photo_removal_evidence_id,profile_updated_at_utc,photo_state,commitment_key_version,profile_commitment,photo_commitment,source_commitment,recorded_at_utc)
 SELECT s.tenant_id,s.request_id,s.plan_revision,s.plan_id,s.target_revision,s.target_id,s.subject_account_id,s.plan_approval_ref,s.target_verification_ref,UNHEX(REPEAT('ef',16)),s.profile_updated_at_utc,2,1,UNHEX(REPEAT('a1',32)),UNHEX(REPEAT('a2',32)),UNHEX(REPEAT('a3',32)),UTC_TIMESTAMP(6)
 FROM c06_privacy_profile_rectification_source s LIMIT 1"
assert "SELECT COUNT(*) FROM c06_privacy_profile_rectification_source" "$(sql "SELECT COUNT(*) FROM c06_privacy_profile_rectification_source")" "photo minimization existing rectification history"
# Ensure the SELECT is nonempty before the rejection oracle.
[[ "$(sql "SELECT COUNT(*) FROM c06_privacy_profile_rectification_source")" -gt 0 ]]
reject "$photo_min_cross" "photo minimization cannot reuse rectification source" 1644
assert "SELECT COUNT(*) FROM $photo_min_table" "0" "photo minimization rejected source remains empty"
[[ "$(sql "SHOW GRANTS FOR 'c05_identity_local_runtime'")" == "$before_grants" ]]
echo "PASS C06-11 PHOTO MINIMIZATION SOURCE SQL empty migration, preservation and cross-effect rejection; no erase effect"

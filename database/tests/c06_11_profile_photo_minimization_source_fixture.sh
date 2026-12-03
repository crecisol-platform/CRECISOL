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
photo_min_rows="FROM c06_privacy_profile_rectification_execution x
 JOIN c06_privacy_profile_rectification_source s ON s.tenant_id=x.tenant_id AND s.request_id=x.request_id AND s.plan_revision=x.plan_revision
 JOIN c05_identity_scoped_profile pf ON pf.tenant_id=x.tenant_id AND pf.account_id=x.subject_account_id
 JOIN c06_privacy_resolution_plan p ON p.tenant_id=s.tenant_id AND p.request_id=s.request_id AND p.revision=s.plan_revision
 JOIN c06_privacy_request q ON q.tenant_id=x.tenant_id AND q.request_id=x.request_id
 WHERE p.effect_code=3 AND q.right_code='rectify' AND q.category_code='profile' AND pf.photo_state=2
 AND pf.photo_png IS NOT NULL AND pf.updated_at_utc<UTC_TIMESTAMP(6) AND p.withdrawn_at_utc IS NULL AND p.valid_until_utc>UTC_TIMESTAMP(6)"
assert "SELECT COUNT(*) $photo_min_rows" "1" "photo minimization cross-effect witness is a committed live rectification with photo"
photo_min_cross="INSERT INTO $photo_min_table(tenant_id,request_id,plan_revision,plan_id,target_revision,target_id,subject_account_id,plan_approval_ref,target_verification_ref,photo_removal_evidence_id,profile_updated_at_utc,photo_state,commitment_key_version,profile_commitment,photo_commitment,source_commitment,recorded_at_utc)
 SELECT s.tenant_id,s.request_id,s.plan_revision,s.plan_id,s.target_revision,s.target_id,s.subject_account_id,s.plan_approval_ref,s.target_verification_ref,UNHEX(REPEAT('ef',16)),pf.updated_at_utc,2,1,UNHEX(REPEAT('a1',32)),UNHEX(REPEAT('a2',32)),UNHEX(REPEAT('a3',32)),UTC_TIMESTAMP(6)
 $photo_min_rows"
reject "$photo_min_cross" "photo minimization cannot reuse rectification source" 1644
assert "SELECT COUNT(*) FROM $photo_min_table" "0" "photo minimization rejected source remains empty"
[[ "$(sql "SHOW GRANTS FOR 'c05_identity_local_runtime'")" == "$before_grants" ]]
echo "PASS C06-11 PHOTO MINIMIZATION SOURCE SQL empty migration, preservation and cross-effect rejection; no erase effect"

# The new terminal migration is applied only after earlier real flows.
photo_execution_up="$ROOT/database/migrations/047_c06_profile_photo_minimization_execution.sql"
photo_execution_down="$ROOT/database/migrations/047_c06_profile_photo_minimization_execution.down.sql"
photo_execution_table="c06_privacy_profile_photo_minimization_execution"
photo_shared_guards="SELECT CONCAT(TRIGGER_NAME,':',SHA2(ACTION_STATEMENT,256)) FROM information_schema.triggers WHERE trigger_schema=DATABASE() AND trigger_name IN('trg_c06_pnc_insert','trg_c06_pnc_consume','trg_c06_pne_insert') ORDER BY trigger_name"
photo_original_guards="$(sql "$photo_shared_guards")"
[[ "$(sql "SELECT COUNT(*) FROM information_schema.triggers WHERE trigger_schema=DATABASE() AND trigger_name IN('trg_c06_pnc_insert','trg_c06_pnc_consume','trg_c06_pne_insert')")" == 3 ]]
apply "$photo_execution_up"
assert "SELECT COUNT(*) FROM $photo_execution_table" "0" "photo minimization execution has no seed"
assert "SELECT COUNT(*) FROM information_schema.triggers WHERE trigger_schema=DATABASE() AND event_object_table='$photo_execution_table'" "3" "photo minimization execution three immutable guards"
photo_extended_guards="$(sql "$photo_shared_guards")"
[[ "$photo_extended_guards" != "$photo_original_guards" ]]
apply "$photo_execution_down"
assert "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE() AND table_name='$photo_execution_table'" "0" "photo minimization execution empty reversal"
[[ "$(sql "$photo_shared_guards")" == "$photo_original_guards" ]]
apply "$photo_execution_up"
[[ "$(sql "$photo_shared_guards")" == "$photo_extended_guards" ]]
# No erase source exists. Reuse exact real rectification proof as the negative
# witness; an arbitrary SHA or evidence reference cannot authorize removal.
photo_wrong_effect="INSERT INTO $photo_execution_table(tenant_id,request_id,plan_revision,subject_account_id,photo_removal_evidence_id,challenge_hmac,execution_id,publication_id,audit_id,after_cipher_sha256,after_profile_commitment,recorded_at_utc)
 SELECT x.tenant_id,x.request_id,x.plan_revision,x.subject_account_id,UNHEX(REPEAT('ee',16)),x.challenge_hmac,UNHEX(REPEAT('de',16)),UNHEX(REPEAT('df',16)),x.audit_id,x.after_cipher_sha256,UNHEX(REPEAT('a1',32)),x.recorded_at_utc
 FROM c06_privacy_profile_rectification_execution x"
assert "SELECT COUNT(*) FROM c06_privacy_profile_rectification_execution" "1" "photo minimization execution cross-effect witness"
reject "$photo_wrong_effect" "photo minimization execution cannot reuse rectification proof" 1644
assert "SELECT COUNT(*) FROM $photo_execution_table" "0" "photo minimization execution rejected proof leaves empty history"
assert "SELECT COUNT(*) FROM c06_privacy_profile_rectification_execution" "1" "photo minimization migration preserves real rectification evidence"
[[ "$(sql "SHOW GRANTS FOR 'c05_identity_local_runtime'")" == "$before_grants" ]]
echo "PASS C06-11 PHOTO MINIMIZATION EXECUTION SQL empty reversal and cross-effect rejection; no erase effect"

#!/usr/bin/env bash
# Disposable E2 fixture only, AFTER two real review MFA transitions.
# Opaque source approval references are synthetic. No execution or delivery.
[[ "${C06_DELEGATION_FLOW_TESTS:-0}" == 1 && "$NAME" == crecisol-c06-delegation-* ]]
resolution_up="$ROOT/database/migrations/032_c06_privacy_resolution_evidence.sql"
resolution_down="$ROOT/database/migrations/032_c06_privacy_resolution_evidence.down.sql"
resolution_tables="'c06_privacy_resolution_recipient','c06_privacy_resolution_target','c06_privacy_resolution_plan','c06_privacy_resolution_authority'"
apply "$resolution_up"
assert "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE() AND table_name IN($resolution_tables)" "4" "resolution source metadata tables"
for table in c06_privacy_resolution_recipient c06_privacy_resolution_target c06_privacy_resolution_plan c06_privacy_resolution_authority; do
  assert "SELECT COUNT(*) FROM $table" "0" "no resolution source seed in $table"
done
apply "$resolution_down"
assert "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE() AND table_name IN($resolution_tables)" "0" "empty resolution source reversal"
apply "$resolution_up"
independence_up="$ROOT/database/migrations/054_c06_privacy_independent_authority.sql"
independence_down="$ROOT/database/migrations/054_c06_privacy_independent_authority.down.sql"
independence_trigger="trg_c06_pru_independent_id"
apply "$independence_up"
assert "SELECT COUNT(*) FROM information_schema.triggers WHERE trigger_schema=DATABASE() AND trigger_name='$independence_trigger'" "1" "independent resolver identifier guard installed"
apply "$independence_down"
assert "SELECT COUNT(*) FROM information_schema.triggers WHERE trigger_schema=DATABASE() AND trigger_name='$independence_trigger'" "0" "independent resolver identifier guard reversal"
apply "$independence_up"
rdeny() {
  local error
  if error="$(sql "$1" 2>&1)"; then
    echo "FAIL C06-11 resolution source unexpectedly accepted: $2" >&2; exit 1
  fi
  if [[ "$error" != *"ERROR 1644 "* || "$error" != *"$3"* ]]; then
    echo "FAIL C06-11 resolution source wrong rejection: $2" >&2; exit 1
  fi
  echo "PASS C06-11 resolution source denied $2"
}
# Do not create, patch, or simulate provenance to make these tests pass.
attestation_hex="$(sql "SELECT HEX(e.event_id) FROM c06_privacy_review_event e JOIN c06_privacy_review_provenance p ON p.tenant_id=e.tenant_id AND p.request_id=e.request_id AND p.event_revision=e.revision AND p.event_id=e.event_id WHERE e.tenant_id=$T AND e.request_id=$Q2 AND e.revision=2 AND e.command_code=2 AND e.outcome_code=4")"
[[ "$attestation_hex" =~ ^[0-9A-F]{32}$ ]]
attestation="UNHEX('$attestation_hex')"
resolver="UNHEX(REPEAT('37',16))"
resolver_member="UNHEX(REPEAT('47',16))"
recipient="UNHEX(REPEAT('71',16))"
target="UNHEX(REPEAT('72',16))"
handler="UNHEX(REPEAT('73',16))"
template="UNHEX(REPEAT('74',16))"
plan="UNHEX(REPEAT('75',16))"
resolver_authority="UNHEX(REPEAT('76',16))"
# This is a non-login fixture membership only, not a new runtime permission.
sql "INSERT INTO c05_identity_account(account_id,login_lookup_hmac,mailbox_ciphertext,mailbox_nonce,mailbox_tag,mailbox_key_version,password_phc,mailbox_verified_at_utc,account_state,created_at_utc,updated_at_utc)
 VALUES($resolver,UNHEX(REPEAT('37',32)),X'00',REPEAT(X'00',12),REPEAT(X'00',16),1,'synthetic',UTC_TIMESTAMP(6),1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6));
 INSERT INTO c05_identity_membership(tenant_id,membership_id,account_id,membership_state,role_code,granted_at_utc,expires_at_utc,created_at_utc)
 VALUES($T,$resolver_member,$resolver,1,'MEMBER',UTC_TIMESTAMP(6)-INTERVAL 1 MINUTE,UTC_TIMESTAMP(6)+INTERVAL 1 DAY,UTC_TIMESTAMP(6))"
# Use explicit values so each negative changes only one dimension.
recipient_sql() {
  printf "INSERT INTO c06_privacy_resolution_recipient VALUES(%s,%s,%s,%s,%s,%s,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 20 MINUTE,NULL)" "$1" "$2" "$recipient" "$3" "$4" "$REF1"
}
target_sql() {
  printf "INSERT INTO c06_privacy_resolution_target VALUES(%s,%s,%s,%s,%s,%s,1,%s,%s,UTC_TIMESTAMP(6),NULL)" "$1" "$2" "$target" "$3" "$4" "$handler" "$REF2" "$5"
}
plan_sql() {
  # tenant, request, revision, attestation id/revision, policy/basis,
  # effect, handler id/revision, target id/revision, protected flag.
  printf "INSERT INTO c06_privacy_resolution_plan VALUES(%s,%s,%s,%s,%s,%s,%s,1,%s,1,%s,1,%s,%s,%s,%s,%s,%s,%s,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 10 MINUTE,NULL)" \
    "$1" "$2" "$plan" "$3" "$4" "$5" "$6" "$7" "$template" "$9" "${10}" "${11}" "${12}" "$8" "$REF3" "${13}"
}
authority_source_sql() {
  printf "INSERT INTO c06_privacy_resolution_authority VALUES(%s,%s,%s,%s,%s,%s,(SELECT security_revision FROM c05_identity_account WHERE account_id=%s),(SELECT approval_revision FROM c05_identity_membership WHERE membership_id=%s AND account_id=%s),%s,%s,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 5 MINUTE,NULL)" \
    "$1" "$2" "$resolver_authority" "$3" "$4" "$5" "$4" "$5" "$4" "$REF4" "$6"
}
recipient_message="C06 resolution recipient scope or version denied"
target_message="C06 resolution target scope or version denied"
plan_message="C06 resolution plan lacks current proven review or exact target"
authority_message="C06 independent resolution authority denied"
rdeny "$(recipient_sql "$U" "$Q2" 1 "$A")" "recipient foreign request" "$recipient_message"
rdeny "$(recipient_sql "$T" "$Q2" 1 "$B")" "recipient other subject" "$recipient_message"
sql "$(recipient_sql "$T" "$Q2" 1 "$A")"
rdeny "$(recipient_sql "$T" "$Q2" 1 "$A")" "recipient stale revision" "$recipient_message"
rdeny "$(target_sql "$U" "$Q2" 1 "$A" 1)" "target foreign request" "$target_message"
rdeny "$(target_sql "$T" "$Q2" 1 "$B" 1)" "target other subject" "$target_message"
reject "$(target_sql "$T" "$Q2" 1 "$A" 0)" "protected records cannot be included" 3819
sql "$(target_sql "$T" "$Q2" 1 "$A" 1)"
rdeny "$(target_sql "$T" "$Q2" 1 "$A" 1)" "target stale revision" "$target_message"
# Build a structurally valid but UNPROVEN review chain on the existing
# object request. Do not create confirmations or provenance for these events.
# This isolates the provenance denial from stale policy, hold, or target.
structural_assessment="UNHEX(REPEAT('77',16))"
structural_attestation="UNHEX(REPEAT('78',16))"
structural_authority="UNHEX(REPEAT('c9',16))"
structural_digest_a="UNHEX(REPEAT('a7',32))"
structural_digest_b="UNHEX(REPEAT('a8',32))"
sql "$(authority_sql "$T" "$Q_object" "$structural_authority" 1 "$F" "$MF");
 $(event_sql "$T" "$Q_object" "$structural_assessment" 1 NULL NULL 1 1 "$queue_basis_object" 1 "$queue_policy_object" 1 "$queue_authority_object" 1 "$E" "$ME" "$structural_digest_a");
 $(event_sql "$T" "$Q_object" "$structural_attestation" 2 1 "$structural_assessment" 2 1 "$queue_basis_object" 1 "$queue_policy_object" 1 "$structural_authority" 1 "$F" "$MF" "$structural_digest_b")"
assert "SELECT COUNT(*) FROM c06_privacy_review_event WHERE tenant_id=$T AND request_id=$Q_object" "2" "structural review chain otherwise valid"
assert "SELECT COUNT(*) FROM c06_privacy_review_provenance WHERE tenant_id=$T AND request_id=$Q_object" "0" "no fabricated review provenance"
rdeny "$(plan_sql "$T" "$Q_object" 1 "$structural_attestation" 2 "$queue_policy_object" "$queue_basis_object" 1 NULL NULL NULL NULL 1)" "structural review without real provenance" "$plan_message"
rdeny "$(plan_sql "$U" "$Q2" 1 "$attestation" 2 "$review_policy" "$review_basis" 3 "$handler" 1 "$target" 1 1)" "foreign plan" "$plan_message"
rdeny "$(plan_sql "$T" "$Q2" 1 "$attestation" 2 "$review_policy" "$review_basis" 4 "$handler" 1 "$target" 1 1)" "rectification cannot become minimization" "$plan_message"
rdeny "$(plan_sql "$T" "$Q2" 1 "$attestation" 2 "$review_policy" "$review_basis" 1 NULL NULL NULL NULL 1)" "further review cannot become final notice" "$plan_message"
rdeny "$(plan_sql "$T" "$Q2" 1 "$attestation" 2 "$review_policy" "$review_basis" 3 "$REF5" 1 "$target" 1 1)" "plan handler substitution" "$plan_message"
rdeny "$(plan_sql "$T" "$Q2" 1 "$attestation" 2 "$review_policy" "$review_basis" 3 "$handler" 2 "$target" 1 1)" "plan handler version substitution" "$plan_message"
sql "$(plan_sql "$T" "$Q2" 1 "$attestation" 2 "$review_policy" "$review_basis" 3 "$handler" 1 "$target" 1 1)"
rdeny "$(plan_sql "$T" "$Q2" 1 "$attestation" 2 "$review_policy" "$review_basis" 3 "$handler" 1 "$target" 1 1)" "plan stale revision" "$plan_message"
rdeny "$(authority_source_sql "$T" "$Q2" 1 "$A" "$MA" 3)" "subject cannot resolve own request" "$authority_message"
rdeny "$(authority_source_sql "$T" "$Q2" 1 "$E" "$ME" 3)" "assessor cannot resolve" "$authority_message"
rdeny "$(authority_source_sql "$T" "$Q2" 1 "$F" "$MF" 3)" "attester cannot resolve" "$authority_message"
rdeny "$(authority_source_sql "$T" "$Q2" 1 "$C" "$MC" 3)" "foreign resolver membership" "$authority_message"
rdeny "$(authority_source_sql "$T" "$Q2" 1 "$resolver" "$resolver_member" 4)" "resolver wrong effect" "$authority_message"
saved_resolver_authority="$resolver_authority"
for review_revision in 1 2; do
  reviewer_authority_hex="$(sql "SELECT HEX(authority_id) FROM c06_privacy_review_event WHERE tenant_id=$T AND request_id=$Q2 AND revision=$review_revision")"
  [[ "$reviewer_authority_hex" =~ ^[0-9A-F]{32}$ ]]
  resolver_authority="UNHEX('$reviewer_authority_hex')"
  rdeny "$(authority_source_sql "$T" "$Q2" 1 "$resolver" "$resolver_member" 3)" "resolver cannot reuse authority of review stage $review_revision" "$authority_message"
done
resolver_authority="$saved_resolver_authority"
sql "$(authority_source_sql "$T" "$Q2" 1 "$resolver" "$resolver_member" 3)"
rdeny "$(authority_source_sql "$T" "$Q2" 1 "$resolver" "$resolver_member" 3)" "authority stale revision" "$authority_message"
resolution_source_password="$(openssl rand -hex 24)"
sql "CREATE USER 'c06_privacy_res_source_test'@'%' IDENTIFIED BY '$resolution_source_password';
 GRANT SELECT (tenant_id,request_id,account_id,right_code,category_code,identity_state,submitted_at_utc)
   ON crecisol_c05.c06_privacy_request TO 'c06_privacy_res_source_test'@'%';
 GRANT SELECT (tenant_id,membership_id,account_id,membership_state,approval_revision,granted_at_utc,expires_at_utc)
   ON crecisol_c05.c05_identity_membership TO 'c06_privacy_res_source_test'@'%';
 GRANT SELECT (account_id,account_state,security_revision,mailbox_verified_at_utc)
   ON crecisol_c05.c05_identity_account TO 'c06_privacy_res_source_test'@'%';"
for table in c06_privacy_resolution_recipient c06_privacy_resolution_target c06_privacy_resolution_plan c06_privacy_resolution_authority; do
  sql "GRANT SELECT ON crecisol_c05.$table TO 'c06_privacy_res_source_test'@'%'"
done
run_resolution_sources() {
  C06_PRIVACY_RESOLUTION_SOURCE_TESTS="$1" \
  C06_PRIVACY_RESOLUTION_SOURCE_DSN="Server=127.0.0.1;Port=$flow_port;Database=crecisol_c05;User ID=c06_privacy_res_source_test;Password=$resolution_source_password;SslMode=None;Pooling=False" \
    dotnet run -c Release --project "$ROOT/backend/tests/Crecisol.C06Delegation.MySqlTests/Crecisol.C06Delegation.MySqlTests.csproj"
}
run_resolution_sources current
# Rollback of candidate replacement is not a committed version change.
sql "START TRANSACTION; $(recipient_sql "$T" "$Q2" 2 "$A"); ROLLBACK"
assert "SELECT MAX(revision) FROM c06_privacy_resolution_recipient WHERE tenant_id=$T AND request_id=$Q2" "1" "recipient replacement rollback"
# Monotonic withdrawal cannot resurrect an older version; supersede explicitly.
rdeny "UPDATE c06_privacy_resolution_recipient SET withdrawn_at_utc=valid_from_utc-INTERVAL 1 SECOND WHERE tenant_id=$T AND request_id=$Q2 AND revision=1" "recipient withdrawal cannot be backdated" "C06 resolution recipient immutable"
sql "UPDATE c06_privacy_resolution_recipient SET withdrawn_at_utc=UTC_TIMESTAMP(6) WHERE tenant_id=$T AND request_id=$Q2 AND revision=1"
rdeny "$(authority_source_sql "$T" "$Q2" 2 "$resolver" "$resolver_member" 3)" "resolver requires current verified recipient" "$authority_message"
rdeny "UPDATE c06_privacy_resolution_recipient SET withdrawn_at_utc=NULL" "recipient withdrawal cannot revive" "C06 resolution recipient immutable"
sql "$(recipient_sql "$T" "$Q2" 2 "$A")"
sql "$(target_sql "$T" "$Q2" 2 "$A" 1)"
rdeny "$(authority_source_sql "$T" "$Q2" 2 "$resolver" "$resolver_member" 3)" "resolver requires current target snapshot" "$authority_message"
rdeny "$(plan_sql "$T" "$Q2" 2 "$attestation" 2 "$review_policy" "$review_basis" 3 "$handler" 1 "$target" 1 1)" "plan stale target snapshot" "$plan_message"
sql "$(plan_sql "$T" "$Q2" 2 "$attestation" 2 "$review_policy" "$review_basis" 3 "$handler" 1 "$target" 2 1)"
sql "UPDATE c06_privacy_resolution_plan SET withdrawn_at_utc=UTC_TIMESTAMP(6) WHERE tenant_id=$T AND request_id=$Q2 AND revision=2"
rdeny "$(authority_source_sql "$T" "$Q2" 2 "$resolver" "$resolver_member" 3)" "withdrawal of newest plan cannot restore older plan" "$authority_message"
rdeny "UPDATE c06_privacy_resolution_plan SET withdrawn_at_utc=NULL WHERE revision=2" "plan withdrawal cannot revive" "C06 resolution plan immutable"
sql "UPDATE c06_privacy_resolution_authority SET revoked_at_utc=UTC_TIMESTAMP(6) WHERE tenant_id=$T AND request_id=$Q2 AND revision=1"
rdeny "UPDATE c06_privacy_resolution_authority SET revoked_at_utc=NULL" "authority revocation cannot revive" "C06 resolution authority immutable"
rdeny "UPDATE c06_privacy_resolution_target SET handler_revision=2" "target handler immutable" "C06 resolution target immutable"
rdeny "UPDATE c06_privacy_resolution_plan SET response_template_revision=2" "response template immutable" "C06 resolution plan immutable"
run_resolution_sources withdrawn
sql "DROP USER 'c06_privacy_res_source_test'@'%'"
for table in c06_privacy_resolution_recipient c06_privacy_resolution_target c06_privacy_resolution_plan c06_privacy_resolution_authority; do
  rdeny "DELETE FROM $table" "$table history immutable" "history immutable"
  if error="$(docker exec -e "MYSQL_PWD=$runtime_password" "$NAME" mysql --protocol=TCP -h127.0.0.1 -uc06_delegation_flow_test -N -B -D crecisol_c05 -e "SELECT COUNT(*) FROM $table" 2>&1)"; then
    echo "FAIL C06-11 existing runtime may read resolution sources" >&2; exit 1
  fi
  [[ "$error" == *"ERROR 1142 "* ]]
done
if error="$(apply "$resolution_down" 2>&1)"; then echo "FAIL populated resolution sources reversal" >&2; exit 1; fi
[[ "$error" == *"ERROR 1644 "* && "$error" == *"C06 resolution source history must be preserved"* ]]
assert "SELECT COUNT(*) FROM c06_privacy_resolution_recipient" "2" "recipient history preserved"
assert "SELECT COUNT(*) FROM c06_privacy_resolution_target" "2" "target history preserved"
assert "SELECT COUNT(*) FROM c06_privacy_resolution_plan" "2" "plan history preserved"
assert "SELECT COUNT(*) FROM c06_privacy_resolution_authority" "1" "authority history preserved"
assert "SELECT COUNT(*) FROM c06_privacy_review_event" "7" "source fixture preserves five structural and two actual review events"
assert "SELECT COUNT(*) FROM c06_privacy_review_provenance" "2" "source fixture preserves only actual review MFA"
assert "SELECT COUNT(*) FROM c06_privacy_request WHERE disposition_state='pending'" "4" "no resolution source performs disposition"
assert "SELECT COUNT(*) FROM c05_identity_private_resource" "3" "no resolution source erases records"
[[ "$(sql "SHOW GRANTS FOR 'c05_identity_local_runtime'")" == "$before_grants" ]]
echo "PASS C06-11 RESOLUTION SOURCE SQL: exact proven review, independent versioned evidence, no execution"
source "$ROOT/database/tests/c06_11_privacy_notice_fixture.sh"

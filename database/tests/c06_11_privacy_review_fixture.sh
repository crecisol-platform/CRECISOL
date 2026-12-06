#!/usr/bin/env bash
# Sourced ONLY by the existing disposable C06-11 E2 MySQL harness, after
# its real four MFA-confirmed self requests. Never a production entrypoint.
[[ "${C06_DELEGATION_FLOW_TESTS:-0}" == 1 && "$NAME" == crecisol-c06-delegation-* ]]
review_up="$ROOT/database/migrations/029_c06_privacy_review_ledger.sql"
review_down="$ROOT/database/migrations/029_c06_privacy_review_ledger.down.sql"
review_tables="'c06_privacy_review_policy','c06_privacy_review_basis','c06_privacy_review_authority','c06_privacy_review_event'"
apply "$review_up"
assert "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='crecisol_c05' AND table_name IN($review_tables)" "4" "privacy review candidate tables"
assert "SELECT COUNT(*) FROM c06_privacy_review_policy" "0" "no default legal policy"
assert "SELECT COUNT(*) FROM c06_privacy_review_authority" "0" "no default reviewer authority"
apply "$review_down"
assert "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='crecisol_c05' AND table_name IN($review_tables)" "0" "empty review reversal"
apply "$review_up"

request_hex="$(sql "SELECT HEX(request_id) FROM c06_privacy_request WHERE tenant_id=$T AND account_id=$A AND right_code='erase' AND category_code='case-records'")"
other_hex="$(sql "SELECT HEX(request_id) FROM c06_privacy_request WHERE tenant_id=$T AND account_id=$A AND right_code='rectify' AND category_code='profile'")"
[[ "$request_hex" =~ ^[0-9A-F]{32}$ && "$other_hex" =~ ^[0-9A-F]{32}$ && "$request_hex" != "$other_hex" ]]
Q="UNHEX('$request_hex')"
Q2="UNHEX('$other_hex')"
POL="UNHEX(REPEAT('91',16))"
POL2="UNHEX(REPEAT('92',16))"
REF1="UNHEX(REPEAT('a1',16))"
REF2="UNHEX(REPEAT('a2',16))"
REF3="UNHEX(REPEAT('a3',16))"
REF4="UNHEX(REPEAT('a4',16))"
REF5="UNHEX(REPEAT('a5',16))"
BAS1="UNHEX(REPEAT('b1',16))"
BAS2="UNHEX(REPEAT('b2',16))"
BAS3="UNHEX(REPEAT('b3',16))"
AUTH1="UNHEX(REPEAT('c1',16))"
AUTH2="UNHEX(REPEAT('c2',16))"
AUTH3="UNHEX(REPEAT('c3',16))"
EV1="UNHEX(REPEAT('d1',16))"
EV2="UNHEX(REPEAT('d2',16))"
EV3="UNHEX(REPEAT('d3',16))"
EV4="UNHEX(REPEAT('d4',16))"
EV5="UNHEX(REPEAT('d5',16))"
policy_sql() {
  # tenant, id, version. Opaque references are synthetic fixtures only.
  printf "INSERT INTO c06_privacy_review_policy VALUES(%s,%s,%s,'erase','case-records',%s,%s,%s,%s,%s,%s,NULL)" "$1" "$2" "$3" "$REF1" "$REF2" "$REF3" "$REF4" "$PAST" "$END"
}
basis_sql() {
  # tenant, request, basis id, version, policy id, version, legal ref,
  # applicability, retention state, retention date, hold state.
  printf "INSERT INTO c06_privacy_review_basis VALUES(%s,%s,%s,%s,%s,%s,%s,%s,%s,%s,%s,%s,%s,%s,%s,%s,UTC_TIMESTAMP(6))" \
    "$1" "$2" "$3" "$4" "$5" "$6" "$REF1" "$REF2" "$7" "$REF4" "$REF5" "$REF1" "$8" "$9" "${10}" "${11}"
}
authority_sql() {
  # tenant, request, authority id, version, reviewer account, membership
  printf "INSERT INTO c06_privacy_review_authority VALUES(%s,%s,%s,%s,%s,%s,(SELECT security_revision FROM c05_identity_account WHERE account_id=%s),(SELECT approval_revision FROM c05_identity_membership WHERE membership_id=%s AND account_id=%s),%s,1,1,%s,%s,NULL)" \
    "$1" "$2" "$3" "$4" "$5" "$6" "$5" "$6" "$5" "$REF2" "$PAST" "$END"
}
event_sql() {
  # tenant, request, event, revision, previous revision, previous event,
  # command, outcome, basis id, basis revision, policy id, policy revision,
  # authority id, authority revision, reviewer account, membership, digest
  printf "INSERT INTO c06_privacy_review_event VALUES(%s,%s,%s,%s,%s,%s,%s,%s,%s,%s,%s,%s,%s,%s,%s,%s,(SELECT security_revision FROM c05_identity_account WHERE account_id=%s),(SELECT approval_revision FROM c05_identity_membership WHERE membership_id=%s AND account_id=%s),UTC_TIMESTAMP(6),%s)" \
    "$1" "$2" "$4" "$3" "$5" "$6" "$7" "$8" "$9" "${10}" "${11}" "${12}" "${13}" "${14}" "${15}" "${16}" "${15}" "${16}" "${15}" "${17}"
}
sql "$(policy_sql "$T" "$POL" 1); $(policy_sql "$U" "$POL" 1);"
assert "SELECT COUNT(*) FROM c06_privacy_review_policy WHERE policy_id=$POL" "2" "colliding policy identifiers tenant isolated"
reject "$(basis_sql "$U" "$Q" "$BAS1" 1 "$POL" 1 "$REF3" 1 1 NULL 2)" "foreign request cannot enter assessment" 1644
reject "$(basis_sql "$T" "$Q2" "$BAS1" 1 "$POL" 1 "$REF3" 1 1 NULL 2)" "policy not transferable across rights or category" 1644
sql "$(basis_sql "$T" "$Q" "$BAS1" 1 "$POL" 1 "$REF3" 1 1 NULL 2)"
reject "$(authority_sql "$T" "$Q" "$AUTH1" 1 "$A" "$MA")" "self review authority" 1644
reject "$(authority_sql "$T" "$Q" "$AUTH1" 1 "$C" "$MC")" "foreign reviewer membership" 1644
sql "$(authority_sql "$T" "$Q" "$AUTH1" 1 "$B" "$MB"); $(authority_sql "$T" "$Q" "$AUTH2" 1 "$D" "$MD");"
# Storage adapter uses a separate disposable principal, not the intake
# principal or a product role. Column-level SELECT excludes private payloads.
review_password="$(openssl rand -hex 24)"
sql "CREATE USER 'c06_privacy_review_writer_test'@'%' IDENTIFIED BY '$review_password';
     GRANT SELECT (tenant_id,request_id,account_id,right_code,category_code,identity_state,submitted_at_utc)
       ON crecisol_c05.c06_privacy_request TO 'c06_privacy_review_writer_test'@'%';
     GRANT SELECT (tenant_id,membership_id,account_id,membership_state,approval_revision,granted_at_utc,expires_at_utc)
       ON crecisol_c05.c05_identity_membership TO 'c06_privacy_review_writer_test'@'%';
     GRANT SELECT (account_id,account_state,security_revision,mailbox_verified_at_utc)
       ON crecisol_c05.c05_identity_account TO 'c06_privacy_review_writer_test'@'%';
     GRANT SELECT ON crecisol_c05.c06_privacy_review_policy TO 'c06_privacy_review_writer_test'@'%';
     GRANT SELECT ON crecisol_c05.c06_privacy_review_basis TO 'c06_privacy_review_writer_test'@'%';
     GRANT SELECT ON crecisol_c05.c06_privacy_review_authority TO 'c06_privacy_review_writer_test'@'%';
     GRANT SELECT,INSERT ON crecisol_c05.c06_privacy_review_event TO 'c06_privacy_review_writer_test'@'%';"
C06_PRIVACY_REVIEW_WRITER_TESTS=1 \
C06_PRIVACY_REVIEW_WRITER_DSN="Server=127.0.0.1;Port=$flow_port;Database=crecisol_c05;User ID=c06_privacy_review_writer_test;Password=$review_password;SslMode=None;Pooling=False" \
  dotnet run -c Release --project "$ROOT/backend/tests/Crecisol.C06Delegation.MySqlTests/Crecisol.C06Delegation.MySqlTests.csproj"
sql "DROP USER 'c06_privacy_review_writer_test'@'%'"
assert "SELECT COUNT(*) FROM c06_privacy_review_event" "0" "actual writer rollback leaves SQL fixture empty"
reject "$(event_sql "$T" "$Q" "$EV1" 1 NULL NULL 1 4 "$BAS1" 1 "$POL" 1 "$AUTH1" 1 "$B" "$MB" "$H1")" "active legal hold blocks positive erase assessment" 1644
reject "$(event_sql "$T" "$Q" "$EV1" 1 NULL NULL 1 2 "$BAS1" 1 "$POL" 1 "$AUTH1" 1 "$D" "$MD" "$H1")" "reviewer cannot borrow another authority" 1644
reject "$(event_sql "$T" "$Q" "$EV1" 1 NULL NULL 1 2 "$BAS1" 1 "$POL" 1 "$AUTH1" 1 "$A" "$MA" "$H1")" "subject cannot assess own request" 1644
first_event="$(event_sql "$T" "$Q" "$EV1" 1 NULL NULL 1 2 "$BAS1" 1 "$POL" 1 "$AUTH1" 1 "$B" "$MB" "$H1")"
sql "$first_event"
assert "SELECT CONCAT(revision,':',command_code,':',outcome_code) FROM c06_privacy_review_event" "1:1:2" "held request recorded as deferred, not erased"
reject "$(event_sql "$T" "$Q" "$EV2" 2 1 "$EV1" 2 2 "$BAS1" 1 "$POL" 1 "$AUTH1" 1 "$B" "$MB" "$H2")" "same actor cannot attest own assessment" 1644
reject "$(event_sql "$T" "$Q" "$EV2" 2 1 "$EV3" 2 2 "$BAS1" 1 "$POL" 1 "$AUTH2" 1 "$D" "$MD" "$H2")" "wrong predecessor" 1644
attest="$(event_sql "$T" "$Q" "$EV2" 2 1 "$EV1" 2 2 "$BAS1" 1 "$POL" 1 "$AUTH2" 1 "$D" "$MD" "$H2")"
sql "START TRANSACTION; $attest; ROLLBACK;"
assert "SELECT COUNT(*) FROM c06_privacy_review_event" "1" "independent attestation rollback"
# A different reviewer with a newer, independent authority may attest. Both
# probes are disposable: they must not leave a second reviewer authority or event.
sql "START TRANSACTION; $(authority_sql "$T" "$Q" "$AUTH3" 2 "$D" "$MD"); $(event_sql "$T" "$Q" "$EV2" 2 1 "$EV1" 2 2 "$BAS1" 1 "$POL" 1 "$AUTH3" 2 "$D" "$MD" "$H2"); ROLLBACK;"
assert "SELECT COUNT(*) FROM c06_privacy_review_authority WHERE tenant_id=$T AND request_id=$Q AND reviewer_account_id=$D" "1" "independent new authority positive control rolled back"
assert "SELECT COUNT(*) FROM c06_privacy_review_event" "1" "independent new authority event rolled back"
# Same new revision and different person, but reusing the first reviewer's
# authority identity is not independent. Require the exact SQL trigger error.
if error="$(sql "START TRANSACTION; $(authority_sql "$T" "$Q" "$AUTH1" 2 "$D" "$MD"); $(event_sql "$T" "$Q" "$EV2" 2 1 "$EV1" 2 2 "$BAS1" 1 "$POL" 1 "$AUTH1" 2 "$D" "$MD" "$H2"); ROLLBACK;" 2>&1)"; then
 echo "FAIL reassigned assessment authority permitted to attest" >&2; exit 1
fi
[[ "$error" == *"ERROR 1644 "* && "$error" == *"C06 review predecessor or independence denied"* ]]
assert "SELECT COUNT(*) FROM c06_privacy_review_authority WHERE tenant_id=$T AND authority_id=$AUTH1" "1" "reassigned assessment authority rolled back"
assert "SELECT COUNT(*) FROM c06_privacy_review_event" "1" "reassigned assessment event denied"
echo "PASS C06-11 SQL independent attestation rejects reused authority identity"
logs="$(mktemp -d)"
trap 'rm -rf "$logs"; cleanup' EXIT
attest_alternative="$(event_sql "$T" "$Q" "$EV3" 2 1 "$EV1" 2 2 "$BAS1" 1 "$POL" 1 "$AUTH2" 1 "$D" "$MD" "$H3")"
(sql "START TRANSACTION; $attest; SELECT SLEEP(1); COMMIT;" >"$logs/a" 2>&1) &
pid_a=$!
(sql "START TRANSACTION; $attest_alternative; SELECT SLEEP(1); COMMIT;" >"$logs/b" 2>&1) &
pid_b=$!
wins=0
losses=0
if wait "$pid_a"; then wins=$((wins+1)); else grep -Eq 'ERROR (1062|1213) ' "$logs/a"; losses=$((losses+1)); fi
if wait "$pid_b"; then wins=$((wins+1)); else grep -Eq 'ERROR (1062|1213) ' "$logs/b"; losses=$((losses+1)); fi
[[ "$wins:$losses" == "1:1" ]]
assert "SELECT COUNT(*) FROM c06_privacy_review_event WHERE tenant_id=$T AND request_id=$Q AND revision=2" "1" "one concurrent attestation winner"
winner="$(sql "SELECT HEX(event_id) FROM c06_privacy_review_event WHERE tenant_id=$T AND request_id=$Q AND revision=2")"
[[ "$winner" =~ ^[0-9A-F]{32}$ ]]
WIN="UNHEX('$winner')"
# Updated basis with missing legal evidence cannot yield a definitive outcome.
sql "$(basis_sql "$T" "$Q" "$BAS2" 2 "$POL" 1 NULL 1 1 NULL 1)"
reject "$(event_sql "$T" "$Q" "$EV4" 3 2 "$WIN" 1 2 "$BAS1" 1 "$POL" 1 "$AUTH1" 1 "$B" "$MB" "$H4")" "old basis cannot reopen review" 1644
reject "$(event_sql "$T" "$Q" "$EV4" 3 2 "$WIN" 1 4 "$BAS2" 2 "$POL" 1 "$AUTH1" 1 "$B" "$MB" "$H4")" "missing legal finding cannot imply eligibility" 1644
sql "$(event_sql "$T" "$Q" "$EV4" 3 2 "$WIN" 1 1 "$BAS2" 2 "$POL" 1 "$AUTH1" 1 "$B" "$MB" "$H4")"
assert "SELECT CONCAT(command_code,':',outcome_code) FROM c06_privacy_review_event WHERE tenant_id=$T AND request_id=$Q AND revision=3" "1:1" "new evidence keeps assessment pending"
sql "UPDATE c06_privacy_review_authority SET revoked_at_utc=UTC_TIMESTAMP(6) WHERE tenant_id=$T AND authority_id=$AUTH1 AND revision=1"
reject "$(event_sql "$T" "$Q" "$EV5" 4 3 "$EV4" 2 1 "$BAS2" 2 "$POL" 1 "$AUTH2" 1 "$D" "$MD" "$H5")" "original reviewer revoked before attestation" 1644
reject "UPDATE c06_privacy_review_authority SET revoked_at_utc=NULL WHERE tenant_id=$T AND authority_id=$AUTH1" "revoked reviewer cannot revive" 1644
sql "$(policy_sql "$T" "$POL2" 2)"
reject "$(basis_sql "$T" "$Q" "$BAS3" 3 "$POL" 1 "$REF3" 1 1 NULL 1)" "superseded legal policy cannot be reused" 1644
sql "$(basis_sql "$T" "$Q" "$BAS3" 3 "$POL2" 2 "$REF3" 1 2 'UTC_TIMESTAMP(6)+INTERVAL 1 DAY' 1)"
# New independent authority version; history of the previous reviewer remains.
sql "$(authority_sql "$T" "$Q" "$AUTH3" 2 "$B" "$MB")"
reject "$(event_sql "$T" "$Q" "$EV5" 4 3 "$EV4" 1 4 "$BAS3" 3 "$POL2" 2 "$AUTH3" 2 "$B" "$MB" "$H5")" "mandatory retention blocks erase recommendation" 1644
sql "UPDATE c06_privacy_review_policy SET withdrawn_at_utc=UTC_TIMESTAMP(6) WHERE tenant_id=$T AND policy_id=$POL2 AND revision=2"
reject "$(event_sql "$T" "$Q" "$EV5" 4 3 "$EV4" 1 2 "$BAS3" 3 "$POL2" 2 "$AUTH3" 2 "$B" "$MB" "$H5")" "withdrawn current policy denies new assessment" 1644
reject "$(basis_sql "$T" "$Q" "$BAS3" 4 "$POL" 1 "$REF3" 1 1 NULL 1)" "withdrawing newest policy cannot restore old version" 1644
reject "UPDATE c06_privacy_review_policy SET withdrawn_at_utc=NULL WHERE tenant_id=$T AND policy_id=$POL2" "withdrawn policy cannot revive" 1644
reject "UPDATE c06_privacy_review_basis SET hold_state=1 WHERE tenant_id=$T AND basis_id=$BAS1" "assessment evidence immutable" 1644
reject "DELETE FROM c06_privacy_review_basis WHERE tenant_id=$T AND basis_id=$BAS1" "assessment evidence history immutable" 1644
reject "UPDATE c06_privacy_review_event SET outcome_code=4 WHERE tenant_id=$T AND event_id=$EV1" "assessment event immutable" 1644
reject "DELETE FROM c06_privacy_review_event WHERE tenant_id=$T AND event_id=$EV1" "assessment event history immutable" 1644
# The existing runtime principal has no review-table privilege. No writer or
# proof is manufactured here. These root fixture events prove SQL shape only.
if error="$(docker exec -e "MYSQL_PWD=$runtime_password" "$NAME" mysql --protocol=TCP -h127.0.0.1 -uc06_delegation_flow_test -N -B -D crecisol_c05 -e 'SELECT * FROM c06_privacy_review_event' 2>&1)"; then
  echo "FAIL C06-11 review ledger readable by intake principal" >&2; exit 1
fi
[[ "$error" == *"ERROR 1142 "* ]]
echo "PASS C06-11 intake principal cannot read review ledger"
if error="$(apply "$review_down" 2>&1)"; then echo "FAIL C06-11 populated review rollback succeeded" >&2; exit 1; fi
[[ "$error" == *"ERROR 1644 "* ]]
assert "SELECT COUNT(*) FROM c06_privacy_review_event" "3" "refused reversal preserves all review events"
assert "SELECT COUNT(*) FROM c06_privacy_review_basis" "3" "refused reversal preserves all evidence"
assert "SELECT COUNT(*) FROM c06_privacy_request WHERE disposition_state='pending'" "4" "assessment never mutates intake receipts"
assert "SELECT COUNT(*) FROM c05_identity_private_resource" "3" "no disposition or private record deletion"
[[ "$(sql "SHOW GRANTS FOR 'c05_identity_local_runtime'")" == "$before_grants" ]]
echo "PASS C06-11 PRIVACY REVIEW SQL: immutable assessment, independent attestation, holds, no fulfilment or runtime MFA claim"
source "$ROOT/database/tests/c06_11_privacy_review_mfa_fixture.sh"
rm -rf "$logs"
trap cleanup EXIT

#!/usr/bin/env bash
# Sourced only after the real C06-11 intake and structural review fixture.
[[ "${C06_DELEGATION_FLOW_TESTS:-0}" == 1 && "$NAME" == crecisol-c06-delegation-* ]]
proof_review_up="$ROOT/database/migrations/030_c06_privacy_review_confirmation.sql"
proof_review_down="$ROOT/database/migrations/030_c06_privacy_review_confirmation.down.sql"
apply "$proof_review_up"
apply "$proof_review_down"
assert "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='crecisol_c05' AND table_name IN('c06_privacy_review_confirmation','c06_privacy_review_provenance')" "0" "empty review proof reversal"
apply "$proof_review_up"
assert "SELECT COUNT(*) FROM c06_privacy_review_provenance" "0" "no proof manufactured for structural history"
queue_index="$ROOT/database/migrations/031_c06_privacy_review_queue_index.sql"
queue_index_down="$ROOT/database/migrations/031_c06_privacy_review_queue_index.down.sql"
apply "$queue_index"
assert "SELECT GROUP_CONCAT(column_name ORDER BY seq_in_index) FROM information_schema.statistics WHERE table_schema='crecisol_c05' AND table_name='c06_privacy_review_authority' AND index_name='ix_c06_pra_reviewer_queue'" "tenant_id,reviewer_account_id,reviewer_membership_id,request_id,revision" "review queue index exact order"
apply "$queue_index_down"
assert "SELECT COUNT(*) FROM information_schema.statistics WHERE table_schema='crecisol_c05' AND table_name='c06_privacy_review_authority' AND index_name='ix_c06_pra_reviewer_queue'" "0" "review queue index reversible"
apply "$queue_index"
reject "INSERT INTO c06_privacy_review_provenance VALUES($T,$Q,1,$EV1,$H1)" "unconsumed structural event cannot gain provenance" 1644

# New reviewer identities and opaque policy/evidence references are entirely
# synthetic. The separate test process enrolls real encrypted factors and
# authenticates sessions; it does not reset replay counters or fabricate MFA.
E="UNHEX(REPEAT('35',16))"
F="UNHEX(REPEAT('36',16))"
ME="UNHEX(REPEAT('45',16))"
MF="UNHEX(REPEAT('46',16))"
review_policy="UNHEX(REPEAT('93',16))"
review_basis="UNHEX(REPEAT('b4',16))"
review_authority_a="UNHEX(REPEAT('c4',16))"
review_authority_b="UNHEX(REPEAT('c5',16))"
sql "INSERT INTO c05_identity_account(account_id,login_lookup_hmac,mailbox_ciphertext,mailbox_nonce,mailbox_tag,mailbox_key_version,password_phc,mailbox_verified_at_utc,account_state,created_at_utc,updated_at_utc) VALUES
 ($E,UNHEX(REPEAT('35',32)),X'00',REPEAT(X'00',12),REPEAT(X'00',16),1,'synthetic',UTC_TIMESTAMP(6),1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)),
 ($F,UNHEX(REPEAT('36',32)),X'00',REPEAT(X'00',12),REPEAT(X'00',16),1,'synthetic',UTC_TIMESTAMP(6),1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6));
 INSERT INTO c05_identity_membership(tenant_id,membership_id,account_id,membership_state,role_code,granted_at_utc,expires_at_utc,created_at_utc) VALUES
 ($T,$ME,$E,1,'MEMBER',$PAST,UTC_TIMESTAMP(6)+INTERVAL 1 DAY,$PAST),
 ($T,$MF,$F,1,'MEMBER',$PAST,UTC_TIMESTAMP(6)+INTERVAL 1 DAY,$PAST);
 INSERT INTO c06_privacy_review_policy VALUES($T,$review_policy,1,'rectify','profile',$REF1,$REF2,$REF3,$REF4,$PAST,$END,NULL);
 $(basis_sql "$T" "$Q2" "$review_basis" 1 "$review_policy" 1 "$REF3" 1 3 NULL 2);
 $(authority_sql "$T" "$Q2" "$review_authority_a" 1 "$E" "$ME");
 $(authority_sql "$T" "$Q2" "$review_authority_b" 1 "$F" "$MF");"
# Reuse the other actual synthetic MFA intake receipts; no new fake receipt.
# Reviewer E has four assignments, but the erase case has withdrawn policy
# and unproven structural history. Discovery must omit it even across pages.
access_hex="$(sql "SELECT HEX(request_id) FROM c06_privacy_request WHERE tenant_id=$T AND account_id=$A AND right_code='access' AND category_code='identity'")"
object_hex="$(sql "SELECT HEX(request_id) FROM c06_privacy_request WHERE tenant_id=$T AND account_id=$A AND right_code='object' AND category_code='security'")"
[[ "$access_hex" =~ ^[0-9A-F]{32}$ && "$object_hex" =~ ^[0-9A-F]{32}$ && "$access_hex" != "$object_hex" ]]
Q_access="UNHEX('$access_hex')"
Q_object="UNHEX('$object_hex')"
queue_policy_access="UNHEX(REPEAT('94',16))"
queue_policy_object="UNHEX(REPEAT('95',16))"
queue_basis_access="UNHEX(REPEAT('b5',16))"
queue_basis_object="UNHEX(REPEAT('b6',16))"
queue_authority_access="UNHEX(REPEAT('c6',16))"
queue_authority_object="UNHEX(REPEAT('c7',16))"
queue_authority_erase="UNHEX(REPEAT('c8',16))"
sql "INSERT INTO c06_privacy_review_policy VALUES
 ($T,$queue_policy_access,1,'access','identity',$REF1,$REF2,$REF3,$REF4,$PAST,$END,NULL),
 ($T,$queue_policy_object,1,'object','security',$REF1,$REF2,$REF3,$REF4,$PAST,$END,NULL);
 $(basis_sql "$T" "$Q_access" "$queue_basis_access" 1 "$queue_policy_access" 1 "$REF3" 1 1 NULL 1);
 $(basis_sql "$T" "$Q_object" "$queue_basis_object" 1 "$queue_policy_object" 1 NULL 1 0 NULL 0);
 $(authority_sql "$T" "$Q_access" "$queue_authority_access" 1 "$E" "$ME");
 $(authority_sql "$T" "$Q_object" "$queue_authority_object" 1 "$E" "$ME");
 $(authority_sql "$T" "$Q" "$queue_authority_erase" 1 "$E" "$ME");"
mfa_password="$(openssl rand -hex 24)"
mfa_rollback_password="$(openssl rand -hex 24)"
sql "CREATE USER 'c06_privacy_mfa_test'@'%' IDENTIFIED BY '$mfa_password';
     CREATE USER 'c06_privacy_mfa_rollback_test'@'%' IDENTIFIED BY '$mfa_rollback_password';"
for principal in c06_privacy_mfa_test c06_privacy_mfa_rollback_test; do
  sql "GRANT 'c05_identity_local_runtime' TO '$principal'@'%';
       SET DEFAULT ROLE 'c05_identity_local_runtime' TO '$principal'@'%';
       GRANT SELECT (tenant_id,request_id,account_id,right_code,category_code,identity_state,submitted_at_utc)
         ON crecisol_c05.c06_privacy_request TO '$principal'@'%';
       GRANT SELECT ON crecisol_c05.c06_privacy_review_policy TO '$principal'@'%';
       GRANT SELECT ON crecisol_c05.c06_privacy_review_basis TO '$principal'@'%';
       GRANT SELECT ON crecisol_c05.c06_privacy_review_authority TO '$principal'@'%';
       GRANT SELECT,INSERT ON crecisol_c05.c06_privacy_review_event TO '$principal'@'%';
       GRANT SELECT,INSERT ON crecisol_c05.c06_privacy_review_confirmation TO '$principal'@'%';
       GRANT UPDATE(consumed_at_utc,accepted_step) ON crecisol_c05.c06_privacy_review_confirmation TO '$principal'@'%';
       GRANT SELECT ON crecisol_c05.c06_privacy_review_provenance TO '$principal'@'%';"
done
sql "GRANT INSERT ON crecisol_c05.c06_privacy_review_provenance TO 'c06_privacy_mfa_test'@'%';
     GRANT SELECT ON crecisol_c05.c06_privacy_review_event TO 'c06_delegation_fixture_test'@'%';
     GRANT SELECT ON crecisol_c05.c06_privacy_review_confirmation TO 'c06_delegation_fixture_test'@'%';
     GRANT SELECT ON crecisol_c05.c06_privacy_review_provenance TO 'c06_delegation_fixture_test'@'%';"
C06_PRIVACY_REVIEW_MFA_TESTS=1 \
C06_DELEGATION_FIXTURE_DSN="Server=127.0.0.1;Port=$flow_port;Database=crecisol_c05;User ID=c06_delegation_fixture_test;Password=$fixture_password;SslMode=None;Pooling=False" \
C06_PRIVACY_REVIEW_MFA_DSN="Server=127.0.0.1;Port=$flow_port;Database=crecisol_c05;User ID=c06_privacy_mfa_test;Password=$mfa_password;SslMode=None;Pooling=False" \
C06_PRIVACY_REVIEW_MFA_ROLLBACK_DSN="Server=127.0.0.1;Port=$flow_port;Database=crecisol_c05;User ID=c06_privacy_mfa_rollback_test;Password=$mfa_rollback_password;SslMode=None;Pooling=False" \
  dotnet run -c Release --project "$ROOT/backend/tests/Crecisol.C06Delegation.FlowTests/Crecisol.C06Delegation.FlowTests.csproj"
assert "SELECT COUNT(*) FROM c06_privacy_review_event" "5" "structural and two actual review events retained separately"
assert "SELECT COUNT(*) FROM c06_privacy_review_provenance" "2" "two proven MFA transitions only"
assert "SELECT COUNT(*) FROM c06_privacy_review_confirmation WHERE consumed_at_utc IS NOT NULL" "2" "no extra consumed confirmation"
reject "UPDATE c06_privacy_review_provenance SET event_id=$EV1" "review proof provenance immutable" 1644
reject "DELETE FROM c06_privacy_review_provenance" "review proof history immutable" 1644
reject "UPDATE c06_privacy_review_confirmation SET consumed_at_utc=NULL,accepted_step=NULL WHERE consumed_at_utc IS NOT NULL" "consumed review proof cannot revive" 1644
reject "DELETE FROM c06_privacy_review_confirmation" "review confirmation history immutable" 1644
if error="$(apply "$proof_review_down" 2>&1)"; then echo "FAIL populated review proof rollback succeeded" >&2; exit 1; fi
[[ "$error" == *"ERROR 1644 "* ]]
assert "SELECT COUNT(*) FROM c06_privacy_review_provenance" "2" "refused reversal preserves real review proof history"
assert "SELECT COUNT(*) FROM c06_privacy_request WHERE disposition_state='pending'" "4" "review leaves all intake dispositions pending"
assert "SELECT COUNT(*) FROM c05_identity_private_resource" "3" "review does not erase records"
sql "DROP USER 'c06_privacy_mfa_test'@'%','c06_privacy_mfa_rollback_test'@'%';"
[[ "$(sql "SHOW GRANTS FOR 'c05_identity_local_runtime'")" == "$before_grants" ]]
echo "PASS C06-11 PRIVACY REVIEW PROOF SQL: actual internal MFA, immutable provenance, no disposition"
source "$ROOT/database/tests/c06_11_privacy_resolution_sources_fixture.sh"

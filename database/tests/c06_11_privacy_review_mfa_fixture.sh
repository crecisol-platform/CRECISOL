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

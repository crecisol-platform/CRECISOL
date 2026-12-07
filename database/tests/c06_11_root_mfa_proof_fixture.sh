#!/usr/bin/env bash
# Isolated real TOTP over synthetic seeds encrypted using the C05 envelope.
# No live keys, customer data, root writes, routes or operational privileges.
[[ "${C06_ROOT_MFA_PROOF_TESTS:-0}" == 1 ]]
apply "$ROOT/database/migrations/038_c06_root_governance_sources.sql"
apply "$ROOT/database/migrations/039_c06_root_policy_revision.sql"
up="$ROOT/database/migrations/040_c06_root_mfa_evidence.sql"
down="$ROOT/database/migrations/040_c06_root_mfa_evidence.down.sql"
apply "$up"
assert "SELECT (SELECT COUNT(*) FROM c06_root_mfa_challenge)+(SELECT COUNT(*) FROM c06_root_mfa_proof)" "0" "root MFA starts empty"
apply "$down"
assert "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='crecisol_c05' AND table_name IN('c06_root_mfa_challenge','c06_root_mfa_proof')" "0" "empty root MFA migration reversible"
apply "$up"
terminal="${C06_ROOT_TERMINAL_TESTS:-0}"
[[ "$terminal" == 0 || "$terminal" == 1 ]]
if [[ "$terminal" == 1 ]]; then
 apply "$ROOT/database/migrations/025_c06_delegation_confirmation.sql"
 apply "$ROOT/database/migrations/034_c06_owner_authority_sources.sql"
 terminal_up="$ROOT/database/migrations/041_c06_root_governance_event.sql"
 terminal_down="$ROOT/database/migrations/041_c06_root_governance_event.down.sql"
 apply "$terminal_up"
 assert "SELECT COUNT(*) FROM c06_root_governance_event" "0" "root terminal history starts empty"
 apply "$terminal_down"
 assert "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='crecisol_c05' AND table_name='c06_root_governance_event'" "0" "empty terminal migration reversible"
 apply "$terminal_up"
 request_up="$ROOT/database/migrations/053_c06_root_approved_request.sql"
 request_down="$ROOT/database/migrations/053_c06_root_approved_request.down.sql"
 apply "$request_up"
 assert "SELECT COUNT(*) FROM c06_root_approved_request" "0" "root approved requests start empty"
 approved_trigger_count="SELECT COUNT(*) FROM information_schema.triggers WHERE trigger_schema='crecisol_c05' AND trigger_name IN('trg_c06_rar_insert','trg_c06_rar_no_update','trg_c06_rar_no_delete','trg_c06_rac_insert','trg_c06_rac_no_update','trg_c06_rac_no_delete','trg_c06_rmc_approved','trg_c06_rmp_approved','trg_c06_rge_approved')"
 assert "$approved_trigger_count" "9" "approved request exact trigger inventory"
 apply "$request_down"
 assert "$approved_trigger_count" "0" "approved request rollback removes every added trigger"
 apply "$request_up"
 assert "$approved_trigger_count" "9" "approved request reapplication restores every added trigger"
fi
O1="UNHEX(REPEAT('a1',16))"; O2="UNHEX(REPEAT('a2',16))"
F1="UNHEX(REPEAT('b1',16))"; F2="UNHEX(REPEAT('b2',16))"
M1="UNHEX(REPEAT('c1',16))"; M2="UNHEX(REPEAT('c2',16))"
S1="UNHEX(REPEAT('c7',16))"; S2="UNHEX(REPEAT('c8',16))"
# Independently generated AES-GCM nonce||tag||ciphertext with synthetic key 0x22.
E1="UNHEX('0101010101010101010101011bdb905bd387221e3c775dc86012c6add93dda824eb6e099d6a8ac801cc84f3d9e62c082')"
E2="UNHEX('020202020202020202020202a5cbe7981dff8638b9afd40e0021a10e74dcff13689fedb4ab4f494b73a292104bdf18f8')"
readarray -t hashes < <(python3 - <<'PY'
import hashlib,hmac
for n in (1,2):
 print(hmac.new(bytes([0x11])*32,b"CRECISOL/C06/root-factor/v1\0"+bytes([n])*20,hashlib.sha256).hexdigest())
for ch in ("A","B"):
 print(hmac.new(bytes([0x33])*32,("C05/platform-session:"+ch*64).encode(),hashlib.sha256).hexdigest())
PY
)
[[ "${#hashes[@]}" == 4 ]]
sql "INSERT INTO c06_root_policy_revision VALUES
 ($T,1,UNHEX(REPEAT('90',16)),1,1,1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 1 HOUR),
 ($U,1,UNHEX(REPEAT('90',16)),1,1,1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 1 HOUR);
 INSERT INTO c05_platform_operator(operator_id,login_hmac,conflict_login_hmac,password_phc,protected_seed,active,security_revision,protected_contact,contact_changed_at_utc,recovery_pending) VALUES
 ($O1,UNHEX(REPEAT('a1',32)),UNHEX(REPEAT('a4',32)),'synthetic',$E1,1,1,X'b1',$PAST,0),
 ($O2,UNHEX(REPEAT('a2',32)),UNHEX(REPEAT('a5',32)),'synthetic',$E2,1,1,X'b2',$PAST,0);
 INSERT INTO c05_platform_identity_audit(audit_id,operator_id,action_code,allowed,created_at_utc) VALUES
 ($M1,$O1,'platform/mailbox/confirm',1,UTC_TIMESTAMP(6)),($M2,$O2,'platform/mailbox/confirm',1,UTC_TIMESTAMP(6));
 INSERT INTO c06_root_factor_identity VALUES
 ($F1,$O1,UNHEX('${hashes[0]}'),UTC_TIMESTAMP(6),NULL),($F2,$O2,UNHEX('${hashes[1]}'),UTC_TIMESTAMP(6),NULL);
 INSERT INTO c06_root_actor_binding VALUES
 ($F1,1,$O1,1,UNHEX(SHA2($E1,256)),UNHEX(SHA2(X'b1',256)),$M1,UNHEX(REPEAT('d1',16)),UTC_TIMESTAMP(6),NULL),
 ($F2,1,$O2,1,UNHEX(SHA2($E2,256)),UNHEX(SHA2(X'b2',256)),$M2,UNHEX(REPEAT('d2',16)),UTC_TIMESTAMP(6),NULL);
 INSERT INTO c06_root_governance_authority VALUES
 ($T,UNHEX(REPEAT('e1',16)),UNHEX(REPEAT('f1',16)),$O1,1,$F1,1,$A,$MA,$BR,$RES,$ACTION,1,1,1,1,0,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 10 MINUTE,UTC_TIMESTAMP(6),1,NULL),
 ($T,UNHEX(REPEAT('e2',16)),UNHEX(REPEAT('f2',16)),$O2,1,$F2,1,$A,$MA,$BR,$RES,$ACTION,1,2,1,1,0,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 10 MINUTE,UTC_TIMESTAMP(6),1,NULL),
 ($U,UNHEX(REPEAT('e1',16)),UNHEX(REPEAT('f1',16)),$O1,1,$F1,1,$C,$MC,$BR,$RES,$ACTION,1,1,1,1,0,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 10 MINUTE,UTC_TIMESTAMP(6),1,NULL);
 INSERT INTO c05_platform_session(token_hmac,operator_id,security_revision,mfa_at_utc,expires_at_utc,last_seen_at_utc,session_id,created_at_utc,auth_method)
 VALUES(UNHEX('${hashes[2]}'),$O1,1,$PAST,$END,UTC_TIMESTAMP(6),$S1,$PAST,'TOTP'),
 (UNHEX('${hashes[3]}'),$O2,1,$PAST,$END,UTC_TIMESTAMP(6),$S2,$PAST,'TOTP');"
if [[ "$terminal" == 1 ]]; then
 sql "INSERT INTO c06_delegation_lab_entitlement VALUES($T,1,1,$PAST,$END);
 INSERT INTO c05_identity_resource_grant VALUES($T,$G1,$A,$BR,NULL,2,'RESOURCE_READ',$A,$PAST,$END,NULL,1);
 INSERT INTO c06_root_governance_authority VALUES
 ($T,UNHEX(REPEAT('e3',16)),UNHEX(REPEAT('f3',16)),$O1,1,$F1,1,$A,$MA,$BR,$RES,$ACTION,2,1,1,0,0,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 10 MINUTE,UTC_TIMESTAMP(6),1,NULL),
 ($T,UNHEX(REPEAT('e4',16)),UNHEX(REPEAT('f4',16)),$O2,1,$F2,1,$A,$MA,$BR,$RES,$ACTION,2,2,1,0,0,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 10 MINUTE,UTC_TIMESTAMP(6),1,NULL);
 SET @recorded=UTC_TIMESTAMP(6);
 INSERT INTO c06_root_approved_request VALUES
 (UNHEX(REPEAT('66',16)),$T,UNHEX(REPEAT('68',16)),UNHEX(REPEAT('77',16)),1,1,$A,$MA,$BR,$RES,$ACTION,0,
  1,1,1,1,1,$G1,1,$B,1,0,NULL,@recorded+INTERVAL 5 MINUTE,NULL,@recorded,@recorded+INTERVAL 4 MINUTE),
 (UNHEX(REPEAT('6a',16)),$T,UNHEX(REPEAT('6b',16)),UNHEX(REPEAT('78',16)),1,1,$A,$MA,$BR,$RES,$ACTION,0,
  1,1,1,1,1,$G1,1,$B,1,0,NULL,@recorded+INTERVAL 5 MINUTE,NULL,@recorded,@recorded+INTERVAL 4 MINUTE);
 INSERT INTO c06_root_approved_request_cancellation VALUES
 ($T,UNHEX(REPEAT('6a',16)),UNHEX(REPEAT('6c',16)),UTC_TIMESTAMP(6));"
fi
password="$(openssl rand -hex 24)"
sql "CREATE USER 'c06_root_mfa_test'@'%' IDENTIFIED BY '$password';
 GRANT SELECT(tenant_id) ON crecisol_c05.c04_tenant_catalog TO 'c06_root_mfa_test'@'%';
 GRANT SELECT ON crecisol_c05.c06_root_policy_revision TO 'c06_root_mfa_test'@'%';
 GRANT SELECT ON crecisol_c05.c06_root_factor_identity TO 'c06_root_mfa_test'@'%';
 GRANT SELECT ON crecisol_c05.c06_root_actor_binding TO 'c06_root_mfa_test'@'%';
 GRANT SELECT ON crecisol_c05.c06_root_governance_authority TO 'c06_root_mfa_test'@'%';
 GRANT SELECT(operator_id,active,recovery_pending,security_revision,protected_seed,protected_contact,contact_changed_at_utc,conflict_login_hmac,last_totp_step),
       UPDATE(last_totp_step) ON crecisol_c05.c05_platform_operator TO 'c06_root_mfa_test'@'%';
 GRANT SELECT(token_hmac,operator_id,security_revision,mfa_at_utc,expires_at_utc,last_seen_at_utc,revoked_at_utc,session_id,created_at_utc,auth_method)
       ON crecisol_c05.c05_platform_session TO 'c06_root_mfa_test'@'%';
 GRANT SELECT ON crecisol_c05.c05_session_idle_policy TO 'c06_root_mfa_test'@'%';
 GRANT SELECT ON crecisol_c05.c05_totp_sha1_policy TO 'c06_root_mfa_test'@'%';
 GRANT SELECT(audit_id,operator_id,action_code,allowed,created_at_utc) ON crecisol_c05.c05_platform_identity_audit TO 'c06_root_mfa_test'@'%';
 GRANT SELECT(tenant_id,membership_id,account_id) ON crecisol_c05.c05_identity_membership TO 'c06_root_mfa_test'@'%';
 GRANT SELECT(account_id,login_lookup_hmac) ON crecisol_c05.c05_identity_account TO 'c06_root_mfa_test'@'%';
 GRANT SELECT(tenant_id,branch_id,resource_id,owner_account_id) ON crecisol_c05.c05_identity_private_resource TO 'c06_root_mfa_test'@'%';
 GRANT SELECT,INSERT,UPDATE ON crecisol_c05.c05_platform_attempt_quota TO 'c06_root_mfa_test'@'%';
 GRANT SELECT,INSERT ON crecisol_c05.c06_root_mfa_challenge TO 'c06_root_mfa_test'@'%';
 GRANT SELECT,INSERT ON crecisol_c05.c06_root_mfa_proof TO 'c06_root_mfa_test'@'%';"
if [[ "$terminal" == 1 ]]; then
 sql "GRANT SELECT(catalog_revision,lifecycle_state) ON crecisol_c05.c04_tenant_catalog TO 'c06_root_mfa_test'@'%';
 GRANT SELECT(approval_revision,membership_state,role_code,granted_at_utc,expires_at_utc) ON crecisol_c05.c05_identity_membership TO 'c06_root_mfa_test'@'%';
 GRANT SELECT(security_revision,account_state,mailbox_verified_at_utc) ON crecisol_c05.c05_identity_account TO 'c06_root_mfa_test'@'%';
 GRANT SELECT(resource_state) ON crecisol_c05.c05_identity_private_resource TO 'c06_root_mfa_test'@'%';
 GRANT SELECT(tenant_id,branch_id,active) ON crecisol_c05.c05_identity_branch TO 'c06_root_mfa_test'@'%';
 GRANT SELECT ON crecisol_c05.c06_delegation_ceiling TO 'c06_root_mfa_test'@'%';
 GRANT SELECT ON crecisol_c05.c06_delegation_lab_entitlement TO 'c06_root_mfa_test'@'%';
 GRANT SELECT(tenant_id,grant_id,account_id,branch_id,resource_id,grant_revision,permission_code,scope_kind,granted_at_utc,expires_at_utc,revoked_at_utc) ON crecisol_c05.c05_identity_resource_grant TO 'c06_root_mfa_test'@'%';
 GRANT SELECT ON crecisol_c05.c06_owner_root_ceiling TO 'c06_root_mfa_test'@'%';
 GRANT SELECT,INSERT ON crecisol_c05.c06_root_governance_event TO 'c06_root_mfa_test'@'%';
 GRANT SELECT ON crecisol_c05.c06_root_approved_request TO 'c06_root_mfa_test'@'%';
 GRANT SELECT ON crecisol_c05.c06_root_approved_request_cancellation TO 'c06_root_mfa_test'@'%';"
fi
port="$(docker port "$NAME" 3306/tcp | sed -n 's/^127\.0\.0\.1://p')"
[[ "$port" =~ ^[0-9]+$ && "$port" != 3306 ]]
run_mfa(){
 C06_ROOT_MFA_PROOF_PHASE="$1" \
 C06_ROOT_MFA_PROOF_DSN="Server=127.0.0.1;Port=$port;Database=crecisol_c05;User ID=c06_root_mfa_test;Password=$password;SslMode=None;Pooling=False" \
 dotnet run -c Release --project "$ROOT/backend/tests/Crecisol.C06Delegation.MySqlTests/Crecisol.C06Delegation.MySqlTests.csproj"
}
# Fail closed at the dedicated entry point, even if a phase is misspelled.
# No database connection or mutation is allowed before the phase check.
if error="$(run_mfa invalid-phase 2>&1)"; then
 echo "FAIL unknown root MFA fixture phase was accepted" >&2; exit 1
fi
[[ "$error" == *"Unknown root MFA fixture phase."* && "$error" != *"Disposable test DSN required."* ]] ||
 { echo "FAIL unknown root MFA phase reached the wrong fixture" >&2; exit 1; }
echo "PASS C06-11 D unknown root MFA phase denied before database dispatch"
# Structural SQL oracle: the real proposal and exact ratifier challenge were
# prepared by .NET. Only this disposable root fixture simulates the second
# counter/proof, then applies an optional invalidation BEFORE the terminal
# event. All statements are explicitly rolled back, including the positive
# control; these are not additional cryptographic MFA proofs.
root_terminal_sql(){
 cat <<SQL
SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
START TRANSACTION;
${2:-}
SET @proof_now=UTC_TIMESTAMP(6);
SET @proof_step=TIMESTAMPDIFF(SECOND,'1970-01-01 00:00:00',@proof_now) DIV 30;
UPDATE c05_platform_operator SET last_totp_step=@proof_step WHERE operator_id=$O2;
INSERT INTO c06_root_mfa_proof(tenant_id,request_id,stage_code,proof_id,operator_id,
 accepted_step,consumed_at_utc,session_authenticated_at_utc,session_expires_at_utc)
 SELECT c.tenant_id,c.request_id,c.stage_code,c.challenge_id,c.operator_id,
 @proof_step,@proof_now,s.created_at_utc,s.expires_at_utc
 FROM c06_root_mfa_challenge c JOIN c05_platform_session s ON s.session_id=c.session_id
 WHERE c.tenant_id=$T AND c.request_id=UNHEX(REPEAT('66',16)) AND c.stage_code=2;
${1:-}
INSERT INTO c06_root_governance_event(tenant_id,request_id,root_approval_ref,command_code,root_revision,
 policy_revision,proposal_proof_id,ratification_proof_id,owner_account_id,owner_membership_id,
 branch_id,resource_id,action_id,account_revision,membership_revision,entitlement_revision,ceiling_revision,
 catalog_revision,source_grant_id,source_revision,resource_owner_account_id,may_assign,may_revoke,
 root_valid_from_utc,root_valid_until_utc,root_recorded_at_utc,recorded_at_utc)
 SELECT c.tenant_id,c.request_id,c.root_reference,c.command_code,1,c.policy_revision,
 pp.proof_id,rp.proof_id,$A,$MA,$BR,$RES,$ACTION,1,1,1,1,1,$G1,1,$B,1,0,
 @proof_now,c.deadline_utc+INTERVAL 1 MINUTE,@proof_now,@proof_now
 FROM c06_root_mfa_challenge c
 JOIN c06_root_mfa_proof pp ON pp.tenant_id=c.tenant_id AND pp.request_id=c.request_id AND pp.stage_code=1
 JOIN c06_root_mfa_proof rp ON rp.tenant_id=c.tenant_id AND rp.request_id=c.request_id AND rp.stage_code=2
 WHERE c.tenant_id=$T AND c.request_id=UNHEX(REPEAT('66',16)) AND c.stage_code=2;
SELECT CONCAT((SELECT COUNT(*) FROM c06_root_governance_event),':',(SELECT COUNT(*) FROM c06_owner_root_ceiling),':',
 (SELECT COUNT(*) FROM c06_root_mfa_proof WHERE stage_code=2));
ROLLBACK;
SQL
}
assert_root_terminal_rollback(){
 assert "SELECT CONCAT((SELECT COUNT(*) FROM c06_root_governance_event),':',(SELECT COUNT(*) FROM c06_owner_root_ceiling),':',(SELECT COUNT(*) FROM c06_root_mfa_proof WHERE stage_code=2))" "0:0:0" "SQL terminal oracle rolls back event root and ratifier proof"
 assert "SELECT COUNT(*) FROM c05_platform_operator WHERE operator_id=$O2 AND last_totp_step IS NULL" "1" "SQL terminal oracle rolls back ratifier counter"
}
reject_root_terminal(){
 local error
 if error="$(sql "$(root_terminal_sql "$1")" 2>&1)"; then
   echo "FAIL SQL terminal oracle unexpectedly permitted: $2" >&2; exit 1
 fi
 [[ "$error" == *"ERROR 1644 "* && "$error" == *"C06 root terminal evidence denied"* ]] ||
   { echo "FAIL SQL terminal oracle wrong rejection: $2" >&2; exit 1; }
 echo "PASS C06-11 SQL terminal stale source denied: $2"
 assert_root_terminal_rollback
}
if [[ "$terminal" == 1 ]]; then
 run_mfa terminal-prepare
 assert "$(root_terminal_sql)" "1:1:1" "SQL terminal oracle positive control before rollback"
 assert_root_terminal_rollback
 # Exact approval must also hold for a direct SQL event or proof.
 bad_sql="$(root_terminal_sql)"
 bad_sql="${bad_sql/c.deadline_utc+INTERVAL 1 MINUTE/c.deadline_utc+INTERVAL 2 MINUTE}"
 if error="$(sql "$bad_sql" 2>&1)"; then
   echo "FAIL terminal bypassed approved root expiry" >&2; exit 1
 fi
 [[ "$error" == *"ERROR 1644 "* && "$error" == *"C06 root approved request required"* ]]
 assert_root_terminal_rollback
 echo "PASS C06-11 SQL approved root terms enforced"
 # Pass the statement as data, not a Bash pattern-replacement literal:
 # quotes around hexadecimal IDs must survive shell expansion.
 cancel_statement="INSERT INTO c06_root_approved_request_cancellation VALUES($T,UNHEX(REPEAT('66',16)),UNHEX(REPEAT('6e',16)),UTC_TIMESTAMP(6)); SELECT 'C06 cancellation inserted';"
 for stage in before-proof before-event; do
   if [[ "$stage" == before-proof ]]; then
     cancel_sql="$(root_terminal_sql "" "$cancel_statement")"
   else
     cancel_sql="$(root_terminal_sql "$cancel_statement")"
   fi
   [[ "$cancel_sql" == *"$cancel_statement"* ]] || { echo "FAIL cancellation SQL lost literal quotes" >&2; exit 1; }
   if error="$(sql "$cancel_sql" 2>&1)"; then
     echo "FAIL terminal bypassed approved request cancellation ($stage)" >&2; exit 1
   fi
   if [[ "$error" != *"C06 cancellation inserted"* || "$error" != *"ERROR 1644 "* || "$error" != *"C06 root approved request required"* ]]; then
     printf 'FAIL SQL cancellation probe (%s): expected successful cancellation followed by exact approval denial; code=%s\n' "$stage" "$(printf '%s' "$error" | grep -oE 'ERROR [0-9]+' | head -n 1 || true)" >&2
     exit 1
   fi
   assert_root_terminal_rollback
   assert "SELECT COUNT(*) FROM c06_root_approved_request_cancellation" "1" "cancellation probe rollback ($stage)"
   echo "PASS C06-11 SQL approved request cancellation enforced ($stage)"
 done
 reject_root_terminal "UPDATE c06_root_factor_identity SET retired_at_utc=UTC_TIMESTAMP(6) WHERE factor_id=$F1;" "retired proposer factor after proof"
 reject_root_terminal "UPDATE c06_root_actor_binding SET withdrawn_at_utc=UTC_TIMESTAMP(6) WHERE factor_id=$F2 AND factor_revision=1;" "withdrawn ratifier binding after proof"
 reject_root_terminal "UPDATE c05_platform_session SET revoked_at_utc=UTC_TIMESTAMP(6) WHERE session_id=$S2;" "revoked ratifier session after proof"
 reject_root_terminal "UPDATE c05_platform_operator SET conflict_login_hmac=UNHEX(REPEAT('32',32)) WHERE operator_id=$O2;" "ratifier conflicts with resource owner after proof"
 run_mfa terminal-issue
 assert "SELECT COUNT(*) FROM c06_owner_root_ceiling WHERE tenant_id=$T AND revision=1 AND revoked_at_utc IS NULL" "1" "terminal issue applied exact root"
 assert "SELECT COUNT(*) FROM c06_root_governance_event WHERE tenant_id=$T AND command_code=1 AND root_revision=1" "1" "terminal issue event preserved"
 sql "UPDATE c05_identity_resource_grant SET revoked_at_utc=UTC_TIMESTAMP(6) WHERE tenant_id=$T AND grant_id=$G1;
 SET @recorded=UTC_TIMESTAMP(6);
 INSERT INTO c06_root_approved_request
 SELECT UNHEX(REPEAT('69',16)),tenant_id,UNHEX(REPEAT('6d',16)),root_approval_ref,2,1,
  owner_account_id,owner_membership_id,branch_id,resource_id,action_id,1,
  account_revision,membership_revision,entitlement_revision,ceiling_revision,NULL,
  source_grant_id,source_revision,resource_owner_account_id,may_assign,may_revoke,
  valid_from_utc,valid_until_utc,recorded_at_utc,@recorded,@recorded+INTERVAL 4 MINUTE
 FROM c06_owner_root_ceiling WHERE tenant_id=$T AND root_approval_ref=UNHEX(REPEAT('77',16));"
 run_mfa terminal-withdraw
 assert "SELECT COUNT(*) FROM c06_owner_root_ceiling WHERE tenant_id=$T AND revision=2 AND revoked_at_utc IS NOT NULL" "1" "terminal withdrawal applied despite revoked source"
 assert "SELECT COUNT(*) FROM c06_root_governance_event WHERE tenant_id=$T" "2" "immutable issue and withdrawal events preserved"
 assert "SELECT COUNT(*) FROM c06_root_mfa_proof WHERE stage_code=2" "2" "each terminal event has one real ratifier proof"
 assert "SELECT COUNT(*) FROM c06_owner_root_ceiling WHERE tenant_id=$U" "0" "terminal operations cannot affect colliding tenant"
 reject "UPDATE c06_root_governance_event SET root_revision=1" "terminal event immutable" 1644
 reject "DELETE FROM c06_root_governance_event" "terminal event cannot be erased" 1644
 reject "UPDATE c06_root_approved_request SET policy_revision=2" "approved root intent immutable" 1644
 reject "DELETE FROM c06_root_approved_request_cancellation" "approved root cancellation immutable" 1644
 for stmt in "UPDATE c06_owner_root_ceiling SET revision=2" "DELETE FROM c06_owner_root_ceiling" "UPDATE c06_root_governance_event SET root_revision=1" "DELETE FROM c06_root_governance_event" "UPDATE c06_root_approved_request SET deadline_utc=UTC_TIMESTAMP(6)" "DELETE FROM c06_root_approved_request" "INSERT INTO c06_root_approved_request_cancellation SELECT tenant_id,request_id,approval_ref,UTC_TIMESTAMP(6) FROM c06_root_approved_request LIMIT 1"; do
   if error="$(docker exec -e "MYSQL_PWD=$password" "$NAME" mysql --protocol=TCP -h127.0.0.1 -uc06_root_mfa_test -N -B -D crecisol_c05 -e "$stmt" 2>&1)"; then
     echo "FAIL root terminal fixture exceeded privilege" >&2; exit 1
   fi
   [[ "$error" == *"ERROR 1142 "* || "$error" == *"ERROR 1143 "* ]]
   echo "PASS C06-11 root terminal direct mutation privilege denied"
 done
 if error="$(apply "$terminal_down" 2>&1)"; then echo "FAIL root terminal populated history dropped" >&2; exit 1; fi
 [[ "$error" == *"ERROR 1644 "* && "$error" == *"C06 root terminal history not empty; preserve evidence"* ]]
 assert "SELECT COUNT(*) FROM c06_root_governance_event" "2" "populated terminal rollback preserves history"
 assert "SELECT COUNT(*) FROM c06_delegation_grant" "0" "terminal root creates no private grant"
 if error="$(apply "$request_down" 2>&1)"; then echo "FAIL approved root request history dropped" >&2; exit 1; fi
 [[ "$error" == *"ERROR 1644 "* && "$error" == *"C06 root approved request history not empty; preserve evidence"* ]]
 assert "SELECT COUNT(*) FROM c06_root_approved_request" "3" "approved root request history preserved"
 assert "SELECT COUNT(*) FROM c06_root_approved_request_cancellation" "1" "cancelled root request history preserved"
 sql "DROP USER 'c06_root_mfa_test'@'%'"
 [[ "$(sql "SHOW GRANTS FOR 'c05_identity_local_runtime'")" == "$before_grants" ]]
 echo "PASS C06-11 ROOT TERMINAL FIXTURE; real TOTP issue and withdrawal, immutable terminal event"
 return 0
fi
run_mfa consume
assert "SELECT COUNT(*) FROM c06_root_mfa_challenge" "4" "exact prepared proposal, same and cross-tenant replay requests and ratifier"
assert "SELECT COUNT(*) FROM c06_root_mfa_proof" "1" "only committed proposal proof persists"
assert "SELECT COUNT(DISTINCT bucket_hmac) FROM c05_platform_attempt_quota WHERE attempts>0" "2" "independent operator quotas persist despite rollback"
# Test the SQL boundary independently from the .NET guard. This is a
# structural fixture, not cryptographic evidence: simulate the counter update
# inside an explicitly rolled-back transaction, never persist a proof.
root_ratification_sql(){
 cat <<SQL
START TRANSACTION;
SET @proof_now=UTC_TIMESTAMP(6);
SET @proof_step=TIMESTAMPDIFF(SECOND,'1970-01-01 00:00:00',@proof_now) DIV 30;
UPDATE c05_platform_operator SET last_totp_step=@proof_step WHERE operator_id=$O2;
INSERT INTO c06_root_mfa_proof(tenant_id,request_id,stage_code,proof_id,operator_id,
 accepted_step,consumed_at_utc,session_authenticated_at_utc,session_expires_at_utc)
 SELECT c.tenant_id,c.request_id,c.stage_code,c.challenge_id,c.operator_id,
 @proof_step,@proof_now,s.created_at_utc,s.expires_at_utc
 FROM c06_root_mfa_challenge c JOIN c05_platform_session s ON s.session_id=c.session_id
 WHERE c.tenant_id=$T AND c.request_id=UNHEX(REPEAT('66',16)) AND c.stage_code=2;
SELECT COUNT(*) FROM c06_root_mfa_proof WHERE tenant_id=$T AND stage_code=2;
ROLLBACK;
SQL
}
assert_root_ratification_rollback(){
 assert "SELECT COUNT(*) FROM c06_root_mfa_proof WHERE stage_code=2" "0" "SQL oracle leaves ratifier proof absent"
 assert "SELECT COUNT(*) FROM c05_platform_operator WHERE operator_id=$O2 AND last_totp_step IS NULL" "1" "SQL oracle leaves ratifier counter unchanged"
}
reject_root_ratification(){
 local error
 if error="$(sql "$(root_ratification_sql)" 2>&1)"; then
   echo "FAIL SQL root ratification unexpectedly permitted: $1" >&2; exit 1
 fi
 [[ "$error" == *"ERROR 1644 "* && "$error" == *"C06 root ratification independence denied"* ]] ||
   { echo "FAIL SQL root ratification wrong rejection: $1" >&2; exit 1; }
 echo "PASS C06-11 SQL root ratification independence denied: $1"
 assert_root_ratification_rollback
}
assert "$(root_ratification_sql)" "1" "SQL ratification oracle positive control before rollback"
assert_root_ratification_rollback
# Synthetic canonical-login conflict introduced AFTER both distinct operator
# records and the ratifier challenge exist; restore before the withdrawal test.
sql "UPDATE c05_platform_operator SET conflict_login_hmac=UNHEX(REPEAT('a4',32)) WHERE operator_id=$O2;"
run_mfa identity-conflict
reject_root_ratification "shared canonical login after preparation"
sql "UPDATE c05_platform_operator SET conflict_login_hmac=UNHEX(REPEAT('a5',32)) WHERE operator_id=$O2;"
# Invalidation after challenge preparation, independently of the other actor.
sql "UPDATE c06_root_governance_authority SET revision=2,withdrawn_at_utc=UTC_TIMESTAMP(6) WHERE tenant_id=$T AND authority_id=UNHEX(REPEAT('e1',16));"
run_mfa proposer-withdrawn
reject_root_ratification "withdrawn proposer after preparation"
sql "UPDATE c05_platform_session SET revoked_at_utc=UTC_TIMESTAMP(6) WHERE session_id=$S2;"
run_mfa revoked
reject "UPDATE c06_root_mfa_challenge SET intent_digest=UNHEX(REPEAT('ab',32))" "challenge history immutable" 1644
reject "DELETE FROM c06_root_mfa_challenge" "challenge history cannot be erased" 1644
reject "UPDATE c06_root_mfa_proof SET accepted_step=accepted_step+1" "proof history immutable" 1644
reject "DELETE FROM c06_root_mfa_proof" "proof history cannot be erased" 1644
mfa_runtime(){ docker exec -e "MYSQL_PWD=$password" "$NAME" mysql --protocol=TCP -h127.0.0.1 -uc06_root_mfa_test -N -B -D crecisol_c05 -e "$1"; }
for stmt in "SELECT password_phc FROM c05_platform_operator LIMIT 1" "SELECT display_reference FROM c05_identity_private_resource LIMIT 1" "UPDATE c05_platform_session SET revoked_at_utc=UTC_TIMESTAMP(6)" "UPDATE c06_root_governance_authority SET revision=2" "DELETE FROM c06_root_mfa_proof"; do
 if error="$(mfa_runtime "$stmt" 2>&1)"; then echo "FAIL root proof fixture exceeded privilege" >&2; exit 1; fi
 [[ "$error" == *"ERROR 1142 "* || "$error" == *"ERROR 1143 "* ]]
 echo "PASS C06-11 root proof writer privilege denied"
done
sql "DROP USER 'c06_root_mfa_test'@'%'"
[[ "$(sql "SHOW GRANTS FOR 'c05_identity_local_runtime'")" == "$before_grants" ]]
assert "SELECT COUNT(*) FROM c06_delegation_grant" "0" "root proof creates no private grant"
if error="$(apply "$down" 2>&1)"; then echo "FAIL root MFA populated history dropped" >&2; exit 1; fi
[[ "$error" == *"ERROR 1644 "* ]]
assert "SELECT (SELECT COUNT(*) FROM c06_root_mfa_challenge)+(SELECT COUNT(*) FROM c06_root_mfa_proof)" "5" "populated rollback preserves root MFA history"
echo "PASS C06-11 ROOT MFA FIXTURE; real TOTP and counter rollback, no terminal root writer"

#!/usr/bin/env bash
# Sourced only by the isolated MySQL 8.4 fixture. Synthetic provenance is
# NOT cryptographic TOTP or mailbox proof and no writer is enabled.
[[ "${C06_ROOT_GOVERNANCE_SOURCE_TESTS:-0}" == 1 ]]
root_up="$ROOT/database/migrations/038_c06_root_governance_sources.sql"
root_down="$ROOT/database/migrations/038_c06_root_governance_sources.down.sql"
apply "$root_up"
total_sources="SELECT (SELECT COUNT(*) FROM c06_root_factor_identity)+(SELECT COUNT(*) FROM c06_root_actor_binding)+(SELECT COUNT(*) FROM c06_root_governance_authority)"
assert "$total_sources" "0" "root governance sources begin empty"
apply "$root_down"
assert "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='crecisol_c05' AND table_name IN('c06_root_factor_identity','c06_root_actor_binding','c06_root_governance_authority')" "0" "empty root sources reversible"
apply "$root_up"
# Separate combined 038/039 mode; the ordinary 038 fixture stays independent.
if [[ "${C06_ROOT_GOVERNANCE_POLICY_BOUND_TESTS:-0}" == 1 ]]; then
 apply "$ROOT/database/migrations/039_c06_root_policy_revision.sql"
 sql "INSERT INTO c06_root_policy_revision VALUES($T,1,UNHEX(REPEAT('90',16)),1,1,1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 1 HOUR);"
fi
O1="UNHEX(REPEAT('a1',16))"; O2="UNHEX(REPEAT('a2',16))"; O3="UNHEX(REPEAT('a3',16))"
F1="UNHEX(REPEAT('b1',16))"; F2="UNHEX(REPEAT('b2',16))"; F3="UNHEX(REPEAT('b3',16))"
M1="UNHEX(REPEAT('c1',16))"; M2="UNHEX(REPEAT('c2',16))"; BADM="UNHEX(REPEAT('c3',16))"
DENIED_MAIL="UNHEX(REPEAT('c4',16))"; REQUEST_MAIL="UNHEX(REPEAT('c5',16))"
OLD_MAIL="UNHEX(REPEAT('c6',16))"; MISSING_MAIL="UNHEX(REPEAT('c7',16))"
REG1="UNHEX(REPEAT('d1',16))"; REG2="UNHEX(REPEAT('d2',16))"; REG3="UNHEX(REPEAT('d3',16))"
AUTH1="UNHEX(REPEAT('e1',16))"; AUTH2="UNHEX(REPEAT('e2',16))"; AUTH3="UNHEX(REPEAT('e3',16))"
REF1="UNHEX(REPEAT('f1',16))"; REF2="UNHEX(REPEAT('f2',16))"; REF3="UNHEX(REPEAT('f3',16))"
AUTH4="UNHEX(REPEAT('e4',16))"; AUTH5="UNHEX(REPEAT('e5',16))"; AUTH6="UNHEX(REPEAT('e6',16))"
REF4="UNHEX(REPEAT('f4',16))"; REF5="UNHEX(REPEAT('f5',16))"; REF6="UNHEX(REPEAT('f6',16))"
NOW="UTC_TIMESTAMP(6)"
sql "INSERT INTO c05_platform_operator(operator_id,login_hmac,conflict_login_hmac,password_phc,protected_seed,active,security_revision,protected_contact,contact_changed_at_utc,recovery_pending) VALUES
 ($O1,UNHEX(REPEAT('a1',32)),UNHEX(REPEAT('a4',32)),'synthetic',X'a1',1,1,X'b1',$PAST,0),
 ($O2,UNHEX(REPEAT('a2',32)),UNHEX(REPEAT('34',32)),'synthetic',X'a2',1,1,X'b2',$PAST,0),
 ($O3,UNHEX(REPEAT('a3',32)),UNHEX(REPEAT('31',32)),'synthetic',X'a3',1,1,X'b3',$PAST,0);
 INSERT INTO c05_platform_identity_audit(audit_id,operator_id,action_code,allowed,created_at_utc) VALUES
 ($M1,$O1,'platform/mailbox/confirm',1,$NOW),($M2,$O2,'platform/mailbox/confirm',1,$NOW),($BADM,$O3,'platform/mailbox/confirm',1,$NOW),
 ($DENIED_MAIL,$O1,'platform/mailbox/confirm',0,$NOW),
 ($REQUEST_MAIL,$O1,'platform/mailbox/request',1,$NOW),
 ($OLD_MAIL,$O1,'platform/mailbox/confirm',1,UTC_TIMESTAMP(6)-INTERVAL 10 MINUTE);"
# C05 audit rows are append-only. Exercise the candidate INSERT itself against
# genuine synthetic denied/request/old events; an earlier audit UPDATE failing
# with the same SQLSTATE must never count as a root-provenance rejection.
reject_root_binding(){
 local error
 if error="$(sql "$1" 2>&1)"; then
  echo "FAIL C06-11 ROOT BINDING unexpectedly permitted: $2" >&2; exit 1
 fi
 if [[ "$error" != *"ERROR 1644 "* || "$error" != *"C06 root actor provenance denied"* ]]; then
  echo "FAIL C06-11 ROOT BINDING wrong rejection source: $2" >&2; exit 1
 fi
 rejected=$((rejected+1))
 echo "PASS C06-11 ROOT BINDING rejected $2"
}
factor_sql(){
 local digest
 digest="$(python3 - "$3" <<'PY'
import hashlib,hmac,sys
seed=bytes.fromhex(sys.argv[1].strip("'"))*20
print(hmac.new(bytes.fromhex("11")*32,b"CRECISOL/C06/root-factor/v1\0"+seed,hashlib.sha256).hexdigest())
PY
)"
 printf "INSERT INTO c06_root_factor_identity VALUES(%s,%s,UNHEX('%s'),UTC_TIMESTAMP(6),NULL)" "$1" "$2" "$digest"
}
binding_sql(){
 printf "INSERT INTO c06_root_actor_binding VALUES(%s,%s,%s,%s,UNHEX(SHA2(%s,256)),UNHEX(SHA2(%s,256)),%s,%s,UTC_TIMESTAMP(6),NULL)" "$1" "$2" "$3" "$4" "$5" "$6" "$7" "$8"
}
authority_sql(){
 # tenant, authority, approval, operator, account revision, factor, factor revision, owner, member, branch, resource, command, stage, assign, revoke
 printf "INSERT INTO c06_root_governance_authority VALUES(%s,%s,%s,%s,%s,%s,%s,%s,%s,%s,%s,'identity.private.read',%s,%s,1,%s,%s,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 10 MINUTE,UTC_TIMESTAMP(6),1,NULL)" "$@"
}
one_factor="$(factor_sql "$F1" "$O1" "'01'")"
two_factor="$(factor_sql "$F2" "$O2" "'02'")"
one_binding="$(binding_sql "$F1" 1 "$O1" 1 "X'a1'" "X'b1'" "$M1" "$REG1")"
two_binding="$(binding_sql "$F2" 1 "$O2" 1 "X'a2'" "X'b2'" "$M2" "$REG2")"
one_authority="$(authority_sql "$T" "$AUTH1" "$REF1" "$O1" 1 "$F1" 1 "$A" "$MA" "$BR" "$RES" 1 1 1 0)"
two_authority="$(authority_sql "$T" "$AUTH2" "$REF2" "$O2" 1 "$F2" 1 "$A" "$MA" "$BR" "$RES" 1 2 1 0)"
reject "START TRANSACTION; UPDATE c05_platform_operator SET recovery_pending=1 WHERE operator_id=$O1; $one_factor" "recovering operator cannot register factor" 1644
reject "START TRANSACTION; UPDATE c05_platform_operator SET active=0 WHERE operator_id=$O1; $one_factor" "inactive operator cannot register factor" 1644
sql "$one_factor; $two_factor; $(factor_sql "$F3" "$O3" "'03'");"
reject "$(factor_sql "UNHEX(REPEAT('b4',16))" "$O2" "'01'")" "shared factor commitment rejected" 1062
reject "$(binding_sql "$F1" 2 "$O1" 1 "X'a1'" "X'b1'" "$M1" "$REG1")" "binding cannot start at arbitrary factor revision" 1644
reject "$(binding_sql "$F1" 1 "$O1" 2 "X'a1'" "X'b1'" "$M1" "$REG1")" "binding must match current account revision" 1644
reject "$(binding_sql "$F1" 1 "$O1" 1 "X'a2'" "X'b1'" "$M1" "$REG1")" "binding requires exact current encrypted seed" 1644
reject "$(binding_sql "$F1" 1 "$O1" 1 "X'a1'" "X'b2'" "$M1" "$REG1")" "binding requires exact current encrypted contact" 1644
reject "$(binding_sql "$F1" 1 "$O1" 1 "X'a1'" "X'b1'" "$M2" "$REG1")" "foreign mailbox proof rejected" 1644
reject_root_binding "$(binding_sql "$F1" 1 "$O1" 1 "X'a1'" "X'b1'" "$DENIED_MAIL" "$REG1")" "denied mailbox event is not proof"
reject_root_binding "$(binding_sql "$F1" 1 "$O1" 1 "X'a1'" "X'b1'" "$REQUEST_MAIL" "$REG1")" "mailbox request is not confirmation"
reject_root_binding "$(binding_sql "$F1" 1 "$O1" 1 "X'a1'" "X'b1'" "$OLD_MAIL" "$REG1")" "historical mailbox event predates contact"
reject_root_binding "$(binding_sql "$F1" 1 "$O1" 1 "X'a1'" "X'b1'" "$MISSING_MAIL" "$REG1")" "missing mailbox event denied"
reject "START TRANSACTION; UPDATE c05_platform_operator SET contact_changed_at_utc=UTC_TIMESTAMP(6)+INTERVAL 1 SECOND WHERE operator_id=$O1; $one_binding" "old confirmation cannot bind changed contact" 1644
reject "START TRANSACTION; UPDATE c06_root_factor_identity SET retired_at_utc=UTC_TIMESTAMP(6) WHERE factor_id=$F1; $one_binding" "retired factor cannot register" 1644
assert "SELECT COUNT(*) FROM c06_root_actor_binding" "0" "all rejected bindings leave sources empty"
sql "$one_binding; $two_binding; $(binding_sql "$F3" 1 "$O3" 1 "X'a3'" "X'b3'" "$BADM" "$REG3");"
reject "START TRANSACTION; UPDATE c05_platform_operator SET security_revision=2 WHERE operator_id=$O1; $one_authority" "stale account binding cannot acquire authority" 1644
reject "START TRANSACTION; UPDATE c05_platform_operator SET protected_seed=X'ff' WHERE operator_id=$O1; $one_authority" "changed encrypted factor denied even without revision change" 1644
reject "START TRANSACTION; UPDATE c05_platform_operator SET protected_contact=X'ff' WHERE operator_id=$O1; $one_authority" "changed encrypted mailbox denied" 1644
reject "START TRANSACTION; UPDATE c06_root_actor_binding SET withdrawn_at_utc=UTC_TIMESTAMP(6) WHERE factor_id=$F1; $one_authority" "withdrawn binding cannot acquire authority" 1644
reject "$(authority_sql "$T" "$AUTH3" "$REF3" "$O3" 1 "$F3" 1 "$A" "$MA" "$BR" "$RES" 1 1 1 0)" "cross-plane owner login conflict denied" 1644
reject "$(authority_sql "$T" "$AUTH3" "$REF3" "$O1" 1 "$F1" 1 "$C" "$MA" "$BR" "$RES" 1 1 1 0)" "owner membership mismatch denied" 1644
reject "$(authority_sql "$T" "$AUTH3" "$REF3" "$O1" 1 "$F1" 1 "$A" "$MA" "$BR" "$RES" 2 1 1 0)" "withdrawal authority cannot carry issuance faculties" 3819
reject "$(authority_sql "$T" "$AUTH3" "$REF3" "$O1" 1 "$F1" 1 "$A" "$MA" "$BR" "$RES" 1 3 1 0)" "unrecognized stage denied" 3819
sql "START TRANSACTION; $one_authority; $two_authority; ROLLBACK;"
assert "SELECT COUNT(*) FROM c06_root_governance_authority" "0" "authority issuance rollback"
sql "$one_authority; $two_authority; $(authority_sql "$U" "$AUTH1" "$REF1" "$O1" 1 "$F1" 1 "$C" "$MC" "$BR" "$RES" 1 1 1 0);
 $(authority_sql "$T" "$AUTH4" "$REF4" "$O1" 1 "$F1" 1 "$A" "$MA" "$BR" "$RES" 2 1 0 0);
 $(authority_sql "$T" "$AUTH5" "$REF5" "$O2" 1 "$F2" 1 "$A" "$MA" "$BR" "$RES" 2 2 0 0);"
assert "SELECT COUNT(*) FROM c06_root_governance_authority WHERE command_code=2 AND may_assign=0 AND may_revoke=0" "2" "separate terminal-only authority sources"
assert "SELECT COUNT(*) FROM c06_root_governance_authority WHERE authority_id=$AUTH1" "2" "same reference exact tenant isolation"
run_root_reader(){
 local phase="$1"
 [[ "${C06_ROOT_GOVERNANCE_READER_TESTS:-0}" == 1 ]] || return 0
 local password port
 password="$(openssl rand -hex 24)"
 sql "CREATE USER 'c06_root_reader_test'@'%' IDENTIFIED BY '$password';
  GRANT SELECT ON crecisol_c05.c06_root_factor_identity TO 'c06_root_reader_test'@'%';
  GRANT SELECT ON crecisol_c05.c06_root_actor_binding TO 'c06_root_reader_test'@'%';
  GRANT SELECT ON crecisol_c05.c06_root_governance_authority TO 'c06_root_reader_test'@'%';
  GRANT SELECT(operator_id,active,recovery_pending,security_revision,protected_seed,protected_contact,contact_changed_at_utc,conflict_login_hmac)
    ON crecisol_c05.c05_platform_operator TO 'c06_root_reader_test'@'%';
  GRANT SELECT(audit_id,operator_id,action_code,allowed,created_at_utc)
    ON crecisol_c05.c05_platform_identity_audit TO 'c06_root_reader_test'@'%';
  GRANT SELECT(tenant_id,membership_id,account_id) ON crecisol_c05.c05_identity_membership TO 'c06_root_reader_test'@'%';
  GRANT SELECT(account_id,login_lookup_hmac) ON crecisol_c05.c05_identity_account TO 'c06_root_reader_test'@'%';
  GRANT SELECT(tenant_id,branch_id,resource_id,owner_account_id) ON crecisol_c05.c05_identity_private_resource TO 'c06_root_reader_test'@'%';"
 if [[ "${C06_ROOT_GOVERNANCE_POLICY_BOUND_TESTS:-0}" == 1 ]]; then
  sql "GRANT SELECT(tenant_id) ON crecisol_c05.c04_tenant_catalog TO 'c06_root_reader_test'@'%';
   GRANT SELECT ON crecisol_c05.c06_root_policy_revision TO 'c06_root_reader_test'@'%';"
 fi
 port="$(docker port "$NAME" 3306/tcp | sed -n 's/^127\.0\.0\.1://p')"
 [[ "$port" =~ ^[0-9]+$ && "$port" != 3306 ]]
 C06_ROOT_GOVERNANCE_READER_PHASE="$phase" \
 C06_ROOT_GOVERNANCE_READER_DSN="Server=127.0.0.1;Port=$port;Database=crecisol_c05;User ID=c06_root_reader_test;Password=$password;SslMode=None;Pooling=False" \
 dotnet run -c Release --project "$ROOT/backend/tests/Crecisol.C06Delegation.MySqlTests/Crecisol.C06Delegation.MySqlTests.csproj"
 sql "DROP USER 'c06_root_reader_test'@'%'"
}
if [[ "${C06_ROOT_GOVERNANCE_POLICY_BOUND_TESTS:-0}" == 1 ]]; then
 run_root_reader policy-bound-initial
 sql "INSERT INTO c06_root_policy_revision VALUES($U,1,UNHEX(REPEAT('90',16)),1,1,1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 1 HOUR);"
 run_root_reader policy-bound-late
 sql "INSERT INTO c06_root_policy_revision VALUES($T,2,UNHEX(REPEAT('91',16)),1,0,1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 1 HOUR);
  INSERT INTO c06_root_governance_authority VALUES
  ($T,UNHEX(REPEAT('e7',16)),UNHEX(REPEAT('f7',16)),$O1,1,$F1,1,$A,$MA,$BR,$RES,$ACTION,1,1,2,1,0,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 10 MINUTE,UTC_TIMESTAMP(6),1,NULL),
  ($T,UNHEX(REPEAT('e8',16)),UNHEX(REPEAT('f8',16)),$O1,1,$F1,1,$A,$MA,$BR,$RES,$ACTION,2,1,2,0,0,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 10 MINUTE,UTC_TIMESTAMP(6),1,NULL);"
 run_root_reader policy-bound-superseded
 assert "SELECT COUNT(*) FROM c06_root_governance_authority" "7" "combined policy fixture keeps source history"
 assert "SELECT COUNT(*) FROM c06_delegation_grant" "0" "combined policy fixture creates no private grant"
 [[ "$(sql "SHOW GRANTS FOR 'c05_identity_local_runtime'")" == "$before_grants" ]]
 echo "PASS C06-11 ROOT POLICY BOUND; synthetic metadata only, no runtime activation"
 return 0
fi
run_root_reader current
reject "UPDATE c06_root_factor_identity SET seed_commitment=UNHEX(REPEAT('99',32)) WHERE factor_id=$F1" "factor commitment immutable" 1644
reject "UPDATE c06_root_actor_binding SET account_revision=2 WHERE factor_id=$F1" "binding revision immutable" 1644
reject "UPDATE c06_root_governance_authority SET stage_code=2 WHERE tenant_id=$T AND authority_id=$AUTH1" "authority cannot switch stage" 1644
reject "UPDATE c06_root_governance_authority SET may_revoke=1 WHERE tenant_id=$T AND authority_id=$AUTH1" "authority cannot widen faculties" 1644
reject "DELETE FROM c06_root_factor_identity WHERE factor_id=$F3" "factor history immutable" 1644
reject "DELETE FROM c06_root_actor_binding WHERE factor_id=$F3" "binding history immutable" 1644
reject "DELETE FROM c06_root_governance_authority WHERE tenant_id=$T AND authority_id=$AUTH1" "authority history immutable" 1644
sql "UPDATE c06_root_governance_authority SET revision=2,withdrawn_at_utc=UTC_TIMESTAMP(6) WHERE tenant_id=$T AND authority_id=$AUTH1;"
run_root_reader authority-withdrawn
sql "UPDATE c05_platform_operator SET security_revision=2 WHERE operator_id=$O1;"
# The tenant U authority and original binding remain active at this point.
# Their denial must come from the changed C05 security revision alone.
run_root_reader stale
sql "UPDATE c06_root_actor_binding SET withdrawn_at_utc=UTC_TIMESTAMP(6) WHERE factor_id=$F1 AND factor_revision=1;"
reject "UPDATE c06_root_governance_authority SET revision=1,withdrawn_at_utc=NULL WHERE tenant_id=$T AND authority_id=$AUTH1" "terminal authority cannot revive" 1644
reject "UPDATE c06_root_actor_binding SET withdrawn_at_utc=NULL WHERE factor_id=$F1" "terminal binding cannot revive" 1644
REG4="UNHEX(REPEAT('d4',16))"
sql "$(binding_sql "$F1" 2 "$O1" 2 "X'a1'" "X'b1'" "$M1" "$REG4");"
assert "SELECT COUNT(*) FROM c06_root_actor_binding WHERE factor_id=$F1" "2" "same real factor may rebind on a new account revision without recycling history"
assert "SELECT COUNT(*) FROM c06_root_governance_authority WHERE tenant_id=$U AND authority_id=$AUTH1 AND revision=1" "1" "other tenant historical authority row unchanged"
rebound_authority="$(authority_sql "$T" "$AUTH6" "$REF6" "$O1" 2 "$F1" 2 "$A" "$MA" "$BR" "$RES" 1 1 1 0)"
sql "$rebound_authority;"
run_root_reader rebound
sql "UPDATE c06_root_actor_binding SET withdrawn_at_utc=UTC_TIMESTAMP(6) WHERE factor_id=$F1 AND factor_revision=2;"
run_root_reader binding-withdrawn
sql "UPDATE c06_root_factor_identity SET retired_at_utc=UTC_TIMESTAMP(6) WHERE factor_id=$F1;"
# Retire the independent ratifier with still-current authority, account and
# binding. This isolates factor retirement from previous invalidations.
sql "UPDATE c06_root_factor_identity SET retired_at_utc=UTC_TIMESTAMP(6) WHERE factor_id=$F2;"
reject "UPDATE c06_root_factor_identity SET retired_at_utc=NULL WHERE factor_id=$F1" "terminal factor cannot revive" 1644
reject "$(authority_sql "$T" "$AUTH3" "$REF3" "$O1" 2 "$F1" 2 "$A" "$MA" "$BR" "$RES" 1 1 1 0)" "retired identity cannot acquire authority" 1644
run_root_reader retired
root_password="$(openssl rand -hex 24)"
sql "CREATE USER 'c06_root_source_test'@'localhost' IDENTIFIED BY '$root_password';
 GRANT 'c05_identity_local_runtime' TO 'c06_root_source_test'@'localhost';
 SET DEFAULT ROLE 'c05_identity_local_runtime' TO 'c06_root_source_test'@'localhost';"
root_runtime(){ docker exec -e "MYSQL_PWD=$root_password" "$NAME" mysql --protocol=SOCKET -uc06_root_source_test -N -B -D crecisol_c05 -e "$1"; }
for table in c06_root_factor_identity c06_root_actor_binding c06_root_governance_authority; do
 for stmt in "SELECT COUNT(*) FROM $table" "UPDATE $table SET recorded_at_utc=UTC_TIMESTAMP(6)" "DELETE FROM $table" "INSERT INTO $table SELECT * FROM $table"; do
  if error="$(root_runtime "$stmt" 2>&1)"; then echo "FAIL C06-11 root source runtime permitted" >&2; exit 1; fi
  [[ "$error" == *"ERROR 1142 "* ]] || { echo "FAIL C06-11 unexpected root runtime denial" >&2; exit 1; }
  echo "PASS C06-11 ROOT SOURCE runtime denied $table"
 done
done
sql "DROP USER 'c06_root_source_test'@'localhost'"
[[ "$(sql "SHOW GRANTS FOR 'c05_identity_local_runtime'")" == "$before_grants" ]]
assert "SELECT COUNT(*) FROM c06_delegation_ceiling" "2" "no raw ceiling created by root governance sources"
assert "SELECT COUNT(*) FROM c06_delegation_grant" "0" "no private read grant created"
if error="$(apply "$root_down" 2>&1)"; then echo "FAIL C06-11 populated root history dropped" >&2; exit 1; fi
[[ "$error" == *"ERROR 1644 "* ]]
assert "$total_sources" "13" "populated rollback preserves source history"
echo "PASS C06-11 ROOT SOURCES real MySQL rejected=$rejected; synthetic metadata only, no MFA or root writer activation"

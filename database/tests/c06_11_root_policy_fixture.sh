#!/usr/bin/env bash
# Sourced by disposable MySQL 8.4 runner; no institutional approval asserted.
[[ "${C06_ROOT_POLICY_SOURCE_TESTS:-0}" == 1 ]]
policy_up="$ROOT/database/migrations/039_c06_root_policy_revision.sql"
policy_down="$ROOT/database/migrations/039_c06_root_policy_revision.down.sql"
apply "$policy_up"
assert "SELECT COUNT(*) FROM c06_root_policy_revision" "0" "root policy starts empty"
apply "$policy_down"
assert "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='crecisol_c05' AND table_name='c06_root_policy_revision'" "0" "empty policy migration reversible"
apply "$policy_up"
P1="UNHEX(REPEAT('d1',16))"; P2="UNHEX(REPEAT('d2',16))"
P3="UNHEX(REPEAT('d3',16))"; P4="UNHEX(REPEAT('d4',16))"
P5="UNHEX(REPEAT('d5',16))"; P6="UNHEX(REPEAT('d6',16))"
policy_sql(){
 printf 'INSERT INTO c06_root_policy_revision VALUES(%s,%s,%s,1,%s,%s,UTC_TIMESTAMP(6),%s)' "$@"
}
run_policy_reader(){
 local phase="$1"
 [[ "${C06_ROOT_POLICY_READER_TESTS:-0}" == 1 ]] || return 0
 local password port
 password="$(openssl rand -hex 24)"
 sql "CREATE USER 'c06_root_policy_reader_test'@'%' IDENTIFIED BY '$password';
  GRANT SELECT(tenant_id) ON crecisol_c05.c04_tenant_catalog TO 'c06_root_policy_reader_test'@'%';
  GRANT SELECT ON crecisol_c05.c06_root_policy_revision TO 'c06_root_policy_reader_test'@'%';"
 port="$(docker port "$NAME" 3306/tcp | sed -n 's/^127\.0\.0\.1://p')"
 [[ "$port" =~ ^[0-9]+$ && "$port" != 3306 ]]
 C06_ROOT_POLICY_READER_PHASE="$phase" \
 C06_ROOT_POLICY_READER_DSN="Server=127.0.0.1;Port=$port;Database=crecisol_c05;User ID=c06_root_policy_reader_test;Password=$password;SslMode=None;Pooling=False" \
 dotnet run -c Release --project "$ROOT/backend/tests/Crecisol.C06Delegation.MySqlTests/Crecisol.C06Delegation.MySqlTests.csproj"
 sql "DROP USER 'c06_root_policy_reader_test'@'%'"
}
run_policy_reader missing
until="UTC_TIMESTAMP(6)+INTERVAL 1 HOUR"
first="$(policy_sql "$T" 1 "$P1" 1 1 "$until")"
foreign="$(policy_sql "$U" 1 "$P1" 1 1 "$until")"
reject "$(policy_sql "$T" 2 "$P2" 1 1 "$until")" "policy cannot start at revision two" 1644
reject "$(policy_sql "UNHEX(REPEAT('33',16))" 1 "$P1" 1 1 "$until")" "unknown policy tenant denied" 1644
reject "$(policy_sql "$T" 1 "$P1" 1 1 "UTC_TIMESTAMP(6)-INTERVAL 1 SECOND")" "expired insertion denied" 1644
reject "INSERT INTO c06_root_policy_revision VALUES($T,1,$P1,1,1,1,UTC_TIMESTAMP(6)+INTERVAL 1 MINUTE,$until)" "future policy insertion denied" 1644
reject "INSERT INTO c06_root_policy_revision VALUES($T,1,$P1,2,1,1,UTC_TIMESTAMP(6),$until)" "unknown policy schema denied" 3819
reject "$(policy_sql "$T" 1 "UNHEX(REPEAT('00',16))" 1 1 "$until")" "empty policy approval denied" 3819
reject "$(policy_sql "$T" 1 "$P1" 2 1 "$until")" "invalid policy flag denied" 3819
sql "START TRANSACTION; $first; ROLLBACK;"
assert "SELECT COUNT(*) FROM c06_root_policy_revision" "0" "policy insert rollback"
sql "$first; $foreign;"
assert "SELECT COUNT(*) FROM c06_root_policy_revision WHERE approval_ref=$P1" "2" "same policy reference separate tenants"
run_policy_reader initial
reject "$(policy_sql "$T" 3 "$P3" 1 1 "$until")" "policy revision gap denied" 1644
reject "$(policy_sql "$T" 2 "$P1" 1 1 "$until")" "policy approval reference cannot recycle" 1062
reject "INSERT INTO c06_root_policy_revision VALUES($T,2,$P2,1,1,1,UTC_TIMESTAMP(6)-INTERVAL 1 DAY,$until)" "policy cannot backdate successor" 1644
reject "UPDATE c06_root_policy_revision SET issue_enabled=0 WHERE tenant_id=$T" "policy history cannot be edited" 1644
reject "DELETE FROM c06_root_policy_revision WHERE tenant_id=$T" "policy history cannot be erased" 1644
second="$(policy_sql "$T" 2 "$P2" 0 1 "$until")"
sql "$second;"
run_policy_reader issue-disabled
third="$(policy_sql "$T" 3 "$P3" 1 1 "UTC_TIMESTAMP(6)+INTERVAL 2 SECOND")"
sql "$third;"
sleep 3
run_policy_reader expired
fourth="$(policy_sql "$T" 4 "$P4" 0 0 "$until")"
sql "$fourth;"
run_policy_reader closed
assert "SELECT COUNT(*) FROM c06_root_policy_revision WHERE tenant_id=$T" "4" "policy history retains every revision"
assert "SELECT COUNT(*) FROM c06_root_policy_revision WHERE tenant_id=$U AND revision=1 AND issue_enabled=1 AND withdrawal_enabled=1" "1" "other tenant policy unchanged"
# Competing successors must not both commit. Exact tenant parent lock and
# monotonically increasing revision are checked with two real connections.
race_dir="$(mktemp -d)"
fifth_a="$(policy_sql "$T" 5 "$P5" 0 0 "$until")"
fifth_b="$(policy_sql "$T" 5 "$P6" 0 0 "$until")"
(sql "$fifth_a;" >"$race_dir/a" 2>&1 && echo PASS >"$race_dir/a.status" || echo DENY >"$race_dir/a.status") &
pa=$!
(sql "$fifth_b;" >"$race_dir/b" 2>&1 && echo PASS >"$race_dir/b.status" || echo DENY >"$race_dir/b.status") &
pb=$!
wait "$pa"; wait "$pb"
[[ "$(cat "$race_dir/a.status" "$race_dir/b.status" | sort | tr '\n' ' ')" == "DENY PASS " ]]
grep -qE 'ERROR (1644|1062) ' "$race_dir/a" "$race_dir/b"
rm -rf "$race_dir"
assert "SELECT COUNT(*) FROM c06_root_policy_revision WHERE tenant_id=$T AND revision=5" "1" "exactly one concurrent policy successor"
password="$(openssl rand -hex 24)"
sql "CREATE USER 'c06_root_policy_runtime_test'@'localhost' IDENTIFIED BY '$password';
 GRANT 'c05_identity_local_runtime' TO 'c06_root_policy_runtime_test'@'localhost';
 SET DEFAULT ROLE 'c05_identity_local_runtime' TO 'c06_root_policy_runtime_test'@'localhost';"
for stmt in "SELECT COUNT(*) FROM c06_root_policy_revision" "UPDATE c06_root_policy_revision SET revision=revision" "DELETE FROM c06_root_policy_revision" "INSERT INTO c06_root_policy_revision SELECT * FROM c06_root_policy_revision"; do
 if error="$(docker exec -e "MYSQL_PWD=$password" "$NAME" mysql --protocol=SOCKET -uc06_root_policy_runtime_test -N -B -D crecisol_c05 -e "$stmt" 2>&1)"; then
  echo "FAIL C06-11 policy runtime unexpectedly privileged" >&2; exit 1
 fi
 [[ "$error" == *"ERROR 1142 "* ]]
 echo "PASS C06-11 root policy runtime denied"
done
sql "DROP USER 'c06_root_policy_runtime_test'@'localhost'"
[[ "$(sql "SHOW GRANTS FOR 'c05_identity_local_runtime'")" == "$before_grants" ]]
if error="$(apply "$policy_down" 2>&1)"; then echo "FAIL C06-11 populated policy history dropped" >&2; exit 1; fi
[[ "$error" == *"ERROR 1644 "* ]]
assert "SELECT COUNT(*) FROM c06_root_policy_revision" "6" "populated policy rollback preserves history"
assert "SELECT COUNT(*) FROM c06_delegation_grant" "0" "no private grant created by policy source"
echo "PASS C06-11 ROOT POLICY SQL rejected=$rejected; no institutional approval or runtime activation"

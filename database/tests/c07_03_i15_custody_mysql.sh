#!/usr/bin/env bash
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
NAME="crecisol-c07-i15-$$"
ROOT_PW="$(openssl rand -hex 24)"
IMAGE='mysql:8.4@sha256:a81d043930e51745522bd5c430961cf8286f0a23f0a9a2a6e0108f7ea71b0902'
cleanup() { docker rm -f "$NAME" >/dev/null 2>&1 || true; }
trap cleanup EXIT
docker run --rm -d --name "$NAME" -p 127.0.0.1::3306 -e "MYSQL_ROOT_PASSWORD=$ROOT_PW" -e MYSQL_DATABASE=crecisol_c07_custody_fixture "$IMAGE" >/dev/null
sql() { docker exec -e "MYSQL_PWD=$ROOT_PW" "$NAME" mysql -uroot -N -B -D crecisol_c07_custody_fixture -e "$1"; }
ready=0
for _ in $(seq 1 120); do
  if docker logs "$NAME" 2>&1 | grep -F 'MySQL init process done. Ready for start up.' >/dev/null &&
     docker exec -e "MYSQL_PWD=$ROOT_PW" "$NAME" mysql --protocol=TCP -h127.0.0.1 -uroot -Nse 'SELECT 1' >/dev/null 2>&1; then
    sleep 1
    if docker exec -e "MYSQL_PWD=$ROOT_PW" "$NAME" mysql --protocol=TCP -h127.0.0.1 -uroot -Nse 'SELECT 1' >/dev/null 2>&1; then ready=1; break; fi
  fi
  sleep 1
done
[[ "$ready" == 1 && "$(sql "SELECT VERSION() LIKE '8.4.%'")" == 1 ]]
docker exec -i -e "MYSQL_PWD=$ROOT_PW" "$NAME" mysql -uroot crecisol_c07_custody_fixture < "$ROOT/database/tests/c07_03_i15_custody_fixture.sql"
mapping="$(docker port "$NAME" 3306/tcp)"
[[ "$mapping" =~ ^127\.0\.0\.1:[0-9]+$ ]]
port="$(printf '%s' "$mapping" | cut -d: -f2)"
[[ "$port" != 3306 ]]
for role in writer reader policy disposer mutator; do
  password="$(openssl rand -hex 24)"
  sql "CREATE USER 'c07_i15_$role'@'%' IDENTIFIED BY '$password'"
  export "C07_I15_$(printf '%s' "$role" | tr '[:lower:]' '[:upper:]')=Server=127.0.0.1;Port=$port;Database=crecisol_c07_custody_fixture;User ID=c07_i15_$role;Password=$password;SslMode=None;Pooling=false;Connection Timeout=10;Default Command Timeout=15"
done
unset password
for table in i15_anchor i15_policy i15_entry i15_payload i15_disposition; do
  sql "GRANT SELECT ON crecisol_c07_custody_fixture.$table TO 'c07_i15_writer'@'%','c07_i15_reader'@'%'"
done
sql "GRANT UPDATE(entries,tail) ON crecisol_c07_custody_fixture.i15_anchor TO 'c07_i15_writer'@'%';
GRANT INSERT ON crecisol_c07_custody_fixture.i15_entry TO 'c07_i15_writer'@'%';
GRANT INSERT ON crecisol_c07_custody_fixture.i15_payload TO 'c07_i15_writer'@'%';
GRANT SELECT, UPDATE(held,sealed) ON crecisol_c07_custody_fixture.i15_policy TO 'c07_i15_policy'@'%';
GRANT EXECUTE ON PROCEDURE crecisol_c07_custody_fixture.i15_dispose TO 'c07_i15_disposer'@'%';
GRANT SELECT, UPDATE(ciphertext,nonce,tag) ON crecisol_c07_custody_fixture.i15_payload TO 'c07_i15_mutator'@'%';"
dotnet run --no-build -c Release --project "$ROOT/qa/c07_03_i15_custody/Crecisol.C07Custody.MySqlTests.csproj"
unset C07_I15_WRITER C07_I15_READER C07_I15_POLICY C07_I15_DISPOSER C07_I15_MUTATOR
[[ "$(sql 'SELECT COUNT(*) FROM i15_entry')" == 9 ]]
[[ "$(sql 'SELECT SUM(entries) FROM i15_anchor')" == 9 ]]
[[ "$(sql 'SELECT COUNT(*) FROM i15_payload')" == 7 ]]
[[ "$(sql 'SELECT COUNT(*) FROM i15_disposition')" == 2 ]]
echo 'PASS I15 independent counts: 9 immutable entries, 9 anchored, 7 encrypted payloads, 2 disposition receipts'
reject() {
  local error
  if error="$(sql "$1" 2>&1)"; then
    echo "FAIL I15 unexpected SQL acceptance: $2" >&2; exit 1
  fi
  [[ "$error" == *"ERROR $3 "* ]] || { echo "FAIL I15 wrong SQL rejection: $2" >&2; exit 1; }
  echo "PASS I15 SQL $2 (MySQL $3)"
}
reject "UPDATE i15_entry SET actor_id=UNHEX(REPEAT('11',16))" "immutable chain metadata even fixture administrator" 1644
reject "DELETE FROM i15_entry" "immutable chain deletion" 1644
reject "UPDATE i15_disposition SET reason_code=1" "immutable disposition update" 1644
reject "DELETE FROM i15_disposition" "immutable disposition deletion" 1644
reject "UPDATE i15_anchor SET entries=entries+2,tail=UNHEX(REPEAT('12',32)) WHERE realm=2" "anchor cannot skip ordinal" 1644
reject "UPDATE i15_policy SET retain_until=UTC_TIMESTAMP(6)" "retention deadline immutable" 1644
[[ "$(sql 'SELECT COUNT(*) FROM i15_entry')" == 9 ]]
[[ "$(sql 'SELECT SUM(entries) FROM i15_anchor')" == 9 ]]
[[ "$(sql 'SELECT COUNT(*) FROM i15_payload')" == 7 ]]
[[ "$(sql 'SELECT COUNT(*) FROM i15_disposition')" == 2 ]]
echo 'PASS I15 six structural denials and unchanged final counts'


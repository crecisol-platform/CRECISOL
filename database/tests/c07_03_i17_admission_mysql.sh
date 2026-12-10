#!/usr/bin/env bash
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
NAME="crecisol-c07-i17-$$"
ROOT_PW="$(openssl rand -hex 24)"
IMAGE='mysql:8.4@sha256:a81d043930e51745522bd5c430961cf8286f0a23f0a9a2a6e0108f7ea71b0902'
cleanup() { docker rm -f "$NAME" >/dev/null 2>&1 || true; }
trap cleanup EXIT
docker run --rm -d --name "$NAME" -p 127.0.0.1::3306 -e "MYSQL_ROOT_PASSWORD=$ROOT_PW" -e MYSQL_DATABASE=crecisol_c07_admission_fixture "$IMAGE" --default-time-zone=+00:00 >/dev/null
sql() { docker exec -e "MYSQL_PWD=$ROOT_PW" "$NAME" mysql -uroot -N -B -D crecisol_c07_admission_fixture -e "$1"; }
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
mapping="$(docker port "$NAME" 3306/tcp)"
[[ "$mapping" =~ ^127\.0\.0\.1:[0-9]+$ ]]
port="$(printf '%s' "$mapping" | cut -d: -f2)"
[[ "$port" != 3306 ]]
for role in issuer gate janitor reader; do
  password="$(openssl rand -hex 24)"
  sql "CREATE USER 'c07_i17_$role'@'%' IDENTIFIED BY '$password'"
  export "C07_I17_$(printf '%s' "$role" | tr '[:lower:]' '[:upper:]')=Server=127.0.0.1;Port=$port;Database=crecisol_c07_admission_fixture;User ID=c07_i17_$role;Password=$password;SslMode=None;Pooling=false;Connection Timeout=15;Default Command Timeout=30"
done
unset password
docker exec -i -e "MYSQL_PWD=$ROOT_PW" "$NAME" mysql -uroot crecisol_c07_admission_fixture < "$ROOT/database/tests/c07_03_i17_admission_fixture.sql"
sql "GRANT EXECUTE ON PROCEDURE crecisol_c07_admission_fixture.i17_issue TO 'c07_i17_issuer'@'%';
GRANT EXECUTE ON PROCEDURE crecisol_c07_admission_fixture.i17_admit TO 'c07_i17_gate'@'%';
GRANT EXECUTE ON PROCEDURE crecisol_c07_admission_fixture.i17_rotate TO 'c07_i17_janitor'@'%';
GRANT SELECT ON crecisol_c07_admission_fixture.i17_window TO 'c07_i17_reader'@'%';
GRANT SELECT ON crecisol_c07_admission_fixture.i17_scope TO 'c07_i17_reader'@'%';
GRANT SELECT ON crecisol_c07_admission_fixture.i17_slot TO 'c07_i17_reader'@'%';"
dotnet run --no-build -c Release --project "$ROOT/qa/c07_03_i17_admission/Crecisol.C07Admission.MySqlTests.csproj"
unset C07_I17_ISSUER C07_I17_GATE C07_I17_JANITOR C07_I17_READER
[[ "$(sql 'SELECT COUNT(*) FROM i17_slot')" == 48 ]]
[[ "$(sql 'SELECT COUNT(*) FROM i17_scope')" == 3 ]]
[[ "$(sql 'SELECT CONCAT(epoch,":",used,":",shared_used) FROM i17_window')" == "2:1:0" ]]
[[ "$(sql 'SELECT COUNT(*) FROM i17_slot WHERE ticket_digest IS NOT NULL AND outcome=1')" == 1 ]]
[[ "$(sql 'SELECT COUNT(*) FROM i17_slot WHERE epoch<>2')" == 0 ]]
echo 'PASS I17 independent final SQL: 48 slots, three scopes, epoch 2, one admitted receipt, no expired generation'

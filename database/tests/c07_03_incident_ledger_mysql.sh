#!/usr/bin/env bash
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
NAME="crecisol-c07-incident-$$"
PASSWORD="$(openssl rand -hex 24)"
WRITER="$(openssl rand -hex 24)"
IMAGE='mysql:8.4@sha256:a81d043930e51745522bd5c430961cf8286f0a23f0a9a2a6e0108f7ea71b0902'
cleanup() { docker rm -f "$NAME" >/dev/null 2>&1 || true; }
trap cleanup EXIT
docker run --rm -d --name "$NAME" -p 127.0.0.1::3306 \
  -e "MYSQL_ROOT_PASSWORD=$PASSWORD" -e MYSQL_DATABASE=crecisol_c07_fixture "$IMAGE" >/dev/null
ready=0
for _ in $(seq 1 120); do
  if docker exec -e "MYSQL_PWD=$PASSWORD" "$NAME" mysql --protocol=TCP -h127.0.0.1 -uroot -Nse 'SELECT 1' >/dev/null 2>&1; then
    ready=1; break
  fi
  sleep 1
done
[[ "$ready" == 1 ]] || { echo "Disposable MySQL readiness failed" >&2; exit 1; }
sql() {
  docker exec -e "MYSQL_PWD=$PASSWORD" "$NAME" mysql -uroot -N -B -D crecisol_c07_fixture -e "$1"
}
[[ "$(sql "SELECT VERSION() LIKE '8.4.%'")" == 1 ]]
echo "PASS C07 I02 actual MySQL 8.4"
docker exec -i -e "MYSQL_PWD=$PASSWORD" "$NAME" mysql -uroot crecisol_c07_fixture \
  < "$ROOT/database/tests/c07_03_incident_ledger_fixture.sql"
# Isolated test principal only. No grants to any CRECISOL runtime user.
sql "CREATE USER 'c07_incident_writer_test'@'%' IDENTIFIED BY '$WRITER';
GRANT SELECT, UPDATE(state,revision) ON crecisol_c07_fixture.c07_fixture_incident_head TO 'c07_incident_writer_test'@'%';
GRANT SELECT, INSERT ON crecisol_c07_fixture.c07_fixture_incident_event TO 'c07_incident_writer_test'@'%';
GRANT SELECT, INSERT ON crecisol_c07_fixture.c07_fixture_consumed_proof TO 'c07_incident_writer_test'@'%';"
port="$(docker port "$NAME" 3306/tcp)"
port="${port##*:}"
[[ "$port" =~ ^[0-9]+$ && "$port" != 3306 ]]
export C07_INCIDENT_FIXTURE_DSN="Server=127.0.0.1;Port=$port;Database=crecisol_c07_fixture;User ID=c07_incident_writer_test;Password=$WRITER;SslMode=None;Pooling=false;Connection Timeout=10;Default Command Timeout=15"
dotnet run --no-build -c Release --project "$ROOT/backend/tests/Crecisol.C07Incident.MySqlTests/Crecisol.C07Incident.MySqlTests.csproj"
unset C07_INCIDENT_FIXTURE_DSN
reject() {
  local error
  if error="$(sql "$1" 2>&1)"; then
    echo "FAIL C07 I02 unexpected SQL acceptance: $2" >&2; exit 1
  fi
  [[ "$error" == *"ERROR $3 "* ]] || { echo "FAIL C07 I02 wrong SQL rejection: $2" >&2; exit 1; }
  echo "PASS C07 I02 SQL $2 (MySQL $3)"
}
reject "INSERT INTO c07_fixture_incident_head VALUES(1,UNHEX(REPEAT('00',16)),UNHEX(REPEAT('11',16)),UNHEX(REPEAT('99',16)),1,1)" "tenant zero sentinel" 3819
reject "INSERT INTO c07_fixture_incident_head VALUES(2,UNHEX(REPEAT('11',16)),UNHEX(REPEAT('00',16)),UNHEX(REPEAT('99',16)),1,1)" "platform tenant scope" 3819
reject "UPDATE c07_fixture_incident_head SET state=4,revision=4 WHERE state=1" "skipped lifecycle step" 1644
reject "UPDATE c07_fixture_incident_event SET reason_code=2" "event immutable even administrator fixture" 1644
reject "DELETE FROM c07_fixture_incident_event" "event deletion rejected" 1644
reject "UPDATE c07_fixture_consumed_proof SET duty=1" "proof immutable even administrator fixture" 1644
reject "DELETE FROM c07_fixture_consumed_proof" "proof deletion rejected" 1644
[[ "$(sql "SELECT COUNT(*) FROM c07_fixture_incident_event")" == 9 ]]
[[ "$(sql "SELECT COUNT(*) FROM c07_fixture_consumed_proof")" == 8 ]]
echo "PASS C07 I02 final ledger 9 events, 8 consumed proofs, 7 direct structural denials"

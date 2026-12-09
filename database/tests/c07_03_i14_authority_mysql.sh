#!/usr/bin/env bash
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
NAME="crecisol-c07-i14-$$"
ROOT_PW="$(openssl rand -hex 24)"
WRITER="$(openssl rand -hex 24)"
ISSUER="$(openssl rand -hex 24)"
IMAGE='mysql:8.4@sha256:a81d043930e51745522bd5c430961cf8286f0a23f0a9a2a6e0108f7ea71b0902'
cleanup() { docker rm -f "$NAME" >/dev/null 2>&1 || true; }
trap cleanup EXIT
docker run --rm -d --name "$NAME" -p 127.0.0.1::3306 -e "MYSQL_ROOT_PASSWORD=$ROOT_PW" -e MYSQL_DATABASE=crecisol_c07_fixture "$IMAGE" >/dev/null
sql() { docker exec -e "MYSQL_PWD=$ROOT_PW" "$NAME" mysql -uroot -N -B -D crecisol_c07_fixture -e "$1"; }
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
for file in c07_03_incident_ledger_fixture.sql c07_03_i14_authority_fixture.sql; do
  docker exec -i -e "MYSQL_PWD=$ROOT_PW" "$NAME" mysql -uroot crecisol_c07_fixture < "$ROOT/database/tests/$file"
done
sql "CREATE USER 'c07_incident_writer_test'@'%' IDENTIFIED BY '$WRITER';
CREATE USER 'c07_i14_issuer_test'@'%' IDENTIFIED BY '$ISSUER';
GRANT SELECT, UPDATE(state,revision) ON crecisol_c07_fixture.c07_fixture_incident_head TO 'c07_incident_writer_test'@'%';
GRANT SELECT, INSERT ON crecisol_c07_fixture.c07_fixture_incident_event TO 'c07_incident_writer_test'@'%';
GRANT SELECT, INSERT ON crecisol_c07_fixture.c07_fixture_consumed_proof TO 'c07_incident_writer_test'@'%';
GRANT SELECT ON crecisol_c07_fixture.c07_i14_policy TO 'c07_incident_writer_test'@'%';
GRANT SELECT ON crecisol_c07_fixture.c07_i14_session TO 'c07_incident_writer_test'@'%';
GRANT SELECT ON crecisol_c07_fixture.c07_i14_authority TO 'c07_incident_writer_test'@'%';
GRANT SELECT ON crecisol_c07_fixture.c07_i14_prepared TO 'c07_incident_writer_test'@'%';
GRANT SELECT, UPDATE(active,revoked_at,session_revision,valid_until) ON crecisol_c07_fixture.c07_i14_session TO 'c07_i14_issuer_test'@'%';
GRANT SELECT, UPDATE(active,revoked_at) ON crecisol_c07_fixture.c07_i14_authority TO 'c07_i14_issuer_test'@'%';"
mapping="$(docker port "$NAME" 3306/tcp)"
[[ "$mapping" =~ ^127\.0\.0\.1:[0-9]+$ ]]
port="$(printf '%s' "$mapping" | cut -d: -f2)"
[[ "$port" != 3306 ]]
export C07_I14_WRITER_DSN="Server=127.0.0.1;Port=$port;Database=crecisol_c07_fixture;User ID=c07_incident_writer_test;Password=$WRITER;SslMode=None;Pooling=false;Connection Timeout=10;Default Command Timeout=15"
export C07_I14_ISSUER_DSN="Server=127.0.0.1;Port=$port;Database=crecisol_c07_fixture;User ID=c07_i14_issuer_test;Password=$ISSUER;SslMode=None;Pooling=false;Connection Timeout=10;Default Command Timeout=15"
dotnet run --no-build -c Release --project "$ROOT/qa/c07_03_i14_authority/Crecisol.C07LockedAuthority.MySqlTests.csproj"
unset C07_I14_WRITER_DSN C07_I14_ISSUER_DSN
[[ "$(sql 'SELECT COUNT(*) FROM c07_fixture_incident_event')" == 5 ]]
[[ "$(sql 'SELECT COUNT(*) FROM c07_fixture_consumed_proof')" == 2 ]]
echo 'PASS I14 independent final MySQL counts: five events and two proofs; fixture only'

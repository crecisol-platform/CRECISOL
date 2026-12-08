#!/usr/bin/env bash
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
NAME="crecisol-c07-recovery-$$"
PASSWORD="$(openssl rand -hex 24)"
READER="$(openssl rand -hex 24)"
WRITER="$(openssl rand -hex 24)"
IMAGE='mysql:8.4@sha256:a81d043930e51745522bd5c430961cf8286f0a23f0a9a2a6e0108f7ea71b0902'
cleanup() { unset C07_RECOVERY_SOURCE_DSN C07_RECOVERY_TARGET_DSN C07_RECOVERY_FIXTURE_KEY; docker rm -f "$NAME" >/dev/null 2>&1 || true; }
trap cleanup EXIT
docker run --rm -d --name "$NAME" -p 127.0.0.1::3306 \
 -e "MYSQL_ROOT_PASSWORD=$PASSWORD" -e MYSQL_DATABASE=crecisol_c07_recovery_source "$IMAGE" >/dev/null
ready=0
for _ in $(seq 1 120); do
 if docker exec -e "MYSQL_PWD=$PASSWORD" "$NAME" mysql --protocol=TCP -h127.0.0.1 -uroot -Nse 'SELECT 1' >/dev/null 2>&1; then
  ready=1; break
 fi
 sleep 1
done
[[ "$ready" == 1 ]] || { echo "Recovery fixture readiness failed" >&2; exit 1; }
sql() {
 docker exec -e "MYSQL_PWD=$PASSWORD" "$NAME" mysql -uroot -N -B -e "$1"
}
[[ "$(sql "SELECT VERSION() LIKE '8.4.%'")" == 1 ]]
docker exec -i -e "MYSQL_PWD=$PASSWORD" "$NAME" mysql -uroot < "$ROOT/database/tests/c07_03_recovery_fixture.sql"
sql "CREATE USER 'c07_recovery_reader_test'@'%' IDENTIFIED BY '$READER';
CREATE USER 'c07_recovery_writer_test'@'%' IDENTIFIED BY '$WRITER';
GRANT SELECT ON crecisol_c07_recovery_source.recovery_fixture_identity TO 'c07_recovery_reader_test'@'%';
GRANT SELECT ON crecisol_c07_recovery_source.recovery_fixture_event TO 'c07_recovery_reader_test'@'%';
GRANT SELECT ON crecisol_c07_recovery_target.recovery_fixture_identity TO 'c07_recovery_writer_test'@'%';
GRANT SELECT, INSERT ON crecisol_c07_recovery_target.recovery_fixture_event TO 'c07_recovery_writer_test'@'%';
GRANT SELECT, INSERT ON crecisol_c07_recovery_target.recovery_fixture_receipt TO 'c07_recovery_writer_test'@'%';"
port="$(docker port "$NAME" 3306/tcp)"
port="${port##*:}"
[[ "$port" =~ ^[0-9]+$ && "$port" != 3306 ]]
export C07_RECOVERY_SOURCE_DSN="Server=127.0.0.1;Port=$port;Database=crecisol_c07_recovery_source;User ID=c07_recovery_reader_test;Password=$READER;SslMode=None;Pooling=false"
export C07_RECOVERY_TARGET_DSN="Server=127.0.0.1;Port=$port;Database=crecisol_c07_recovery_target;User ID=c07_recovery_writer_test;Password=$WRITER;SslMode=None;Pooling=false"
export C07_RECOVERY_FIXTURE_KEY="$(openssl rand -hex 32)"
dotnet run --no-build -c Release --project "$ROOT/backend/tests/Crecisol.C07Recovery.MySqlTests/Crecisol.C07Recovery.MySqlTests.csproj"
[[ "$(sql "SELECT COUNT(*) FROM crecisol_c07_recovery_source.recovery_fixture_event")" == 1002 ]]
[[ "$(sql "SELECT COUNT(*) FROM crecisol_c07_recovery_target.recovery_fixture_event")" == 1001 ]]
[[ "$(sql "SELECT COUNT(*) FROM crecisol_c07_recovery_target.recovery_fixture_receipt")" == 1 ]]
echo "PASS C07 I05 SQL final counts: source 1002, target 1001, one receipt"

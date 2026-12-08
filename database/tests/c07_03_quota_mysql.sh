#!/usr/bin/env bash
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
NAME="crecisol-c07-quota-$$"
PASSWORD="$(openssl rand -hex 24)"
WRITER="$(openssl rand -hex 24)"
IMAGE='mysql:8.4@sha256:a81d043930e51745522bd5c430961cf8286f0a23f0a9a2a6e0108f7ea71b0902'
cleanup() { unset C07_QUOTA_FIXTURE_DSN C07_QUOTA_FIXTURE_KEY; docker rm -f "$NAME" >/dev/null 2>&1 || true; }
trap cleanup EXIT
docker run --rm -d --name "$NAME" -p 127.0.0.1::3306 \
  -e "MYSQL_ROOT_PASSWORD=$PASSWORD" -e MYSQL_DATABASE=crecisol_c07_quota_fixture "$IMAGE" >/dev/null
ready=0
for _ in $(seq 1 120); do
  if docker exec -e "MYSQL_PWD=$PASSWORD" "$NAME" mysql --protocol=TCP -h127.0.0.1 -uroot -Nse 'SELECT 1' >/dev/null 2>&1; then
    ready=1; break
  fi
  sleep 1
done
[[ "$ready" == 1 ]] || { echo "Disposable quota fixture readiness failed" >&2; exit 1; }
sql() {
  docker exec -e "MYSQL_PWD=$PASSWORD" "$NAME" mysql -uroot -N -B -D crecisol_c07_quota_fixture -e "$1"
}
[[ "$(sql "SELECT VERSION() LIKE '8.4.%'")" == 1 ]]
docker exec -i -e "MYSQL_PWD=$PASSWORD" "$NAME" mysql -uroot crecisol_c07_quota_fixture \
  < "$ROOT/database/tests/c07_03_quota_fixture.sql"
sql "CREATE USER 'c07_quota_writer_test'@'%' IDENTIFIED BY '$WRITER';
GRANT SELECT, UPDATE(window_revision,window_started_utc) ON crecisol_c07_quota_fixture.c07_quota_scope TO 'c07_quota_writer_test'@'%';
GRANT SELECT, INSERT, UPDATE(attempts) ON crecisol_c07_quota_fixture.c07_quota_counter TO 'c07_quota_writer_test'@'%';
GRANT SELECT, INSERT, UPDATE(observed_utc) ON crecisol_c07_quota_fixture.c07_quota_signal TO 'c07_quota_writer_test'@'%';
GRANT SELECT, INSERT ON crecisol_c07_quota_fixture.c07_quota_receipt TO 'c07_quota_writer_test'@'%';"
port="$(docker port "$NAME" 3306/tcp)"
port="${port##*:}"
[[ "$port" =~ ^[0-9]+$ && "$port" != 3306 ]]
export C07_QUOTA_FIXTURE_DSN="Server=127.0.0.1;Port=$port;Database=crecisol_c07_quota_fixture;User ID=c07_quota_writer_test;Password=$WRITER;SslMode=None;Pooling=false;Connection Timeout=20;Default Command Timeout=30"
export C07_QUOTA_FIXTURE_KEY="$(openssl rand -hex 32)"
project="$ROOT/backend/tests/Crecisol.C07Quota.MySqlTests/Crecisol.C07Quota.MySqlTests.csproj"
dotnet run --no-build -c Release --project "$project"
sql "REVOKE INSERT ON crecisol_c07_quota_fixture.c07_quota_receipt FROM 'c07_quota_writer_test'@'%';"
dotnet run --no-build -c Release --project "$project" -- --storage-denied
reject() {
  local error
  if error="$(sql "$1" 2>&1)"; then
    echo "FAIL C07 I04 unexpected SQL acceptance: $2" >&2; exit 1
  fi
  [[ "$error" == *"ERROR $3 "* ]] || { echo "FAIL C07 I04 wrong SQL rejection: $2" >&2; exit 1; }
  echo "PASS C07 I04 SQL $2 (MySQL $3)"
}
reject "INSERT INTO c07_quota_scope(realm,tenant_id,window_seconds,tenant_limit,operation_limit,actor_limit,peer_limit) VALUES(1,UNHEX(REPEAT('00',16)),10,1,1,1,1)" "tenant zero sentinel" 3819
reject "INSERT INTO c07_quota_scope(realm,tenant_id,window_seconds,tenant_limit,operation_limit,actor_limit,peer_limit) VALUES(2,UNHEX(REPEAT('11',16)),10,1,1,1,1)" "platform tenant sentinel" 3819
reject "UPDATE c07_quota_scope SET window_revision=window_revision+1,window_started_utc=window_started_utc WHERE tenant_id=UNHEX('00000001000000000000000000000000')" "premature reset" 1644
reject "UPDATE c07_quota_receipt SET allowed=1" "immutable receipt" 1644
reject "DELETE FROM c07_quota_receipt" "receipt deletion" 1644
reject "UPDATE c07_quota_signal SET observed_utc=DATE_ADD(observed_utc,INTERVAL 1 SECOND)" "immutable signal" 1644
reject "UPDATE c07_quota_counter SET attempts=1 WHERE attempts>2" "counter decrement rejected" 1644
reject "DELETE FROM c07_quota_counter" "counter deletion rejected" 1644
reject "DELETE FROM c07_quota_signal" "signal deletion rejected" 1644
[[ "$(sql "SELECT COUNT(*) FROM c07_quota_receipt")" == 113 ]]
[[ "$(sql "SELECT SUM(allowed) FROM c07_quota_receipt")" == 29 ]]
[[ "$(sql "SELECT COUNT(*) FROM c07_quota_signal")" == 18 ]]
echo "PASS C07 I04 final ledger: 113 receipts, 29 reserved, 18 deduplicated signals, 9 direct SQL denials"

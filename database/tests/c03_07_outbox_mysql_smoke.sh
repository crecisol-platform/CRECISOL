#!/usr/bin/env bash
# C03-07: transient MySQL 8.4 UNIX-socket-only contract runner.
# It NEVER uses production hosts, DNS, ports, credentials or tenant data.
set -euo pipefail
source "$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd -P)/c07_06_fixture_root.sh"

CONTAINER="crecisol-c03-07-$RANDOM"
DB="crecisol_c03_07_test"
SOCKET_DIR="$(mktemp -d)"
chmod 777 "$SOCKET_DIR"

cleanup() {
  local status=$?
  crecisol_qa_root_cleanup restore-socket-owner || status=1
  rm -rf -- "$SOCKET_DIR" || status=1
  exit "$status"
}
trap cleanup EXIT
crecisol_qa_root_create "$CONTAINER"
sql() {
  docker exec --user 0:0 "$CONTAINER" mysql --defaults-file=/run/crecisol-qa-credentials/client.cnf --no-login-paths --protocol=socket -u root --batch --skip-column-names -D "$DB" -e "$1"
}

docker run --rm -d --network none --name "$CONTAINER" \
  -v "$SOCKET_DIR:/var/run/mysqld" \
  --cidfile "$CRECISOL_QA_ROOT_DIR/cid" --label "$CRECISOL_QA_ROOT_LABEL=${CRECISOL_QA_ROOT_DIR##*.}" \
  --mount "type=bind,source=${CRECISOL_QA_ROOT_DIR},target=/run/crecisol-qa-credentials,readonly" \
  -e MYSQL_ROOT_HOST=localhost -e MYSQL_ROOT_PASSWORD_FILE=/run/crecisol-qa-credentials/password -e MYSQL_DATABASE="$DB" \
  mysql:8.4@sha256:a81d043930e51745522bd5c430961cf8286f0a23f0a9a2a6e0108f7ea71b0902 >/dev/null
crecisol_qa_root_prove
CONTAINER="$CRECISOL_QA_ROOT_ID"

# A successful SQL probe during the temporary initialization server is
# not final readiness. Use the pinned image's initialization marker and
# two successful probes after shutdown of the temporary server.
ready=0
init_done=0
for i in $(seq 1 90); do
  if [ "$init_done" -eq 0 ] &&
     docker logs "$CONTAINER" 2>&1 |
       grep -F 'MySQL init process done. Ready for start up.' >/dev/null; then
    init_done=1
  fi
  if [ "$init_done" -eq 1 ] && sql 'SELECT 1' >/dev/null 2>&1; then
    sleep 1
    if sql 'SELECT 1' >/dev/null 2>&1; then ready=1; break; fi
  fi
  sleep 1
done
[ "$ready" -eq 1 ] || { echo "FAIL C03-07: MySQL final server initialization/socket readiness" >&2; exit 1; }
case "$(sql 'SELECT VERSION()')" in 8.4.*) : ;; *)
  echo "FAIL C03-07: MySQL 8.4 expected" >&2; exit 1 ;;
esac
[ -S "$SOCKET_DIR/mysqld.sock" ] || { echo "FAIL C03-07: local socket missing" >&2; exit 1; }

docker exec -i --user 0:0 "$CONTAINER" mysql --defaults-file=/run/crecisol-qa-credentials/client.cnf --no-login-paths --protocol=socket -u root -D "$DB" < database/c03_07_outbox_schema.sql
# Synthetic aggregate: exists ONLY in this disposable test database.
sql 'CREATE TABLE c03_07_test_aggregate(event_id BINARY(16) PRIMARY KEY) ENGINE=InnoDB'

RELAY_PASSWORD="$(openssl rand -hex 18)"
docker exec -i --user 0:0 "$CONTAINER" mysql --defaults-file=/run/crecisol-qa-credentials/client.cnf --no-login-paths --protocol=socket -u root -D "$DB" >/dev/null <<SQL
CREATE USER 'c03_07_runner'@'localhost' IDENTIFIED BY '$RELAY_PASSWORD';
GRANT SELECT, INSERT, UPDATE ON \`$DB\`.\`c03_07_outbox_events\` TO 'c03_07_runner'@'localhost';
GRANT SELECT, INSERT, UPDATE ON \`$DB\`.\`c03_07_inbox_receipts\` TO 'c03_07_runner'@'localhost';
GRANT SELECT, INSERT ON \`$DB\`.\`c03_07_test_aggregate\` TO 'c03_07_runner'@'localhost';
SQL
export CRECISOL_C03_07_TEST_DSN="Server=$SOCKET_DIR/mysqld.sock;Connection Protocol=Unix;User ID=c03_07_runner;Password=$RELAY_PASSWORD;Database=$DB;Pooling=False;"

dotnet run --no-build -c Release \
  --project backend/tests/Crecisol.Outbox.ContractsTests/Crecisol.Outbox.ContractsTests.csproj \
  -- mysql

# SQL permission denial must be enforced by MySQL itself, not source inspection.
if docker exec -e MYSQL_PWD="$RELAY_PASSWORD" "$CONTAINER" mysql -u c03_07_runner -D "$DB" \
  -e 'DROP TABLE c03_07_inbox_receipts' >/dev/null 2>&1; then
  echo 'FAIL C03-07: worker was granted DDL' >&2; exit 1
fi
if docker exec -e MYSQL_PWD="$RELAY_PASSWORD" "$CONTAINER" mysql -u c03_07_runner -D "$DB" \
  -e 'DELETE FROM c03_07_outbox_events' >/dev/null 2>&1; then
  echo 'FAIL C03-07: worker was granted DELETE' >&2; exit 1
fi
echo 'PASS C03-07 MySQL8.4: atomic aggregate/outbox rollback, fenced leases, retries, dead-letter, composite tenant FK, duplicate-safe receipts, no DDL/DELETE.'
echo 'LIMIT: disposable synthetic local foundation only; no private auth, external effects or production dispatch.'

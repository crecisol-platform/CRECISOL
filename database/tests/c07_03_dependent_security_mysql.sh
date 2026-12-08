#!/usr/bin/env bash
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
NAME="crecisol-c07-dependent-$$"
PASSWORD="$(openssl rand -hex 24)"
WRITER="$(openssl rand -hex 24)"
TOKEN_A="$(openssl rand -hex 32)"
TOKEN_B="$(openssl rand -hex 32)"
TOKEN_ALT="$(openssl rand -hex 32)"
IMAGE='mysql:8.4@sha256:a81d043930e51745522bd5c430961cf8286f0a23f0a9a2a6e0108f7ea71b0902'
cleanup() {
  unset C07_DEPENDENT_FIXTURE_DSN C07_DEPENDENT_FIXTURE_KEY C07_DEPENDENT_TOKEN_A C07_DEPENDENT_TOKEN_B C07_DEPENDENT_TOKEN_ALT
  docker rm -f "$NAME" >/dev/null 2>&1 || true
}
trap cleanup EXIT
docker run --rm -d --name "$NAME" -p 127.0.0.1::3306 \
 -e "MYSQL_ROOT_PASSWORD=$PASSWORD" -e MYSQL_DATABASE=crecisol_c07_dependent_fixture "$IMAGE" >/dev/null
ready=0
for _ in $(seq 1 120); do
 if docker exec -e "MYSQL_PWD=$PASSWORD" "$NAME" mysql --protocol=TCP -h127.0.0.1 -uroot -Nse 'SELECT 1' >/dev/null 2>&1; then
  ready=1; break
 fi
 sleep 1
done
[[ "$ready" == 1 ]] || { echo "Disposable dependent fixture not ready" >&2; exit 1; }
sql() {
 docker exec -e "MYSQL_PWD=$PASSWORD" "$NAME" mysql -uroot -N -B -D crecisol_c07_dependent_fixture -e "$1"
}
[[ "$(sql "SELECT VERSION() LIKE '8.4.%'")" == 1 ]]
docker exec -i -e "MYSQL_PWD=$PASSWORD" "$NAME" mysql -uroot crecisol_c07_dependent_fixture \
 < "$ROOT/database/tests/c07_03_dependent_security_fixture.sql"
sql "INSERT INTO c07_offer(tenant_id,offer_id,revision,unit_price,quantity,tax_bp,currency,token_hash,issued_utc,expires_utc)
VALUES
 (UNHEX('00000001000000000000000000000000'),UNHEX('0000000A000000000000000000000000'),1,1000,1,1500,'HNL',UNHEX(SHA2('$TOKEN_A',256)),UTC_TIMESTAMP(6),DATE_ADD(UTC_TIMESTAMP(6),INTERVAL 4 MINUTE)),
 (UNHEX('00000002000000000000000000000000'),UNHEX('0000000A000000000000000000000000'),1,1000,1,1500,'HNL',UNHEX(SHA2('$TOKEN_B',256)),UTC_TIMESTAMP(6),DATE_ADD(UTC_TIMESTAMP(6),INTERVAL 4 MINUTE)),
 (UNHEX('00000001000000000000000000000000'),UNHEX('0000000B000000000000000000000000'),1,1000,1,1500,'HNL',UNHEX(SHA2('$TOKEN_ALT',256)),UTC_TIMESTAMP(6),DATE_ADD(UTC_TIMESTAMP(6),INTERVAL 4 MINUTE));"
sql "CREATE USER 'c07_dependent_writer_test'@'%' IDENTIFIED BY '$WRITER';
GRANT SELECT, UPDATE(used) ON crecisol_c07_dependent_fixture.c07_offer TO 'c07_dependent_writer_test'@'%';
GRANT SELECT, INSERT ON crecisol_c07_dependent_fixture.c07_effect TO 'c07_dependent_writer_test'@'%';
GRANT SELECT, UPDATE(stage,revision) ON crecisol_c07_dependent_fixture.c07_case TO 'c07_dependent_writer_test'@'%';
GRANT SELECT, INSERT ON crecisol_c07_dependent_fixture.c07_case_event TO 'c07_dependent_writer_test'@'%';"
port="$(docker port "$NAME" 3306/tcp)"
port="${port##*:}"
[[ "$port" =~ ^[0-9]+$ && "$port" != 3306 ]]
export C07_DEPENDENT_FIXTURE_DSN="Server=127.0.0.1;Port=$port;Database=crecisol_c07_dependent_fixture;User ID=c07_dependent_writer_test;Password=$WRITER;SslMode=None;Pooling=false;Connection Timeout=20;Default Command Timeout=30"
export C07_DEPENDENT_FIXTURE_KEY="$(openssl rand -hex 32)"
export C07_DEPENDENT_TOKEN_A="$TOKEN_A" C07_DEPENDENT_TOKEN_B="$TOKEN_B" C07_DEPENDENT_TOKEN_ALT="$TOKEN_ALT"
dotnet run --no-build -c Release --project "$ROOT/backend/tests/Crecisol.C07DependentSecurity.MySqlTests/Crecisol.C07DependentSecurity.MySqlTests.csproj"
reject() {
 local error
 if error="$(sql "$1" 2>&1)"; then
  echo "FAIL C07 I07 SQL unexpected acceptance: $2" >&2; exit 1
 fi
 [[ "$error" == *"ERROR 1644 "* ]] || { echo "FAIL C07 I07 SQL wrong rejection: $2" >&2; exit 1; }
 echo "PASS C07 I07 SQL $2"
}
reject "UPDATE c07_offer SET used=0" "consumed QR reset denied"
reject "UPDATE c07_effect SET amount=1" "effect rewrite denied"
reject "DELETE FROM c07_effect" "effect deletion denied"
reject "UPDATE c07_case SET stage=1,revision=revision+1" "case reopen denied"
reject "UPDATE c07_case_event SET to_stage=1" "case event rewrite denied"
reject "DELETE FROM c07_case_event" "case event deletion denied"
[[ "$(sql "SELECT COUNT(*) FROM c07_effect")" == 3 ]]
[[ "$(sql "SELECT SUM(amount) FROM c07_effect")" == 3450 ]]
[[ "$(sql "SELECT SUM(used) FROM c07_offer")" == 3 ]]
[[ "$(sql "SELECT COUNT(*) FROM c07_case_event")" == 1 ]]
[[ "$(sql "SELECT SUM(revision) FROM c07_case")" == 7 ]]
echo "PASS C07 I07 final ledger: 3 effects, 3450 synthetic minor units, 1 case event, 6 direct SQL denials"

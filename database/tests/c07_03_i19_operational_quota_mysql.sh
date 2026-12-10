#!/usr/bin/env bash
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
NAME="crecisol-c07-i19-$$"
export MYSQL_ROOT_PASSWORD="$(openssl rand -hex 24)"
APP="$(openssl rand -hex 24)"
IMAGE='mysql:8.4@sha256:a81d043930e51745522bd5c430961cf8286f0a23f0a9a2a6e0108f7ea71b0902'
cleanup() { unset C07_I19_DSN MYSQL_ROOT_PASSWORD MYSQL_PWD APP; docker rm -f "$NAME" >/dev/null 2>&1 || true; }
trap cleanup EXIT
docker run --rm -d --name "$NAME" -p 127.0.0.1::3306 -e MYSQL_ROOT_PASSWORD -e MYSQL_DATABASE=crecisol_c05 "$IMAGE" >/dev/null
export MYSQL_PWD="$MYSQL_ROOT_PASSWORD"
sql() { docker exec -e MYSQL_PWD "$NAME" mysql -uroot -N -B -D crecisol_c05 -e "$1"; }
ready=0
for _ in $(seq 1 120); do
  if docker logs "$NAME" 2>&1 | grep -F 'MySQL init process done. Ready for start up.' >/dev/null &&
     docker exec -e MYSQL_PWD "$NAME" mysql --protocol=TCP -h127.0.0.1 -uroot -Nse 'SELECT 1' >/dev/null 2>&1; then
    sleep 1
    if docker exec -e MYSQL_PWD "$NAME" mysql --protocol=TCP -h127.0.0.1 -uroot -Nse 'SELECT 1' >/dev/null 2>&1; then ready=1; break; fi
  fi
  sleep 1
done
[[ "$ready" == 1 && "$(sql "SELECT VERSION() LIKE '8.4.%'")" == 1 ]]
for migration in 001_c05_identity_operational 002_c05_registration_proof_outbox 003_c05_pending_account_completion 004_c05_local_proof_delivery 005_c05_operational_login_directory 006_c05_operational_identity_flow 007_c05_passkeys 008_c05_terms_invitations 009_c05_pairing 010_c05_security_notices 011_c05_platform_recovery 012_c05_scoped_profile 013_c05_abuse_signals 014_c05_operator_recovery 015_c05_session_devices 016_c05_existing_identity_join 017_c05_totp_sha1_exclusive 018_c05_session_idle_policy; do
  docker exec -i -e MYSQL_PWD "$NAME" mysql -uroot crecisol_c05 < "$ROOT/database/migrations/$migration.sql"
done
sql "INSERT INTO c04_tenant_catalog VALUES
 (UNHEX('00000000000000000000000000000001'),'tenant-a','Tenant A',3,2,1,UTC_TIMESTAMP(6)),
 (UNHEX('00000000000000000000000000000002'),'tenant-b','Tenant B',3,2,1,UTC_TIMESTAMP(6)),
 (UNHEX('00000000000000000000000000000003'),'tenant-c','Tenant C',3,2,1,UTC_TIMESTAMP(6));
 INSERT INTO c04_verified_tenant_host VALUES
 ('tenant-a.example.test',UNHEX('00000000000000000000000000000001'),2,2,1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 1 DAY),
 ('tenant-b.example.test',UNHEX('00000000000000000000000000000002'),2,2,1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 1 DAY),
 ('tenant-c.example.test',UNHEX('00000000000000000000000000000003'),2,2,1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 1 DAY);
 INSERT INTO c05_identity_terms(tenant_id,terms_version,content_text,content_hash,published_at_utc,active)
 SELECT tenant_id,'local-v1','Synthetic quota test',UNHEX(SHA2('Synthetic quota test',256)),UTC_TIMESTAMP(6),TRUE FROM c04_tenant_catalog;
 CREATE USER 'c07_i19_runtime'@'%' IDENTIFIED BY '$APP';"
docker exec -i -e MYSQL_PWD "$NAME" mysql -uroot crecisol_c05 < "$ROOT/database/operations/c05_local_runtime_role.sql"
sql "GRANT 'c05_identity_local_runtime' TO 'c07_i19_runtime'@'%'; SET DEFAULT ROLE 'c05_identity_local_runtime' TO 'c07_i19_runtime'@'%';"
docker exec -i -e MYSQL_PWD "$NAME" mysql -uroot crecisol_c05 <<'SQL'
DELIMITER $$
CREATE TRIGGER i19_test_signal_failure BEFORE INSERT ON c05_identity_abuse_signal FOR EACH ROW
BEGIN
 IF NEW.tenant_id=UNHEX('00000000000000000000000000000003') AND NEW.signal_kind='ROUTE' THEN
  SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='I19_SIGNAL_FAILURE';
 END IF;
END$$
DELIMITER ;
SQL
mapping="$(docker port "$NAME" 3306/tcp)"
[[ "$mapping" =~ ^127\.0\.0\.1:[0-9]+$ ]]
port="$(printf '%s' "$mapping" | cut -d: -f2)"
[[ "$port" != 3306 ]]
export C07_I19_DSN="Server=127.0.0.1;Port=$port;Database=crecisol_c05;User ID=c07_i19_runtime;Password=$APP;SslMode=None;Pooling=false"
dotnet run --no-build -c Release --project "$ROOT/qa/c07_03_i19_runtime/Crecisol.C07OperationalQuota.Tests.csproj"
[[ "$(sql 'SELECT COUNT(*) FROM c05_identity_abuse_signal')" == 3 ]]
[[ "$(sql 'SELECT COUNT(*) FROM c05_identity_attempt_quota')" == 667 ]]
[[ "$(sql 'SELECT COUNT(*) FROM c05_platform_attempt_quota')" == 364 ]]
echo 'PASS I19 independent SQL: exact 667 tenant counters, three signals and 364 platform counters; disposable real schema'

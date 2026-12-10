#!/usr/bin/env bash
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
NAME="crecisol-c07-i19-$$"
export MYSQL_ROOT_PASSWORD="$(openssl rand -hex 24)"
APP="$(openssl rand -hex 24)"
IMAGE='mysql:8.4@sha256:a81d043930e51745522bd5c430961cf8286f0a23f0a9a2a6e0108f7ea71b0902'
cleanup() { unset C07_I19_DSN MYSQL_ROOT_PASSWORD MYSQL_PWD APP MAINT; docker rm -f "$NAME" >/dev/null 2>&1 || true; }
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
[[ "$(sql 'SELECT COUNT(*) FROM c05_identity_attempt_quota')" == 672 ]]
[[ "$(sql 'SELECT COUNT(*) FROM c05_platform_attempt_quota')" == 366 ]]
echo 'PASS I19 independent SQL: exact 672 tenant counters, three signals and 366 platform counters; disposable real schema'

# The original quota and bulkhead assertions above must pass first. Install
# maintenance only in this disposable container; never a live database.
MAINT="$(openssl rand -hex 24)"
docker exec -i -e MYSQL_PWD "$NAME" mysql -uroot crecisol_c05 < "$ROOT/database/operations/c07_quota_maintenance_local.sql"
sql "CREATE USER 'c07_i19_maintenance'@'localhost' IDENTIFIED BY '$MAINT';
 GRANT 'c07_quota_local_maintenance' TO 'c07_i19_maintenance'@'localhost';
 SET DEFAULT ROLE 'c07_quota_local_maintenance' TO 'c07_i19_maintenance'@'localhost';"
maint() { docker exec -e "MYSQL_PWD=$MAINT" "$NAME" mysql -uc07_i19_maintenance -N -B -D crecisol_c05 -e "SET time_zone='+00:00'; $1"; }
app_sql() { docker exec -e "MYSQL_PWD=$APP" "$NAME" mysql -uc07_i19_runtime -N -B -D crecisol_c05 -e "$1"; }
expect_error() {
  local expected="$1" output
  shift
  if output="$("$@" 2>&1)"; then echo 'NO-GO: expected database denial' >&2; exit 1; fi
  [[ "$output" == *"$expected"* ]]
}
[[ "$(sql "SELECT account_locked FROM mysql.user WHERE User='c07_quota_maintenance_definer' AND Host='localhost'")" == Y ]]
now="$(sql "SELECT TIMESTAMPDIFF(SECOND,'1970-01-01 00:00:00',UTC_TIMESTAMP(6)) DIV 60")"
[[ "$now" =~ ^[0-9]+$ ]]
old=$((now-3001)); cutoff=$((now-2880))
A="UNHEX('00000000000000000000000000000001')"
B="UNHEX('00000000000000000000000000000002')"
held="UNHEX(SHA2('I19_RETENTION_HELD',256))"
sql "INSERT INTO c05_identity_attempt_quota(tenant_id,bucket_hmac,window_utc,attempts)
 WITH RECURSIVE seq(n) AS (SELECT 1 UNION ALL SELECT n+1 FROM seq WHERE n<501)
 SELECT $A,UNHEX(SHA2(CONCAT('I19_RETENTION_',n),256)),$old,1 FROM seq;
 INSERT INTO c05_platform_attempt_quota(bucket_hmac,window_utc,attempts)
 WITH RECURSIVE seq(n) AS (SELECT 1 UNION ALL SELECT n+1 FROM seq WHERE n<501)
 SELECT UNHEX(SHA2(CONCAT('I19_RETENTION_',n),256)),$old,1 FROM seq;
 INSERT INTO c05_identity_attempt_quota VALUES
 ($A,$held,$old,81),($A,$held,$cutoff,1),($A,$held,$now,1),($B,$held,$old,1);
 INSERT INTO c05_platform_attempt_quota VALUES($held,$cutoff,1),($held,$now,1);
 INSERT INTO c05_identity_abuse_signal VALUES($A,$held,$old,'PEER',UTC_TIMESTAMP(6));"
audit_before="$(sql 'SELECT (SELECT COUNT(*) FROM c05_identity_audit),(SELECT COUNT(*) FROM c05_platform_identity_audit)')"
# A real privilege failure is required, not merely a failed connection.
expect_error 'ERROR 1370' app_sql "CALL c07_prune_tenant_quota($A,$cutoff)"
expect_error 'ERROR 1370' app_sql "CALL c07_prune_platform_quota($cutoff)"
expect_error 'ERROR 1142' app_sql "DELETE FROM c05_identity_attempt_quota WHERE tenant_id=$A"
expect_error 'ERROR 1142' maint 'SELECT * FROM c05_identity_attempt_quota'
expect_error 'ERROR 1142' maint 'DELETE FROM c05_platform_attempt_quota'
expect_error 'ERROR 1142' maint 'DELETE FROM c05_identity_abuse_signal'
expect_error 'ERROR 1142' maint 'DELETE FROM c05_identity_audit'
expect_error 'ERROR 1142' maint 'DELETE FROM c05_platform_identity_audit'
for value in NULL 0 "$now" "$((now-60))"; do
  expect_error C07_QUOTA_INVALID_CUTOFF_OR_SCOPE maint "CALL c07_prune_tenant_quota($A,$value)"
  expect_error C07_QUOTA_INVALID_CUTOFF_OR_SCOPE maint "CALL c07_prune_platform_quota($value)"
done
for scope in NULL "X'01'" "UNHEX(REPEAT('00',16))" "UNHEX(REPEAT('01',17))"; do
  expect_error C07_QUOTA_INVALID_CUTOFF_OR_SCOPE maint "CALL c07_prune_tenant_quota($scope,$cutoff)"
done
expect_error C07_QUOTA_INVALID_CUTOFF_OR_SCOPE maint "SET time_zone='+01:00'; CALL c07_prune_platform_quota($cutoff)"
# Root can set the session timestamp even on configurations where ordinary
# sessions cannot. The locked definer must still use the server's live clock.
expect_error C07_QUOTA_INVALID_CUTOFF_OR_SCOPE sql "SET time_zone='+00:00'; SET timestamp=2147483647; CALL c07_prune_platform_quota($now)"
expect_error C07_QUOTA_INVALID_CUTOFF_OR_SCOPE sql "SET time_zone='+00:00'; SET timestamp=2147483647; CALL c07_prune_tenant_quota($A,$now)"
[[ "$(maint "START TRANSACTION; CALL c07_prune_tenant_quota($A,$cutoff); ROLLBACK")" == 500 ]]
[[ "$(sql "SELECT COUNT(*) FROM c05_identity_attempt_quota WHERE tenant_id=$A AND window_utc=$old")" == 502 ]]
[[ "$(maint "CALL c07_prune_tenant_quota($A,$cutoff)")" == 500 ]]
[[ "$(maint "CALL c07_prune_tenant_quota($A,$cutoff)")" == 1 ]]
[[ "$(maint "CALL c07_prune_tenant_quota($A,$cutoff)")" == 0 ]]
[[ "$(maint "CALL c07_prune_platform_quota($cutoff)")" == 500 ]]
[[ "$(maint "CALL c07_prune_platform_quota($cutoff)")" == 1 ]]
[[ "$(maint "CALL c07_prune_platform_quota($cutoff)")" == 0 ]]
[[ "$(sql "SELECT COUNT(*) FROM c05_identity_attempt_quota WHERE tenant_id=$A AND bucket_hmac=$held AND window_utc IN($old,$cutoff,$now)")" == 3 ]]
[[ "$(sql "SELECT COUNT(*) FROM c05_identity_attempt_quota WHERE tenant_id=$B AND bucket_hmac=$held AND window_utc=$old")" == 1 ]]
[[ "$(sql "SELECT COUNT(*) FROM c05_platform_attempt_quota WHERE bucket_hmac=$held AND window_utc IN($cutoff,$now)")" == 2 ]]
[[ "$(sql 'SELECT COUNT(*) FROM c05_identity_attempt_quota')" == 676 ]]
[[ "$(sql 'SELECT COUNT(*) FROM c05_platform_attempt_quota')" == 368 ]]
[[ "$(sql 'SELECT COUNT(*) FROM c05_identity_abuse_signal')" == 4 ]]
[[ "$(sql 'SELECT (SELECT COUNT(*) FROM c05_identity_audit),(SELECT COUNT(*) FROM c05_platform_identity_audit)')" == "$audit_before" ]]
sql "DROP USER 'c07_i19_maintenance'@'localhost'"
docker exec -i -e MYSQL_PWD "$NAME" mysql -uroot crecisol_c05 < "$ROOT/database/operations/c07_quota_maintenance_local.down.sql"
[[ "$(sql "SELECT COUNT(*) FROM information_schema.routines WHERE routine_schema='crecisol_c05' AND routine_name IN('c07_prune_tenant_quota','c07_prune_platform_quota')")" == 0 ]]
[[ "$(sql "SELECT COUNT(*) FROM information_schema.statistics WHERE table_schema='crecisol_c05' AND index_name IN('ix_c07_tenant_quota_expiry','ix_c07_platform_quota_expiry')")" == 0 ]]
[[ "$(sql "SELECT COUNT(*) FROM mysql.user WHERE User IN('c07_quota_maintenance_definer','c07_quota_local_maintenance')")" == 0 ]]
unset MAINT
echo 'PASS I19 retention: bounded batches, real privileges, clock forgery denied, rollback and evidence preserved'

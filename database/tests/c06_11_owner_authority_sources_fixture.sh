#!/usr/bin/env bash
# Sourced only in the dedicated disposable 034 test mode. No live database.
# All identities and approvals are synthetic; root is the migration oracle,
# not an application operator, legal approver or cryptographic MFA verifier.
[[ "${C06_OWNER_ADMIN_SOURCE_TESTS:-0}" == 1 ]]
owner_up="$ROOT/database/migrations/034_c06_owner_authority_sources.sql"
owner_down="$ROOT/database/migrations/034_c06_owner_authority_sources.down.sql"
apply "$ROOT/database/migrations/025_c06_delegation_confirmation.sql"
apply "$owner_up"
assert "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='crecisol_c05' AND table_name IN('c06_owner_admin_authority','c06_owner_root_ceiling')" "2" "owner authority sources created"
assert "SELECT (SELECT COUNT(*) FROM c06_owner_admin_authority)+(SELECT COUNT(*) FROM c06_owner_root_ceiling)" "0" "no owner source backfilled"
apply "$owner_down"
assert "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='crecisol_c05' AND table_name IN('c06_owner_admin_authority','c06_owner_root_ceiling')" "0" "empty owner sources reversible"
apply "$owner_up"

OA="UNHEX(REPEAT('91',16))"
OB="UNHEX(REPEAT('92',16))"
OC="UNHEX(REPEAT('93',16))"
OD="UNHEX(REPEAT('94',16))"
OE="UNHEX(REPEAT('95',16))"
AP="UNHEX(REPEAT('96',16))"
AQ="UNHEX(REPEAT('97',16))"
AR="UNHEX(REPEAT('98',16))"
AS="UNHEX(REPEAT('99',16))"
ROOTREF="UNHEX(REPEAT('9a',16))"
ROOTREF2="UNHEX(REPEAT('9b',16))"
SOURCE="UNHEX(REPEAT('9c',16))"
OTHER_SOURCE="UNHEX(REPEAT('9d',16))"
ZERO="UNHEX(REPEAT('00',16))"
from="UTC_TIMESTAMP(6)"
until="UTC_TIMESTAMP(6)+INTERVAL 30 MINUTE"
sql "INSERT INTO c06_delegation_lab_entitlement VALUES($T,1,1,$PAST,$END),($U,1,1,$PAST,$END);
 INSERT INTO c05_identity_resource_grant VALUES
 ($T,$SOURCE,$A,$BR,NULL,2,'RESOURCE_READ',$A,$PAST,$END,NULL,1),
 ($U,$SOURCE,$C,$BR,NULL,2,'RESOURCE_READ',$C,$PAST,$END,NULL,1);"
owner_approval() {
  # tenant, authority, approval, owner account, membership, mask,
  # branch, resource, action, assign, revoke, entitlement revision, until
  printf "INSERT INTO c06_owner_admin_authority(tenant_id,authority_id,approval_ref,owner_account_id,owner_membership_id,account_revision,membership_revision,entitlement_revision,revision,action_mask,branch_id,resource_id,action_id,may_assign,may_revoke,valid_from_utc,valid_until_utc,recorded_at_utc,revoked_at_utc) VALUES(%s,%s,%s,%s,%s,1,1,%s,1,%s,%s,%s,%s,%s,%s,%s,%s,%s,NULL)" "$1" "$2" "$3" "$4" "$5" "${12:-1}" "$6" "$7" "$8" "$9" "${10}" "${11}" "$from" "${13:-$until}" "$from"
}
owner_root() {
  # tenant, reference, owner account, membership, branch, resource,
  # resource owner, source grant, source revision, entitlement revision,
  # ceiling flags, until
  printf "INSERT INTO c06_owner_root_ceiling(tenant_id,root_approval_ref,owner_account_id,owner_membership_id,branch_id,resource_id,action_id,account_revision,membership_revision,entitlement_revision,ceiling_revision,source_grant_id,source_revision,resource_owner_account_id,may_assign,may_revoke,valid_from_utc,valid_until_utc,recorded_at_utc,revision,revoked_at_utc) VALUES(%s,%s,%s,%s,%s,%s,%s,1,1,%s,1,%s,%s,%s,%s,%s,%s,%s,%s,1,NULL)" "$1" "$2" "$3" "$4" "$5" "$6" "$ACTION" "${10:-1}" "$8" "$9" "$7" "${11:-1}" "${12:-1}" "$from" "${13:-$until}" "$from"
}
role_sql="$(owner_approval "$T" "$OA" "$AP" "$A" "$MA" 3 NULL NULL NULL 0 0)"
scope_sql="$(owner_approval "$T" "$OB" "$AQ" "$A" "$MA" 12 "$BR" "$RES" "$ACTION" 1 1)"
root_sql="$(owner_root "$T" "$ROOTREF" "$A" "$MA" "$BR" "$RES" "$B" "$SOURCE" 1 1 1 0)"
reject "$(owner_approval "$T" "$OA" "$AP" "$B" "$MB" 3 NULL NULL NULL 0 0)" "non-owner cannot acquire administrative approval" 1644
reject "$(owner_approval "$T" "$OA" "$AP" "$C" "$MC" 3 NULL NULL NULL 0 0)" "foreign owner membership" 1644
reject "$(owner_approval "$T" "$OA" "$AP" "$B" "$MA" 3 NULL NULL NULL 0 0)" "owner account membership mismatch" 1644
reject "$(owner_approval "$T" "$OA" "$AP" "$A" "$MA" 3 NULL NULL NULL 0 0 2)" "stale entitlement approval" 1644
reject "$(owner_approval "$T" "$OA" "$AP" "$A" "$MA" 3 NULL NULL NULL 0 0 1 'UTC_TIMESTAMP(6)+INTERVAL 2 HOUR')" "approval cannot outlive entitlement" 1644
reject "$(owner_approval "$T" "$OA" "$ZERO" "$A" "$MA" 3 NULL NULL NULL 0 0)" "empty independent approval reference" 3819
reject "$(owner_approval "$T" "$OA" "$AP" "$A" "$MA" 7 NULL NULL NULL 0 0)" "mixed catalogue and ceiling administration denied" 3819
reject "$(owner_approval "$T" "$OA" "$AP" "$A" "$MA" 3 NULL NULL NULL 1 0)" "role approval cannot include ceiling flags" 3819
reject "$(owner_approval "$T" "$OA" "$AP" "$A" "$MA" 4 "$BR" "$RES" NULL 1 1)" "nullable scoped action cannot bypass closed mask" 3819
reject "$(owner_approval "$T" "$OA" "$AP" "$A" "$MA" 4 "$BR" "$RES" "'cases.read'" 1 1)" "unregistered action cannot be administered" 3819
reject "$(owner_approval "$T" "$OA" "$AP" "$A" "$MA" 4 "$BR2" "$RES" "$ACTION" 1 1)" "approval scope exact resource and branch" 1644
reject "$(owner_approval "$T" "$OA" "$AP" "$A" "$MA" 4 "$BR" "$RES" "$ACTION" 0 0)" "empty issuance flags denied" 3819
reject "$(owner_approval "$T" "$OA" "$AP" "$A" "$MA" 8 "$BR" "$RES" "$ACTION" 1 0)" "revoke-only approval cannot issue flags" 3819

reject "$(owner_root "$T" "$ROOTREF" "$B" "$MB" "$BR" "$RES" "$B" "$SOURCE" 1)" "recipient cannot bootstrap root ceiling" 1644
reject "$(owner_root "$T" "$ROOTREF" "$A" "$MA" "$BR2" "$RES" "$B" "$SOURCE" 1)" "root scope cannot cross branch" 1644
reject "$(owner_root "$T" "$ROOTREF" "$A" "$MA" "$BR" "$RES" "$C" "$SOURCE" 1)" "root owner source cannot substitute private owner" 1644
reject "$(owner_root "$T" "$ROOTREF" "$A" "$MA" "$BR" "$RES" "$B" "$OTHER_SOURCE" 1)" "invented effective source denied" 1644
reject "$(owner_root "$T" "$ROOTREF" "$A" "$MA" "$BR" "$RES" "$B" "$SOURCE" 2)" "stale effective source revision" 1644
reject "$(owner_root "$T" "$ROOTREF" "$A" "$MA" "$BR" "$RES" "$B" "$SOURCE" 1 2)" "stale root entitlement" 1644
reject "$(owner_root "$T" "$ROOTREF" "$A" "$MA" "$BR" "$RES" "$B" "$SOURCE" 1 1 1 1 'UTC_TIMESTAMP(6)+INTERVAL 2 HOUR')" "root cannot amplify expiration" 1644
reject "START TRANSACTION; UPDATE c05_identity_resource_grant SET revoked_at_utc=UTC_TIMESTAMP(6) WHERE tenant_id=$T AND grant_id=$SOURCE; $root_sql" "revoked source cannot establish root" 1644
reject "START TRANSACTION; UPDATE c06_delegation_ceiling SET revision=2,revoked_at_utc=UTC_TIMESTAMP(6) WHERE tenant_id=$T AND actor_membership_id=$MA AND branch_id=$BR AND resource_id=$RES; $root_sql" "revoked ceiling cannot establish root" 1644
reject "START TRANSACTION; UPDATE c05_identity_branch SET active=0 WHERE tenant_id=$T AND branch_id=$BR; $root_sql" "inactive branch cannot establish root" 1644
reject "START TRANSACTION; INSERT INTO c05_identity_resource_grant VALUES($T,$OTHER_SOURCE,$A,$BR,$RES,1,'RESOURCE_READ',$A,$PAST,$END,NULL,1); $root_sql" "ambiguous owner read cannot establish root" 1644
assert "SELECT (SELECT COUNT(*) FROM c06_owner_admin_authority)+(SELECT COUNT(*) FROM c06_owner_root_ceiling)" "0" "denials leave no approval"

sql "START TRANSACTION; $role_sql; $scope_sql; $root_sql; ROLLBACK;"
assert "SELECT (SELECT COUNT(*) FROM c06_owner_admin_authority)+(SELECT COUNT(*) FROM c06_owner_root_ceiling)" "0" "owner source transaction rollback"
sql "$role_sql; $scope_sql; $root_sql;
 $(owner_approval "$U" "$OA" "$AP" "$C" "$MC" 3 NULL NULL NULL 0 0);
 $(owner_root "$U" "$ROOTREF" "$C" "$MC" "$BR" "$RES" "$C" "$SOURCE" 1);
 $(owner_approval "$T" "$OC" "$AR" "$A" "$MA" 8 "$BR" "$RES" "$ACTION" 0 0);"
assert "SELECT COUNT(*) FROM c06_owner_admin_authority WHERE authority_id=$OA AND approval_ref=$AP" "2" "same authority reference isolated by tenant"
assert "SELECT COUNT(*) FROM c06_owner_root_ceiling WHERE root_approval_ref=$ROOTREF AND source_grant_id=$SOURCE" "2" "colliding root reference isolated by tenant"

# Optional .NET reader mode uses a separate least-privilege user, not the
# operational runtime role. Only metadata columns required by joins.
run_owner_reader() {
  local phase="$1"
  [[ "${C06_OWNER_ADMIN_READER_TESTS:-0}" == 1 ]] || return 0
  local password port
  password="$(openssl rand -hex 24)"
  sql "CREATE USER 'c06_owner_reader_test'@'%' IDENTIFIED BY '$password';
    GRANT SELECT ON crecisol_c05.c06_owner_admin_authority TO 'c06_owner_reader_test'@'%';
    GRANT SELECT ON crecisol_c05.c06_owner_root_ceiling TO 'c06_owner_reader_test'@'%';
    GRANT SELECT ON crecisol_c05.c06_delegation_ceiling TO 'c06_owner_reader_test'@'%';
    GRANT SELECT ON crecisol_c05.c06_delegation_lab_entitlement TO 'c06_owner_reader_test'@'%';
    GRANT SELECT ON crecisol_c05.c05_identity_resource_grant TO 'c06_owner_reader_test'@'%';
    GRANT SELECT ON crecisol_c05.c05_identity_membership TO 'c06_owner_reader_test'@'%';
    GRANT SELECT ON crecisol_c05.c05_identity_branch TO 'c06_owner_reader_test'@'%';
    GRANT SELECT ON crecisol_c05.c04_tenant_catalog TO 'c06_owner_reader_test'@'%';
    GRANT SELECT(account_id,account_state,security_revision,mailbox_verified_at_utc)
      ON crecisol_c05.c05_identity_account TO 'c06_owner_reader_test'@'%';
    GRANT SELECT(tenant_id,branch_id,resource_id,resource_state,owner_account_id)
      ON crecisol_c05.c05_identity_private_resource TO 'c06_owner_reader_test'@'%';"
  port="$(docker port "$NAME" 3306/tcp | sed -n 's/^127\.0\.0\.1://p')"
  [[ "$port" =~ ^[0-9]+$ && "$port" != 3306 ]]
  C06_OWNER_AUTHORITY_READER_PHASE="$phase" \
  C06_OWNER_AUTHORITY_SOURCE_DSN="Server=127.0.0.1;Port=$port;Database=crecisol_c05;User ID=c06_owner_reader_test;Password=$password;SslMode=None;Pooling=False" \
    dotnet run -c Release --project "$ROOT/backend/tests/Crecisol.C06Delegation.MySqlTests/Crecisol.C06Delegation.MySqlTests.csproj"
  sql "DROP USER 'c06_owner_reader_test'@'%'"
}
run_owner_reader current

reject "$(owner_approval "$T" "$OD" "$AP" "$A" "$MA" 3 NULL NULL NULL 0 0)" "independent approval reference cannot be reused" 1062
reject "$(owner_root "$T" "$ROOTREF2" "$A" "$MA" "$BR" "$RES" "$B" "$SOURCE" 1)" "one root source per exact ceiling" 1062
reject "UPDATE c06_owner_admin_authority SET action_mask=12 WHERE tenant_id=$T AND authority_id=$OA" "cannot widen existing approval" 1644
reject "UPDATE c06_owner_admin_authority SET approval_ref=$AS WHERE tenant_id=$T AND authority_id=$OA" "approval provenance immutable" 1644
reject "UPDATE c06_owner_root_ceiling SET source_revision=2 WHERE tenant_id=$T AND root_approval_ref=$ROOTREF" "root source immutable" 1644
reject "UPDATE c06_owner_root_ceiling SET valid_until_utc=UTC_TIMESTAMP(6)+INTERVAL 2 HOUR WHERE tenant_id=$T" "root window immutable" 1644
reject "DELETE FROM c06_owner_admin_authority WHERE tenant_id=$T" "owner approval history cannot be erased" 1644
reject "DELETE FROM c06_owner_root_ceiling WHERE tenant_id=$T" "root history cannot be erased" 1644
sql "START TRANSACTION; UPDATE c06_owner_admin_authority SET revision=2,revoked_at_utc=UTC_TIMESTAMP(6) WHERE tenant_id=$T AND authority_id=$OA;
 UPDATE c06_owner_root_ceiling SET revision=2,revoked_at_utc=UTC_TIMESTAMP(6) WHERE tenant_id=$T AND root_approval_ref=$ROOTREF; ROLLBACK;"
assert "SELECT COUNT(*) FROM c06_owner_root_ceiling WHERE revision=1 AND revoked_at_utc IS NULL" "2" "root withdrawal rollback"
assert "SELECT COUNT(*) FROM c06_owner_admin_authority WHERE revision=1 AND revoked_at_utc IS NULL" "4" "approval withdrawal rollback"
sql "UPDATE c06_owner_admin_authority SET revision=2,revoked_at_utc=UTC_TIMESTAMP(6) WHERE tenant_id=$T AND authority_id=$OA;
 UPDATE c06_owner_root_ceiling SET revision=2,revoked_at_utc=UTC_TIMESTAMP(6) WHERE tenant_id=$T AND root_approval_ref=$ROOTREF;"
reject "UPDATE c06_owner_admin_authority SET revision=1,revoked_at_utc=NULL WHERE tenant_id=$T AND authority_id=$OA" "withdrawn approval cannot revive" 1644
reject "UPDATE c06_owner_root_ceiling SET revision=1,revoked_at_utc=NULL WHERE tenant_id=$T AND root_approval_ref=$ROOTREF" "withdrawn root cannot revive" 1644
reject "$(owner_approval "$T" "$OE" "$AP" "$A" "$MA" 3 NULL NULL NULL 0 0)" "withdrawn approval reference cannot recycle" 1062
reject "$(owner_root "$T" "$ROOTREF2" "$A" "$MA" "$BR" "$RES" "$B" "$SOURCE" 1)" "withdrawn root scope cannot recycle" 1062
assert "SELECT COUNT(*) FROM c06_owner_admin_authority WHERE tenant_id=$U AND revision=1 AND revoked_at_utc IS NULL" "1" "tenant B approval unchanged"
assert "SELECT COUNT(*) FROM c06_owner_root_ceiling WHERE tenant_id=$U AND revision=1 AND revoked_at_utc IS NULL" "1" "tenant B root unchanged"
run_owner_reader withdrawn

# The real inherited application role must not see or mutate new sources.
owner_password="$(openssl rand -hex 24)"
sql "CREATE USER 'c06_owner_source_test'@'localhost' IDENTIFIED BY '$owner_password';
 GRANT 'c05_identity_local_runtime' TO 'c06_owner_source_test'@'localhost';
 SET DEFAULT ROLE 'c05_identity_local_runtime' TO 'c06_owner_source_test'@'localhost';"
owner_runtime() { docker exec -e "MYSQL_PWD=$owner_password" "$NAME" mysql --protocol=SOCKET -uc06_owner_source_test -N -B -D crecisol_c05 -e "$1"; }
for table in c06_owner_admin_authority c06_owner_root_ceiling; do
  for stmt in "SELECT COUNT(*) FROM $table" "DELETE FROM $table WHERE tenant_id=$T" "UPDATE $table SET revision=2 WHERE tenant_id=$T" "INSERT INTO $table SELECT * FROM $table WHERE tenant_id=$T"; do
    if error="$(owner_runtime "$stmt" 2>&1)"; then echo "FAIL C06-11 owner source runtime permitted" >&2; exit 1; fi
    [[ "$error" == *"ERROR 1142 "* ]] || { echo "FAIL C06-11 unexpected source runtime rejection" >&2; exit 1; }
    echo "PASS C06-11 OWNER SOURCE runtime denied $table"
  done
done
sql "DROP USER 'c06_owner_source_test'@'localhost'"
[[ "$(sql "SHOW GRANTS FOR 'c05_identity_local_runtime'")" == "$before_grants" ]]
assert "SELECT COUNT(*) FROM c06_delegation_ceiling" "2" "no operational ceiling minted by source"
assert "SELECT COUNT(*) FROM c06_delegation_role" "2" "no role minted by source"
assert "SELECT COUNT(*) FROM c06_delegation_grant" "0" "no delegation grant minted by source"
assert "SELECT COUNT(*) FROM c05_identity_resource_grant" "2" "existing source grants unchanged"
if error="$(apply "$owner_down" 2>&1)"; then echo "FAIL C06-11 owner approval history dropped" >&2; exit 1; fi
[[ "$error" == *"ERROR 1644 "* ]]
assert "SELECT COUNT(*) FROM c06_owner_admin_authority" "4" "populated rollback preserves all approvals"
assert "SELECT COUNT(*) FROM c06_owner_root_ceiling" "2" "populated rollback preserves root sources"
if [[ "${C06_OWNER_ADMIN_READER_TESTS:-0}" == 1 ]]; then
  sql "UPDATE c06_delegation_lab_entitlement SET revision=2 WHERE tenant_id=$T;
    UPDATE c05_identity_resource_grant SET revoked_at_utc=UTC_TIMESTAMP(6) WHERE tenant_id=$U AND grant_id=$SOURCE;"
  run_owner_reader stale
fi
echo "PASS C06-11 OWNER SOURCES real MySQL rejected=$rejected; no new runtime grant or owner operation activated"

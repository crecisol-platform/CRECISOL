#!/usr/bin/env bash
# Dedicated disposable MySQL 8.4 fixture. No production approvals or grants.
[[ "${C06_OWNER_ROLE_FLOW_TESTS:-0}" == 1 ]]
role_up="$ROOT/database/migrations/035_c06_owner_role_transition.sql"
role_down="$ROOT/database/migrations/035_c06_owner_role_transition.down.sql"
apply "$ROOT/database/migrations/025_c06_delegation_confirmation.sql"
apply "$ROOT/database/migrations/034_c06_owner_authority_sources.sql"
apply "$role_up"
assert "SELECT (SELECT COUNT(*) FROM c06_owner_role_confirmation)+(SELECT COUNT(*) FROM c06_owner_role_event)" "0" "owner role history starts empty"
apply "$role_down"
assert "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='crecisol_c05' AND table_name IN('c06_owner_role_confirmation','c06_owner_role_event')" "0" "empty owner role migration reversible"
apply "$role_up"
custom_proof_up="$ROOT/database/migrations/056_c06_custom_role_confirmation.sql"
custom_proof_down="$ROOT/database/migrations/056_c06_custom_role_confirmation.down.sql"
apply "$custom_proof_up"
apply "$custom_proof_down"
apply "$custom_proof_up"
for invalid_role in tenant-admin tenant-custom-a tenant-custom-Admin tenant-custom-9abc tenant-custom-a_b; do
  reject "INSERT INTO c06_delegation_role VALUES($T,UNHEX(REPEAT('69',16)),'$invalid_role',1,$PAST,NULL)" "invalid custom role code $invalid_role" 3819 ck_c06_dr_custom_code
done
AO="UNHEX(REPEAT('91',16))"
AP="UNHEX(REPEAT('96',16))"
SO="UNHEX(REPEAT('92',16))"
SP="UNHEX(REPEAT('97',16))"
VR="UNHEX(REPEAT('66',16))"
sql "INSERT INTO c06_delegation_lab_entitlement VALUES($T,1,1,$PAST,$END),($U,1,1,$PAST,$END);
 INSERT INTO c06_owner_admin_authority
 (tenant_id,authority_id,approval_ref,owner_account_id,owner_membership_id,account_revision,membership_revision,
  entitlement_revision,revision,action_mask,branch_id,resource_id,action_id,may_assign,may_revoke,valid_from_utc,
  valid_until_utc,recorded_at_utc,revoked_at_utc)
 VALUES($T,$AO,$AP,$A,$MA,1,1,1,1,3,NULL,NULL,NULL,0,0,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 30 MINUTE,UTC_TIMESTAMP(6),NULL),
 ($T,$SO,$SP,$A,$MA,1,1,1,1,1,NULL,NULL,NULL,0,0,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 30 MINUTE,UTC_TIMESTAMP(6),NULL);
 INSERT INTO c06_delegation_role VALUES($U,$VR,'tenant-viewer',1,$PAST,NULL);"
role_flow_password="$(openssl rand -hex 24)"
role_fixture_password="$(openssl rand -hex 24)"
role_rollback_password="$(openssl rand -hex 24)"
sql "CREATE USER 'c06_owner_role_flow'@'%' IDENTIFIED BY '$role_flow_password';
 CREATE USER 'c06_owner_role_fixture'@'%' IDENTIFIED BY '$role_fixture_password';
 CREATE USER 'c06_owner_role_rollback'@'%' IDENTIFIED BY '$role_rollback_password';"
for principal in c06_owner_role_flow c06_owner_role_rollback; do
  sql "GRANT 'c05_identity_local_runtime' TO '$principal'@'%';
    SET DEFAULT ROLE 'c05_identity_local_runtime' TO '$principal'@'%';
    GRANT SELECT ON crecisol_c05.c06_owner_admin_authority TO '$principal'@'%';
    GRANT SELECT ON crecisol_c05.c06_delegation_lab_entitlement TO '$principal'@'%';
    GRANT SELECT ON crecisol_c05.c06_delegation_role TO '$principal'@'%';
    GRANT SELECT,INSERT ON crecisol_c05.c06_owner_role_confirmation TO '$principal'@'%';
    GRANT UPDATE(consumed_at_utc,accepted_step) ON crecisol_c05.c06_owner_role_confirmation TO '$principal'@'%';
    GRANT SELECT ON crecisol_c05.c06_owner_role_event TO '$principal'@'%';"
done
sql "GRANT INSERT ON crecisol_c05.c06_owner_role_event TO 'c06_owner_role_flow'@'%';
 GRANT SELECT ON crecisol_c05.c05_identity_account TO 'c06_owner_role_fixture'@'%';
 GRANT SELECT ON crecisol_c05.c05_identity_membership TO 'c06_owner_role_fixture'@'%';
 GRANT SELECT,INSERT ON crecisol_c05.c04_verified_tenant_host TO 'c06_owner_role_fixture'@'%';
 GRANT SELECT,INSERT ON crecisol_c05.c05_identity_mfa_factor TO 'c06_owner_role_fixture'@'%';
 GRANT SELECT,INSERT ON crecisol_c05.c05_identity_session TO 'c06_owner_role_fixture'@'%';
 GRANT SELECT,INSERT ON crecisol_c05.c05_identity_terms TO 'c06_owner_role_fixture'@'%';
 GRANT SELECT,INSERT ON crecisol_c05.c05_identity_terms_acceptance TO 'c06_owner_role_fixture'@'%';
 GRANT SELECT ON crecisol_c05.c05_identity_audit TO 'c06_owner_role_fixture'@'%';
 GRANT SELECT ON crecisol_c05.c06_owner_admin_authority TO 'c06_owner_role_fixture'@'%';
 GRANT UPDATE(revision,revoked_at_utc) ON crecisol_c05.c06_owner_admin_authority TO 'c06_owner_role_fixture'@'%';
 GRANT SELECT ON crecisol_c05.c06_owner_role_confirmation TO 'c06_owner_role_fixture'@'%';
 GRANT SELECT ON crecisol_c05.c06_owner_role_event TO 'c06_owner_role_fixture'@'%';
 GRANT SELECT ON crecisol_c05.c06_delegation_role TO 'c06_owner_role_fixture'@'%';
 GRANT SELECT ON crecisol_c05.c06_delegation_grant TO 'c06_owner_role_fixture'@'%';"
role_flow_port="$(docker port "$NAME" 3306/tcp | sed -n 's/^127\.0\.0\.1://p')"
[[ "$role_flow_port" =~ ^[0-9]+$ && "$role_flow_port" != 3306 ]]
role_writer() { docker exec -e "MYSQL_PWD=$role_flow_password" "$NAME" mysql --protocol=TCP -h127.0.0.1 -uc06_owner_role_flow -N -B -D crecisol_c05 -e "$1"; }
for stmt in "INSERT INTO c06_delegation_role VALUES($T,$VR,'tenant-viewer',1,$PAST,NULL)" \
  "UPDATE c06_delegation_role SET revision=2,retired_at_utc=UTC_TIMESTAMP(6) WHERE tenant_id=$T" \
  "DELETE FROM c06_delegation_role WHERE tenant_id=$T" \
  "UPDATE c06_owner_admin_authority SET revision=2,revoked_at_utc=UTC_TIMESTAMP(6) WHERE tenant_id=$T"; do
  if error="$(role_writer "$stmt" 2>&1)"; then echo "FAIL C06-11 direct owner role writer privilege" >&2; exit 1; fi
  [[ "$error" == *"ERROR 1142 "* || "$error" == *"ERROR 1143 "* ]]
  echo "PASS C06-11 owner role writer cannot mutate authority or role directly"
done
C06_OWNER_ROLE_FIXTURE_DSN="Server=127.0.0.1;Port=$role_flow_port;Database=crecisol_c05;User ID=c06_owner_role_fixture;Password=$role_fixture_password;SslMode=None;Pooling=False" \
C06_OWNER_ROLE_FLOW_DSN="Server=127.0.0.1;Port=$role_flow_port;Database=crecisol_c05;User ID=c06_owner_role_flow;Password=$role_flow_password;SslMode=None;Pooling=False" \
C06_OWNER_ROLE_ROLLBACK_DSN="Server=127.0.0.1;Port=$role_flow_port;Database=crecisol_c05;User ID=c06_owner_role_rollback;Password=$role_rollback_password;SslMode=None;Pooling=False" \
 dotnet run -c Release --project "$ROOT/backend/tests/Crecisol.C06Delegation.FlowTests/Crecisol.C06Delegation.FlowTests.csproj"
assert "SELECT COUNT(*) FROM c06_owner_role_event" "5" "three predefined and two custom immutable owner role events"
assert "SELECT COUNT(*) FROM c06_owner_role_confirmation WHERE consumed_at_utc IS NOT NULL" "5" "five separate consumed MFA proofs"
assert "SELECT COUNT(*) FROM c06_owner_role_confirmation WHERE consumed_at_utc IS NULL" "2" "withdrawn and losing proofs remain unconsumed"
assert "SELECT CONCAT(revision,':',retired_at_utc IS NOT NULL) FROM c06_delegation_role WHERE tenant_id=$T AND role_id=$VR" "2:1" "owner role terminal retirement"
assert "SELECT COUNT(*) FROM c06_delegation_role WHERE tenant_id=$U AND role_id=$VR AND revision=1 AND retired_at_utc IS NULL" "1" "foreign role untouched"
assert "SELECT COUNT(*) FROM c06_delegation_role" "6" "no extra role mutation"
assert "SELECT CONCAT(revision,':',retired_at_utc IS NOT NULL) FROM c06_delegation_role WHERE tenant_id=$T AND role_code='tenant-custom-operaciones'" "2:1" "custom registry lifecycle persisted"
if error="$(apply "$custom_proof_down" 2>&1)"; then echo "FAIL populated custom role confirmation reversal" >&2; exit 1; fi
[[ "$error" == *"ERROR 1644 "* && "$error" == *"C06 custom role confirmation history must be preserved"* ]]
if error="$(apply "$custom_registry_down" 2>&1)"; then echo "FAIL populated custom role registry reversal" >&2; exit 1; fi
[[ "$error" == *"ERROR 1644 "* && "$error" == *"C06 custom role history must be preserved"* ]]
assert "SELECT COUNT(*) FROM c06_delegation_ceiling" "2" "no ceiling issued by role flow"
assert "SELECT COUNT(*) FROM c06_delegation_grant" "0" "no private read grant issued"
assert "SELECT COUNT(*) FROM c06_owner_admin_authority WHERE tenant_id=$T AND revision=2 AND revoked_at_utc IS NOT NULL" "2" "both fixture approvals withdrawn and no catalog mint"
assert "SELECT COUNT(*) FROM c06_owner_role_confirmation" "7" "catalog adds no hidden confirmation"
reject "UPDATE c06_owner_role_event SET revision=1" "owner role event immutable" 1644
reject "DELETE FROM c06_owner_role_event" "owner role event history immutable" 1644
reject "UPDATE c06_owner_role_confirmation SET consumed_at_utc=NULL,accepted_step=NULL WHERE consumed_at_utc IS NOT NULL" "owner role proof cannot revive" 1644
reject "DELETE FROM c06_owner_role_confirmation" "owner role proof history immutable" 1644
reject "INSERT INTO c06_owner_role_event(tenant_id,event_id,challenge_hmac,role_id,revision,recorded_at_utc) VALUES($T,UNHEX(REPEAT('88',16)),UNHEX(REPEAT('88',32)),$VR,2,UTC_TIMESTAMP(6))" "owner role event requires exact consumed proof" 1644
if error="$(apply "$role_down" 2>&1)"; then echo "FAIL C06-11 populated owner role rollback" >&2; exit 1; fi
[[ "$error" == *"ERROR 1644 "* ]]
assert "SELECT COUNT(*) FROM c06_owner_role_event" "5" "populated down preserves owner role history"
[[ "$(sql "SHOW GRANTS FOR 'c05_identity_local_runtime'")" == "$before_grants" ]]
sql "DROP USER 'c06_owner_role_flow'@'%','c06_owner_role_fixture'@'%','c06_owner_role_rollback'@'%';"
echo "PASS C06-11 OWNER ROLE MYSQL actual C05 MFA, role CAS, immutable events, rollback and no runtime privilege changes"

#!/usr/bin/env bash
# Dedicated disposable MySQL 8.4 + actual C05 cryptographic TOTP and HTTP.
# Only the test principals below receive grants; production role unchanged.
[[ "${C06_OWNER_CEILING_FLOW_TESTS:-0}" == 1 ]]
apply "$ROOT/database/migrations/025_c06_delegation_confirmation.sql"
apply "$ROOT/database/migrations/026_c06_delegation_authority.sql"
apply "$ROOT/database/migrations/028_c06_delegation_cycle_head.sql"
apply "$ROOT/database/migrations/034_c06_owner_authority_sources.sql"
apply "$ROOT/database/migrations/036_c06_owner_ceiling_transition.sql"
E="UNHEX(REPEAT('e1',16))"
F="UNHEX(REPEAT('e2',16))"
MR="UNHEX(REPEAT('e3',16))"
AUTH="UNHEX(REPEAT('91',16))"
APP="UNHEX(REPEAT('96',16))"
REVOKE_AUTH="UNHEX(REPEAT('92',16))"
REVOKE_APP="UNHEX(REPEAT('97',16))"
ROOTREF="UNHEX(REPEAT('9a',16))"
SOURCE="UNHEX(REPEAT('9c',16))"
OTHER_SOURCE="UNHEX(REPEAT('9d',16))"
sql "INSERT INTO c05_identity_account(account_id,login_lookup_hmac,mailbox_ciphertext,mailbox_nonce,mailbox_tag,mailbox_key_version,password_phc,mailbox_verified_at_utc,account_state,created_at_utc,updated_at_utc) VALUES
 ($E,UNHEX(REPEAT('e1',32)),X'00',REPEAT(X'00',12),REPEAT(X'00',16),1,'synthetic',UTC_TIMESTAMP(6),1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)),
 ($F,UNHEX(REPEAT('e2',32)),X'00',REPEAT(X'00',12),REPEAT(X'00',16),1,'synthetic',UTC_TIMESTAMP(6),1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6));
 INSERT INTO c05_identity_membership(tenant_id,membership_id,account_id,membership_state,role_code,granted_at_utc,expires_at_utc,created_at_utc) VALUES
 ($T,$MR,$E,1,'ADMIN',$PAST,UTC_TIMESTAMP(6)+INTERVAL 1 DAY,$PAST),
 ($U,$MR,$F,1,'ADMIN',$PAST,UTC_TIMESTAMP(6)+INTERVAL 1 DAY,$PAST);
 INSERT INTO c06_delegation_lab_entitlement VALUES($T,1,1,$PAST,$END),($U,1,1,$PAST,$END);
 INSERT INTO c05_identity_resource_grant VALUES
 ($T,$SOURCE,$A,$BR,NULL,2,'RESOURCE_READ',$A,$PAST,$END,NULL,1),
 ($T,$OTHER_SOURCE,$E,$BR,NULL,2,'RESOURCE_READ',$A,$PAST,$END,NULL,1),
 ($U,$SOURCE,$C,$BR,NULL,2,'RESOURCE_READ',$C,$PAST,$END,NULL,1);
 INSERT INTO c06_owner_admin_authority
 (tenant_id,authority_id,approval_ref,owner_account_id,owner_membership_id,account_revision,membership_revision,entitlement_revision,revision,action_mask,branch_id,resource_id,action_id,may_assign,may_revoke,valid_from_utc,valid_until_utc,recorded_at_utc,revoked_at_utc)
 VALUES($T,$AUTH,$APP,$A,$MA,1,1,1,1,4,$BR,$RES,$ACTION,1,1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 30 MINUTE,UTC_TIMESTAMP(6),NULL),
 ($U,$AUTH,$APP,$C,$MC,1,1,1,1,4,$BR,$RES,$ACTION,1,1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 30 MINUTE,UTC_TIMESTAMP(6),NULL),
 ($T,$REVOKE_AUTH,$REVOKE_APP,$A,$MA,1,1,1,1,8,$BR,$RES,$ACTION,0,0,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 30 MINUTE,UTC_TIMESTAMP(6),NULL);
 INSERT INTO c06_owner_root_ceiling
 (tenant_id,root_approval_ref,owner_account_id,owner_membership_id,branch_id,resource_id,action_id,account_revision,membership_revision,entitlement_revision,ceiling_revision,source_grant_id,source_revision,resource_owner_account_id,may_assign,may_revoke,valid_from_utc,valid_until_utc,recorded_at_utc,revision,revoked_at_utc)
 VALUES($T,$ROOTREF,$A,$MA,$BR,$RES,$ACTION,1,1,1,1,$SOURCE,1,$B,1,0,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 30 MINUTE,UTC_TIMESTAMP(6),1,NULL),
 ($U,$ROOTREF,$C,$MC,$BR,$RES,$ACTION,1,1,1,1,$SOURCE,1,$C,1,0,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 30 MINUTE,UTC_TIMESTAMP(6),1,NULL);"
# Ten eligible recipients (two baseline plus eight synthetic) let the
# actual ADMIN HTTP fixture prove that pagination cannot expose raw rows.
for n in $(seq 101 108); do
  aid="$(printf '%032x' "$n")"
  mid="$(printf '%032x' "$((n+100))")"
  lookup="$(printf '%064x' "$n")"
  sql "INSERT INTO c05_identity_account(account_id,login_lookup_hmac,mailbox_ciphertext,mailbox_nonce,mailbox_tag,mailbox_key_version,password_phc,mailbox_verified_at_utc,account_state,created_at_utc,updated_at_utc)
    VALUES(UNHEX('$aid'),UNHEX('$lookup'),X'00',REPEAT(X'00',12),REPEAT(X'00',16),1,'synthetic',UTC_TIMESTAMP(6),1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6));
    INSERT INTO c05_identity_membership(tenant_id,membership_id,account_id,membership_state,role_code,granted_at_utc,expires_at_utc,created_at_utc)
    VALUES($T,UNHEX('$mid'),UNHEX('$aid'),1,'MEMBER',$PAST,UTC_TIMESTAMP(6)+INTERVAL 1 DAY,$PAST);"
done
# Eighty-one synthetic ADMIN memberships plus the original ADMIN prove
# complete multi-page discovery and a >72-candidate fail-closed scan.
# They have no direct read grant, child ceiling, session or MFA factor.
for n in $(seq 201 281); do
  aid="$(printf '%032x' "$n")"
  mid="$(printf '%032x' "$((n+100))")"
  lookup="$(printf '%064x' "$n")"
  sql "INSERT INTO c05_identity_account(account_id,login_lookup_hmac,mailbox_ciphertext,mailbox_nonce,mailbox_tag,mailbox_key_version,password_phc,mailbox_verified_at_utc,account_state,created_at_utc,updated_at_utc)
    VALUES(UNHEX('$aid'),UNHEX('$lookup'),X'00',REPEAT(X'00',12),REPEAT(X'00',16),1,'synthetic',UTC_TIMESTAMP(6),1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6));
    INSERT INTO c05_identity_membership(tenant_id,membership_id,account_id,membership_state,role_code,granted_at_utc,expires_at_utc,created_at_utc)
    VALUES($T,UNHEX('$mid'),UNHEX('$aid'),1,'ADMIN',$PAST,UTC_TIMESTAMP(6)+INTERVAL 1 DAY,$PAST);"
done
# Measure the exact candidate query from the production source in this
# disposable MySQL instance. EXPLAIN ANALYZE executes only the SELECT; no
# added privileges for the HTTP runtime, no product identifiers in logs.
owner_candidate_sql="$(python3 - "$ROOT/backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.OwnerCeilings.cs" <<'PY'
import pathlib, re, sys
source = pathlib.Path(sys.argv[1]).read_text(encoding="utf-8")
match = re.findall(r'Task<List<Dictionary<string,object>>> Candidates\(byte\[\] after,bool first\)=>u\.All\("""\s*(SELECT DISTINCT .*?)\s*""",', source, re.S)
assert len(match) == 1, "exact owner candidate SQL extraction failed"
query = match[0].strip()
assert query.startswith("SELECT DISTINCT au.branch_id,au.resource_id,m.membership_id")
assert query.endswith("LIMIT 9") and ";" not in query
assert set(re.findall(r"@([a-zA-Z]+)", query)) == {"t","a","m","ar","mr","er","now","first","lb","lr","lm"}
print(query)
PY
)"
owner_candidate_plan="$(sql "SET @t=$T,@a=$A,@m=$MA,@ar=1,@mr=1,@er=1,@now=UTC_TIMESTAMP(6),@first=1,@lb=UNHEX(REPEAT('00',16)),@lr=UNHEX(REPEAT('00',16)),@lm=UNHEX(REPEAT('00',16));
 EXPLAIN ANALYZE $owner_candidate_sql")"
[[ "$owner_candidate_plan" == *"actual time="* && "$owner_candidate_plan" == *"rows="* && "$owner_candidate_plan" == *"loops="* ]]
printf 'MEASURE C06-11 OWNER CEILING EXACT CANDIDATE PLAN synthetic_admins=82\n%s\n' "$owner_candidate_plan"
ceiling_flow_password="$(openssl rand -hex 24)"
ceiling_fixture_password="$(openssl rand -hex 24)"
ceiling_rollback_password="$(openssl rand -hex 24)"
sql "CREATE USER 'c06_owner_ceiling_flow'@'%' IDENTIFIED BY '$ceiling_flow_password';
 CREATE USER 'c06_owner_ceiling_fixture'@'%' IDENTIFIED BY '$ceiling_fixture_password';
 CREATE USER 'c06_owner_ceiling_rollback'@'%' IDENTIFIED BY '$ceiling_rollback_password';"
for principal in c06_owner_ceiling_flow c06_owner_ceiling_rollback; do
  sql "GRANT 'c05_identity_local_runtime' TO '$principal'@'%';
    SET DEFAULT ROLE 'c05_identity_local_runtime' TO '$principal'@'%';
    GRANT SELECT ON crecisol_c05.c06_owner_admin_authority TO '$principal'@'%';
    GRANT SELECT ON crecisol_c05.c06_delegation_lab_entitlement TO '$principal'@'%';
    GRANT SELECT ON crecisol_c05.c06_delegation_role TO '$principal'@'%';
    GRANT SELECT ON crecisol_c05.c06_delegation_ceiling TO '$principal'@'%';
    GRANT SELECT ON crecisol_c05.c06_owner_root_ceiling TO '$principal'@'%';
    GRANT SELECT,INSERT ON crecisol_c05.c06_delegation_grant TO '$principal'@'%';
    GRANT SELECT ON crecisol_c05.c06_delegation_cycle_head TO '$principal'@'%';
    GRANT SELECT,INSERT ON crecisol_c05.c06_delegation_revocation TO '$principal'@'%';
    GRANT SELECT,INSERT ON crecisol_c05.c06_delegation_authority TO '$principal'@'%';
    GRANT SELECT,INSERT ON crecisol_c05.c06_delegation_confirmation TO '$principal'@'%';
    GRANT UPDATE(consumed_at_utc) ON crecisol_c05.c06_delegation_confirmation TO '$principal'@'%';
    GRANT SELECT,INSERT ON crecisol_c05.c06_owner_ceiling_confirmation TO '$principal'@'%';
    GRANT UPDATE(consumed_at_utc,accepted_step) ON crecisol_c05.c06_owner_ceiling_confirmation TO '$principal'@'%';
    GRANT SELECT ON crecisol_c05.c06_owner_ceiling_event TO '$principal'@'%';"
done
sql "GRANT INSERT ON crecisol_c05.c06_owner_ceiling_event TO 'c06_owner_ceiling_flow'@'%';
 GRANT SELECT ON crecisol_c05.c05_identity_account TO 'c06_owner_ceiling_fixture'@'%';
 GRANT SELECT ON crecisol_c05.c05_identity_membership TO 'c06_owner_ceiling_fixture'@'%';
 GRANT SELECT,INSERT ON crecisol_c05.c04_verified_tenant_host TO 'c06_owner_ceiling_fixture'@'%';
 GRANT SELECT,INSERT ON crecisol_c05.c05_identity_mfa_factor TO 'c06_owner_ceiling_fixture'@'%';
 GRANT SELECT,INSERT ON crecisol_c05.c05_identity_session TO 'c06_owner_ceiling_fixture'@'%';
 GRANT SELECT,INSERT ON crecisol_c05.c05_identity_terms TO 'c06_owner_ceiling_fixture'@'%';
 GRANT SELECT,INSERT ON crecisol_c05.c05_identity_terms_acceptance TO 'c06_owner_ceiling_fixture'@'%';
 GRANT SELECT ON crecisol_c05.c05_identity_audit TO 'c06_owner_ceiling_fixture'@'%';
 GRANT SELECT ON crecisol_c05.c06_owner_admin_authority TO 'c06_owner_ceiling_fixture'@'%';
 GRANT SELECT,INSERT ON crecisol_c05.c05_identity_resource_grant TO 'c06_owner_ceiling_fixture'@'%';
 GRANT UPDATE(revoked_at_utc) ON crecisol_c05.c05_identity_resource_grant TO 'c06_owner_ceiling_fixture'@'%';
 GRANT SELECT ON crecisol_c05.c06_delegation_confirmation TO 'c06_owner_ceiling_fixture'@'%';
 GRANT SELECT ON crecisol_c05.c06_owner_root_ceiling TO 'c06_owner_ceiling_fixture'@'%';
 GRANT UPDATE(revision,revoked_at_utc) ON crecisol_c05.c06_owner_root_ceiling TO 'c06_owner_ceiling_fixture'@'%';
 GRANT SELECT ON crecisol_c05.c06_delegation_ceiling TO 'c06_owner_ceiling_fixture'@'%';
 GRANT SELECT ON crecisol_c05.c06_owner_ceiling_confirmation TO 'c06_owner_ceiling_fixture'@'%';
 GRANT SELECT ON crecisol_c05.c06_owner_ceiling_event TO 'c06_owner_ceiling_fixture'@'%';
 GRANT SELECT ON crecisol_c05.c06_delegation_role TO 'c06_owner_ceiling_fixture'@'%';
 GRANT SELECT ON crecisol_c05.c06_delegation_grant TO 'c06_owner_ceiling_fixture'@'%';"
ceiling_flow_port="$(docker port "$NAME" 3306/tcp | sed -n 's/^127\.0\.0\.1://p')"
[[ "$ceiling_flow_port" =~ ^[0-9]+$ && "$ceiling_flow_port" != 3306 ]]
ceiling_writer() { docker exec -e "MYSQL_PWD=$ceiling_flow_password" "$NAME" mysql --protocol=TCP -h127.0.0.1 -uc06_owner_ceiling_flow -N -B -D crecisol_c05 -e "$1"; }
for stmt in "UPDATE c06_delegation_ceiling SET revision=2 WHERE tenant_id=$T" \
 "DELETE FROM c06_delegation_ceiling WHERE tenant_id=$T" \
 "INSERT INTO c06_delegation_ceiling SELECT * FROM c06_delegation_ceiling WHERE tenant_id=$T" \
 "UPDATE c06_owner_root_ceiling SET revision=2 WHERE tenant_id=$T" \
 "UPDATE c06_owner_admin_authority SET revision=2 WHERE tenant_id=$T"; do
 if error="$(ceiling_writer "$stmt" 2>&1)"; then echo "FAIL C06-11 direct ceiling writer privilege" >&2; exit 1; fi
 [[ "$error" == *"ERROR 1142 "* || "$error" == *"ERROR 1143 "* ]]
 echo "PASS C06-11 ceiling writer cannot mutate ceiling or independent approval directly"
done
C06_OWNER_CEILING_FIXTURE_DSN="Server=127.0.0.1;Port=$ceiling_flow_port;Database=crecisol_c05;User ID=c06_owner_ceiling_fixture;Password=$ceiling_fixture_password;SslMode=None;Pooling=False" \
C06_OWNER_CEILING_FLOW_DSN="Server=127.0.0.1;Port=$ceiling_flow_port;Database=crecisol_c05;User ID=c06_owner_ceiling_flow;Password=$ceiling_flow_password;SslMode=None;Pooling=False" \
C06_OWNER_CEILING_ROLLBACK_DSN="Server=127.0.0.1;Port=$ceiling_flow_port;Database=crecisol_c05;User ID=c06_owner_ceiling_rollback;Password=$ceiling_rollback_password;SslMode=None;Pooling=False" \
 dotnet run -c Release --project "$ROOT/backend/tests/Crecisol.C06Delegation.FlowTests/Crecisol.C06Delegation.FlowTests.csproj"
assert "SELECT COUNT(*) FROM c06_owner_ceiling_event" "2" "two immutable owner ceiling events"
assert "SELECT COUNT(*) FROM c06_owner_ceiling_confirmation WHERE consumed_at_utc IS NOT NULL" "2" "two separate consumed real MFA proofs"
assert "SELECT COUNT(*) FROM c06_owner_ceiling_confirmation WHERE consumed_at_utc IS NULL AND accepted_step IS NULL" "1" "concurrent losing ceiling proof never consumed"
assert "SELECT COUNT(*) FROM c06_owner_ceiling_confirmation" "3" "owner discovery never appends hidden confirmation"
assert "SELECT COUNT(*) FROM c06_owner_admin_authority" "3" "owner discovery never mints independent authority"
assert "SELECT COUNT(*) FROM c06_delegation_confirmation WHERE consumed_at_utc IS NULL" "1" "withdrawn root leaves subordinate proof unconsumed"
assert "SELECT COUNT(*) FROM c06_delegation_confirmation WHERE consumed_at_utc IS NOT NULL" "1" "only one delegated confirmation consumed"
assert "SELECT COUNT(*) FROM c05_identity_resource_grant WHERE tenant_id=$T AND grant_id=$SOURCE AND revoked_at_utc IS NOT NULL" "1" "owner source withdrawal preserved"
assert "SELECT COUNT(*) FROM c05_identity_resource_grant WHERE tenant_id=$U AND grant_id=$SOURCE AND revoked_at_utc IS NULL" "1" "foreign source remains untouched"
assert "SELECT COUNT(*) FROM c06_delegation_ceiling WHERE tenant_id=$T AND actor_membership_id=$MR AND revision=2 AND revoked_at_utc IS NOT NULL" "1" "terminal exact administrator child"
assert "SELECT COUNT(*) FROM c06_delegation_ceiling" "3" "only one child inserted"
assert "SELECT COUNT(*) FROM c06_owner_root_ceiling WHERE tenant_id=$T AND revision=2 AND revoked_at_utc IS NOT NULL" "1" "root withdrawal preserved"
assert "SELECT COUNT(*) FROM c06_owner_root_ceiling WHERE tenant_id=$U AND revision=1 AND revoked_at_utc IS NULL" "1" "foreign root unchanged"
assert "SELECT COUNT(*) FROM c06_delegation_grant" "1" "one historical subordinate grant"
assert "SELECT COUNT(*) FROM c06_delegation_authority" "1" "one historical issuance provenance"
assert "SELECT COUNT(*) FROM c05_identity_resource_grant" "5" "three original sources and two terminal synthetic ambiguity witnesses"
assert "SELECT COUNT(*) FROM c05_identity_resource_grant WHERE tenant_id=$T AND account_id=$A AND grant_id<>$SOURCE AND revoked_at_utc IS NOT NULL" "1" "owner ambiguity witness withdrawn without changing original source"
assert "SELECT COUNT(*) FROM c05_identity_membership WHERE tenant_id=$T AND role_code='ADMIN'" "82" "eighty-two synthetic eligible ADMIN rows retained"
assert "SELECT COUNT(*) FROM c05_identity_resource_grant WHERE tenant_id=$T AND account_id=$E AND revoked_at_utc IS NULL" "1" "no additional active direct private grant"
assert "SELECT COUNT(*) FROM c05_identity_resource_grant WHERE tenant_id=$T AND account_id=$D" "0" "employee never receives direct read grant"
reject "UPDATE c06_owner_ceiling_event SET revision=1" "ceiling event immutable" 1644
reject "DELETE FROM c06_owner_ceiling_event" "ceiling history immutable" 1644
reject "UPDATE c06_owner_ceiling_confirmation SET consumed_at_utc=NULL,accepted_step=NULL WHERE consumed_at_utc IS NOT NULL" "consumed proof immutable" 1644
reject "DELETE FROM c06_owner_ceiling_confirmation" "proof history immutable" 1644
[[ "$(sql "SHOW GRANTS FOR 'c05_identity_local_runtime'")" == "$before_grants" ]]
sql "DROP USER 'c06_owner_ceiling_flow'@'%','c06_owner_ceiling_fixture'@'%','c06_owner_ceiling_rollback'@'%';"
echo "PASS C06-11 OWNER CEILING MYSQL actual MFA, subordinate HTTP, root withdrawal, terminal revocation and unchanged runtime role"

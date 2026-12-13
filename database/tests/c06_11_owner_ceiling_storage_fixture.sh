#!/usr/bin/env bash
# Disposable SQL-only oracle for 036. Synthetic factor steps below are NOT
# cryptographic TOTP verification. No runtime writer, private data or API.
[[ "${C06_OWNER_CEILING_STORAGE_TESTS:-0}" == 1 ]]
ceiling_up="$ROOT/database/migrations/036_c06_owner_ceiling_transition.sql"
ceiling_down="$ROOT/database/migrations/036_c06_owner_ceiling_transition.down.sql"
apply "$ROOT/database/migrations/025_c06_delegation_confirmation.sql"
apply "$ROOT/database/migrations/034_c06_owner_authority_sources.sql"
apply "$ceiling_up"
assert "SELECT (SELECT COUNT(*) FROM c06_owner_ceiling_confirmation)+(SELECT COUNT(*) FROM c06_owner_ceiling_event)" "0" "ceiling transition history starts empty"
apply "$ceiling_down"
assert "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='crecisol_c05' AND table_name IN('c06_owner_ceiling_confirmation','c06_owner_ceiling_event')" "0" "empty ceiling history reversible"
apply "$ceiling_up"

E="UNHEX(REPEAT('e1',16))"
F="UNHEX(REPEAT('e2',16))"
MR="UNHEX(REPEAT('e3',16))"
FA="UNHEX(REPEAT('e4',16))"
FC="UNHEX(REPEAT('e5',16))"
SA="UNHEX(REPEAT('e6',16))"
SC="UNHEX(REPEAT('e7',16))"
AUTH="UNHEX(REPEAT('91',16))"
APP="UNHEX(REPEAT('96',16))"
REVOKE_AUTH="UNHEX(REPEAT('92',16))"
REVOKE_APP="UNHEX(REPEAT('97',16))"
ROOTREF="UNHEX(REPEAT('9a',16))"
SOURCE="UNHEX(REPEAT('9c',16))"
OTHER_SOURCE="UNHEX(REPEAT('9d',16))"
ISSUE_EVENT="UNHEX(REPEAT('ab',16))"
REVOKE_EVENT="UNHEX(REPEAT('ac',16))"
UNKNOWN_EVENT="UNHEX(REPEAT('ad',16))"
HASH_A="UNHEX(REPEAT('b1',32))"
HASH_B="UNHEX(REPEAT('b2',32))"
HASH_REVOKE="UNHEX(REPEAT('b3',32))"
HASH_BAD="UNHEX(REPEAT('b4',32))"

sql "INSERT INTO c05_identity_account(account_id,login_lookup_hmac,mailbox_ciphertext,mailbox_nonce,mailbox_tag,mailbox_key_version,password_phc,mailbox_verified_at_utc,account_state,created_at_utc,updated_at_utc) VALUES
 ($E,UNHEX(REPEAT('e1',32)),X'00',REPEAT(X'00',12),REPEAT(X'00',16),1,'synthetic',UTC_TIMESTAMP(6),1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)),
 ($F,UNHEX(REPEAT('e2',32)),X'00',REPEAT(X'00',12),REPEAT(X'00',16),1,'synthetic',UTC_TIMESTAMP(6),1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6));
 INSERT INTO c05_identity_membership(tenant_id,membership_id,account_id,membership_state,role_code,granted_at_utc,expires_at_utc,created_at_utc) VALUES
 ($T,$MR,$E,1,'ADMIN',$PAST,UTC_TIMESTAMP(6)+INTERVAL 1 DAY,$PAST),
 ($U,$MR,$F,1,'ADMIN',$PAST,UTC_TIMESTAMP(6)+INTERVAL 1 DAY,$PAST);
 INSERT INTO c05_identity_mfa_factor
 (account_id,factor_id,factor_kind,protected_secret,secret_nonce,secret_tag,key_version,factor_state,enrolled_at_utc) VALUES
 ($A,$FA,1,UNHEX(REPEAT('11',20)),UNHEX(REPEAT('22',12)),UNHEX(REPEAT('33',16)),1,1,$PAST),
 ($C,$FC,1,UNHEX(REPEAT('44',20)),UNHEX(REPEAT('55',12)),UNHEX(REPEAT('66',16)),1,1,$PAST);
 INSERT INTO c05_identity_session
 (tenant_id,session_id,account_id,membership_id,token_hmac,session_family,mfa_factor_id,
  account_revision,membership_revision,mfa_verified_at_utc,issued_at_utc,expires_at_utc,last_seen_at_utc,auth_method)
 VALUES($T,$SA,$A,$MA,UNHEX(REPEAT('e6',32)),$SA,$FA,1,1,$PAST,$PAST,$END,$PAST,'TOTP'),
 ($U,$SC,$C,$MC,UNHEX(REPEAT('e7',32)),$SC,$FC,1,1,$PAST,$PAST,$END,$PAST,'TOTP');
 INSERT INTO c06_delegation_lab_entitlement VALUES($T,1,1,$PAST,$END),($U,1,1,$PAST,$END);
 INSERT INTO c05_identity_resource_grant VALUES
 ($T,$SOURCE,$A,$BR,NULL,2,'RESOURCE_READ',$A,$PAST,$END,NULL,1),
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

use_a() { tenant="$T"; owner="$A"; owner_member="$MA"; recipient="$E"; recipient_member="$MR"; step_factor="$FA"; session="$SA"; resource_owner="$B"; }
use_b() { tenant="$U"; owner="$C"; owner_member="$MC"; recipient="$F"; recipient_member="$MR"; step_factor="$FC"; session="$SC"; resource_owner="$C"; }
issue_proof() {
  local h="$1" assign="${2:-1}" revoke="${3:-0}" root="${4:-$ROOTREF}" source="${5:-$SOURCE}" until="${6:-}"
  if [[ -z $until ]]; then until='UTC_TIMESTAMP(6)+INTERVAL 15 MINUTE'; fi
  local ra="${7:-$recipient}" rm="${8:-$recipient_member}" authority="${9:-$AUTH}" approval="${10:-$APP}"
  printf '%s' "INSERT INTO c06_owner_ceiling_confirmation
 (tenant_id,challenge_hmac,owner_account_id,owner_membership_id,session_id,session_revision,account_revision,membership_revision,factor_id,factor_revision,host_revision,catalog_revision,authority_id,approval_ref,authority_revision,entitlement_revision,recipient_account_id,recipient_membership_id,recipient_account_revision,recipient_membership_revision,branch_id,resource_id,action_id,command_code,expected_revision,prior_issue_event_id,parent_revision,root_approval_ref,source_grant_id,source_revision,resource_owner_account_id,may_assign,may_revoke,ceiling_until_utc,binding_hmac,issued_at_utc,expires_at_utc)
 VALUES($tenant,$h,$owner,$owner_member,$session,1,1,1,$step_factor,1,1,1,$authority,$approval,1,1,$ra,$rm,1,1,$BR,$RES,$ACTION,1,0,NULL,1,$root,$source,1,$resource_owner,$assign,$revoke,$until,UNHEX(REPEAT('cc',32)),UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 4 MINUTE)"
}
revoke_proof() {
  local h="$1" prior="$2" authority="${3:-$REVOKE_AUTH}" approval="${4:-$REVOKE_APP}"
  printf '%s' "INSERT INTO c06_owner_ceiling_confirmation
 (tenant_id,challenge_hmac,owner_account_id,owner_membership_id,session_id,session_revision,account_revision,membership_revision,factor_id,factor_revision,host_revision,catalog_revision,authority_id,approval_ref,authority_revision,entitlement_revision,recipient_account_id,recipient_membership_id,recipient_account_revision,recipient_membership_revision,branch_id,resource_id,action_id,command_code,expected_revision,prior_issue_event_id,parent_revision,root_approval_ref,source_grant_id,source_revision,resource_owner_account_id,may_assign,may_revoke,ceiling_until_utc,binding_hmac,issued_at_utc,expires_at_utc)
 VALUES($tenant,$h,$owner,$owner_member,$session,1,1,1,$step_factor,1,1,1,$authority,$approval,1,1,$recipient,$recipient_member,1,1,$BR,$RES,$ACTION,2,1,$prior,0,NULL,NULL,0,NULL,0,0,NULL,UNHEX(REPEAT('cd',32)),UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 4 MINUTE)"
}
event_sql() {
  local h="$1" id="$2" revision="$3"
  printf '%s' "INSERT INTO c06_owner_ceiling_event(tenant_id,event_id,challenge_hmac,recipient_membership_id,branch_id,resource_id,action_id,revision,recorded_at_utc)
 VALUES($tenant,$id,$h,$recipient_member,$BR,$RES,$ACTION,$revision,@now)"
}
finish_sql() {
  local h="$1" id="$2" revision="$3" step="$4"
  printf '%s' "SET @now=UTC_TIMESTAMP(6);
 UPDATE c05_identity_mfa_factor SET last_accepted_step=$step WHERE account_id=$owner AND factor_id=$step_factor;
 UPDATE c06_owner_ceiling_confirmation SET consumed_at_utc=@now,accepted_step=$step WHERE tenant_id=$tenant AND challenge_hmac=$h;
 $(event_sql "$h" "$id" "$revision");"
}

# Separate restricted test principal for the real .NET metadata adapter.
# Historical synthetic SQL steps above/below are not cryptographic MFA.
run_child_reader() {
 local phase="$1"
 [[ "${C06_OWNER_CEILING_READER_TESTS:-0}" == 1 ]] || return 0
 local password port
 password="$(openssl rand -hex 24)"
 sql "CREATE USER 'c06_child_reader_test'@'%' IDENTIFIED BY '$password';
  GRANT SELECT(tenant_id,event_id,challenge_hmac,recipient_membership_id,branch_id,resource_id,action_id,revision,recorded_at_utc)
   ON crecisol_c05.c06_owner_ceiling_event TO 'c06_child_reader_test'@'%';
  GRANT SELECT(tenant_id,challenge_hmac,owner_account_id,owner_membership_id,session_id,session_revision,account_revision,membership_revision,
   factor_id,factor_revision,host_revision,catalog_revision,authority_id,approval_ref,authority_revision,entitlement_revision,
   recipient_account_id,recipient_membership_id,recipient_account_revision,recipient_membership_revision,branch_id,resource_id,action_id,
   command_code,expected_revision,prior_issue_event_id,parent_revision,root_approval_ref,source_grant_id,source_revision,
   resource_owner_account_id,may_assign,may_revoke,ceiling_until_utc,issued_at_utc,expires_at_utc,consumed_at_utc,accepted_step)
   ON crecisol_c05.c06_owner_ceiling_confirmation TO 'c06_child_reader_test'@'%';
  GRANT SELECT ON crecisol_c05.c06_owner_admin_authority TO 'c06_child_reader_test'@'%';
  GRANT SELECT ON crecisol_c05.c06_owner_root_ceiling TO 'c06_child_reader_test'@'%';
  GRANT SELECT ON crecisol_c05.c06_delegation_ceiling TO 'c06_child_reader_test'@'%';
  GRANT SELECT ON crecisol_c05.c06_delegation_lab_entitlement TO 'c06_child_reader_test'@'%';
  GRANT SELECT(tenant_id,membership_id,account_id,approval_revision,role_code,membership_state,granted_at_utc,expires_at_utc)
   ON crecisol_c05.c05_identity_membership TO 'c06_child_reader_test'@'%';
  GRANT SELECT(account_id,security_revision,account_state,mailbox_verified_at_utc)
   ON crecisol_c05.c05_identity_account TO 'c06_child_reader_test'@'%';
  GRANT SELECT(tenant_id,branch_id,account_id,resource_id,grant_id,grant_revision,permission_code,scope_kind,granted_at_utc,expires_at_utc,revoked_at_utc)
   ON crecisol_c05.c05_identity_resource_grant TO 'c06_child_reader_test'@'%';
  GRANT SELECT(tenant_id,lifecycle_state,catalog_revision,updated_at_utc)
   ON crecisol_c05.c04_tenant_catalog TO 'c06_child_reader_test'@'%';
  GRANT SELECT(tenant_id,branch_id,active)
   ON crecisol_c05.c05_identity_branch TO 'c06_child_reader_test'@'%';
  GRANT SELECT(tenant_id,branch_id,resource_id,resource_state,owner_account_id)
   ON crecisol_c05.c05_identity_private_resource TO 'c06_child_reader_test'@'%';"
 port="$(docker port "$NAME" 3306/tcp | sed -n 's/^127\.0\.0\.1://p')"
 [[ "$port" =~ ^[0-9]+$ && "$port" != 3306 ]]
 C06_SUBORDINATE_READER_PHASE="$phase" \
 C06_SUBORDINATE_READER_DSN="Server=127.0.0.1;Port=$port;Database=crecisol_c05;User ID=c06_child_reader_test;Password=$password;SslMode=None;Pooling=False" \
  dotnet run -c Release --project "$ROOT/backend/tests/Crecisol.C06Delegation.MySqlTests/Crecisol.C06Delegation.MySqlTests.csproj"
 sql "DROP USER 'c06_child_reader_test'@'%'"
}
run_child_reader missing

use_a
reject "$(issue_proof "$HASH_BAD" 1 1)" "child cannot amplify root revoke flag" 1644
reject "$(issue_proof "$HASH_BAD" 1 0 "$UNKNOWN_EVENT")" "invented root cannot prepare child" 1644
reject "$(issue_proof "$HASH_BAD" 1 0 "$ROOTREF" "$OTHER_SOURCE")" "substituted source cannot prepare child" 1644
reject "$(issue_proof "$HASH_BAD" 1 0 "$ROOTREF" "$SOURCE" 'UTC_TIMESTAMP(6)+INTERVAL 2 HOUR')" "child cannot exceed root or approval expiry" 1644
reject "$(issue_proof "$HASH_BAD" 1 0 "$ROOTREF" "$SOURCE" 'UTC_TIMESTAMP(6)+INTERVAL 15 MINUTE' "$F" "$MR")" "colliding foreign recipient account denied" 1644
reject "$(issue_proof "$HASH_BAD" 1 0 "$ROOTREF" "$SOURCE" 'UTC_TIMESTAMP(6)+INTERVAL 15 MINUTE' "$B" "$MB")" "ordinary member cannot acquire administrative ceiling" 1644
reject "$(issue_proof "$HASH_BAD" 1 0 "$ROOTREF" "$SOURCE" 'UTC_TIMESTAMP(6)+INTERVAL 15 MINUTE' "$E" "$MR" "$REVOKE_AUTH" "$REVOKE_APP")" "revoke approval cannot issue child" 1644
reject "START TRANSACTION; UPDATE c06_owner_root_ceiling SET revision=2,revoked_at_utc=UTC_TIMESTAMP(6) WHERE tenant_id=$T AND root_approval_ref=$ROOTREF; $(issue_proof "$HASH_BAD")" "withdrawn root denies preparation" 1644
reject "START TRANSACTION; UPDATE c05_identity_resource_grant SET revoked_at_utc=UTC_TIMESTAMP(6) WHERE tenant_id=$T AND grant_id=$SOURCE; $(issue_proof "$HASH_BAD")" "revoked original grant denies preparation" 1644
reject "START TRANSACTION; INSERT INTO c05_identity_resource_grant VALUES($T,$OTHER_SOURCE,$A,$BR,$RES,1,'RESOURCE_READ',$A,$PAST,$END,NULL,1); $(issue_proof "$HASH_BAD")" "ambiguous owner source denies preparation" 1644
reject "START TRANSACTION; UPDATE c05_identity_branch SET active=0 WHERE tenant_id=$T AND branch_id=$BR; $(issue_proof "$HASH_BAD")" "inactive branch denies preparation" 1644
assert "SELECT COUNT(*) FROM c06_owner_ceiling_confirmation" "0" "negative preparations leave no proof"
sql "$(issue_proof "$HASH_A")"
reject "SET @now=UTC_TIMESTAMP(6); $(event_sql "$HASH_A" "$ISSUE_EVENT" 1)" "event without consumed proof denied" 1644
reject "UPDATE c06_owner_ceiling_confirmation SET may_revoke=1 WHERE tenant_id=$T AND challenge_hmac=$HASH_A" "prepared flags immutable" 1644
reject "UPDATE c06_owner_ceiling_confirmation SET consumed_at_utc=UTC_TIMESTAMP(6),accepted_step=1000 WHERE tenant_id=$T AND challenge_hmac=$HASH_A" "proof requires matching stored factor step" 1644
reject "START TRANSACTION; UPDATE c06_owner_admin_authority SET revision=2,revoked_at_utc=UTC_TIMESTAMP(6) WHERE tenant_id=$T AND authority_id=$AUTH; $(finish_sql "$HASH_A" "$ISSUE_EVENT" 1 1000)" "withdrawal after preparation blocks confirmation" 1644
reject "START TRANSACTION; UPDATE c05_identity_resource_grant SET revoked_at_utc=UTC_TIMESTAMP(6) WHERE tenant_id=$T AND grant_id=$SOURCE; $(finish_sql "$HASH_A" "$ISSUE_EVENT" 1 1000)" "grant withdrawal after preparation blocks confirmation" 1644
sql "START TRANSACTION; $(finish_sql "$HASH_A" "$ISSUE_EVENT" 1 1000) ROLLBACK;"
assert "SELECT COUNT(*) FROM c06_owner_ceiling_event" "0" "rollback removes event"
assert "SELECT COUNT(*) FROM c06_owner_ceiling_confirmation WHERE consumed_at_utc IS NOT NULL" "0" "rollback removes proof consumption"
assert "SELECT COUNT(*) FROM c06_delegation_ceiling WHERE actor_membership_id=$MR" "0" "rollback removes child ceiling"
assert "SELECT COUNT(*) FROM c05_identity_mfa_factor WHERE account_id=$A AND factor_id=$FA AND last_accepted_step IS NULL" "1" "rollback removes synthetic factor step"
sql "START TRANSACTION; $(finish_sql "$HASH_A" "$ISSUE_EVENT" 1 1000) COMMIT;"
assert "SELECT COUNT(*) FROM c06_owner_ceiling_event e JOIN c06_owner_ceiling_confirmation p ON p.tenant_id=e.tenant_id AND p.challenge_hmac=e.challenge_hmac JOIN c06_delegation_ceiling c ON c.tenant_id=e.tenant_id AND c.actor_membership_id=e.recipient_membership_id AND c.branch_id=e.branch_id AND c.resource_id=e.resource_id AND c.action_id=e.action_id WHERE e.tenant_id=$T AND e.event_id=$ISSUE_EVENT AND p.accepted_step=1000 AND p.consumed_at_utc=e.recorded_at_utc AND c.valid_from_utc=e.recorded_at_utc AND c.valid_until_utc=p.ceiling_until_utc AND c.may_assign=1 AND c.may_revoke=0 AND c.revision=1" "1" "exact bounded child and provenance committed"
reject "$(issue_proof "$HASH_BAD")" "existing child cannot be reissued" 1644
reject "UPDATE c06_owner_ceiling_confirmation SET consumed_at_utc=NULL,accepted_step=NULL WHERE tenant_id=$T AND challenge_hmac=$HASH_A" "consumed proof cannot revive" 1644
reject "SET @now=UTC_TIMESTAMP(6); $(event_sql "$HASH_A" "$UNKNOWN_EVENT" 1)" "consumed proof cannot mint second event" 1644

use_b
sql "$(issue_proof "$HASH_B"); START TRANSACTION; $(finish_sql "$HASH_B" "$ISSUE_EVENT" 1 1000) COMMIT;"
assert "SELECT COUNT(*) FROM c06_owner_ceiling_event WHERE event_id=$ISSUE_EVENT" "2" "colliding event references isolated by tenant"
assert "SELECT COUNT(*) FROM c06_delegation_ceiling WHERE actor_membership_id=$MR AND revision=1" "2" "colliding recipient memberships isolated by tenant"
run_child_reader current

use_a
reject "$(revoke_proof "$HASH_BAD" "$UNKNOWN_EVENT")" "revocation requires exact issued child event" 1644
reject "$(revoke_proof "$HASH_BAD" "$ISSUE_EVENT" "$AUTH" "$APP")" "issue approval cannot revoke child" 1644
sql "UPDATE c06_owner_root_ceiling SET revision=2,revoked_at_utc=UTC_TIMESTAMP(6) WHERE tenant_id=$T AND root_approval_ref=$ROOTREF;
 UPDATE c05_identity_resource_grant SET revoked_at_utc=UTC_TIMESTAMP(6) WHERE tenant_id=$T AND grant_id=$SOURCE;
 $(revoke_proof "$HASH_REVOKE" "$ISSUE_EVENT")"
run_child_reader withdrawn
sql "START TRANSACTION; $(finish_sql "$HASH_REVOKE" "$REVOKE_EVENT" 2 1001) ROLLBACK;"
assert "SELECT COUNT(*) FROM c06_delegation_ceiling WHERE tenant_id=$T AND actor_membership_id=$MR AND revision=1 AND revoked_at_utc IS NULL" "1" "revocation rollback preserves original child"
assert "SELECT last_accepted_step FROM c05_identity_mfa_factor WHERE account_id=$A AND factor_id=$FA" "1000" "revocation rollback restores previous synthetic step"
sql "START TRANSACTION; $(finish_sql "$HASH_REVOKE" "$REVOKE_EVENT" 2 1001) COMMIT;"
assert "SELECT COUNT(*) FROM c06_owner_ceiling_event e JOIN c06_owner_ceiling_confirmation p ON p.tenant_id=e.tenant_id AND p.challenge_hmac=e.challenge_hmac JOIN c06_delegation_ceiling c ON c.tenant_id=e.tenant_id AND c.actor_membership_id=e.recipient_membership_id AND c.branch_id=e.branch_id AND c.resource_id=e.resource_id AND c.action_id=e.action_id WHERE e.tenant_id=$T AND e.event_id=$REVOKE_EVENT AND p.prior_issue_event_id=$ISSUE_EVENT AND p.accepted_step=1001 AND c.revision=2 AND c.revoked_at_utc=e.recorded_at_utc" "1" "independent terminal revocation succeeds despite withdrawn root and source"
reject "$(revoke_proof "$HASH_BAD" "$ISSUE_EVENT")" "terminal child cannot revoke twice" 1644
reject "$(issue_proof "$HASH_BAD")" "terminal child cannot be reactivated" 1644
reject "UPDATE c06_owner_ceiling_event SET revision=2 WHERE tenant_id=$T AND event_id=$ISSUE_EVENT" "ceiling event history immutable" 1644
reject "DELETE FROM c06_owner_ceiling_event" "ceiling event cannot be deleted" 1644
reject "DELETE FROM c06_owner_ceiling_confirmation" "ceiling proof cannot be deleted" 1644
assert "SELECT COUNT(*) FROM c06_delegation_ceiling WHERE tenant_id=$U AND actor_membership_id=$MR AND revision=1 AND revoked_at_utc IS NULL" "1" "foreign child remains unchanged"
run_child_reader terminal
assert "SELECT COUNT(*) FROM c06_owner_ceiling_event" "3" "exactly three isolated transition events"
assert "SELECT COUNT(*) FROM c06_owner_ceiling_confirmation WHERE consumed_at_utc IS NOT NULL" "3" "exactly three consumed synthetic proofs"
assert "SELECT COUNT(*) FROM c06_delegation_ceiling" "4" "only exact child ceilings added"
assert "SELECT COUNT(*) FROM c06_delegation_grant" "0" "no private grant issued by storage test"

storage_password="$(openssl rand -hex 24)"
sql "CREATE USER 'c06_ceiling_storage_test'@'localhost' IDENTIFIED BY '$storage_password';
 GRANT 'c05_identity_local_runtime' TO 'c06_ceiling_storage_test'@'localhost';
 SET DEFAULT ROLE 'c05_identity_local_runtime' TO 'c06_ceiling_storage_test'@'localhost';"
storage_runtime() { docker exec -e "MYSQL_PWD=$storage_password" "$NAME" mysql --protocol=SOCKET -uc06_ceiling_storage_test -N -B -D crecisol_c05 -e "$1"; }
for table in c06_owner_ceiling_confirmation c06_owner_ceiling_event; do
 for stmt in "SELECT COUNT(*) FROM $table" "DELETE FROM $table WHERE tenant_id=$T" "UPDATE $table SET tenant_id=tenant_id WHERE tenant_id=$T" "INSERT INTO $table SELECT * FROM $table WHERE tenant_id=$T"; do
  if error="$(storage_runtime "$stmt" 2>&1)"; then echo "FAIL C06-11 ceiling storage runtime access" >&2; exit 1; fi
  [[ "$error" == *"ERROR 1142 "* ]] || { echo "FAIL C06-11 unexpected runtime denial" >&2; exit 1; }
  echo "PASS C06-11 runtime denied ceiling history"
 done
done
sql "DROP USER 'c06_ceiling_storage_test'@'localhost'"
[[ "$(sql "SHOW GRANTS FOR 'c05_identity_local_runtime'")" == "$before_grants" ]]
if error="$(apply "$ceiling_down" 2>&1)"; then echo "FAIL C06-11 populated ceiling history dropped" >&2; exit 1; fi
[[ "$error" == *"ERROR 1644 "* ]]
assert "SELECT COUNT(*) FROM c06_owner_ceiling_event" "3" "populated reversal preserves ceiling events"
assert "SELECT COUNT(*) FROM c06_owner_ceiling_confirmation" "3" "populated reversal preserves ceiling proof"
# Additional concurrent issuance in an independent foreign-tenant scope.
# Only the disposable reader mode uses this fixture; the original D oracle
# and its exact row counts remain unchanged. These are synthetic factor steps.
ceiling_race() (
 use_b
 BR="$BR2"; RES="$R2"
 AUTH="UNHEX(REPEAT('93',16))"; APP="UNHEX(REPEAT('98',16))"
 ROOTREF="UNHEX(REPEAT('9b',16))"; SOURCE="UNHEX(REPEAT('9e',16))"
 local ha="UNHEX(REPEAT('b5',32))" hb="UNHEX(REPEAT('b6',32))"
 local ea="UNHEX(REPEAT('ae',16))" eb="UNHEX(REPEAT('af',16))"
 local race_dir first_pid second_pid ok_count fail_count
 sql "INSERT INTO c05_identity_branch VALUES($U,$BR,TRUE);
 INSERT INTO c05_identity_private_resource VALUES($U,$BR,$RES,$C,1,'SYNTHETIC-RACE');
 INSERT INTO c06_delegation_ceiling VALUES($U,$MC,$BR,$RES,$ACTION,1,1,1,$PAST,$END,NULL);
 INSERT INTO c05_identity_resource_grant VALUES($U,$SOURCE,$C,$BR,NULL,2,'RESOURCE_READ',$C,$PAST,$END,NULL,1);
 INSERT INTO c06_owner_admin_authority
 (tenant_id,authority_id,approval_ref,owner_account_id,owner_membership_id,account_revision,membership_revision,entitlement_revision,revision,action_mask,branch_id,resource_id,action_id,may_assign,may_revoke,valid_from_utc,valid_until_utc,recorded_at_utc,revoked_at_utc)
 VALUES($U,$AUTH,$APP,$C,$MC,1,1,1,1,4,$BR,$RES,$ACTION,1,0,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 30 MINUTE,UTC_TIMESTAMP(6),NULL);
 INSERT INTO c06_owner_root_ceiling
 (tenant_id,root_approval_ref,owner_account_id,owner_membership_id,branch_id,resource_id,action_id,account_revision,membership_revision,entitlement_revision,ceiling_revision,source_grant_id,source_revision,resource_owner_account_id,may_assign,may_revoke,valid_from_utc,valid_until_utc,recorded_at_utc,revision,revoked_at_utc)
 VALUES($U,$ROOTREF,$C,$MC,$BR,$RES,$ACTION,1,1,1,1,$SOURCE,1,$C,1,0,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 30 MINUTE,UTC_TIMESTAMP(6),1,NULL);"
 sql "$(issue_proof "$ha"); $(issue_proof "$hb");"
 assert "SELECT COUNT(*) FROM c06_owner_ceiling_confirmation WHERE tenant_id=$U AND branch_id=$BR AND resource_id=$RES AND consumed_at_utc IS NULL" "2" "two independent pending ceiling race proofs"
 race_dir="$(mktemp -d)"
 trap 'rm -rf -- "$race_dir"' EXIT
 attempt() {
  local proof="$1" event="$2" label="$3"
  # Lock the same factor row in both independent connections. The sleep
  # after acquiring the row lock creates an overlapping lock contention
  # window; no wall-clock timestamp is used as proof of success.
  if sql "SET SESSION TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    START TRANSACTION;
    UPDATE c05_identity_mfa_factor SET last_accepted_step=1001 WHERE account_id=$C AND factor_id=$FC;
    DO SLEEP(1);
    $(finish_sql "$proof" "$event" 1 1001)
    COMMIT;" >"$race_dir/$label.log" 2>&1; then
   printf '%s\n' success >"$race_dir/$label.status"
  else
   if ! grep -Eq 'ERROR (1644|1062|1213) ' "$race_dir/$label.log"; then
    echo "FAIL C06-11 unexpected concurrent ceiling error" >&2
    return 1
   fi
   printf '%s\n' rejected >"$race_dir/$label.status"
  fi
 }
 attempt "$ha" "$ea" a & first_pid=$!
 attempt "$hb" "$eb" b & second_pid=$!
 wait "$first_pid"; wait "$second_pid"
 ok_count="$(grep -hcx success "$race_dir/a.status" "$race_dir/b.status" | awk '{n+=$1} END{print n+0}')"
 fail_count="$(grep -hcx rejected "$race_dir/a.status" "$race_dir/b.status" | awk '{n+=$1} END{print n+0}')"
 [[ "$ok_count" == 1 && "$fail_count" == 1 ]]
 assert "SELECT COUNT(*) FROM c06_owner_ceiling_event WHERE tenant_id=$U AND branch_id=$BR AND resource_id=$RES AND revision=1" "1" "exactly one concurrent ceiling event committed"
 assert "SELECT COUNT(*) FROM c06_owner_ceiling_confirmation WHERE tenant_id=$U AND branch_id=$BR AND resource_id=$RES AND consumed_at_utc IS NOT NULL" "1" "exactly one concurrent proof consumed"
 assert "SELECT COUNT(*) FROM c06_owner_ceiling_confirmation WHERE tenant_id=$U AND branch_id=$BR AND resource_id=$RES AND consumed_at_utc IS NULL AND accepted_step IS NULL" "1" "losing ceiling proof stays unconsumed"
 assert "SELECT COUNT(*) FROM c06_delegation_ceiling WHERE tenant_id=$U AND actor_membership_id=$MR AND branch_id=$BR AND resource_id=$RES AND revision=1 AND revoked_at_utc IS NULL" "1" "exactly one child from concurrent issuance"
 assert "SELECT COUNT(*) FROM c06_owner_ceiling_event ev JOIN c06_owner_ceiling_confirmation p ON p.tenant_id=ev.tenant_id AND p.challenge_hmac=ev.challenge_hmac JOIN c06_delegation_ceiling child ON child.tenant_id=ev.tenant_id AND child.actor_membership_id=ev.recipient_membership_id AND child.branch_id=ev.branch_id AND child.resource_id=ev.resource_id AND child.action_id=ev.action_id JOIN c05_identity_mfa_factor f ON f.account_id=p.owner_account_id AND f.factor_id=p.factor_id WHERE ev.tenant_id=$U AND ev.branch_id=$BR AND ev.resource_id=$RES AND p.accepted_step=1001 AND f.last_accepted_step=p.accepted_step AND p.consumed_at_utc=ev.recorded_at_utc AND child.valid_from_utc=ev.recorded_at_utc AND child.valid_until_utc=p.ceiling_until_utc AND child.may_assign=1 AND child.may_revoke=0" "1" "winning ceiling event proof factor and child match exactly"
 assert "SELECT COUNT(*) FROM c06_delegation_grant" "0" "concurrent ceiling issue grants no private access"
 echo "PASS C06-11 CEILING STORAGE concurrent serializable issue one winner, one rejected, no partial proof"
)

if [[ "${C06_OWNER_CEILING_READER_TESTS:-0}" == 1 ]]; then
 ceiling_race
 # Real live ambiguity on the still-active foreign original owner source.
 sql "INSERT INTO c05_identity_resource_grant VALUES($U,$OTHER_SOURCE,$C,$BR,$RES,1,'RESOURCE_READ',$C,$PAST,$END,NULL,1);"
 run_child_reader ambiguous
 sql "UPDATE c05_identity_resource_grant SET revoked_at_utc=UTC_TIMESTAMP(6) WHERE tenant_id=$U AND grant_id=$OTHER_SOURCE;"
 run_child_reader terminal
 sql "UPDATE c06_delegation_lab_entitlement SET revision=2 WHERE tenant_id=$U;
  INSERT INTO c06_delegation_ceiling VALUES($T,$MR,$BR2,$R2,$ACTION,1,1,0,$PAST,$END,NULL);"
 run_child_reader stale
fi
echo "PASS C06-11 CEILING TRANSITION STORAGE SQL rejected=$rejected; synthetic proof only, no cryptographic MFA, no runtime privileges or private grant"

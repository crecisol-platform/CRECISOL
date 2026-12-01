#!/usr/bin/env bash
# Sourced only after 032's independent real tests. Disposable identities,
# synthetic policy/evidence references; real review and resolution TOTP.
[[ "${C06_DELEGATION_FLOW_TESTS:-0}" == 1 && "$NAME" == crecisol-c06-delegation-* ]]
notice_up="$ROOT/database/migrations/033_c06_privacy_notice.sql"
notice_down="$ROOT/database/migrations/033_c06_privacy_notice.down.sql"
notice_tables="'c06_privacy_notice_confirmation','c06_privacy_notice_event'"
apply "$notice_up"
assert "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE() AND table_name IN($notice_tables)" "2" "notice schema created"
assert "SELECT COUNT(*) FROM c06_privacy_notice_event" "0" "no seeded publication"
apply "$notice_down"
assert "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE() AND table_name IN($notice_tables)" "0" "empty notice reversal"
apply "$notice_up"
notice_queue_up="$ROOT/database/migrations/037_c06_privacy_notice_queue_index.sql"
notice_queue_down="$ROOT/database/migrations/037_c06_privacy_notice_queue_index.down.sql"
notice_queue_columns="tenant_id,resolver_account_id,resolver_membership_id,account_revision,membership_revision,effect_code,revoked_at_utc,request_id,valid_until_utc,valid_from_utc"
apply "$notice_queue_up"
assert "SELECT GROUP_CONCAT(column_name ORDER BY seq_in_index) FROM information_schema.statistics WHERE table_schema=DATABASE() AND table_name='c06_privacy_resolution_authority_head' AND index_name='ix_c06_prh_resolver_queue'" "$notice_queue_columns" "notice resolver seek index exact order"
# Compare every derived row against the canonical latest original source.
notice_head_drift="SELECT COUNT(*) FROM c06_privacy_resolution_authority a
 LEFT JOIN c06_privacy_resolution_authority_head h ON h.tenant_id=a.tenant_id AND h.request_id=a.request_id
   AND h.resolver_account_id=a.resolver_account_id
 WHERE NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_authority n WHERE n.tenant_id=a.tenant_id
   AND n.request_id=a.request_id AND n.resolver_account_id=a.resolver_account_id AND n.revision>a.revision)
 AND (h.revision IS NULL OR h.revision<>a.revision OR h.resolver_membership_id<>a.resolver_membership_id
   OR h.account_revision<>a.account_revision OR h.membership_revision<>a.membership_revision
   OR h.effect_code<>a.effect_code OR h.valid_from_utc<>a.valid_from_utc OR h.valid_until_utc<>a.valid_until_utc
   OR NOT(h.revoked_at_utc<=>a.revoked_at_utc))"
assert "$notice_head_drift" "0" "notice derived head exact populated backfill"
assert "SELECT COUNT(*) FROM c06_privacy_resolution_authority_head WHERE revoked_at_utc IS NOT NULL" "1" "notice backfill retains revoked latest source"

# Use existing genuine MFA intake access/identity, not the structural object
# review used by 032. Provision new missing-evidence basis and fresh actors.
notice_reviewer_a="UNHEX(REPEAT('38',16))"
notice_reviewer_b="UNHEX(REPEAT('39',16))"
notice_member_a="UNHEX(REPEAT('48',16))"
notice_member_b="UNHEX(REPEAT('49',16))"
notice_basis="UNHEX(REPEAT('b7',16))"
notice_authority_a="UNHEX(REPEAT('ca',16))"
notice_authority_b="UNHEX(REPEAT('cb',16))"
sql "INSERT INTO c05_identity_account(account_id,login_lookup_hmac,mailbox_ciphertext,mailbox_nonce,mailbox_tag,mailbox_key_version,password_phc,mailbox_verified_at_utc,account_state,created_at_utc,updated_at_utc) VALUES
 ($notice_reviewer_a,UNHEX(REPEAT('38',32)),X'00',REPEAT(X'00',12),REPEAT(X'00',16),1,'synthetic',UTC_TIMESTAMP(6),1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)),
 ($notice_reviewer_b,UNHEX(REPEAT('39',32)),X'00',REPEAT(X'00',12),REPEAT(X'00',16),1,'synthetic',UTC_TIMESTAMP(6),1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6));
 INSERT INTO c05_identity_membership(tenant_id,membership_id,account_id,membership_state,role_code,granted_at_utc,expires_at_utc,created_at_utc) VALUES
 ($T,$notice_member_a,$notice_reviewer_a,1,'MEMBER',UTC_TIMESTAMP(6)-INTERVAL 1 MINUTE,UTC_TIMESTAMP(6)+INTERVAL 1 DAY,UTC_TIMESTAMP(6)),
 ($T,$notice_member_b,$notice_reviewer_b,1,'MEMBER',UTC_TIMESTAMP(6)-INTERVAL 1 MINUTE,UTC_TIMESTAMP(6)+INTERVAL 1 DAY,UTC_TIMESTAMP(6));
 $(basis_sql "$T" "$Q_access" "$notice_basis" 2 "$queue_policy_access" 1 NULL 1 0 NULL 0);
 $(authority_sql "$T" "$Q_access" "$notice_authority_a" 1 "$notice_reviewer_a" "$notice_member_a");
 $(authority_sql "$T" "$Q_access" "$notice_authority_b" 1 "$notice_reviewer_b" "$notice_member_b");"
# Independent, disposable catalog subject; real intake via the existing intake
# principal, never through the notice principal or the source fixture.
notice_catalog_subject="$(openssl rand -hex 16)"
notice_catalog_member="$(openssl rand -hex 16)"
notice_catalog_login="$(openssl rand -hex 32)"
sql "INSERT INTO c05_identity_account(account_id,login_lookup_hmac,mailbox_ciphertext,mailbox_nonce,mailbox_tag,mailbox_key_version,password_phc,mailbox_verified_at_utc,account_state,created_at_utc,updated_at_utc)
 VALUES(UNHEX('$notice_catalog_subject'),UNHEX('$notice_catalog_login'),X'00',REPEAT(X'00',12),REPEAT(X'00',16),1,'synthetic',UTC_TIMESTAMP(6),1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6));
 INSERT INTO c05_identity_membership(tenant_id,membership_id,account_id,membership_state,role_code,granted_at_utc,expires_at_utc,created_at_utc)
 VALUES($T,UNHEX('$notice_catalog_member'),UNHEX('$notice_catalog_subject'),1,'MEMBER',UTC_TIMESTAMP(6)-INTERVAL 1 MINUTE,UTC_TIMESTAMP(6)+INTERVAL 1 DAY,UTC_TIMESTAMP(6));"
notice_runtime_password="$(openssl rand -hex 24)"
notice_rollback_password="$(openssl rand -hex 24)"
sql "CREATE USER 'c06_privacy_notice_test'@'%' IDENTIFIED BY '$notice_runtime_password';
     CREATE USER 'c06_privacy_notice_rollback_test'@'%' IDENTIFIED BY '$notice_rollback_password';"
for principal in c06_privacy_notice_test c06_privacy_notice_rollback_test; do
  sql "GRANT 'c05_identity_local_runtime' TO '$principal'@'%';
       SET DEFAULT ROLE 'c05_identity_local_runtime' TO '$principal'@'%';
       GRANT SELECT (tenant_id,request_id,account_id,right_code,category_code,identity_state,submitted_at_utc)
         ON crecisol_c05.c06_privacy_request TO '$principal'@'%';
       GRANT SELECT ON crecisol_c05.c06_privacy_review_policy TO '$principal'@'%';
       GRANT SELECT ON crecisol_c05.c06_privacy_review_basis TO '$principal'@'%';
       GRANT SELECT ON crecisol_c05.c06_privacy_review_authority TO '$principal'@'%';
       GRANT SELECT,INSERT ON crecisol_c05.c06_privacy_review_event TO '$principal'@'%';
       GRANT SELECT,INSERT ON crecisol_c05.c06_privacy_review_confirmation TO '$principal'@'%';
       GRANT UPDATE(consumed_at_utc,accepted_step) ON crecisol_c05.c06_privacy_review_confirmation TO '$principal'@'%';
       GRANT SELECT,INSERT ON crecisol_c05.c06_privacy_review_provenance TO '$principal'@'%';
       GRANT SELECT ON crecisol_c05.c06_privacy_resolution_recipient TO '$principal'@'%';
       GRANT SELECT ON crecisol_c05.c06_privacy_resolution_plan TO '$principal'@'%';
       GRANT SELECT ON crecisol_c05.c06_privacy_resolution_authority TO '$principal'@'%';
       GRANT SELECT ON crecisol_c05.c06_privacy_resolution_authority_head TO '$principal'@'%';
       GRANT SELECT,INSERT ON crecisol_c05.c06_privacy_notice_confirmation TO '$principal'@'%';
       GRANT UPDATE(consumed_at_utc,accepted_step) ON crecisol_c05.c06_privacy_notice_confirmation TO '$principal'@'%';
       GRANT SELECT ON crecisol_c05.c06_privacy_notice_event TO '$principal'@'%';"
done
sql "GRANT INSERT ON crecisol_c05.c06_privacy_notice_event TO 'c06_privacy_notice_test'@'%';
     GRANT SELECT,INSERT ON crecisol_c05.c06_privacy_resolution_recipient TO 'c06_delegation_fixture_test'@'%';
     GRANT UPDATE(withdrawn_at_utc) ON crecisol_c05.c06_privacy_resolution_recipient TO 'c06_delegation_fixture_test'@'%';
     GRANT SELECT,INSERT ON crecisol_c05.c06_privacy_resolution_plan TO 'c06_delegation_fixture_test'@'%';
     GRANT SELECT,INSERT ON crecisol_c05.c06_privacy_resolution_authority TO 'c06_delegation_fixture_test'@'%';
     GRANT UPDATE(revoked_at_utc) ON crecisol_c05.c06_privacy_resolution_authority TO 'c06_delegation_fixture_test'@'%';
     GRANT INSERT ON crecisol_c05.c06_privacy_review_basis TO 'c06_delegation_fixture_test'@'%';
     GRANT INSERT ON crecisol_c05.c06_privacy_review_authority TO 'c06_delegation_fixture_test'@'%';
     GRANT SELECT ON crecisol_c05.c06_privacy_notice_confirmation TO 'c06_delegation_fixture_test'@'%';
     GRANT SELECT ON crecisol_c05.c06_privacy_notice_event TO 'c06_delegation_fixture_test'@'%';"
# Neither the runtime nor the source fixture can alter the derived head.
for pair in "c06_privacy_notice_test:$notice_runtime_password" "c06_privacy_notice_rollback_test:$notice_rollback_password" "c06_delegation_fixture_test:$fixture_password"; do
  principal="${pair%%:*}"
  principal_password="${pair#*:}"
  for statement in "UPDATE c06_privacy_resolution_authority_head SET revision=2" "DELETE FROM c06_privacy_resolution_authority_head"; do
    if error="$(docker exec -e "MYSQL_PWD=$principal_password" "$NAME" mysql --protocol=TCP -h127.0.0.1 -u"$principal" -N -B -D crecisol_c05 -e "$statement" 2>&1)"; then
      echo "FAIL C06-11 runtime can modify derived notice head" >&2; exit 1
    fi
    [[ "$error" == *"ERROR 1142 "* ]]
  done
done
unset principal_password pair statement
echo "PASS C06-11 derived notice head has no direct writer"
# The fixture principal CANNOT write confirmations, provenance or notices.
C06_PRIVACY_NOTICE_TESTS=1 \
C06_NOTICE_CATALOG_SUBJECT="$notice_catalog_subject" \
C06_NOTICE_CATALOG_MEMBER="$notice_catalog_member" \
C06_PRIVACY_NOTICE_INTAKE_DSN="Server=127.0.0.1;Port=$flow_port;Database=crecisol_c05;User ID=c06_delegation_flow_test;Password=$runtime_password;SslMode=None;Pooling=False" \
C06_DELEGATION_FIXTURE_DSN="Server=127.0.0.1;Port=$flow_port;Database=crecisol_c05;User ID=c06_delegation_fixture_test;Password=$fixture_password;SslMode=None;Pooling=False" \
C06_PRIVACY_NOTICE_DSN="Server=127.0.0.1;Port=$flow_port;Database=crecisol_c05;User ID=c06_privacy_notice_test;Password=$notice_runtime_password;SslMode=None;Pooling=False" \
C06_PRIVACY_NOTICE_ROLLBACK_DSN="Server=127.0.0.1;Port=$flow_port;Database=crecisol_c05;User ID=c06_privacy_notice_rollback_test;Password=$notice_rollback_password;SslMode=None;Pooling=False" \
  dotnet run -c Release --project "$ROOT/backend/tests/Crecisol.C06Delegation.FlowTests/Crecisol.C06Delegation.FlowTests.csproj"
assert "SELECT COUNT(*) FROM c06_privacy_notice_event" "1" "exact one protected notice"
assert "SELECT COUNT(*) FROM c06_privacy_notice_confirmation WHERE consumed_at_utc IS NOT NULL" "1" "exact one consumed notice proof"
assert "SELECT COUNT(*) FROM c06_privacy_review_provenance" "12" "four original plus eight genuine catalog review MFA transitions"
assert "SELECT COUNT(*) FROM c06_privacy_request WHERE disposition_state='pending'" "8" "four original plus four genuine catalog requests remain pending"
assert "SELECT COUNT(*) FROM c06_privacy_request WHERE account_id=UNHEX('$notice_catalog_subject') AND right_code='access' AND category_code='identity'" "4" "exact four extra real catalog receipts"
assert "SELECT COUNT(*) FROM c06_privacy_resolution_authority WHERE resolver_account_id=UNHEX(REPEAT('37',16)) AND effect_code=1 AND revoked_at_utc IS NOT NULL" "2" "exact two catalog authorities revoked"
assert "SELECT COUNT(*) FROM c06_privacy_resolution_authority WHERE resolver_account_id=UNHEX(REPEAT('37',16)) AND effect_code=1 AND revision>1" "80" "eighty independent historical source revisions retained"
assert "SELECT COUNT(*) FROM c06_privacy_resolution_authority WHERE resolver_account_id=UNHEX(REPEAT('37',16)) AND effect_code=1 AND revision=81 AND revoked_at_utc IS NOT NULL" "1" "latest stress source revoked without historical resurrection"
# Measure the exact SQL used by the runtime. All values are synthetic.
notice_candidate_sql="$(python3 - "$ROOT/backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.PrivacyNotice.cs" <<'PY'
import pathlib, re, sys
source = pathlib.Path(sys.argv[1]).read_text(encoding="utf-8")
match = re.findall(r'NextRequest\(byte\[\] after\)=>u\.One\("""\s*(SELECT .*?)\s*""",', source, re.S)
assert len(match) == 1, "exact notice candidate SQL extraction failed"
query = match[0].strip()
assert query.startswith("SELECT h.request_id FROM c06_privacy_resolution_authority_head h FORCE INDEX (ix_c06_prh_resolver_queue)")
assert query.endswith("LIMIT 1 FOR SHARE") and ";" not in query
assert set(re.findall(r"@([a-zA-Z]+)", query)) == {"t","a","m","ar","mr","last","now"}
print(query)
PY
)"
notice_history_hex="$(sql "SELECT HEX(request_id) FROM c06_privacy_resolution_authority WHERE resolver_account_id=UNHEX(REPEAT('37',16)) AND effect_code=1 AND revision=81")"
[[ "$notice_history_hex" =~ ^[0-9A-F]{32}$ ]]
assert "$notice_head_drift" "0" "notice derived head exact after eighty supersessions and revocations"
assert "SELECT COUNT(*) FROM c06_privacy_resolution_authority_head WHERE resolver_account_id=UNHEX(REPEAT('37',16)) AND effect_code=1 AND revision=81 AND revoked_at_utc IS NOT NULL" "1" "notice head carries only terminal latest revision"
assert "SELECT COUNT(*) FROM c06_privacy_resolution_authority_head WHERE resolver_account_id=UNHEX(REPEAT('37',16)) AND effect_code=1 AND revision>1" "1" "notice head collapses eighty-one source revisions"
notice_candidate_plan="$(sql "SET @t=$T,@a=UNHEX(REPEAT('37',16)),@m=UNHEX(REPEAT('47',16)),@last=UNHEX('$notice_history_hex'),@now=UTC_TIMESTAMP(6);
 SET @ar=(SELECT security_revision FROM c05_identity_account WHERE account_id=@a),@mr=(SELECT approval_revision FROM c05_identity_membership WHERE tenant_id=@t AND membership_id=@m);
 EXPLAIN ANALYZE $notice_candidate_sql")"
[[ "$notice_candidate_plan" == *"ix_c06_prh_resolver_queue"* && "$notice_candidate_plan" == *"actual time="* && "$notice_candidate_plan" == *"rows=1 loops=1"* ]]
printf 'MEASURE C06-11 NOTICE EXACT CANDIDATE PLAN historical_revisions=81\n%s\n' "$notice_candidate_plan"
# Reversal on populated history: only the reconstructible projection goes.
notice_authority_count="$(sql "SELECT COUNT(*) FROM c06_privacy_resolution_authority")"
notice_head_count="$(sql "SELECT COUNT(*) FROM c06_privacy_resolution_authority_head")"
apply "$notice_queue_down"
assert "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE() AND table_name='c06_privacy_resolution_authority_head'" "0" "notice derived head reversible on populated sources"
assert "SELECT COUNT(*) FROM c06_privacy_resolution_authority" "$notice_authority_count" "notice index reversal preserves all source revisions"
apply "$notice_queue_up"
assert "SELECT GROUP_CONCAT(column_name ORDER BY seq_in_index) FROM information_schema.statistics WHERE table_schema=DATABASE() AND table_name='c06_privacy_resolution_authority_head' AND index_name='ix_c06_prh_resolver_queue'" "$notice_queue_columns" "notice seek index restored"
assert "SELECT COUNT(*) FROM c06_privacy_resolution_authority" "$notice_authority_count" "notice index restoration preserves all source revisions"
assert "SELECT COUNT(*) FROM c06_privacy_resolution_authority_head" "$notice_head_count" "notice head reconstruction preserves exact distinct scopes"
assert "$notice_head_drift" "0" "notice head reconstruction exact latest sources"
assert "SELECT COUNT(*) FROM c05_identity_private_resource" "3" "notice never mutates private category records"
reject "UPDATE c06_privacy_notice_event SET status_code=2" "notice status immutable" 1644
reject "DELETE FROM c06_privacy_notice_event" "notice history immutable" 1644
reject "UPDATE c06_privacy_notice_confirmation SET consumed_at_utc=NULL,accepted_step=NULL WHERE consumed_at_utc IS NOT NULL" "notice consumed proof cannot revive" 1644
reject "DELETE FROM c06_privacy_notice_confirmation" "notice proof history immutable" 1644
reject "INSERT INTO c06_privacy_notice_event(tenant_id,request_id,revision,event_id,publication_id,subject_account_id,attestation_revision,status_code,challenge_hmac,recorded_at_utc) VALUES($T,$Q_access,1,UNHEX(REPEAT('81',16)),UNHEX(REPEAT('82',16)),$A,2,1,UNHEX(REPEAT('83',32)),UTC_TIMESTAMP(6))" "notice cannot be manufactured without proof" 1644
if error="$(apply "$notice_down" 2>&1)"; then echo "FAIL populated notice reversal" >&2; exit 1; fi
[[ "$error" == *"ERROR 1644 "* && "$error" == *"C06 notice history must be preserved"* ]]
assert "SELECT COUNT(*) FROM c06_privacy_notice_event" "1" "refused notice reversal preserves publication"
[[ "$(sql "SHOW GRANTS FOR 'c05_identity_local_runtime'")" == "$before_grants" ]]
sql "DROP USER 'c06_privacy_notice_test'@'%','c06_privacy_notice_rollback_test'@'%';"
echo "PASS C06-11 NOTICE SQL: real review MFA, real notice MFA and rollback, subject-only structured receipt; no category effect"

// Test-only extension of the existing C05 audit boundary. No new product routes.
import { randomBytes, randomUUID } from 'node:crypto';
import { verifyTenantAuditBoundary as original } from './c05_tenant_audit_checks.mjs';
const FIXTURE_B = '00000000000000000000000000000002';
const columns = 'tenant_id,audit_id,actor_account_id,subject_account_id,action_code,outcome_code,context_hmac,created_at_utc';
const rowGrammar = /^[A-F0-9]{32}:[A-F0-9]{32}:(?:NULL|[A-F0-9]{32}):(?:NULL|[A-F0-9]{32}):(?:[A-F0-9]{2}){0,64}:[0-9]{1,3}:[A-F0-9]{64}:[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}\.[0-9]{6}$/;
const scope = `tenant_id=UNHEX('${FIXTURE_B}')`;
const projection = `SELECT CONCAT_WS(':',HEX(tenant_id),HEX(audit_id),IFNULL(HEX(actor_account_id),'NULL'),IFNULL(HEX(subject_account_id),'NULL'),HEX(action_code),outcome_code,HEX(context_hmac),DATE_FORMAT(created_at_utc,'%Y-%m-%dT%H:%i:%s.%f')) FROM c05_identity_audit WHERE ${scope} ORDER BY audit_id`;
const countQuery = `SELECT COUNT(*) FROM c05_identity_audit WHERE ${scope}`;
export function snapshot(sql, check) {
  const rows = sql(projection);
  const count = Number(sql(countQuery));
  const parts = rows ? rows.split('\n') : [];
  check(Number.isSafeInteger(count) && count > 0 && count === parts.length && parts.every(row => rowGrammar.test(row) && row.startsWith(FIXTURE_B.toUpperCase()+':')), 'C07-04 TEN-009 nonempty complete canonical B snapshot');
  return rows;
}
function denySql(sql, statement, app, code, check, label) {
  let found = null;
  try { sql(statement, app); } catch (error) { found = /\bERROR\s+(\d+)\b/.exec(String(error.message))?.[1] ?? null; }
  check(found === code, label);
}
function neutral400(receipt) {
  const body = receipt?.data;
  return receipt?.status === 400 && (body === null || (body && typeof body === 'object' && !Array.isArray(body) && Object.keys(body).length === 0));
}
export async function verifyTenantAuditBoundary(context) {
  const { api, check, token, sql, B } = context;
  check(B === FIXTURE_B && sql('SELECT DATABASE()') === 'crecisol_c05', 'C07-04 isolated C05 audit fixture only');
  check(sql("SELECT GROUP_CONCAT(COLUMN_NAME ORDER BY ORDINAL_POSITION SEPARATOR ',') FROM information_schema.columns WHERE table_schema=DATABASE() AND table_name='c05_identity_audit'") === columns, 'C07-04 TEN-009 all eight persisted columns covered');
  await original(context);
  const id = randomUUID().replaceAll('-', '');
  const digest = randomBytes(32).toString('hex');
  const action = 'C07_04_SYNTHETIC_SENTINEL';
  const exact = `${scope} AND audit_id=UNHEX('${id}')`;
  sql(`INSERT INTO c05_identity_audit(tenant_id,audit_id,actor_account_id,subject_account_id,action_code,outcome_code,context_hmac,created_at_utc) VALUES(UNHEX('${FIXTURE_B}'),UNHEX('${id}'),NULL,NULL,'${action}',1,UNHEX('${digest}'),UTC_TIMESTAMP(6))`);
  const before = snapshot(sql, check);
  check(before.split('\n').some(row => row.split(':')[1] === id.toUpperCase() && row.split(':')[4] === Buffer.from(action).toString('hex').toUpperCase() && row.split(':')[6] === digest.toUpperCase()), 'C07-04 TEN-009 sentinel present in exact baseline');
  for (const fields of [{ tenantId: B }, { accountId: id }, { export: 'true' }]) {
    check(neutral400(await api('security/events', fields, token)), 'C07-04 TEN-009 forged audit selector denied with neutral receipt');
    check(snapshot(sql, check) === before, 'C07-04 TEN-009 all B row contents unchanged after HTTP denial');
  }
  const update = `UPDATE c05_identity_audit SET action_code='C07_04_SYNTHETIC_CHANGED' WHERE ${exact}`;
  const remove = `DELETE FROM c05_identity_audit WHERE ${exact}`;
  denySql(sql, update, true, '1142', check, 'C07-04 TEN-009 runtime UPDATE privilege denied');
  check(snapshot(sql, check) === before, 'C07-04 TEN-009 B unchanged after runtime UPDATE denial');
  denySql(sql, remove, true, '1142', check, 'C07-04 TEN-009 runtime DELETE privilege denied');
  check(snapshot(sql, check) === before, 'C07-04 TEN-009 B unchanged after runtime DELETE denial');
  denySql(sql, update, false, '1644', check, 'C07-04 TEN-009 root UPDATE blocked by append-only trigger');
  check(snapshot(sql, check) === before, 'C07-04 TEN-009 B unchanged after trigger UPDATE denial');
  denySql(sql, remove, false, '1644', check, 'C07-04 TEN-009 root DELETE blocked by append-only trigger');
  check(snapshot(sql, check) === before, 'C07-04 TEN-009 B unchanged after trigger DELETE denial');
  const own = await api('security/events', {}, token);
  check(own.status === 200 && Array.isArray(own.data?.events), 'C07-04 TEN-009 valid tenant session remains functional');
  check(snapshot(sql, check) === before, 'C07-04 TEN-009 exact foreign audit boundary complete');
  // No cleanup mutation of immutable evidence. Existing isolated runner destroys its DB.
}

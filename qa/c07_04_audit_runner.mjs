// Isolated focused runner: preserve original QA files byte-for-byte.
import { createHash, randomUUID } from 'node:crypto';
import { readFileSync, writeFileSync, unlinkSync } from 'node:fs';
import { spawnSync } from 'node:child_process';
import { fileURLToPath, pathToFileURL } from 'node:url';
export const PIN = '24eb1adfe376f458a03fac2148b266f596c2ec18';
const from = "import { verifyTenantAuditBoundary } from './c05_tenant_audit_checks.mjs';";
const to = "import { verifyTenantAuditBoundary } from './c07_04_audit_exact.mjs';";
export function gitBlob(bytes) {
  return createHash('sha1').update(`blob ${bytes.length}\0`).update(bytes).digest('hex');
}
export function focusedSource(bytes, expected = PIN) {
  if (gitBlob(bytes) !== expected) throw new Error('C07-04 historical runner pin mismatch');
  const source = bytes.toString('utf8');
  if (source.split(from).length !== 2 || source.includes(to)) throw new Error('C07-04 expected unique QA import');
  const result = source.replace(from, to);
  if (result.replace(to, from) !== source) throw new Error('C07-04 nonreversible QA transform');
  return result;
}
export function main() {
  if (process.argv.length !== 2) throw new Error('C07-04 focused runner takes no arguments');
  const original = fileURLToPath(new URL('./c05_operational_flow_e2e.mjs', import.meta.url));
  const bytes = readFileSync(original);
  const focused = focusedSource(bytes);
  const temp = fileURLToPath(new URL(`./.c07-04-audit-${randomUUID()}.mjs`, import.meta.url));
  writeFileSync(temp, focused, { flag: 'wx', mode: 0o600 });
  try {
    const run = spawnSync(process.execPath, [temp, '--focus=audit'], { stdio: 'inherit', timeout: 20*60*1000 });
    if (run.error || run.status !== 0) throw new Error('C07-04 focused audit process did not pass');
    if (!readFileSync(original).equals(bytes)) throw new Error('C07-04 original runner changed');
  } finally { unlinkSync(temp); }
}
if (process.argv[1] && pathToFileURL(process.argv[1]).href === import.meta.url) main();

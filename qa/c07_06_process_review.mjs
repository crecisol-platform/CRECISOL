import assert from 'node:assert/strict';
import { pathToFileURL } from 'node:url';

// Reviewed call sites only. No rule-wide, directory-wide or line-range exemption.
// Dependencies must match their exact current Git blobs and expected source groups.
const qa = path => ({ path, group: 'qa-fixture' });
const config = path => ({ path, group: 'configuration' });
const localOperation = path => ({ path, group: 'product-or-local-operation' });
const i11 = 'qa/c07_03_i11_live_composition.py';
const i16 = 'qa/c07_03_i16_scope.py';
const i19 = 'qa/c07_03_i19_scope.py';
const i11Workflow = config('.github/workflows/c07-03-i11-composition-http.yml');
const sites = [
  ['qa/c03_09_dev_db_tls_probe.py', 86, 89, []],
  [i11, 205, 206, [i11Workflow]],
  [i11, 222, 223, [i11Workflow]],
  ['qa/c07_03_i13_live_egress.py', 130, 131, [qa(i11), config('.github/workflows/c07-03-i13-egress.yml')]],
  [i16, 110, 110, [qa('qa/c07_03_i10_scope.py')]],
  [i16, 127, 127, [qa('qa/c07_03_i03_scope.py')]],
  [i19, 105, 105, [qa('qa/c07_03_i37_mysql_readiness.py')]],
  [i19, 136, 136, [qa(i16)]],
  ['qa/c07_04_db_boundary.py', 211, 212, [config('.github/workflows/c07-04-db-boundary.yml')]],
  ['qa/c07_04_quota_measure.py', 274, 274, [config('.github/workflows/c07-04-quota-measure.yml'),
    localOperation('database/migrations/001_c05_identity_operational.sql'),
    localOperation('database/migrations/006_c05_operational_identity_flow.sql'),
    localOperation('database/migrations/011_c05_platform_recovery.sql'),
    localOperation('database/migrations/013_c05_abuse_signals.sql'),
    localOperation('database/operations/c07_quota_maintenance_local.sql')]],
  ['qa/c07_06_i02_regression_scope.py', 278, 279, [qa(i19), qa('qa/c07_01_requirements_audit.py'), qa('qa/c07_02_design_audit.py')]],
  ['qa/c07_06_image_successor_scope.py', 191, 192, [qa('qa/c07_06_i02_regression_scope.py'), qa('qa/test_c07_06_xml_successor.py'), config('.github/workflows/c07-06-sast.yml')]],
  ['qa/c07_06_image_transport.py', 93, 94, [qa('qa/c07_06_image_run.py'), qa('qa/c07_06_image_mysql_credentials.py'), config('.github/workflows/c07-06-images.yml')]],
  ['qa/c07_06_image_transport.py', 120, 120, []],
];
const key = (path, line, end) => [path, line, end].join('\0');
const registry = new Map(sites.map(([path, line, end, refs]) => [key(path, line, end), refs]));
const hash = /^[0-9a-f]{40}$/;
function need(ok) { if (!ok) throw Error('C07-06 SAST NO-GO: invalid bounded process review'); }
export function processEvidence(entry) {
  need(entry && entry.reviewKind === 'bounded-process' && entry.rule === 'dangerous-subprocess-use-audit' &&
    entry.group === 'qa-fixture' && entry.severity === 'ERROR' && entry.dependency === undefined &&
    typeof entry.path === 'string' && Number.isSafeInteger(entry.line) && Number.isSafeInteger(entry.end));
  const required = registry.get(key(entry.path, entry.line, entry.end));
  const evidence = entry.evidence;
  need(Array.isArray(required) && Array.isArray(evidence) && evidence.length === required.length);
  need(evidence.every(e => e && typeof e === 'object' && Object.keys(e).length === 3 &&
    typeof e.path === 'string' && typeof e.group === 'string' && typeof e.blob === 'string' && hash.test(e.blob) &&
    required.some(ref => ref.path === e.path && ref.group === e.group)) &&
    new Set(evidence.map(e => e.path)).size === required.length);
  return evidence;
}
export function selfTest() {
  let count = 0;
  const check = fn => { fn(); count++; };
  const reject = fn => check(() => assert.throws(fn, /invalid bounded process review/));
  for (const [path, line, end, refs] of sites) {
    const entry = { path, line, end, rule: 'dangerous-subprocess-use-audit', severity: 'ERROR', group: 'qa-fixture',
      reviewKind: 'bounded-process', evidence: refs.map(ref => ({ ...ref, blob: 'a'.repeat(40) })) };
    check(() => assert.deepEqual(processEvidence(entry), entry.evidence));
    reject(() => processEvidence({ ...entry, end: end + 1 }));
    reject(() => processEvidence({ ...entry, line: String(line) }));
    reject(() => processEvidence({ ...entry, path: 'qa/unreviewed.py' }));
    reject(() => processEvidence({ ...entry, rule: 'other-rule' }));
    reject(() => processEvidence({ ...entry, severity: 'WARNING' }));
    reject(() => processEvidence({ ...entry, group: 'product-or-local-operation' }));
    reject(() => processEvidence({ ...entry, dependency: {} }));
    reject(() => processEvidence({ ...entry, evidence: undefined }));
    reject(() => processEvidence({ ...entry, evidence: [...entry.evidence, { path: 'qa/extra.py', group: 'qa-fixture', blob: 'a'.repeat(40) }] }));
    if (refs.length) {
      reject(() => processEvidence({ ...entry, evidence: entry.evidence.slice(1) }));
      reject(() => processEvidence({ ...entry, evidence: [{ ...entry.evidence[0], group: 'unknown' }, ...entry.evidence.slice(1)] }));
      reject(() => processEvidence({ ...entry, evidence: [{ ...entry.evidence[0], blob: 'a'.repeat(39) }, ...entry.evidence.slice(1)] }));
      reject(() => processEvidence({ ...entry, evidence: [{ ...entry.evidence[0], extra: true }, ...entry.evidence.slice(1)] }));
    }
    if (refs.length > 1) reject(() => processEvidence({ ...entry, evidence: [entry.evidence[0], ...entry.evidence.slice(0, -1)] }));
  }
  return count;
}
if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href)
  console.log('PASS C07-06 bounded process review: ' + selfTest() + ' controls');

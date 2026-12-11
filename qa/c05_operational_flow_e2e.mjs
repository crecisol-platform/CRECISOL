// Real local product composition: Chromium/Angular -> Kestrel -> MySQL 8.4.
// All credentials/proofs are generated in memory; SMTP receipts are private
// child-process pipes. No route mocking, external mail or real users.
import { spawn, spawnSync } from 'node:child_process';
import { readFileSync, writeFileSync, mkdirSync } from 'node:fs';
import { createRequire } from 'node:module';
import { createHash, createHmac, randomBytes } from 'node:crypto';
import { createInterface } from 'node:readline';
import { request as httpRequest, createServer } from 'node:http';
import assert from 'node:assert/strict';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { verifyPasskeys } from './c05_passkey_browser_checks.mjs';
import { verifyInvitations } from './c05_invitation_checks.mjs';
import { verifyPairing } from './c05_pairing_browser_checks.mjs';
import { verifyAssisted } from './c05_assisted_browser_checks.mjs';
import { verifyProfile } from './c05_profile_browser_checks.mjs';
import { verifyTenantAuditBoundary } from './c05_tenant_audit_checks.mjs';
import { verifyOperatorRecovery } from './c05_operator_recovery_checks.mjs';
import { verifySha1EnrollmentQr } from './c05_totp_qr_checks.mjs';
import { verifyExceptionalAccess } from './c06_06_exceptional_access_checks.mjs';
import { inspectPrivacyResponse, reportPrivacyResponses } from './c06_07_privacy_response_checks.mjs';
import { startPrivacyRelay } from './c06_07_privacy_relay.mjs';
import { verifyScopedQueries, verifyBrowserScopedPages } from './c06_08_query_checks.mjs';
import { verifyDeliveryBoundary, verifyPrivateReference } from './c06_09_delivery_checks.mjs';
import { verifyAuthorizationMatrix, verifySameTenantObjects, verifyBrowserDenial } from './c06_10_offensive_checks.mjs';
import { randomUUID } from 'node:crypto';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
mkdirSync(path.join(root, '.cache'), { recursive: true });
const require = createRequire(path.join(root, 'frontend/package.json'));
const { chromium } = require('@playwright/test');
const AxeBuilder = require('@axe-core/playwright').default;
if (process.argv.includes('--help')) { console.log('Usage: node qa/c05_operational_flow_e2e.mjs [--preview | --focus=operator | --focus=audit]'); process.exit(0); }
if (process.argv.slice(2).some(a => !['--preview', '--focus=operator', '--focus=audit', '--c06-04', '--c06-05', '--c06-06', '--c06-07', '--c06-08', '--c06-09', '--c06-10'].includes(a))) throw new Error('Unknown isolated runner argument');
const preview = process.argv.includes('--preview');
const focus = process.argv.includes('--focus=operator') ? 'operator' : process.argv.includes('--focus=audit') ? 'audit' : null;
const c06Abac = process.argv.includes('--c06-04');
const c06StepUp = process.argv.includes('--c06-05');
const c06Exceptional = process.argv.includes('--c06-06');
const c06Privacy = process.argv.includes('--c06-07');
const c06Queries = process.argv.includes('--c06-08');
const c06Delivery = process.argv.includes('--c06-09');
const c06Offensive = process.argv.includes('--c06-10');
if (c06Offensive && !c06Delivery) throw new Error('C06-10 requires all prior isolated security regressions');
if (c06Delivery && !c06Queries) throw new Error('C06-09 requires all scoped-query and privacy regressions');
if (c06Queries && !c06Privacy) throw new Error('C06-08 requires full C06-07 privacy regression');
if (c06Privacy && !c06Exceptional) throw new Error('C06-07 requires full isolated C06-06 flow');
if (c06Exceptional && (!c06Abac || !c06StepUp || preview || focus)) throw new Error('C06-06 requires isolated full C06-04/05 flow');
if (c06StepUp && (process.argv.includes('--preview') || focus)) throw new Error('C06-05 E2E requires full isolated flow');
if (c06Abac && (process.argv.includes('--preview') || focus)) throw new Error('C06-04 E2E requires full isolated flow');
if (preview && focus) throw new Error('Preview and focused verification are separate modes');
const offset = Number(process.env.CRECISOL_C05_TEST_PORT_OFFSET || '0');
if (![0, 1].includes(offset) || (preview && offset !== 0)) throw new Error('Invalid isolated port offset');
const apiPort = 5187 + offset, uiPort = 4200 + offset;
const name = `crecisol-c05-${preview ? 'preview' : 'flow'}-${process.pid}`;
const secret = () => randomBytes(32).toString('hex');
const rootPassword = secret(), appPassword = secret();
const keys = Object.fromEntries(['MAILBOX_HMAC', 'PEER_HMAC', 'MAILBOX_ENCRYPTION',
  'PROOF_OUTBOX_ENCRYPTION', 'LOGIN_LOOKUP_HMAC', 'TOKEN_HMAC', 'FACTOR_ENCRYPTION']
  .map(k => [`CRECISOL_C05_${k}_KEY`, secret()]));
const children = [];
const mails = [];
const notices = [];
const confidential = [rootPassword, appPassword, ...Object.values(keys)];
let apiLogs = '', uiLogs = '', browser, assertions = 0;
let privacyRelay;
async function drainPrivacyRelay() { if (privacyRelay) await privacyRelay.drain(); }
const A = '00000000000000000000000000000001';
const B = '00000000000000000000000000000002';
const branch = '10000000-0000-4000-8000-000000000001';
const otherBranch = '10000000-0000-4000-8000-000000000002';
const resource = '20000000-0000-4000-8000-000000000001';
const password = preview ? 'Preview-' + secret().slice(0, 24) + '!' : 'Local-C05-identity-strong-1!';
const newPassword = 'Local-C05-recovered-strong-2!';
confidential.push(password, newPassword);
const delay = ms => new Promise(resolve => setTimeout(resolve, ms));
function run(command, args, options = {}) {
  const result = spawnSync(command, args, { cwd: root, encoding: 'utf8', windowsHide: true, ...options });
  if (result.status !== 0) throw new Error(`Command failed: ${command} ${args[0]} (${result.status}) ${result.stderr?.slice(0, 300)}`);
  return result.stdout.trim();
}
function child(command, args, env = process.env, cwd = root) {
  const p = spawn(command, args, { cwd, env, windowsHide: true, stdio: ['ignore', 'pipe', 'pipe'] });
  children.push(p);
  return p;
}
function sql(text, app = false) {
  return run('docker', ['exec', '-i', '-e', 'MYSQL_PWD', name,
    'mysql', app ? '-uc05_flow' : '-uroot', '-N', '-B', 'crecisol_c05'],
    { input: text, env: { ...process.env, MYSQL_PWD: app ? appPassword : rootPassword } });
}
function check(condition, label) {
  assert.ok(condition, label); assertions++; console.log(`PASS ${label}`);
}
async function until(fn, label, timeout = 60000) {
  const end = Date.now() + timeout;
  while (Date.now() < end) { const value = await fn(); if (value) return value; await delay(250); }
  throw new Error(`Timed out: ${label}`);
}
async function api(operation, fields = {}, token, host = 'tenant-a.example.test', extra = {}) {
  const body = JSON.stringify(fields);
  return await new Promise((resolve, reject) => {
    const endpoint = operation.startsWith('platform/') ? '/api/v1/platform-identity/' + operation.slice(9) : '/api/v1/identity/' + operation;
    const req = httpRequest({ agent: false, hostname: '127.0.0.1', port: apiPort, path: endpoint, method: 'POST',
      headers: { Host: host, 'Content-Type': 'application/json', 'Content-Length': Buffer.byteLength(body),
        ...(token ? { Authorization: `Bearer ${token}` } : {}), ...extra } }, response => {
      let text = ''; response.setEncoding('utf8'); response.on('data', chunk => text += chunk);
      response.on('end', () => { let data; try { data = JSON.parse(text); } catch { data = null; }
        try {
          if (c06Privacy) inspectPrivacyResponse(operation,response.statusCode,text,response.headers['cache-control'],extra);
          resolve({ status: response.statusCode, data, cacheControl: response.headers['cache-control'] });
        } catch (error) { reject(error); }
      });
    });
    req.setTimeout(120000, () => {
      console.error('Safe timeout operation=' + operation);
      try { console.error('DB wait states=' + sql('SELECT COMMAND,COALESCE(STATE,"idle"),COUNT(*),MAX(TIME) FROM information_schema.PROCESSLIST GROUP BY COMMAND,STATE'));
        console.error('DB lock waits=' + sql('SELECT COUNT(*) FROM performance_schema.data_lock_waits')); } catch { /* No private SQL text is printed. */ }
      req.destroy(new Error('Isolated HTTP request deadline exceeded'));
    });
    req.on('error', reject); req.end(body);
  });
}
const platform = (operation, fields = {}, token) => api('platform/' + operation, fields, token, 'platform-admin.example.test');
function provisionPlatformOperator(mailbox) {
  const operatorPassword = 'Fictional-operator-' + secret().slice(0, 24) + '!';
  const bundle = JSON.parse(run('dotnet', ['backend/tools/Crecisol.LocalIdentityProvisioner/bin/Release/net10.0/Crecisol.LocalIdentityProvisioner.dll', '--isolated-test-bundle'],
    { input: JSON.stringify({ Mailbox: mailbox, Password: operatorPassword }), env: { ...process.env, ...keys } }));
  confidential.push(operatorPassword, bundle.seed, bundle.phc, bundle.envelope, ...bundle.backups);
  sql(`INSERT INTO c05_platform_operator(operator_id,login_hmac,conflict_login_hmac,password_phc,protected_seed,active,security_revision,last_totp_step,protected_contact,can_manage_session_policy) VALUES(UNHEX('${bundle.id}'),UNHEX('${bundle.hash}'),UNHEX('${bundle.conflict}'),'${bundle.phc}',UNHEX('${bundle.envelope}'),TRUE,1,NULL,UNHEX('${bundle.contact}'),${mailbox === 'identity.one@example.test' ? 'TRUE' : 'FALSE'})`);
  for (const hash of bundle.backupHashes) sql(`INSERT INTO c05_platform_mfa_backup VALUES(UNHEX('${bundle.id}'),UNHEX('${hash}'),NULL)`);
  return { mailbox, password: operatorPassword, seed: bundle.seed, id: bundle.id, backups: bundle.backups };
}
async function mailFor(mailbox) {
  return await until(() => { const index = mails.findIndex(m => m.mailbox === mailbox); return index < 0 ? null : mails.splice(index, 1)[0].token; }, 'local SMTP receipt');
}
async function noticeFor(mailbox, purpose) {
  return await until(() => { const index = notices.findIndex(m => m.mailbox === mailbox && m.purpose === purpose); return index < 0 ? null : notices.splice(index, 1)[0].token; }, 'independent SMTP security notice');
}
const loginHmac = mailbox => createHmac('sha256', Buffer.from(keys.CRECISOL_C05_LOGIN_LOOKUP_HMAC_KEY, 'hex')).update(mailbox.toLowerCase()).digest('hex');
const accountId = mailbox => sql(`SELECT HEX(account_id) FROM c05_identity_account WHERE login_lookup_hmac=UNHEX('${loginHmac(mailbox)}')`);
const membershipId = mailbox => sql(`SELECT BIN_TO_UUID(membership_id,0) FROM c05_identity_membership WHERE account_id=UNHEX('${accountId(mailbox)}') AND tenant_id=UNHEX('${A}')`);
function totp(seed, previous = false) {
  const alphabet = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567';
  let bits = 0, value = 0; const out = [];
  for (const c of seed) { value = (value << 5) | alphabet.indexOf(c); bits += 5; if (bits >= 8) { out.push((value >>> (bits - 8)) & 255); bits -= 8; } }
  const counter = Buffer.alloc(8); counter.writeBigInt64BE(BigInt(Math.floor(Date.now() / 30000) - (previous ? 1 : 0)));
  const hash = createHmac('sha1', Buffer.from(out)).update(counter).digest();
  const offset = hash.at(-1) & 15;
  return String((hash.readUInt32BE(offset) & 0x7fffffff) % 1000000).padStart(6, '0');
}
async function nextCode(seed) {
  // No clock injection into the product. Use real RFC6238 time and wait only
  // when a fresh code is needed. Previous step is valid for initial enrollment.
  const code = totp(seed);
  if (used.get(seed) === code) await delay(30500 - Date.now() % 30000);
  const fresh = totp(seed); used.set(seed, fresh); confidential.push(fresh); return fresh;
}
const used = new Map();
async function reserveTestWindow(capacity) {
  const bucket = createHmac('sha256', Buffer.from(keys.CRECISOL_C05_TOKEN_HMAC_KEY, 'hex')).update('C05/quota:peer:::ffff:127.0.0.1').digest('hex');
  const peak = Number(sql(`SELECT COALESCE(MAX(attempts),0) FROM c05_identity_attempt_quota WHERE bucket_hmac=UNHEX('${bucket}') AND window_utc=FLOOR(UNIX_TIMESTAMP()/60)`));
  if (peak + capacity > 80) {
    console.log(`INFO waiting for real peer quota window (peak=${peak}, required=${capacity})`);
    await delay(60500 - Date.now() % 60000);
  }
}
async function reservePlatformWindow(capacity) {
  const peak = Number(sql('SELECT COALESCE(MAX(attempts),0) FROM c05_platform_attempt_quota WHERE window_utc=FLOOR(UNIX_TIMESTAMP()/60)'));
  if (peak + capacity > 40) { console.log(`INFO waiting for real platform quota window (peak=${peak}, required=${capacity})`); await delay(60500 - Date.now() % 60000); }
}
async function register(mailbox, page) {
  check((await api('registration-intents', { mailbox })).status === 202, 'neutral registration receipt');
  const token = await mailFor(mailbox); confidential.push(token);
  const proof = sql(`SELECT BIN_TO_UUID(proof_id,0) FROM c05_identity_mailbox_proof WHERE tenant_id=UNHEX('${A}') AND proof_state=0 ORDER BY created_at_utc DESC LIMIT 1`);
  if (page) {
    await drainPrivacyRelay();
    await page.goto(`http://127.0.0.1:${uiPort}/cuenta?vista=confirmar`);
    await page.getByLabel('Identificador de confirmación', { exact: true }).fill(proof);
    await page.getByLabel('Código de confirmación', { exact: true }).fill(token);
    await page.getByLabel('Correo de la solicitud').fill(mailbox);
    await page.getByLabel('Crear contraseña').fill(password);
    const response = page.waitForResponse(r => r.url().endsWith('/registration-completions'));
    await page.getByRole('button', { name: 'Crear cuenta pendiente', exact: true }).click();
    check((await response).status() === 202, 'Angular -> registration completion API');
  } else {
    check((await api('registration-completions', { proofId: proof, code: token, mailbox, password })).status === 202, 'registration proof completion');
  }
  check(Boolean(accountId(mailbox)), 'Argon2id account persisted');
  check(sql(`SELECT CONCAT(account_state,':',membership_state) FROM c05_identity_account JOIN c05_identity_membership USING(account_id) WHERE account_id=UNHEX('${accountId(mailbox)}')`) === '0:0', 'registration never grants membership');
}
async function enrollLogin(mailbox) {
  const login = await api('login', { mailbox, password }); check(login.status === 200, 'contextual password login');
  confidential.push(login.data.challenge);
  if(c06Offensive && mailbox==='approver@example.test') {
    await reserveTestWindow(5);await reservePlatformWindow(5);
    check((await api('mfa/enroll',{challenge:login.data.challenge},undefined,'tenant-b.example.test')).status===401,'C06-10 real unused A password challenge cannot enroll in B');
    check((await platform('mfa',{challenge:login.data.challenge,code:'000000'})).status===401,'C06-10 real unused tenant challenge cannot enter platform realm');
  }
  const enrollment = await api('mfa/enroll', { challenge: login.data.challenge }); check(enrollment.status === 200, 'MFA enrollment uses password-bound challenge');
  const seed = enrollment.data.secret; confidential.push(seed);
  check(/^[A-Z2-7]{32}$/.test(seed) &&
    enrollment.data.uri.startsWith('otpauth://totp/') &&
    new URL(enrollment.data.uri).searchParams.get('algorithm') === 'SHA1' &&
    new URL(enrollment.data.uri).searchParams.get('secret') === seed &&
    new URL(enrollment.data.uri).searchParams.get('digits') === '6' &&
    new URL(enrollment.data.uri).searchParams.get('period') === '30',
    'real enrollment offers only RFC6238 SHA1 via otpauth URI');
  const code = totp(seed, true); confidential.push(code);
  const verified = await api('mfa/verify', { challenge: login.data.challenge, code });
  check(verified.status === 200, 'real TOTP verification issues session');
  confidential.push(verified.data.sessionToken);
  confidential.push(...verified.data.recoveryCodes);
  return { seed, token: verified.data.sessionToken, challenge: login.data.challenge, backups: [...verified.data.recoveryCodes] };
}
async function browserSession(page) {
  // Observe the bearer actually used by Angular, and the DOM codes shown once.
  // Chromium can evict a response body before CDP Network.getResponseBody;
  // request observation avoids that race without intercepting/mocking traffic.
  // Account actions now live in separate authenticated views. Enter the
  // overview before observing the actual POST, without mocking the response.
  await page.getByRole('link', { name: 'Resumen', exact: true }).click();
  const request = page.waitForRequest(r => r.url().endsWith('/sessions') && r.method() === 'POST');
  const response = page.waitForResponse(r => r.url().endsWith('/sessions'));
  await page.getByRole('button', { name: 'Actualizar dispositivos', exact: true }).click();
  await request;
  const token = (await page.context().cookies()).find(c => c.name === '__Host-crecisol-c05')?.value;
  check((await response).status() === 200, 'Angular validates its HttpOnly session cookie against the persistent session endpoint');
  confidential.push(token); return token;
}

try {
  console.log('C05 isolated operational flow: starting');
  run('docker', ['run', '--rm', '-d', '--name', name, '-p', '127.0.0.1::3306', '-e', 'MYSQL_ROOT_PASSWORD',
    '-e', 'MYSQL_DATABASE=crecisol_c05', 'mysql:8.4@sha256:a81d043930e51745522bd5c430961cf8286f0a23f0a9a2a6e0108f7ea71b0902'],
    { env: { ...process.env, MYSQL_ROOT_PASSWORD: rootPassword } });
  await until(() => {
    const p = spawnSync('docker', ['exec', '-e', 'MYSQL_PWD', name, 'mysql', '-uroot', '-Nse', 'SELECT 1'],
      { encoding: 'utf8', windowsHide: true, env: { ...process.env, MYSQL_PWD: rootPassword } });
    return p.status === 0 && run('docker', ['logs', name]).includes('MySQL init process done');
  }, 'MySQL 8.4 readiness', 120000);
  const port = run('docker', ['port', name, '3306/tcp']).split(':').at(-1);
  for (const migration of ['001_c05_identity_operational', '002_c05_registration_proof_outbox', '003_c05_pending_account_completion',
    '004_c05_local_proof_delivery', '005_c05_operational_login_directory', '006_c05_operational_identity_flow', '007_c05_passkeys', '008_c05_terms_invitations', '009_c05_pairing', '010_c05_security_notices', '011_c05_platform_recovery', '012_c05_scoped_profile', '013_c05_abuse_signals', '014_c05_operator_recovery', '015_c05_session_devices', '016_c05_existing_identity_join', '017_c05_totp_sha1_exclusive', '018_c05_session_idle_policy'])
    sql(readFileSync(path.join(root, 'database/migrations', migration + '.sql'), 'utf8'));
  // Opt-in C06-04 isolates its new case assignment schema from historic C05 runs.
  if (c06Abac) sql(readFileSync(path.join(root, 'database/migrations/020_c06_case_abac.sql'), 'utf8'));
  if (c06Exceptional) sql(readFileSync(path.join(root, 'database/migrations/021_c06_exceptional_access.sql'), 'utf8'));
  const queryIndexBaseline = () => sql("SELECT table_name,index_name,non_unique,seq_in_index,column_name,COALESCE(sub_part,0),COALESCE(collation,''),index_type,is_visible FROM information_schema.statistics WHERE table_schema=DATABASE() AND LEFT(index_name,10)<>'ix_c06_08_' ORDER BY table_name,index_name,seq_in_index");
  const queryFkBaseline = () => sql("SELECT table_name,constraint_name,ordinal_position,column_name,referenced_table_name,referenced_column_name FROM information_schema.key_column_usage WHERE table_schema=DATABASE() AND referenced_table_name IS NOT NULL ORDER BY table_name,constraint_name,ordinal_position");
  const queryIndexesBefore = c06Queries ? queryIndexBaseline() : null;
  const queryFksBefore = c06Queries ? queryFkBaseline() : null;
  if (c06Queries) {
    sql(readFileSync(path.join(root, 'database/migrations/023_c06_scoped_query_indexes.sql'), 'utf8'));
    check(queryIndexesBefore !== '' && queryIndexBaseline() === queryIndexesBefore && queryFksBefore !== '' && queryFkBaseline() === queryFksBefore,
      'C06-08 forward indexes preserve all original indexes and foreign keys');
  }
  check(sql('SELECT VERSION()').startsWith('8.4.'), 'eighteen forward migrations on real MySQL 8.4');
  sql(`INSERT INTO c04_tenant_catalog VALUES
    (UNHEX('${A}'),'tenant-a','Tenant A',3,2,1,UTC_TIMESTAMP(6)),
    (UNHEX('${B}'),'tenant-b','Tenant B',3,2,1,UTC_TIMESTAMP(6));
    INSERT INTO c04_verified_tenant_host VALUES
    ('tenant-a.example.test',UNHEX('${A}'),2,2,1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 1 DAY),
    ('tenant-b.example.test',UNHEX('${B}'),2,2,1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 1 DAY);
    CREATE USER 'c05_flow'@'%' IDENTIFIED BY '${appPassword}';`);
  sql(`INSERT INTO c05_identity_terms (tenant_id,terms_version,content_text,content_hash,published_at_utc,active)
    SELECT tenant_id,'local-v1','Entorno ficticio de pruebas CRECISOL. Solo datos sinteticos; no constituye un contrato productivo.',
      UNHEX(SHA2('Entorno ficticio de pruebas CRECISOL. Solo datos sinteticos; no constituye un contrato productivo.',256)),UTC_TIMESTAMP(6),TRUE FROM c04_tenant_catalog;`);
  sql(readFileSync(path.join(root, 'database/operations/c05_local_runtime_role.sql'), 'utf8'));
  sql("GRANT 'c05_identity_local_runtime' TO 'c05_flow'@'%'; SET DEFAULT ROLE 'c05_identity_local_runtime' TO 'c05_flow'@'%';");
  if (c06Abac) sql(readFileSync(path.join(root, 'database/operations/c06_04_local_runtime_role.sql'), 'utf8'));
  if (c06Exceptional) sql(readFileSync(path.join(root, 'database/operations/c06_06_local_runtime_role.sql'), 'utf8'));

  const operators = [provisionPlatformOperator('identity.one@example.test'), provisionPlatformOperator('identity.two@example.test'), provisionPlatformOperator('identity.three@example.test')];
  const smtp = child('dotnet', [process.env.CRECISOL_C05_SMTP_DLL || 'backend/tests/Crecisol.LoopbackSmtpReceiver/bin/Release/net10.0/Crecisol.LoopbackSmtpReceiver.dll']);
  let smtpPort;
  createInterface({ input: smtp.stdout }).on('line', line => {
    if (line.startsWith('READY ')) smtpPort = line.slice(6).trim();
    const match = /^MAIL (\S+) ([A-F0-9]{64})$/.exec(line.trim());
    if (match) mails.push({ mailbox: match[1], token: match[2] });
    const capability = /^CAPABILITY (\S+) ([A-F0-9]{64}) ([A-Z_]+)$/.exec(line.trim());
    if (capability) mails.push({ mailbox: capability[1], token: capability[2], purpose: capability[3] });
    const notice = /^NOTICE (\S+) ([A-F0-9]{64}) ([A-Z_]+)$/.exec(line.trim());
    if (notice) { notices.push({ mailbox: notice[1], token: notice[2], purpose: notice[3] }); confidential.push(notice[2]); }
  });
  await until(() => smtpPort, 'independent SMTP receiver');
  const env = { ...process.env, ...keys, CRECISOL_C01_ALLOWED_HOSTS: '127.0.0.1;tenant-a.example.test;tenant-b.example.test;platform-admin.example.test',
    CRECISOL_C05_REGISTRATION_ENABLED: 'true', CRECISOL_C05_LOCAL_ACCOUNT_COMPLETION_ENABLED: 'true', CRECISOL_C05_LOCAL_IDENTITY_ENABLED: 'true',
    CRECISOL_C05_KEY_VERSION: '1', CRECISOL_C05_LOCAL_SMTP_PORT: smtpPort,
    CRECISOL_C06_BREAKGLASS_ENABLED: c06Exceptional ? 'true' : 'false',
    CRECISOL_C05_IDENTITY_DSN: `Server=127.0.0.1;Port=${port};Database=crecisol_c05;User ID=c05_flow;Password=${appPassword};SslMode=None;` };
  const startApi = () => {
    const p = child('dotnet', [process.env.CRECISOL_C05_API_DLL || 'backend/src/Crecisol.Api/bin/Release/net10.0/Crecisol.Api.dll', '--urls', `http://127.0.0.1:${apiPort}`], env);
    p.stdout.on('data', b => apiLogs += b); p.stderr.on('data', b => apiLogs += b);
    return p;
  };
  let apiProcess = startApi();
  await until(async () => { try { return (await api('login', {})).status === 400; } catch { return false; } }, 'Kestrel readiness');
  // Fail early on ingress privacy regressions before the long MFA/UX suite.
  // api() invokes the independent wire oracle: status, empty denial, both
  // cache directives. Keep the original authenticated negative matrix below.
  if (c06Privacy) {
    for (const [op, host] of [['sessions','tenant-a.example.test'],['platform/sessions','platform-admin.example.test']]) {
      check((await api(op, {}, undefined, 'evil.example.test')).status === 400,
        'C06-07 ingress '+op+' unallowlisted Host: empty private denial');
      for (const header of ['X-Forwarded-Host','Forwarded']) {
        check((await api(op, {}, undefined, host, { [header]:'forged' })).status === 400,
          'C06-07 ingress '+op+' '+header+': empty private denial');
      }
    }
  }
  if (c06Privacy) privacyRelay = await startPrivacyRelay(apiPort, inspectPrivacyResponse);
  const proxyPort = privacyRelay?.port ?? apiPort;
  const proxyPath = path.join(root, '.cache', `c05-proxy-${process.pid}.json`);
  writeFileSync(proxyPath, JSON.stringify({
    '/api/v1/platform-identity': { target: `http://127.0.0.1:${proxyPort}`, secure: false, changeOrigin: true, headers: { Host: 'platform-admin.example.test' } },
    '/api': { target: `http://127.0.0.1:${proxyPort}`, secure: false, changeOrigin: true, headers: { Host: 'tenant-a.example.test' } }
  }));
  const ui = child(process.execPath, [path.join(root, 'frontend/node_modules/@angular/cli/bin/ng.js'), 'serve', '--host', '127.0.0.1', '--port', String(uiPort),
    '--watch=false', '--proxy-config', proxyPath], { ...process.env, ...(preview ? {} : { CI: 'true' }), NG_CLI_ANALYTICS: 'false' }, path.join(root, 'frontend'));
  // Angular workspace must be the child cwd, without a shell/interpolated command.
  ui.stdout.on('data', b => uiLogs += b); ui.stderr.on('data', b => uiLogs += b);
  // ng requires workspace cwd: the runner below passes --project only if launched
  // from frontend. See child helper's explicit cwd override.
  await until(async () => { try { return (await fetch(`http://127.0.0.1:${uiPort}/cuenta`)).ok; } catch { return false; } }, 'Angular readiness', 180000);
  if (preview) {
    await register('reviewer@example.test');
    apiProcess.kill();
    await until(() => apiProcess.exitCode !== null || apiProcess.signalCode !== null, 'offline preview bootstrap');
    sql(`SET @bootstrap_account=UNHEX('${accountId('reviewer@example.test')}'); SET @bootstrap_tenant=UNHEX('${A}');\n${readFileSync(path.join(root, 'database/operations/c05_bootstrap_local_authority.sql'), 'utf8')}`);
    // Long-lived fictional membership/host permits a manual 24h recovery test.
    // The privileged approval and private-resource grants still expire at 8h.
    sql(`UPDATE c04_verified_tenant_host SET valid_until_utc=UTC_TIMESTAMP(6)+INTERVAL 7 DAY;
      UPDATE c05_identity_membership SET expires_at_utc=UTC_TIMESTAMP(6)+INTERVAL 7 DAY WHERE tenant_id=UNHEX('${A}') AND account_id=UNHEX('${accountId('reviewer@example.test')}')`);
    sql(`INSERT INTO c05_identity_branch VALUES(UNHEX('${A}'),UUID_TO_BIN('${branch}',0),TRUE);
      INSERT INTO c05_identity_private_resource VALUES(UNHEX('${A}'),UUID_TO_BIN('${branch}',0),UUID_TO_BIN('${resource}',0),UNHEX('${accountId('reviewer@example.test')}'),1,'LOCAL-DEMO-PRIVATE-001');
      INSERT INTO c05_identity_resource_grant VALUES(UNHEX('${A}'),UUID_TO_BIN(UUID(),0),UNHEX('${accountId('reviewer@example.test')}'),UUID_TO_BIN('${branch}',0),UUID_TO_BIN('${resource}',0),1,'RESOURCE_READ',UNHEX('${accountId('reviewer@example.test')}'),UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 8 HOUR,NULL,1);
      INSERT INTO c05_identity_audit VALUES(UNHEX('${A}'),UUID_TO_BIN(UUID(),0),UNHEX('${accountId('reviewer@example.test')}'),UNHEX('${accountId('reviewer@example.test')}'),'OFFLINE_SYNTHETIC_RESOURCE',1,UNHEX(SHA2(UUID(),256)),UTC_TIMESTAMP(6));`);
    apiProcess = startApi();
    await until(async () => { try { return (await api('login', {})).status === 400; } catch { return false; } }, 'preview API restart');
    const previewKey = secret(); confidential.push(previewKey);
    const folder = path.join(root, '.cache/c05-preview'); mkdirSync(folder, { recursive: true });
    writeFileSync(path.join(folder, 'access.md'), `# CRECISOL — prueba local\n\nFrontend: http://127.0.0.1:4200/cuenta\nBackend: http://127.0.0.1:5187 (Host interno tenant-a.example.test)\nBuzón local: http://127.0.0.1:8025\n\nCuenta ficticia de revisión: reviewer@example.test\nContraseña: ${password}\nConfigura MFA al iniciar por primera vez. La cuenta tiene autoridad local temporal de ocho horas.\n\nUsuario del buzón: preview\nContraseña del buzón: ${previewKey}\n\nSolo @example.test. No uses datos personales. El buzón permite revisar las pruebas de correo e IDs de membresías del entorno ficticio; no es un endpoint del producto. Para detener todo, utiliza su botón Detener.\n`, { mode: 0o600 });
    writeFileSync(path.join(folder, 'access.md'), '\n## Operadores ficticios de identidad de plataforma\n\nLa consola está en la sección Personal autorizado de identidad CRECISOL. No son administradores productivos. TOTP: SHA1, seis dígitos, 30 segundos. Cada operador conserva su propia contraseña y semilla. Nunca uses estos datos fuera de este entorno.\n\n' + operators.map(o => `Correo: ${o.mailbox}\nContraseña: ${o.password}\nSemilla TOTP: ${o.seed}\nRespaldos de un uso: ${o.backups.join(' / ')}\n`).join('\n'), { flag: 'a', mode: 0o600 });
    writeFileSync(path.join(folder, 'access.md'), `\n## Recurso privado ficticio de reviewer\n\nAcepta primero las condiciones de prueba desde el portal.\nSucursal: ${branch}\nRecurso: ${resource}\nResultado autorizado: LOCAL-DEMO-PRIVATE-001\nLa autorización vence junto con la autoridad de prueba; no concede acceso a otro tenant o propietario.\n`, { flag: 'a', mode: 0o600 });
    writeFileSync(path.join(folder, 'access.md'), '\nLa membresía y los hosts ficticios duran siete días para permitir pruebas manuales del enfriamiento de 24 horas. Los permisos administrativos y del recurso privado duran solo ocho horas. El entorno termina al detenerlo, cerrar Docker o apagar el equipo.\n', { flag: 'a', mode: 0o600 });
    const escape = value => String(value).replaceAll('&','&amp;').replaceAll('<','&lt;').replaceAll('>','&gt;').replaceAll('"','&quot;');
    let stop;
    const stopped = new Promise(resolve => { stop = resolve; });
    const mailbox = createServer((request, response) => {
      response.setHeader('Cache-Control', 'no-store');
      response.setHeader('Referrer-Policy', 'no-referrer');
      response.setHeader('X-Content-Type-Options', 'nosniff');
      if (request.headers.authorization !== 'Basic ' + Buffer.from('preview:' + previewKey).toString('base64')) {
        response.writeHead(401, { 'WWW-Authenticate': 'Basic realm="CRECISOL local preview"' }); response.end(); return;
      }
      if (request.headers['sec-fetch-site'] === 'cross-site' || (request.headers.origin && request.headers.origin !== 'http://127.0.0.1:8025')) {
        response.writeHead(403); response.end(); return;
      }
      if (request.url === '/stop' && request.method === 'POST' && request.headers['content-type'] === 'application/json') {
        response.end('Entorno local detenido.'); stop(); return;
      }
      if (request.url !== '/' || request.method !== 'GET') { response.writeHead(404); response.end(); return; }
      const records = [...mails, ...notices].map(m => {
        let id = '';
        if (!m.purpose) {
          for (const tenant of [A, B]) {
            const digest = createHmac('sha256', Buffer.from(keys.CRECISOL_C05_MAILBOX_HMAC_KEY,'hex')).update(Buffer.concat([Buffer.from(tenant,'hex'),Buffer.from(m.mailbox)])).digest('hex');
            const proofs = sql(`SELECT CONCAT(BIN_TO_UUID(proof_id,0),'|',HEX(proof_token_hmac)) FROM c05_identity_mailbox_proof WHERE tenant_id=UNHEX('${tenant}') AND mailbox_hmac=UNHEX('${digest}')`).split('\n').filter(Boolean);
            for (const proof of proofs) {
              const [reference, stored] = proof.split('|');
              const bound = createHash('sha256').update(Buffer.concat([Buffer.from('CRECISOL/C05-02/mailbox-possession/v1/','ascii'), Buffer.from(tenant,'hex'), Buffer.from(reference.replaceAll('-',''),'hex'), Buffer.from(m.token,'hex')])).digest('hex').toUpperCase();
              if (bound === stored.trim()) id = reference;
            }
          }
        }
        return `<tr><td>${escape(m.mailbox)}</td><td>${escape(m.purpose || 'REGISTRO')}</td><td>${escape(m.purpose ? '—' : id)}</td><td><code>${escape(m.token)}</code></td></tr>`;
      }).join('');
      const memberships = sql("SELECT CONCAT(BIN_TO_UUID(m.membership_id,0),' | ',m.membership_state,' | ',m.role_code) FROM c05_identity_membership m ORDER BY created_at_utc DESC");
      response.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8' });
      response.end(`<!doctype html><html lang="es"><meta charset="utf-8"><title>CRECISOL — buzón local de prueba</title><style>body{font:16px system-ui;max-width:1000px;margin:2rem auto;padding:1rem}table{border-collapse:collapse}td,th{padding:.6rem;border:1px solid #aaa}code{overflow-wrap:anywhere}button,a{padding:.7rem}</style><h1>Buzón local protegido</h1><p>Solo datos ficticios. Este panel pertenece al arnés local, no al producto.</p><a href="/">Actualizar</a><a href="http://127.0.0.1:4200/cuenta">Abrir cuenta</a><h2>Mensajes SMTP recibidos</h2><table><tr><th>Destinatario</th><th>ID de confirmación de registro</th><th>Token / código</th></tr>${records}</table><h2>Membresías de prueba</h2><p>Estado 0: pendiente; 1: activa. Usa el ID en el formulario de aprobación del portal.</p><pre>${escape(memberships)}</pre><button id="stop">Detener entorno local</button><script>document.getElementById('stop').onclick=async()=>{await fetch('/stop',{method:'POST',headers:{'Content-Type':'application/json'},body:'{}'});document.body.textContent='Entorno detenido';}</script></html>`);
    });
    await new Promise(resolve => mailbox.listen(8025, '127.0.0.1', resolve));
    process.once('SIGTERM', stop); process.once('SIGINT', stop);
    console.log('PREVIEW READY frontend=127.0.0.1:4200 backend=127.0.0.1:5187 mailbox=127.0.0.1:8025 credentials=.cache/c05-preview/access.md');
    await stopped;
    await new Promise(resolve => mailbox.close(resolve));
  } else {
  browser = await chromium.launch({ headless: true });
  if (focus === 'operator') {
    await verifyOperatorRecovery({ browser, platform, api, check, confidential, operators, nextCode, totp,
      sql, noticeFor, mailFor, uiPort, reservePlatformWindow });
  } else {
  const browserContext = await browser.newContext();
  const page = await browserContext.newPage();

  // REAL MySQL+HTTP session-policy matrix: only the platform security admin
  // may modify the global inactivity window; no tenant or reviewer can.
  check((await platform('session-policy')).status === 401,
    'anonymous caller cannot inspect protected session policy');
  check([400, 401].includes((await api('platform/session-policy', {}, undefined, 'tenant-a.example.test')).status),
    'tenant identity host cannot impersonate platform session policy');
  const reviewerLogin = await platform('login', { mailbox: operators[1].mailbox, password: operators[1].password });
  check(reviewerLogin.status === 200, 'independent nonadministrator can request their own MFA');
  const reviewerProof = await platform('mfa', {
    challenge: reviewerLogin.data.challenge, code: operators[1].backups.pop()
  });
  check(reviewerProof.status === 200, 'nonadministrator operator MFA establishes only a normal session');
  const reviewerToken = reviewerProof.data.sessionToken; confidential.push(reviewerToken);
  const reviewerPolicy = await platform('session-policy', {}, reviewerToken);
  check(reviewerPolicy.status === 200 && reviewerPolicy.data.idleMinutes === 30 && reviewerPolicy.data.canManage === false,
    'read-only operator sees default 30-minute policy without change privileges');
  check((await platform('session-policy/update', {
    minutes: '120', expectedRevision: '1', code: operators[1].backups.at(-1)
  }, reviewerToken)).status === 401, 'operator without policy grant cannot modify global idle timeout');
  const adminLogin = await platform('login', { mailbox: operators[0].mailbox, password: operators[0].password });
  check(adminLogin.status === 200, 'synthetic security-policy administrator requires password challenge');
  const adminProof = await platform('mfa', { challenge: adminLogin.data.challenge, code: operators[0].backups.pop() });
  check(adminProof.status === 200,
    'policy administrator authenticates by independent MFA; browser-only idle receipt is not required for bearer clients');
  const adminToken = adminProof.data.sessionToken; confidential.push(adminToken);
  const initialPolicy = await platform('session-policy', {}, adminToken);
  check(initialPolicy.status === 200 && initialPolicy.data.canManage === true &&
    initialPolicy.data.idleMinutes === 30 && initialPolicy.data.revision === 1,
    'administrator reads server version and initial 30-minute inactivity');
  for (const [minutes, expectedRevision] of [['4', '1'], ['121', '1'], ['30', '0']]) {
    check((await platform('session-policy/update', {
      minutes, expectedRevision, code: operators[0].backups.at(-1)
    }, adminToken)).status === 401, 'invalid timeout or stale policy revision denied');
  }
  const shorter = await platform('session-policy/update', {
    minutes: '5', expectedRevision: '1', code: operators[0].backups.pop()
  }, adminToken);
  check(shorter.status === 200 && shorter.data.idleMinutes === 5 && shorter.data.revision === 2,
    'authorized MFA revision changes global inactivity from 30 to 5 minutes');
  const reviewerHash = createHmac('sha256', Buffer.from(keys.CRECISOL_C05_TOKEN_HMAC_KEY, 'hex'))
    .update('C05/platform-session:' + reviewerToken).digest('hex');
  const reviewerWindow = () => Number(sql(
    "SELECT TIMESTAMPDIFF(SECOND,last_seen_at_utc,expires_at_utc) FROM c05_platform_session " +
    "WHERE token_hmac=UNHEX('" + reviewerHash + "') AND revoked_at_utc IS NULL"));
  check(reviewerWindow() === 300,
    'reducing global policy immediately narrows another active operator session to five minutes');
  check((await api('sessions', {}, adminToken)).status === 401,
    'platform-only admin credential cannot enter a business tenant realm');
  const restoredPolicy = await platform('session-policy/update', {
    minutes: '30', expectedRevision: '2', code: operators[0].backups.pop()
  }, adminToken);
  check(restoredPolicy.status === 200 && restoredPolicy.data.idleMinutes === 30 &&
    restoredPolicy.data.revision === 3, 'MFA administrator restores configured 30-minute idle window');
  check(sql('SELECT idle_minutes FROM c05_session_idle_policy WHERE policy_id=1') === '30',
    'inactivity policy is persisted globally in MySQL rather than browser storage');
  check(reviewerWindow() === 1800,
    'increasing global policy immediately extends a previously valid existing session to 30 minutes');
  const live = await platform('sessions', {}, reviewerToken);
  check(live.status === 200 && live.data.sessions.length > 0, 'another operator session is unaffected by permitted configuration');
  if (c06Queries) {
    const adminList=await platform('sessions',{},adminToken);
    check(adminList.status===200 && adminList.data.sessions.length>0 && adminList.data.sessions.every(a=>!live.data.sessions.some(b=>a.id===b.id)), 'C06-08 operator session inventory isolates distinct authenticated operators');
    check((await platform('sessions',{operatorId:'forged'},adminToken)).status===400,'C06-08 caller-selected platform operator denied');
  }
  // Simulate old last activity with SQL ONLY in the disposable database; do
  // not wait 30 actual minutes or forge the API clock.
  const adminDigest = createHmac('sha256', Buffer.from(keys.CRECISOL_C05_TOKEN_HMAC_KEY, 'hex'))
    .update('C05/platform-session:' + adminToken).digest('hex');
  sql("UPDATE c05_platform_session SET last_seen_at_utc=UTC_TIMESTAMP(6)-INTERVAL 31 MINUTE, " +
    "expires_at_utc=UTC_TIMESTAMP(6)+INTERVAL 30 MINUTE WHERE token_hmac=UNHEX('" + adminDigest + "')");
  check((await platform('sessions', {}, adminToken)).status === 401,
    'server rejects inactivity of 31 minutes even when token has a later absolute expiry');
  check(sql("SELECT COUNT(*) FROM c05_platform_session WHERE token_hmac=UNHEX('" +
    adminDigest + "') AND revoked_at_utc IS NOT NULL") === '1',
    'server permanently revokes expired operator session, preventing later policy increase from reviving it');
  check((await platform('sessions', {}, reviewerToken)).status === 200,
    'unrelated authorized operator remains active after stale-session rejection');

  await register('approver@example.test', page);
  check((await api('login', { mailbox: 'approver@example.test', password })).status === 401, 'pending account cannot log in');
  // Privileged setup is offline, explicit, audited and one-time. It creates no
  // session or factor; subsequent approval is done by a real HTTP MFA session.
  const bootstrap = readFileSync(path.join(root, 'database/operations/c05_bootstrap_local_authority.sql'), 'utf8');
  apiProcess.kill();
  await until(() => apiProcess.exitCode !== null || apiProcess.signalCode !== null, 'offline bootstrap API stop');
  sql(`SET @bootstrap_account=UNHEX('${accountId('approver@example.test')}'); SET @bootstrap_tenant=UNHEX('${A}');\n${bootstrap}`);
  apiProcess = startApi();
  await until(async () => { try { return (await api('login', {})).status === 400; } catch { return false; } }, 'Kestrel restart');
  const approver = await enrollLogin('approver@example.test');
  const terms = (await api('terms')).data;
  check((await api('terms/accept', { version: terms.version, hash: terms.hash, accepted: 'true' }, approver.token)).status === 200,
    'verified approver explicitly accepts the published tenant terms');
  await verifyTenantAuditBoundary({ api, platform, check, token: approver.token, sql, B });
  if (c06Delivery) await verifyDeliveryBoundary({api,check,sql,A,actor:accountId('approver@example.test'),token:approver.token,apiPort,confidential,reserveTestWindow});
  if(c06Offensive) await verifyAuthorizationMatrix({api,platform,sql,check,A,B,tenantToken:approver.token,operatorToken:reviewerToken,uiPort,reserveTestWindow,reservePlatformWindow,confidential});
  if (focus !== 'audit') {
  await verifyInvitations({ api, check, register, mailFor, password, approver, terms, sql, A, B, accountId });
  await reserveTestWindow(65);
  await register('member@example.test', page);
  const memberId = membershipId('member@example.test');
  sql(`UPDATE c05_identity_resource_grant SET branch_id=UUID_TO_BIN('${otherBranch}',0) WHERE permission_code='MEMBERSHIP_APPROVE'`);
  check((await api('memberships/pending', { cursor: 'start' }, approver.token)).status === 401,
    'branch-scoped grant cannot list pending enterprise memberships');
  check((await api('memberships/decide', { membershipId: memberId, decision: 'approve', reason: 'Wrong authority scope', code: approver.backups.pop() }, approver.token)).status === 401,
    'branch-scoped approval permission cannot become tenant-wide administrative authority');
  sql(`UPDATE c05_identity_resource_grant SET branch_id=tenant_id WHERE permission_code='MEMBERSHIP_APPROVE'`);
  check((await api('memberships/decide', { membershipId: memberId, decision: 'approve',
    reason: '   ', code: '000000' }, approver.token)).status === 400,
    'blank administrative justification is rejected at the HTTP boundary before step-up');
  check((await api('memberships/decide', { membershipId: memberId, decision: 'approve',
    reason: 'X'.repeat(241), code: '000000' }, approver.token)).status === 400,
    'oversize administrative justification is rejected at the HTTP boundary');
  let c06ReasonProof;
  if (c06StepUp) {
    c06ReasonProof = approver.backups.pop();
    check(typeof c06ReasonProof === 'string' && c06ReasonProof.length === 32,
      'C06-05 isolated fresh backup fixture available');
    check((await api('memberships/decide', { membershipId: memberId, decision: 'approve',
      reason: 'Synthetic local approval' }, approver.token)).status === 400,
      'C06-05 session alone cannot approve a membership');
    check((await api('memberships/decide', { membershipId: memberId, decision: 'approve',
      reason: 'Synthetic local approval', code: c06ReasonProof, stepUpVerified: 'true' }, approver.token)).status === 400,
      'C06-05 browser cannot assert step-up');
    check((await api('memberships/decide', { membershipId: memberId, decision: 'approve',
      reason: '------------', code: c06ReasonProof }, approver.token)).status === 401,
      'C06-05 service rejects punctuation-only reason even with fresh proof');
    check((await api('memberships/decide', { membershipId: memberId, decision: 'approve',
      reason: 'Synthetic local approval', code: '0'.repeat(32) }, approver.token)).status === 401,
      'C06-05 well-shaped invalid backup proof cannot authorize');
    check(Number(sql(`SELECT membership_state FROM c05_identity_membership WHERE tenant_id=UNHEX('${A}') AND membership_id=UUID_TO_BIN('${memberId}',0)`)) === 0,
      'C06-05 rejected purposes and proofs leave membership pending');
  }
  const pendingInventory = await api('memberships/pending', { cursor: 'start' }, approver.token);
  check(pendingInventory.status === 200 &&
    Array.isArray(pendingInventory.data?.requests) &&
    pendingInventory.data.requests.some(entry => entry.id === memberId) &&
    pendingInventory.data.requests.every(entry => entry.mailboxHint !== 'member@example.test'),
    'authorized tenant-scoped approval inbox returns pending verified records with redacted contact');
  check((await api('memberships/pending', { cursor: 'start' }, approver.token,
    'tenant-b.example.test')).status === 401,
    'token from tenant A cannot enumerate tenant B approval inbox');
  check((await api('memberships/pending', { cursor: 'malformed' }, approver.token)).status === 401,
    'malformed keyset cursor fails closed without applicant details');
  if (c06Queries) await verifyScopedQueries({api,check,sql,A,B,actor:accountId('approver@example.test'),token:approver.token,
    key:keys.CRECISOL_C05_TOKEN_HMAC_KEY,memberId,reserveTestWindow,confidential,c06Offensive,nextProof:()=>nextCode(approver.seed)});
  // Registration completion is now an independent screen; return to the login view.
  await drainPrivacyRelay();
  await page.goto(`http://127.0.0.1:${uiPort}/cuenta`);
  await page.getByRole('region', { name: 'Iniciar sesión', exact: true }).getByLabel('Correo electrónico', { exact: true }).fill('approver@example.test');
  await page.getByLabel('Contraseña', { exact: true }).fill(password);
  await page.getByRole('button', { name: 'Continuar', exact: true }).click();
  await page.getByLabel('Código de tu aplicación de autenticación').fill(approver.backups.pop());
  await page.getByRole('button', { name: 'Verificar', exact: true }).click();
  await page.getByRole('link', { name: 'Aprobaciones', exact: true }).click();
  const queueResponse = page.waitForResponse(response => response.url().endsWith('/memberships/pending'));
  await page.getByRole('button', { name: 'Consultar solicitudes', exact: true }).click();
  check((await queueResponse).status() === 200, 'Angular obtains allowed pending memberships through real tenant-authorized API');
  if (c06Queries) await verifyBrowserScopedPages({page,check,sql,A,actor:accountId('approver@example.test'),reserveTestWindow});
  await page.getByRole('button', { name: 'Revisar solicitud', exact: true }).first().click();
  await page.getByLabel('Solicitud pendiente seleccionada', { exact: true }).selectOption(memberId);
  await page.getByLabel('Decisión', { exact: true }).selectOption('approve');
  await page.getByLabel('Motivo de la decisión', { exact: true }).fill('Synthetic local approval');
  await page.getByLabel('Código MFA del aprobador', { exact: true }).fill(c06ReasonProof ?? approver.backups.pop());
  await page.getByLabel('Revisé la solicitud y confirmo que esta es la decisión que deseo registrar.').check();
  const approvalResponse = page.waitForResponse(r => r.url().endsWith('/memberships/decide'));
  await page.getByRole('button', { name: 'Registrar decisión', exact: true }).click();
  check((await approvalResponse).status() === 200, 'Angular real MFA approver activates pending membership through API');
  if (c06StepUp) {
    check(Number(sql(`SELECT membership_state FROM c05_identity_membership WHERE tenant_id=UNHEX('${A}') AND membership_id=UUID_TO_BIN('${memberId}',0)`)) === 1,
      'C06-05 valid proof survives malformed purpose and authorizes exactly the accepted decision');
    check((await api('invitations/issue', { mailbox: 'c06-step-up-replay@example.test', code: c06ReasonProof },
      approver.token)).status === 401, 'C06-05 consumed proof cannot be reused for another sensitive operation');
  }
  const selfDecision = await api('memberships/decide', { membershipId: membershipId('approver@example.test'), decision: 'approve', reason: 'Self denied', code: await nextCode(approver.seed) }, approver.token);
  check(selfDecision.status === 401, 'self approval denied');
  await register('approval.race@example.test');
  const approvalRaceCode = approver.backups.pop();
  const approvalRaceMembership = membershipId('approval.race@example.test');
  const approvalRace = await Promise.all(Array.from({ length: 12 }, () => api('memberships/decide', {
    membershipId: approvalRaceMembership, decision: 'approve', reason: 'Concurrent isolated approval', code: approvalRaceCode
  }, approver.token)));
  check(approvalRace.filter(r => r.status === 200).length === 1, 'twelve concurrent approvals have exactly one audited winner');
  check((await api('sessions/revoke', { sessionId: '77777777-7777-4777-8777-777777777777' }, approver.token)).status === 401,
    'session inventory cannot revoke an unrelated or unknown session identifier');
  const approverTokenDigest = createHmac('sha256', Buffer.from(keys.CRECISOL_C05_TOKEN_HMAC_KEY, 'hex'))
    .update('C05/session:' + approver.token).digest('hex');
  const approverSessionId = sql(`SELECT BIN_TO_UUID(session_id,0) FROM c05_identity_session WHERE tenant_id=UNHEX('${A}') AND token_hmac=UNHEX('${approverTokenDigest}')`);
  check((await api('sessions/revoke', { sessionId: approverSessionId }, approver.token)).status === 200,
    'explicit own-session revocation endpoint commits server-side');
  check((await api('sessions', {}, approver.token)).status === 401, 'explicitly revoked session cannot be reused');
  // Browser sessions now survive reload in an HttpOnly cookie. Explicitly log
  // out the approver's distinct UI session before switching to the member.
  await page.keyboard.press('Escape'); // Cerrar el modal de revisión antes de cerrar la sesión.
  const approverLogout = page.waitForResponse(r => r.url().endsWith('/logout'));
  await page.getByRole('button', { name: 'Cerrar sesión', exact: true }).click();
  check((await approverLogout).status() === 200, 'browser logout completes server revocation and cookie deletion before navigation');
  await page.getByRole('heading', { name: 'Iniciar sesión', exact: true }).waitFor();
  // Angular login and enrollment traverse the real same-origin proxy.
  await drainPrivacyRelay();
  await page.goto(`http://127.0.0.1:${uiPort}/cuenta`);
  await page.getByRole('region', { name: 'Iniciar sesión', exact: true }).getByLabel('Correo electrónico', { exact: true }).fill('member@example.test');
  await page.getByLabel('Contraseña', { exact: true }).fill(password);
  await page.getByRole('button', { name: 'Continuar', exact: true }).click();
  await page.getByRole('button', { name: 'Configurar segundo factor' }).click();
  await page.getByText('No puedo escanear: mostrar clave manual', { exact: true }).click();
  const seed = await page.getByLabel('Clave de configuración MFA').innerText(); confidential.push(seed);
  await drainPrivacyRelay();
  await verifySha1EnrollmentQr(page, 'Código QR privado para vincular CRECISOL con tu aplicación de autenticación', seed, check);
  await page.getByLabel('Código de tu aplicación de autenticación').fill(totp(seed, true));
  const verified = page.waitForResponse(r => r.url().endsWith('/mfa/verify'));
  await page.getByRole('button', { name: 'Verificar', exact: true }).click();
  check((await verified).status() === 200, 'Angular MFA request accepted by the real backend');
  await page.getByRole('heading', { name: 'Tu sesión actual', exact: true }).waitFor();
  const backupCodes = await page.getByLabel('Códigos de respaldo MFA').locator('code').allTextContents(); confidential.push(...backupCodes);
  check(backupCodes.length === 10, 'MFA enrollment returns ten one-use backup codes once');
  let token = await browserSession(page);
  check(Boolean(token), 'Angular password -> enrollment -> TOTP -> authenticated session');
  // The tenant actor cannot extend an expired credential. Simulate elapsed
  // database time on an independently cloned disposable test session only.
  const tokenDigest = createHmac('sha256', Buffer.from(keys.CRECISOL_C05_TOKEN_HMAC_KEY, 'hex'))
    .update('C05/session:' + token).digest('hex');
  const staleTenantToken = secret(); confidential.push(staleTenantToken);
  const staleTenantHash = createHmac('sha256', Buffer.from(keys.CRECISOL_C05_TOKEN_HMAC_KEY, 'hex'))
    .update('C05/session:' + staleTenantToken).digest('hex');
  sql("INSERT INTO c05_identity_session " +
    "(tenant_id,session_id,account_id,membership_id,token_hmac,session_family,mfa_factor_id,mfa_verified_at_utc," +
    "issued_at_utc,expires_at_utc,account_revision,membership_revision,last_seen_at_utc,device_label,peer_hmac,auth_method) " +
    "SELECT tenant_id,UUID_TO_BIN(UUID(),0),account_id,membership_id,UNHEX('" + staleTenantHash + "'),UUID_TO_BIN(UUID(),0)," +
    "mfa_factor_id,mfa_verified_at_utc,UTC_TIMESTAMP(6)-INTERVAL 31 MINUTE," +
    "UTC_TIMESTAMP(6)+INTERVAL 30 MINUTE,account_revision,membership_revision," +
    "UTC_TIMESTAMP(6)-INTERVAL 31 MINUTE,'idle-expired',peer_hmac,auth_method " +
    "FROM c05_identity_session WHERE token_hmac=UNHEX('" + tokenDigest + "') LIMIT 1");
  check((await api('sessions', {}, staleTenantToken)).status === 401,
    'tenant session idle for 31 minutes is denied despite a future token expiry');
  check(sql("SELECT COUNT(*) FROM c05_identity_session WHERE token_hmac=UNHEX('" +
    staleTenantHash + "') AND revoked_at_utc IS NOT NULL") === '1',
    'expired tenant token is irrevocably marked revoked and cannot revive');
  // DB clock controls sliding: narrow an ACTIVE fixture expiry to 1 minute
  // while keeping the last activity recent, then refresh via real HTTP.
  sql("UPDATE c05_identity_session SET expires_at_utc=UTC_TIMESTAMP(6)+INTERVAL 1 MINUTE " +
    "WHERE token_hmac=UNHEX('" + tokenDigest + "')");
  check((await api('sessions', {}, token)).status === 200,
    'validated API activity refreshes an active tenant session');
  const remaining = Number(sql("SELECT TIMESTAMPDIFF(SECOND,UTC_TIMESTAMP(6),expires_at_utc) " +
    "FROM c05_identity_session WHERE token_hmac=UNHEX('" + tokenDigest + "')"));
  check(remaining >= 29 * 60 && remaining <= 30 * 60 + 2,
    'server slides the effective tenant session expiry to 30 minutes after activity');
  const sessionCookie = (await browserContext.cookies()).find(c => c.name === '__Host-crecisol-c05');
  check(sessionCookie.secure && sessionCookie.httpOnly && sessionCookie.sameSite === 'Strict' && sessionCookie.path === '/',
    'browser session uses Secure HttpOnly SameSite Strict host-only cookie');
  check(!(await page.evaluate(() => document.cookie)).includes('__Host-crecisol-c05'), 'JavaScript cannot read the session cookie');
  check((await api('sessions', {}, undefined, 'tenant-a.example.test', {
    'X-Crecisol-Browser': '1', Origin: `http://127.0.0.1:${uiPort}`, Cookie: `__Host-crecisol-c05=${token}`
  })).status === 400, 'ambient cookie cannot authorize a mutation without session-bound CSRF proof');
  const restoredRequest = page.waitForResponse(r => r.url().endsWith('/browser/restore'));
  await drainPrivacyRelay();
  await page.reload();
  check((await restoredRequest).status() === 200, 'reload restores only a server-validated cookie session and CSRF material');
  await page.getByRole('heading', { name: 'Tu sesión actual', exact: true }).waitFor();
  await page.getByText('Condiciones de la cuenta', { exact: true }).click();
  await page.getByRole('button', { name: 'Leer condiciones vigentes', exact: true }).click();
  await page.getByLabel('Acepto esta versión de las condiciones', { exact: true }).check();
  const termsAccepted = page.waitForResponse(r => r.url().endsWith('/terms/accept'));
  await page.getByRole('button', { name: 'Registrar aceptación', exact: true }).click();
  check((await termsAccepted).status() === 200, 'Angular records deliberate acceptance of the exact published terms version and hash');
  const axe = await new AxeBuilder({ page }).analyze();
  const severeAxe = axe.violations.filter(v => ['critical', 'serious'].includes(v.impact));
  if (severeAxe.length) {
    // Expose only rule IDs and node counts; never log form values, MFA or secrets.
    console.error('C05 accessibility rule diagnostics: ' +
      severeAxe.map(v => v.id + ':nodes=' + v.nodes.length).join(', '));
    // Safe diagnostic metadata only: static selector, contrast colors and ratio.
    // Do not log HTML, visible text, form values, tokens or user data.
    for (const violation of severeAxe) for (const node of violation.nodes) {
      const selector = (node.target || []).map(value => String(value)
        .replace(/\\[[^\\]]*\\]/g, '[attribute]')
        .replace(/[0-9a-f]{8}-[0-9a-f-]{27,}/gi, 'id'))
        .join(' > ').slice(0, 180);
      const data = [...node.any, ...node.all, ...node.none]
        .find(item => item.id === 'color-contrast')?.data;
      console.error('C05 a11y safe selector=' + selector +
        ' contrast=' + JSON.stringify({
          fg: data?.fgColor, bg: data?.bgColor,
          ratio: data?.contrastRatio, required: data?.expectedContrastRatio
        }));
    }
  }
  check(severeAxe.length === 0, 'authenticated Angular accessibility has no serious/critical axe findings');
  check(await page.evaluate(() => localStorage.length === 0 && sessionStorage.length === 0), 'no bearer stored in browser storage');
  const actor = accountId('member@example.test');
  sql(`INSERT INTO c05_identity_branch VALUES(UNHEX('${A}'),UUID_TO_BIN('${branch}',0),TRUE),(UNHEX('${A}'),UUID_TO_BIN('${otherBranch}',0),TRUE);
    INSERT INTO c05_identity_private_resource VALUES(UNHEX('${A}'),UUID_TO_BIN('${branch}',0),UUID_TO_BIN('${resource}',0),UNHEX('${actor}'),1,'LOCAL-PRIVATE-REFERENCE');
    INSERT INTO c05_identity_resource_grant VALUES(UNHEX('${A}'),UUID_TO_BIN(UUID(),0),UNHEX('${actor}'),UUID_TO_BIN('${branch}',0),UUID_TO_BIN('${resource}',0),1,'RESOURCE_READ',UNHEX('${accountId('approver@example.test')}'),UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 1 HOUR,NULL,1);`);
  // Rare/advanced operations are intentionally collapsed in the redesigned
  // account summary; E2E must follow the same contextual journey as a user.
  await page.locator('details.identity-summary-extras > summary').click();
  await page.getByRole('button', { name: 'Comprobar un acceso privado', exact: true }).click();
  await page.getByLabel('Sucursal del recurso').fill(branch); await page.getByLabel('Identificador del recurso').fill(resource);
  await page.getByRole('button', { name: 'Consultar recurso autorizado' }).click();
  await page.getByLabel('Referencia privada').waitFor();
  assert.equal(await page.getByLabel('Referencia privada').innerText(), 'LOCAL-PRIVATE-REFERENCE');
  await page.keyboard.press('Escape'); // Recuperar acceso al resumen tras cerrar el modal.
  check(true, 'Angular private resource authorized by tenant, branch and owner');
  if (c06Delivery) await verifyPrivateReference({api,check,sql,A,branch,resource,token,confidential,reserveTestWindow});
  if(c06Offensive) {
    await reserveTestWindow(30);
    const start=await api('login',{mailbox:'approver@example.test',password});
    check(start.status===200,'C06-10 approver obtains new real password challenge');
    confidential.push(start.data.challenge);
    const authenticated=await api('mfa/verify',{challenge:start.data.challenge,code:await nextCode(approver.seed)});
    check(authenticated.status===200,'C06-10 approver obtains independent fresh MFA session');
    const secondApprover=authenticated.data.sessionToken;confidential.push(secondApprover);
    await register('c06-10.pending@example.test');
    await verifySameTenantObjects({api,sql,check,A,memberToken:token,approverToken:secondApprover,reviewerToken,memberId:membershipId('c06-10.pending@example.test'),memberProof:await nextCode(seed),branch,resource,reserveTestWindow,reservePlatformWindow});
    await verifyBrowserDenial({page,check,AxeBuilder,branch,otherBranch,resource,reserveTestWindow});
    check((await api('logout',{},secondApprover)).status===200,'C06-10 supplemental approver session revoked explicitly');
  }
  if (c06Abac) {
    // The positive owner-read and negative ABAC assertions must exercise
    // authorization, not the independent rate limiter. Read real counters
    // before the cohort, wait for a natural window if needed, and reject
    // quota-contaminated results rather than retrying or clearing counters.
    const abacBuckets=['peer:::ffff:127.0.0.1','tenant','route:private/read:::ffff:127.0.0.1']
      .map(bucket=>createHmac('sha256',Buffer.from(keys.CRECISOL_C05_TOKEN_HMAC_KEY,'hex')).update('C05/quota:'+bucket).digest('hex'));
    const abacWindow=()=>Number(sql('SELECT FLOOR(UNIX_TIMESTAMP()/60)'));
    const abacPeaks=window=>{
      assert.ok(Number.isSafeInteger(window)&&window>0,'invalid disposable quota window');
      const columns=abacBuckets.map(bucket=>`COALESCE(MAX(CASE WHEN bucket_hmac=UNHEX('${bucket}') THEN attempts END),0)`);
      const values=sql(`SELECT ${columns.join(',')} FROM c05_identity_attempt_quota WHERE window_utc>=${window}`).split('\t').map(Number);
      assert.ok(values.length===3&&values.every(value=>Number.isSafeInteger(value)&&value>=0),'invalid quota counter snapshot');
      return values;
    };
    const limits=[80,400,40];
    const capacity=[20,20,12];
    let abacStart=abacWindow();
    const room=()=>abacPeaks(abacStart).every((used,index)=>used+capacity[index]<=limits[index]);
    for(let wait=0;wait<2&&!room();wait++){
      console.log('INFO waiting for natural ABAC quota window; no counter or server clock changes');
      await until(()=>abacWindow()>abacStart,'ABAC quota window rollover',70000);
      abacStart=abacWindow();
    }
    assert.ok(room(),'ABAC cohort has no clean quota budget');
    const abacRead=async(fields,host='tenant-a.example.test')=>{
      const response=await api('private/read',fields,token,host);
      const used=abacPeaks(abacStart);
      assert.ok(used.every((value,index)=>value<=limits[index]),
        'ABAC oracle contaminated by quota; peer/tenant/route='+used.join('/'));
      return response;
    };
    // Synthetic MySQL rows tested through the real Angular/Kestrel/C05 flow.
    const coworker = accountId('approver@example.test');
    const assignedCase = '30000000-0000-4000-8000-000000000001';
    const unassignedCase = '30000000-0000-4000-8000-000000000002';
    sql(`INSERT INTO c05_identity_private_resource VALUES
      (UNHEX('${A}'),UUID_TO_BIN('${branch}',0),UUID_TO_BIN('${assignedCase}',0),UNHEX('${coworker}'),1,'LOCAL-C06-ASSIGNED-001'),
      (UNHEX('${A}'),UUID_TO_BIN('${branch}',0),UUID_TO_BIN('${unassignedCase}',0),UNHEX('${coworker}'),1,'LOCAL-C06-UNASSIGNED-002');`);
    check((await abacRead({ branchId: branch, resourceId: assignedCase })).status === 401,
      'C06-04 same tenant and branch, coworker case denied without grant');
    sql(`INSERT INTO c05_identity_resource_grant VALUES(
      UNHEX('${A}'),UUID_TO_BIN(UUID(),0),UNHEX('${actor}'),UUID_TO_BIN('${branch}',0),
      NULL,2,'RESOURCE_READ',UNHEX('${coworker}'),
      UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 1 HOUR,NULL,1);`);
    check((await abacRead({ branchId: branch, resourceId: assignedCase })).status === 401,
      'C06-04 broad branch grant alone cannot read a coworker case');
    check((await abacRead({ branchId: branch, resourceId: resource })).status === 401,
      'C06-04 duplicate matching owner and branch grants fail closed');
    sql(`INSERT INTO c06_case_resource_assignment(
      tenant_id,assignment_id,branch_id,resource_id,account_id,approved_by_account_id,
      action_id,assignment_state,revision,issued_at_utc,expires_at_utc)
      VALUES(UNHEX('${A}'),UUID_TO_BIN(UUID(),0),UUID_TO_BIN('${branch}',0),
      UUID_TO_BIN('${assignedCase}',0),UNHEX('${actor}'),UNHEX('${coworker}'),
      'identity.private.read',1,1,UTC_TIMESTAMP(6)-INTERVAL 1 MINUTE,UTC_TIMESTAMP(6)+INTERVAL 1 HOUR);`);
    const assignedRead = await abacRead({ branchId: branch, resourceId: assignedCase });
    check(assignedRead.status === 200 && assignedRead.data?.reference === 'LOCAL-C06-ASSIGNED-001',
      'C06-04 exact assignment allows only the intended coworker case');
    check((await abacRead({ branchId: branch, resourceId: unassignedCase })).status === 401,
      'C06-04 second coworker case in the same branch remains private');
    check((await abacRead({ branchId: otherBranch, resourceId: assignedCase })).status === 401,
      'C06-04 assignment cannot extend to another branch');
    check((await abacRead({ branchId: branch, resourceId: assignedCase }, 'tenant-b.example.test')).status === 401,
      'C06-04 assignment cannot extend to another tenant');
    sql(`UPDATE c06_case_resource_assignment
      SET assignment_state=3,revision=revision+1,revoked_at_utc=UTC_TIMESTAMP(6)
      WHERE tenant_id=UNHEX('${A}') AND resource_id=UUID_TO_BIN('${assignedCase}',0);`);
    check((await abacRead({ branchId: branch, resourceId: assignedCase })).status === 401,
      'C06-04 assignment revocation immediately denies future read');
    sql(`UPDATE c05_identity_resource_grant SET revoked_at_utc=UTC_TIMESTAMP(6)
      WHERE tenant_id=UNHEX('${A}') AND account_id=UNHEX('${actor}')
        AND permission_code='RESOURCE_READ' AND scope_kind=2;`);
    check((await abacRead({ branchId: branch, resourceId: resource })).status === 200,
      'C06-04 original owner-only grant still works after broad grant revocation');
    check(abacPeaks(abacStart).every((value,index)=>value<=limits[index]),
      'C06-04 ABAC cohort ran independently of peer tenant and route quotas');
  }

  if (c06Exceptional) await verifyExceptionalAccess({platform,api,sql,check,provisionPlatformOperator,
    reservePlatformWindow,A,B,branch,otherBranch,resource,tenantToken:token,confidential,randomUUID,nextCode});

  check((await api('private/read', { branchId: branch, resourceId: resource }, token, 'tenant-b.example.test')).status === 401, 'tenant B cannot use session A');
  check((await api('private/read', { branchId: otherBranch, resourceId: resource }, token)).status === 401, 'cross-branch IDOR denied');
  check((await api('sessions', {}, token, 'evil.example.test')).status === 400, 'unallowlisted Host denied');
  for (const header of ['X-Forwarded-Host', 'X-Forwarded-For', 'Forwarded', 'X-Tenant-Id', 'X-Actor-Id', 'X-Role'])
    check([400, 401].includes((await api('sessions', {}, token, 'tenant-a.example.test', { [header]: 'forged' })).status), `${header} cannot grant context`);
  check((await api('sessions', {}, token, 'tenant-a.example.test', { Origin: 'https://attacker.invalid' })).status === 400, 'cross-origin CSRF request denied');
  check((await api('sessions', {}, token, 'tenant-a.example.test', { Cookie: 'session=forged' })).status === 400, 'ambient cookie/fixation denied');
  check((await api('sessions', {}, secret())).status === 401, 'forged bearer denied');
  check((await api('login', { mailbox: 'member@example.test', password, tenantId: B })).status === 400, 'browser tenant selector in JSON denied');
  sql(`UPDATE c05_identity_branch SET active=0 WHERE branch_id=UUID_TO_BIN('${branch}',0)`);
  check((await api('private/read', { branchId: branch, resourceId: resource }, token)).status === 401, 'inactive branch denied');
  sql(`UPDATE c05_identity_branch SET active=1 WHERE branch_id=UUID_TO_BIN('${branch}',0);
    UPDATE c05_identity_private_resource SET owner_account_id=UNHEX('${accountId('approver@example.test')}')`);
  check((await api('private/read', { branchId: branch, resourceId: resource }, token)).status === 401, 'owner-scoped grant cannot read another owner');
  sql(`UPDATE c05_identity_private_resource SET owner_account_id=UNHEX('${actor}');
    UPDATE c05_identity_resource_grant SET revoked_at_utc=UTC_TIMESTAMP(6) WHERE permission_code='RESOURCE_READ';`);
  const denied = await Promise.all(Array.from({ length: 12 }, () => api('private/read', { branchId: branch, resourceId: resource }, token)));
  check(denied.every(r => r.status === 401), '12 concurrent private reads deny after grant revocation');
  sql(`UPDATE c05_identity_account SET account_state=2 WHERE account_id=UNHEX('${actor}')`);
  check((await api('sessions', {}, token)).status === 401, 'suspended account invalidates existing session');
  sql(`UPDATE c05_identity_account SET account_state=1 WHERE account_id=UNHEX('${actor}')`);
  // The rotation cohort requires a full live peer-quota budget. Prior real
  // negative-security calls can consume the 80-request/minute allowance and
  // would otherwise deny the *winner verification* at attempt 81. Wait for a
  // fresh real quota window without modifying quota rows, server clocks,
  // concurrency, expected 401/200 outcomes or any product security policy.
  await reserveTestWindow(30);
  const rotations = await Promise.all(Array.from({ length: 8 }, () => api('sessions/rotate', {}, token)));
  check(rotations.filter(r => r.status === 200).length === 1, '8 concurrent rotations have one winner');
  const oldToken = token; token = rotations.find(r => r.status === 200).data.sessionToken; confidential.push(token);
  check((await api('sessions', {}, oldToken)).status === 401, 'rotated token cannot be replayed');
  check((await api('sessions', {}, token)).status === 200, 'rotation winner remains usable');
  // Re-login/MFA challenge negative cases use current live factor.
  const login = await api('login', { mailbox: 'member@example.test', password });
  check(login.status === 200, 'persistent login after MFA enrollment');
  check((await api('mfa/verify', { challenge: login.data.challenge, code: '000000' })).status === 401, 'invalid MFA denied');
  const mfaCode = await nextCode(seed);
  const mfaRace = await Promise.all(Array.from({ length: 6 }, () => api('mfa/verify', { challenge: login.data.challenge, code: mfaCode })));
  check(mfaRace.filter(r => r.status === 200).length === 1, 'concurrent TOTP/challenge consumption has one winner');
  check((await api('mfa/verify', { challenge: login.data.challenge, code: mfaCode })).status === 401, 'MFA replay denied');
  await page.getByRole('button', { name: 'Actualizar dispositivos', exact: true }).click();
  await page.getByRole('heading', { name: 'Iniciar sesión', exact: true }).waitFor();
  check(true, 'Angular clears revoked session on server validation');
  await reserveTestWindow(35);
  await drainPrivacyRelay();
  await page.goto(`http://127.0.0.1:${uiPort}/cuenta?vista=recuperar`);
  await page.getByLabel('Correo para recuperación').fill('member@example.test');
  const recoveryReceipt = page.waitForResponse(r => r.url().endsWith('/recovery/request'));
  await page.getByRole('button', { name: 'Solicitar recuperación', exact: true }).click();
  check((await recoveryReceipt).status() === 202, 'Angular neutral recovery request -> real API');
  const recovery = await mailFor('member@example.test'); confidential.push(recovery);
  check((await api('recovery/request', { mailbox: 'unknown@example.test' })).status === 202, 'unknown recovery returns same receipt');
  check((await api('recovery/complete', { token: recovery, code: '000000', newPassword })).status === 401, 'mailbox recovery cannot bypass MFA');
  const resetCode = backupCodes.pop();
  await page.getByText('Ya tengo mi código de recuperación', { exact: true }).click();
  await page.getByLabel('Token de recuperación').fill(recovery);
  await page.getByLabel('Código MFA para recuperación').fill(resetCode);
  await page.getByLabel('Contraseña recuperada').fill(newPassword);
  const resetResponse = page.waitForResponse(r => r.url().endsWith('/recovery/complete'));
  await page.getByRole('button', { name: 'Restablecer contraseña', exact: true }).click();
  check((await resetResponse).status() === 200, 'Angular recovery proof + one-use MFA backup changes persistent password');
  check((await api('recovery/complete', { token: recovery, code: resetCode, newPassword })).status === 401, 'recovery token one-use replay denied');
  check((await api('sessions', {}, token)).status === 401, 'recovery revokes all previous sessions');
  check((await api('login', { mailbox: 'member@example.test', password })).status === 401, 'old password denied after recovery');
  check((await api('login', { mailbox: 'member@example.test', password: newPassword })).status === 200, 'new password works after recovery');
  async function uiLogin(mailbox, currentPassword) {
    await drainPrivacyRelay();
    await page.goto(`http://127.0.0.1:${uiPort}/cuenta`);
    const factorBucket = createHmac('sha256', Buffer.from(keys.CRECISOL_C05_TOKEN_HMAC_KEY, 'hex'))
      .update('C05/quota:mfa:' + accountId(mailbox)).digest('hex');
    const currentAttempts = Number(sql(`SELECT COALESCE(MAX(attempts),0) FROM c05_identity_attempt_quota WHERE tenant_id=UNHEX('${A}') AND bucket_hmac=UNHEX('${factorBucket}') AND window_utc=FLOOR(UNIX_TIMESTAMP()/60)`));
    if (currentAttempts >= 8) {
      console.log('INFO waiting for real MFA quota window after adversarial cohort');
      await delay(60500 - Date.now() % 60000);
    }
    await page.getByRole('region', { name: 'Iniciar sesión', exact: true }).getByLabel('Correo electrónico', { exact: true }).fill(mailbox);
    await page.getByLabel('Contraseña', { exact: true }).fill(currentPassword);
    await page.getByRole('button', { name: 'Continuar', exact: true }).click();
    await page.getByLabel('Código de tu aplicación de autenticación').fill(backupCodes.pop());
    const response = page.waitForResponse(r => r.url().endsWith('/mfa/verify'));
    await page.getByRole('button', { name: 'Verificar', exact: true }).click();
    const result = await response; check(result.status() === 200, 'Angular persistent login with one-use backup factor');
    await page.getByRole('heading', { name: 'Tu sesión actual', exact: true }).waitFor();
    return await browserSession(page);
  }
  token = await uiLogin('member@example.test', newPassword);
  check((await api('mfa/verify', { challenge: (await api('login', { mailbox: 'member@example.test', password: newPassword })).data.challenge, code: resetCode })).status === 401, 'consumed MFA backup cannot be reused for login');
  await page.getByRole('link', { name: 'Seguridad', exact: true }).click();
  await page.getByRole('button', { name: 'Cambiar correo', exact: true }).click();
  await page.getByLabel('Nuevo correo', { exact: true }).fill('member.changed@example.test');
  await page.getByLabel('Código MFA para solicitar correo').fill(backupCodes.pop());
  const mailboxRequest = page.waitForResponse(r => r.url().endsWith('/mailbox/request'));
  await page.getByRole('button', { name: 'Solicitar cambio de correo', exact: true }).click();
  check((await mailboxRequest).status() === 200, 'Angular mailbox change requires authenticated fresh second factor');
  const mailboxProof = await mailFor('member.changed@example.test'); confidential.push(mailboxProof);
  await page.getByText('Ya tengo el token del nuevo correo', { exact: true }).click();
  await page.getByLabel('Token del nuevo correo').fill(mailboxProof);
  await page.getByLabel('Código MFA para confirmar correo').fill(backupCodes.pop());
  const mailboxConfirmation = page.waitForResponse(r => r.url().endsWith('/mailbox/complete'));
  await page.getByRole('button', { name: 'Confirmar cambio de correo', exact: true }).click();
  check((await mailboxConfirmation).status() === 200, 'Angular verifies new mailbox and revokes sessions');
  check((await api('sessions', {}, token)).status === 401, 'mailbox change revokes old session');
  check((await api('login', { mailbox: 'member@example.test', password: newPassword })).status === 401, 'old mailbox no longer authenticates');
  token = await uiLogin('member.changed@example.test', newPassword);
  await page.getByRole('link', { name: 'Seguridad', exact: true }).click();
  await page.getByRole('button', { name: 'Cambiar contraseña', exact: true }).click();
  await page.getByLabel('Contraseña actual', { exact: true }).fill(newPassword);
  await page.getByLabel('Nueva contraseña', { exact: true }).fill(password);
  await page.getByLabel('Código MFA para contraseña', { exact: true }).fill(backupCodes.pop());
  const changedPassword = page.waitForResponse(r => r.url().endsWith('/password/change'));
  await page.getByRole('button', { name: 'Actualizar contraseña', exact: true }).click();
  check((await changedPassword).status() === 200, 'Angular sensitive password change verifies current password and MFA');
  check((await api('sessions', {}, token)).status === 401, 'password change revokes prior session');
  token = await uiLogin('member.changed@example.test', password);
  const rotatedUi = page.waitForResponse(r => r.url().endsWith('/sessions/rotate'));
  await page.getByRole('button', { name: 'Renovar sesión', exact: true }).click();
  const rotationResponse = await rotatedUi;
  check(rotationResponse.status() === 200, 'Angular rotates persistent session');
  const logoutUi = page.waitForResponse(r => r.url().endsWith('/logout'));
  const logoutToken = (await page.context().cookies()).find(c => c.name === '__Host-crecisol-c05')?.value; confidential.push(logoutToken);
  await page.getByRole('button', { name: 'Cerrar sesión', exact: true }).click();

  check((await logoutUi).status() === 200, 'Angular logout revokes server session');
  check((await api('sessions', {}, logoutToken)).status === 401, 'logout session replay denied');
  token = await uiLogin('member.changed@example.test', password);
  // Reserve room for the real negative replacement proof and the subsequent
  // positive enrollment. Do not let quota denial impersonate the security test.
  await reserveTestWindow(12);
  const replacementBucket = createHmac('sha256', Buffer.from(keys.CRECISOL_C05_TOKEN_HMAC_KEY, 'hex'))
    .update('C05/quota:mfa:' + actor).digest('hex');
  const replacementAttempts = Number(sql(`SELECT COALESCE(MAX(attempts),0) FROM c05_identity_attempt_quota WHERE tenant_id=UNHEX('${A}') AND bucket_hmac=UNHEX('${replacementBucket}') AND window_utc=FLOOR(UNIX_TIMESTAMP()/60)`));
  if (replacementAttempts + 5 > 8) await delay(60500 - Date.now() % 60000);
  await page.getByRole('link', { name: 'Seguridad', exact: true }).click();
  await page.getByRole('button', { name: 'Reemplazar segundo factor', exact: true }).click();
  await page.getByLabel('Contraseña para reemplazar MFA').fill(password);
  await page.getByLabel('Código actual o respaldo MFA').fill(backupCodes.pop());
  const factorReplacement = page.waitForResponse(r => r.url().endsWith('/factor/replace') && r.request().method() === 'POST')
    .then(async r => ({ status: r.status(), challenge: r.status() === 200 ? (await r.json()).challenge : undefined }));
  const [replacementStart] = await Promise.all([
    factorReplacement,
    page.getByRole('button', { name: 'Reemplazar factor MFA', exact: true }).click()
  ]);
  check(replacementStart.status === 200, 'Angular factor replacement requires password plus a current one-use factor');
  const replacementChallenge = replacementStart.challenge;
  confidential.push(replacementChallenge);
  check(typeof replacementChallenge === 'string' && replacementChallenge.length === 64, 'replacement exposes only its challenge before enrollment');
  check((await api('sessions', {}, token)).status === 401, 'factor replacement revokes existing sessions');
  const priorBackup = backupCodes[0];
  check(typeof priorBackup === 'string' && /^[0-9a-f]{32}$/i.test(priorBackup), 'replacement regression has an unused old backup proof');
  const replacementHash = createHmac('sha256', Buffer.from(keys.CRECISOL_C05_TOKEN_HMAC_KEY, 'hex'))
    .update('C05/challenge:' + replacementChallenge).digest('hex');
  const priorBackupHash = createHmac('sha256', Buffer.from(keys.CRECISOL_C05_TOKEN_HMAC_KEY, 'hex'))
    .update('C05/backup:' + actor + ':' + priorBackup.toUpperCase()).digest('hex');
  const replacementChallengeState = () => sql(`SELECT CONCAT(factor_id IS NULL,':',consumed_at_utc IS NULL,':',attempts) FROM c05_identity_challenge WHERE tenant_id=UNHEX('${A}') AND token_hmac=UNHEX('${replacementHash}') AND account_id=UNHEX('${actor}') AND replace_factor_id IS NOT NULL`);
  const credentialState = () => [
    sql(`SELECT security_revision FROM c05_identity_account WHERE account_id=UNHEX('${actor}')`),
    sql(`SELECT CONCAT_WS(':',HEX(factor_id),factor_state,factor_revision,revoked_at_utc IS NULL,COALESCE(last_accepted_step,-1)) FROM c05_identity_mfa_factor WHERE account_id=UNHEX('${actor}') ORDER BY factor_id`),
    sql(`SELECT COUNT(*) FROM c05_identity_mfa_backup WHERE account_id=UNHEX('${actor}') AND consumed_at_utc IS NULL`),
    sql(`SELECT COUNT(*) FROM c05_identity_session WHERE account_id=UNHEX('${actor}')`)
  ].join('|');
  check(replacementChallengeState() === '1:1:0', 'replacement starts with an unconsumed challenge and no pending factor');
  check(sql(`SELECT COUNT(*) FROM c05_identity_mfa_backup WHERE account_id=UNHEX('${actor}') AND token_hmac=UNHEX('${priorBackupHash}') AND consumed_at_utc IS NULL`) === '1', 'old backup proof is valid before negative replacement verification');
  const beforeReplacementProof = credentialState();
  check((await api('mfa/verify', { challenge: replacementChallenge, code: priorBackup })).status === 401, 'replacement cannot verify the old factor before enrollment');
  check(credentialState() === beforeReplacementProof, 'premature replacement verification cannot change factors account revision backups or sessions');
  check(replacementChallengeState() === '1:1:1', 'premature proof charges the challenge attempt without consuming it');
  await page.getByRole('button', { name: 'Configurar segundo factor' }).click();
  await page.getByText('No puedo escanear: mostrar clave manual', { exact: true }).click();
  const replacedSeed = await page.getByLabel('Clave de configuración MFA').innerText(); confidential.push(replacedSeed);
  check(replacementChallengeState() === '0:1:1', 'replacement now binds exactly one pending factor');
  const afterReplacementEnrollment = credentialState();
  check((await api('mfa/enroll', { challenge: replacementChallenge })).status === 401, 'real backend denies a second seed for the same replacement challenge');
  check(credentialState() === afterReplacementEnrollment && replacementChallengeState() === '0:1:1', 'duplicate enrollment does not discard the previously issued factor');
  await drainPrivacyRelay();
  await verifySha1EnrollmentQr(page, 'Código QR privado para vincular CRECISOL con tu aplicación de autenticación', replacedSeed, check);
  await page.getByLabel('Código de tu aplicación de autenticación').fill(totp(replacedSeed, true));
  const reverified = page.waitForResponse(r => r.url().endsWith('/mfa/verify'));
  await page.getByRole('button', { name: 'Verificar', exact: true }).click();
  const replacedReceipt = await reverified;
  check(replacedReceipt.status() === 200, 'replacement TOTP enrollment issues a fresh MFA-bound session');
  // The restored account keeps its Seguridad deep link. Open Resumen
  // before asserting a heading that exists only on the summary screen.
  await page.getByRole('link', { name: 'Resumen', exact: true }).click();
  await page.getByRole('heading', { name: 'Tu sesión actual', exact: true }).waitFor();
  const replacementData = { sessionToken: await browserSession(page), recoveryCodes: await page.getByLabel('Códigos de respaldo MFA').locator('code').allTextContents() };
  confidential.push(...replacementData.recoveryCodes);
  check(sql(`SELECT COUNT(*) FROM c05_identity_mfa_factor WHERE account_id=UNHEX('${actor}') AND factor_state=1`) === '1', 'replacement leaves exactly one active TOTP factor');
  check(sql(`SELECT COUNT(*) FROM c05_identity_mfa_factor WHERE account_id=UNHEX('${actor}') AND factor_state=1 AND revoked_at_utc IS NULL`) === '1', 'replacement leaves a genuinely usable nonrevoked active factor');
  check(replacementChallengeState() === '0:0:2', 'new TOTP consumes the replacement challenge after the denied premature proof');
  check(sql(`SELECT COUNT(*) FROM c05_identity_mfa_backup WHERE account_id=UNHEX('${actor}') AND consumed_at_utc IS NULL`) === '10', 'old backup codes invalidated when factor is replaced');
  // Expired and cross-tenant proofs/challenges are exercised dynamically.
  const expiredLogin = await api('login', { mailbox: 'member.changed@example.test', password });
  check(expiredLogin.status === 200, 'login prepares an expirable challenge');
  sql(`UPDATE c05_identity_challenge SET expires_at_utc=UTC_TIMESTAMP(6)-INTERVAL 1 SECOND WHERE account_id=UNHEX('${actor}') AND consumed_at_utc IS NULL`);
  const expiredStatus = (await api('mfa/verify', { challenge: expiredLogin.data.challenge, code: replacementData.recoveryCodes[0] })).status;
  check(expiredStatus === 401, 'expired MFA challenge denied (HTTP ' + expiredStatus + ')');
  check((await api('mfa/verify', { challenge: expiredLogin.data.challenge, code: replacementData.recoveryCodes[0] }, undefined, 'tenant-b.example.test')).status === 401, 'challenge bound to tenant A cannot authorize B');
  check((await api('recovery/request', { mailbox: 'member.changed@example.test' })).status === 202, 'prepare expirable recovery proof');
  const expiredRecovery = await mailFor('member.changed@example.test'); confidential.push(expiredRecovery);
  check((await api('recovery/complete', { token: expiredRecovery, code: replacementData.recoveryCodes[1], newPassword }, undefined, 'tenant-b.example.test')).status === 401, 'recovery proof cannot cross tenants');
  sql(`UPDATE c05_identity_recovery SET created_at_utc=UTC_TIMESTAMP(6)-INTERVAL 20 MINUTE,expires_at_utc=UTC_TIMESTAMP(6)-INTERVAL 1 SECOND WHERE account_id=UNHEX('${actor}') AND consumed_at_utc IS NULL`);
  check((await api('recovery/complete', { token: expiredRecovery, code: replacementData.recoveryCodes[1], newPassword })).status === 401, 'expired recovery proof denied');
  const incidentToken = await noticeFor('member@example.test', 'PASSWORD_CHANGED');
  check((await api('incidents/report', { token: incidentToken })).status === 202, 'owner receives a real SMTP security notice and neutral fraud-report receipt');
  check((await api('sessions', {}, replacementData.sessionToken)).status === 401, 'fraud report delivered to the previous verified channel revokes current sessions');
  check((await api('incidents/report', { token: secret() })).status === 202, 'unknown fraud-report token cannot enumerate security events');
  const passkeyRecovered = await verifyPasskeys({ browser, api, check, confidential, password, mailbox: 'member.changed@example.test',
    backups: replacementData.recoveryCodes, delay, uiPort, mailFor, totp });
  replacementData.sessionToken = passkeyRecovered.token;
  replacementData.sessionToken = await verifyPairing({ browser, api, check, confidential, password: passkeyRecovered.password, mailbox: 'member.changed@example.test',
    backups: replacementData.recoveryCodes, uiPort, sql });
  sql(`UPDATE c05_identity_mfa_factor SET factor_state=2,revoked_at_utc=UTC_TIMESTAMP(6) WHERE account_id=UNHEX('${actor}') AND factor_state=1`);
  check((await api('sessions', {}, replacementData.sessionToken)).status === 401, 'factor revocation immediately denies an unexpired session');
  check((await api('login', { mailbox: 'member.changed@example.test', password: passkeyRecovered.password })).status === 401, 'revoked MFA cannot downgrade account to password-only enrollment');
  const recoveredOwner = await verifyAssisted({ browser, api, platform, check, confidential, operators: operators.slice(0, 2), password, enrollLogin, nextCode, totp,
    mailFor, noticeFor, sql, A, accountId, uiPort, reserveTestWindow });
  await verifyProfile({ browser, api, platform, check, confidential, owner: recoveredOwner, sql, A, B, accountId, uiPort, mailFor, approver, password, c06Delivery, reserveTestWindow, reservePlatformWindow });
  const monitorToken = await verifyOperatorRecovery({ browser, platform, api, check, confidential, operators, nextCode, totp,
    sql, noticeFor, mailFor, uiPort, reservePlatformWindow, c06Delivery });
  // Least privileges are asserted dynamically, not by searching GRANT text.
  for (const statement of ["UPDATE c05_identity_resource_grant SET permission_code='ADMIN'", 'DELETE FROM c05_identity_audit',
    "UPDATE c05_identity_audit SET action_code='FORGED'", 'CREATE TABLE unauthorized(id INT)']) {
    let refused = false; try { sql(statement, true); } catch { refused = true; }
    check(refused, 'SQL API role denies unauthorized mutation');
  }
  // Database failure is fail-closed. Revoking SELECT does not produce a fallback session.
  sql("REVOKE SELECT ON crecisol_c05.c05_identity_account FROM 'c05_identity_local_runtime';");
  check((await api('login', { mailbox: 'approver@example.test', password })).status === 401, 'database permission failure denies login');
  sql("GRANT SELECT ON crecisol_c05.c05_identity_account TO 'c05_identity_local_runtime';");
  check((await api('login', { mailbox: 'approver@example.test', password })).status === 200, 'restored database permission restores eligible login');
  // Keep the concurrent cohort in one actual server minute, without changing
  // the clock or clearing quotas to manufacture an admission result.
  if (Date.now() % 60000 > 50000) await delay(60500 - Date.now() % 60000);
  const logins = await Promise.all(Array.from({ length: 12 }, () => api('login', { mailbox: 'approver@example.test', password })));
  check(logins.filter(r => r.status === 200).length <= 8 && logins.some(r => r.status === 401), 'concurrent login quota admits at most eight password challenges per account-minute');
  const abuse = await platform('abuse-summary', {}, monitorToken);
  check(abuse.status === 200 && abuse.data.signals.some(s => s.kind === 'ACCOUNT' && s.count > 0),
    'real abuse threshold creates a durable redacted signal visible only in the platform monitor');
  check(!confidential.filter(s => typeof s === 'string' && s.length >= 12).some(s => apiLogs.includes(s)), 'API logs contain no password, seed, token or key');
  check(!apiLogs.includes('member@example.test') && !apiLogs.includes('LOCAL-PRIVATE-REFERENCE'), 'API logs contain no mailbox or private resource');
  if (c06Delivery) {
    check(!confidential.filter(v=>typeof v==='string'&&v.startsWith('C06_09_')).some(v=>apiLogs.includes(v)), 'C06-09 raw request path, query, headers and persisted audit canaries absent from runtime logs');
    check(/CRECISOL_RUNTIME source=http level=2 event=404/.test(apiLogs) && /CRECISOL_RUNTIME source=http level=2 event=200/.test(apiLogs), 'C06-09 redacted HTTP diagnostics remain operational');
    check(!/Request starting|Request finished|System\.InvalidOperationException:/.test(apiLogs),'C06-09 raw framework request and exception formatting absent');
  }
  }
  }
  await browser.close(); browser = undefined;
  if (c06Privacy) { await privacyRelay.finish(); reportPrivacyResponses(); }
  for (const p of children.reverse()) { p.kill(); }
  await delay(1500);
  if (c06Queries) {
    const membershipCount=Number(sql('SELECT COUNT(*) FROM c05_identity_membership'));
    sql(readFileSync(path.join(root, 'database/migrations/023_c06_scoped_query_indexes.down.sql'), 'utf8'));
    check(sql("SELECT COUNT(*) FROM information_schema.statistics WHERE table_schema=DATABASE() AND index_name LIKE 'ix_c06_08_%'")==='0','C06-08 rollback removes only query indexes');
    check(Number(sql('SELECT COUNT(*) FROM c05_identity_membership'))===membershipCount,'C06-08 rollback preserves membership rows');
    check(queryIndexBaseline() === queryIndexesBefore && queryFkBaseline() === queryFksBefore,
      'C06-08 rollback preserves all original indexes and foreign keys after real HTTP and browser flow');
  }
  if (c06Exceptional) {
    const resourceCount=Number(sql('SELECT COUNT(*) FROM c05_identity_private_resource'));
    const platformCount=Number(sql('SELECT COUNT(*) FROM c05_platform_operator'));
    sql(readFileSync(path.join(root, 'database/migrations/021_c06_exceptional_access.down.sql'), 'utf8'));
    check(sql("SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE() AND table_name LIKE 'c06_exception_%'")==='0','C06-06 rollback removes exception tables');
    check(Number(sql('SELECT COUNT(*) FROM c05_identity_private_resource'))===resourceCount &&
      Number(sql('SELECT COUNT(*) FROM c05_platform_operator'))===platformCount,'C06-06 rollback preserves private resources and operators');
  }
  // C06-04 has a composite FK to C05 resources and membership. Reverse its
  // assignment table FIRST on this disposable schema; never disable FKs to
  // conceal an unsafe rollback and never attempt deletion of real user data.
  if (c06Abac) {
    const resourceCount = Number(sql('SELECT COUNT(*) FROM c05_identity_private_resource'));
    const membershipCount = Number(sql('SELECT COUNT(*) FROM c05_identity_membership'));
    sql(readFileSync(path.join(root, 'database/migrations/020_c06_case_abac.down.sql'), 'utf8'));
    check(sql("SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE() AND table_name='c06_case_resource_assignment'") === '0',
      'C06-04 ABAC rollback removes exact assignments before C05 resource tables');
    check(Number(sql('SELECT COUNT(*) FROM c05_identity_private_resource')) === resourceCount &&
      Number(sql('SELECT COUNT(*) FROM c05_identity_membership')) === membershipCount,
      'C06-04 rollback preserves existing C05 cases and tenant memberships');
  }
  // Reversible migrations are exercised on the actual populated schema.
  for (const migration of ['018_c05_session_idle_policy', '017_c05_totp_sha1_exclusive', '016_c05_existing_identity_join', '015_c05_session_devices', '014_c05_operator_recovery', '013_c05_abuse_signals', '012_c05_scoped_profile', '011_c05_platform_recovery', '010_c05_security_notices', '009_c05_pairing', '008_c05_terms_invitations', '007_c05_passkeys', '006_c05_operational_identity_flow', '005_c05_operational_login_directory', '004_c05_local_proof_delivery',
    '003_c05_pending_account_completion', '002_c05_registration_proof_outbox', '001_c05_identity_operational'])
    sql(readFileSync(path.join(root, 'database/migrations', migration + '.down.sql'), 'utf8'));
  check(sql('SHOW TABLES') === '', 'eighteen reverse migrations leave no schema tables; SHA256 credentials not restored by down');
  console.log(`PASS C05 ${focus ? focus + ' focused' : 'operational integrated'} assertions=${assertions}; A/B/C evidence is limited to executed cases; no production certification`);
  }
} catch (error) {
  // Assertions identify the failed requirement without disclosing request bodies.
  let message = error.message;
  for (const value of confidential.filter(v => typeof v === 'string' && v.length >= 6).sort((a, b) => b.length - a.length))
    message = message.replaceAll(value, '[redacted]');
  console.error(`FAIL ${message}`);
  try {
    console.error('Safe diagnostics: quota peak=' + sql('SELECT COALESCE(MAX(attempts),0) FROM c05_identity_attempt_quota WHERE window_utc=FLOOR(UNIX_TIMESTAMP()/60)') +
      '; pending sensitive outbox=' + sql('SELECT COUNT(*) FROM c05_identity_sensitive_outbox WHERE delivered_at_utc IS NULL'));
  } catch { /* No private context is printed on diagnostic failure. */ }
  console.error(`State: assertions=${assertions}; API alive=${children[1]?.exitCode === null}; Angular tail=${uiLogs.slice(-400).replace(/\x1b\[[0-9;]*m/g, '')}`);
  process.exitCode = 1;
} finally {
  if (browser) await browser.close();
  if (privacyRelay) await privacyRelay.close();
  for (const p of children) { if (p.exitCode === null) p.kill(); }
  spawnSync('docker', ['rm', '-f', name], { windowsHide: true, stdio: 'ignore' });
}

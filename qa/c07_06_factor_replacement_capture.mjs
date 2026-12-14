// QA-only receipt capture from the existing real loopback HTTP relay.
// Never log, persist, replay or modify the MFA replacement response.
import assert from 'node:assert/strict';
import { pathToFileURL } from 'node:url';

function need(ok, label) {
  if (!ok) throw new Error('C07-06 factor replacement capture: ' + label);
}

export function createFactorReplacementCapture() {
  let state = 'idle', receipt;
  return {
    arm() {
      need(state === 'idle', 'capture already armed or used');
      state = 'armed';
    },
    observe(op, status, raw, cacheControl, headers, source) {
      if (op !== 'factor/replace' || state === 'idle' || state === 'used') return;
      need(state === 'armed', 'duplicate replacement response');
      need(source === 'relay' && headers?.host === 'tenant-a.example.test' &&
        headers?.['x-crecisol-browser'] === '1', 'wrong browser wire boundary');
      need(Number.isInteger(status) && status >= 100 && status <= 599, 'invalid HTTP status');
      if (status !== 200) {
        receipt = { status, challenge: undefined };
        state = 'captured';
        return;
      }
      const directives = typeof cacheControl === 'string' ? cacheControl.toLowerCase().split(',').map(v => v.trim()) : [];
      need(directives.includes('private') && directives.includes('no-store'), 'unsafe cache policy');
      need(typeof raw === 'string' && raw.length > 0 && raw.length <= 4096, 'missing or excessive receipt');
      let value;
      try { value = JSON.parse(raw); } catch { need(false, 'invalid receipt JSON'); }
      need(value !== null && typeof value === 'object' && !Array.isArray(value) &&
        Object.keys(value).length === 3 && ['challenge', 'enrollmentRequired', 'stepUpRequired'].every(k => Object.hasOwn(value, k)) &&
        typeof value.challenge === 'string' && /^[a-f0-9]{64}$/i.test(value.challenge) &&
        typeof value.enrollmentRequired === 'boolean' && typeof value.stepUpRequired === 'boolean', 'invalid receipt shape');
      receipt = { status, challenge: value.challenge };
      state = 'captured';
    },
    take(browserStatus) {
      const captured = receipt;
      const valid = state === 'captured' && captured?.status === browserStatus;
      receipt = undefined;
      state = 'used';
      need(valid, 'browser/wire receipt mismatch');
      return captured;
    },
    clear() {
      receipt = undefined;
      state = 'used';
    }
  };
}

export function selfTest() {
  const challenge = 'a'.repeat(64), headers = { host: 'tenant-a.example.test', 'x-crecisol-browser': '1' };
  const body = JSON.stringify({ challenge, enrollmentRequired: true, stepUpRequired: false });
  const cache = 'private, no-store';
  let count = 0;
  const check = fn => { fn(); count++; };
  const fresh = () => { const c = createFactorReplacementCapture(); c.arm(); return c; };
  const observe = (c, op = 'factor/replace', status = 200, raw = body, policy = cache, h = headers, source = 'relay') => c.observe(op, status, raw, policy, h, source);
  const reject = fn => check(() => assert.throws(fn, /C07-06 factor replacement capture:/));
  check(() => { const c = fresh(); observe(c); assert.deepEqual(c.take(200), { status: 200, challenge }); });
  check(() => { const c = fresh(); observe(c, 'factor/replace', 401, ''); assert.deepEqual(c.take(401), { status: 401, challenge: undefined }); });
  check(() => { const c = fresh(); observe(c, 'sessions'); observe(c); assert.equal(c.take(200).challenge, challenge); });
  check(() => { const c = createFactorReplacementCapture(); observe(c); c.arm(); observe(c); assert.equal(c.take(200).challenge, challenge); });
  reject(() => { const c = fresh(); c.arm(); });
  reject(() => { const c = fresh(); observe(c); observe(c); });
  reject(() => fresh().take(200));
  reject(() => { const c = fresh(); observe(c); c.take(401); });
  reject(() => { const c = fresh(); observe(c); c.take(200); c.take(200); });
  reject(() => { const c = fresh(); observe(c); c.clear(); c.take(200); });
  reject(() => { const c = fresh(); observe(c, 'factor/replace', 200, body, cache, headers, 'direct'); });
  reject(() => { const c = fresh(); observe(c, 'factor/replace', 200, body, cache, { ...headers, host: 'tenant-b.example.test' }); });
  reject(() => { const c = fresh(); observe(c, 'factor/replace', 200, body, cache, { ...headers, 'x-crecisol-browser': '0' }); });
  reject(() => { const c = fresh(); observe(c, 'factor/replace', '200'); });
  for (const policy of ['', 'private', 'no-store', 'public']) reject(() => observe(fresh(), 'factor/replace', 200, body, policy));
  for (const raw of ['', '{', 'null', '[]', 'x'.repeat(4097), JSON.stringify({ challenge }),
    JSON.stringify({ challenge: 'z'.repeat(64), enrollmentRequired: true, stepUpRequired: false }),
    JSON.stringify({ challenge, enrollmentRequired: 1, stepUpRequired: false }),
    JSON.stringify({ challenge, enrollmentRequired: true, stepUpRequired: false, sessionToken: challenge })]) {
    reject(() => observe(fresh(), 'factor/replace', 200, raw));
  }
  return count;
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href)
  console.log('PASS C07-06 factor replacement capture: ' + selfTest() + ' synthetic controls');

import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createServer, request } from 'node:http';
import { connect } from 'node:net';
import { createLocalMailboxHandler, escapeMailboxText } from './c07_06_mailbox_guard.mjs';

const password = 'fixture-only-password';
const auth = 'Basic ' + Buffer.from('preview:' + password).toString('base64');
const hostile = '<img src=x onerror="alert(1)">&\' </td><script>bad()</script>';
const records = [{ kind: hostile, mailbox: hostile, token: hostile, purpose: hostile }];

async function withServer(fn, supply = () => records) {
  let handler;
  const server = createServer((req, res) => handler(req, res));
  await new Promise((resolve, reject) => { server.once('error', reject); server.listen(0, '127.0.0.1', resolve); });
  const port = server.address().port;
  const host = `127.0.0.1:${port}`;
  handler = createLocalMailboxHandler({password, mailboxPort:port, uiPort:4201, receipts:supply});
  const get = (headers = {}, method = 'GET', path = '/') => new Promise((resolve, reject) => {
    const req = request({host:'127.0.0.1', port, path, method, headers:{Host:host, Authorization:auth, ...headers}}, res => {
      let body=''; res.setEncoding('utf8'); res.on('data', c => body += c);
      res.on('end', () => resolve({status:res.statusCode, headers:res.headers, body})); res.on('error', reject);
    });
    req.on('error', reject); req.end();
  });
  try { await fn(get, host); } finally { await new Promise(resolve => server.close(resolve)); }
}

test('all five HTML entities are escaped once; ordinary text preserved', () => {
  assert.equal(escapeMailboxText('&<>"\''), '&amp;&lt;&gt;&quot;&#39;');
  assert.equal(escapeMailboxText('registro@example.test'), 'registro@example.test');
  assert.equal(escapeMailboxText('&lt;'), '&amp;lt;');
});
test('configuration rejects invalid ports, missing callback and password', () => {
  for (const patch of [{mailboxPort:0}, {uiPort:65536}, {receipts:null}, {password:''}]) {
    assert.throws(() => createLocalMailboxHandler({password, mailboxPort:8025, uiPort:4201, receipts:()=>[], ...patch}), TypeError);
  }
});
test('authorized GET returns escaped text in each SMTP cell, never raw HTML', async () => {
  await withServer(async get => {
    const r=await get(); assert.equal(r.status,200);
    assert.equal(r.body.split(escapeMailboxText(hostile)).length-1,4);
    assert.ok(!r.body.includes('<img')&&!r.body.includes('<script>')&&!r.body.includes(hostile));
    assert.ok(r.body.includes('http://127.0.0.1:4201/cuenta'));
  });
});
test('successful response has deny-by-default CSP and privacy headers', async () => {
  await withServer(async get => {
    const r=await get(); assert.equal(r.status,200);
    assert.equal(r.headers['cache-control'],'no-store');
    assert.equal(r.headers['referrer-policy'],'no-referrer');
    assert.equal(r.headers['x-frame-options'],'DENY');
    assert.equal(r.headers['x-content-type-options'],'nosniff');
    assert.equal(r.headers['content-security-policy'],"default-src 'none'; base-uri 'none'; frame-ancestors 'none'; form-action 'none'");
  });
});
for (const [label, headers, status] of [
  ['invalid credentials',{Authorization:'Basic wrong'},401],
  ['missing credentials',{Authorization:''},401],
  ['foreign host',{Host:'foreign.example.test'},403],
  ['cross-site request',{'Sec-Fetch-Site':'cross-site'},403],
  ['foreign origin',{Origin:'http://foreign.example.test'},403],
  ['duplicate authorization',{Authorization:[auth,auth]},401],
  ['duplicate origin',{Origin:['http://127.0.0.1','http://foreign.example.test']},403],
]) {
  test(label, async () => {
    let reads=0;
    await withServer(async get => {
      const r=await get(headers); assert.equal(r.status,status); assert.equal(r.body,'');
      assert.equal(Boolean(r.headers['www-authenticate']),status===401);
      assert.equal(r.headers['cache-control'],'no-store');
    },()=>{reads++;return records;});
    assert.equal(reads,0);
  });
}
test('duplicate Host rejected even when first Host is correct', async () => {
  let reads=0;
  await withServer(async (get,host) => {
    const raw=await new Promise((resolve,reject)=>{
      const socket=connect({host:'127.0.0.1',port:Number(host.split(':')[1])});
      let body='';socket.setEncoding('utf8');socket.setTimeout(2000,()=>socket.destroy(Error('fixture deadline')));
      socket.on('connect',()=>socket.write(`GET / HTTP/1.1\r\nHost: ${host}\r\nHost: foreign.example.test\r\nAuthorization: ${auth}\r\nConnection: close\r\n\r\n`));
      socket.on('data',chunk=>body+=chunk);socket.on('end',()=>resolve(body));socket.on('error',reject);
    });
    assert.match(raw,/^HTTP\/1\.1 (?:400|403) /);assert.ok(!raw.includes('SMTP local'));
  },()=>{reads++;return records;});
  assert.equal(reads,0);
});
test('method and path restrictions deny without reading receipts', async () => {
  let reads=0;
  await withServer(async get => {
    for (const [method,path] of [['POST','/'],['GET','/private'],['HEAD','/']]) {
      const r=await get({},method,path);assert.equal(r.status,404);assert.equal(r.body,'');
    }
  },()=>{reads++;return records;});
  assert.equal(reads,0);
});
test('same origin is valid; response errors are neutral', async () => {
  await withServer(async (get,host)=>assert.equal((await get({Origin:'http://'+host})).status,200));
  await withServer(async get=>{const r=await get();assert.equal(r.status,500);assert.equal(r.body,'');},()=>{throw Error('private fixture');});
});

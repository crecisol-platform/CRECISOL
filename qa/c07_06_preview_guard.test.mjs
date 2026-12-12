import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createServer, request } from 'node:http';
import { createHash } from 'node:crypto';
import { createPreviewMailboxHandler } from './c07_06_preview_guard.mjs';
import { escapeMailboxText } from './c07_06_mailbox_guard.mjs';
const password='fixture-only';
const auth='Basic '+Buffer.from('preview:'+password).toString('base64');
const hostile='<img src=x onerror="fixture">&\' </td><script>fixture()</script>';
async function run(fn, override={}) {
  let handler, reads=0, stops=0;
  const server=createServer((req,res)=>handler(req,res));
  await new Promise((resolve,reject)=>{server.once('error',reject);server.listen(0,'127.0.0.1',resolve);});
  const port=server.address().port,host=`127.0.0.1:${port}`,origin=`http://${host}`;
  handler=createPreviewMailboxHandler({password,mailboxPort:port,uiPort:4200,
    receipts:()=>{reads++;return [{mailbox:hostile,reference:hostile,token:hostile},{mailbox:hostile,purpose:hostile,token:hostile}];},
    memberships:()=>{reads++;return hostile;},stop:()=>{stops++;},...override});
  const call=({method='GET',path='/',headers={},body}={})=>new Promise((resolve,reject)=>{
    const req=request({host:'127.0.0.1',port,method,path,headers:{Host:host,Authorization:auth,...headers}},res=>{
      let body='';res.setEncoding('utf8');res.on('data',c=>body+=c);res.on('end',()=>resolve({status:res.statusCode,headers:res.headers,body}));res.on('error',reject);
    });req.on('error',reject);req.end(body);
  });
  const post=(headers={},body='{}')=>call({method:'POST',path:'/stop',headers:{Origin:origin,'Sec-Fetch-Site':'same-origin','Content-Type':'application/json','Content-Length':Buffer.byteLength(body),...headers},body});
  try {await fn({call,post,origin,counts:()=>({reads,stops})});} finally {await new Promise(resolve=>server.close(resolve));}
}
test('escape every displayed field, maintain table and stop control',()=>run(async({call,counts})=>{
  const r=await call();assert.equal(r.status,200);assert.equal(r.body.split(escapeMailboxText(hostile)).length-1,7);assert.ok(!r.body.includes(hostile));assert.ok(r.body.includes('id="stop"'));assert.equal(counts().reads,2);
}));
test('CSP authorizes exactly the static script and style hashes',()=>run(async({call})=>{
  const r=await call();const csp=r.headers['content-security-policy'];assert.match(csp,/default-src 'none'/);assert.ok(!csp.includes('unsafe-inline'));
  for(const tag of ['script','style']){const match=r.body.match(new RegExp('<'+tag+'>(.*?)</'+tag+'>','s'));const hash=createHash('sha256').update(match[1]).digest('base64');assert.ok(csp.includes(`${tag}-src 'sha256-${hash}'`));}assert.equal(r.headers['cache-control'],'no-store');assert.equal(r.headers['x-frame-options'],'DENY');
}));
for(const [name,headers,status] of [['host',{Host:'foreign.example.test'},403],['foreign origin',{Origin:'http://foreign.example.test'},403],['cross site',{'Sec-Fetch-Site':'cross-site'},403],['bad auth',{Authorization:'Basic wrong'},401],['duplicate auth',{Authorization:[auth,auth]},401]])test(name,()=>run(async({call,counts})=>{const r=await call({headers});assert.equal(r.status,status);assert.equal(r.body,'');assert.deepEqual(counts(),{reads:0,stops:0});assert.equal(Boolean(r.headers['www-authenticate']),status===401);}));
test('GET stop cannot stop',()=>run(async({call,counts})=>{assert.equal((await call({path:'/stop'})).status,404);assert.equal(counts().stops,0);}));
test('POST missing origin rejected',()=>run(async({call,counts})=>{assert.equal((await call({method:'POST',path:'/stop',headers:{'Content-Type':'application/json','Content-Length':2},body:'{}'})).status,403);assert.deepEqual(counts(),{reads:0,stops:0});}));
for(const [name,headers,body,status] of [['foreign stop origin',{Origin:'http://foreign.example.test'},'{}',403],['same-site not same-origin',{'Sec-Fetch-Site':'same-site'},'{}',403],['wrong content type',{'Content-Type':'text/plain'},'{}',400],['invalid JSON body',{},'xx',400],['oversize body',{},'{ }',400],['duplicate origin',{Origin:['http://foreign.example.test','http://foreign.example.test']},'{}',403]])test(name,()=>run(async({post,counts})=>{assert.equal((await post(headers,body)).status,status);assert.deepEqual(counts(),{reads:0,stops:0});}));
test('valid same-origin stop once, duplicate rejected',()=>run(async({post,counts})=>{assert.equal((await post()).status,200);assert.equal((await post()).status,409);assert.deepEqual(counts(),{reads:0,stops:1});}));
test('supplier failure is neutral',()=>run(async({call,counts})=>{const r=await call();assert.equal(r.status,500);assert.equal(r.body,'');assert.equal(counts().stops,0);},{receipts:()=>{throw Error(hostile);}}));
test('invalid options fail before binding',()=>{for(const patch of [{uiPort:0},{stop:null},{memberships:null},{password:''}])assert.throws(()=>createPreviewMailboxHandler({password,mailboxPort:8025,uiPort:4200,receipts:()=>[],memberships:()=>'',stop:()=>{},...patch}),TypeError);});

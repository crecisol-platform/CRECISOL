import assert from 'node:assert/strict';
import { verifyTenantAuditBoundary } from './c07_04_audit_exact.mjs';
import { focusedSource, gitBlob } from './c07_04_audit_runner.mjs';
const B = '00000000000000000000000000000002';
const schema = 'tenant_id,audit_id,actor_account_id,subject_account_id,action_code,outcome_code,context_hmac,created_at_utc';
function fixture(mode) {
  let rows=[], calls=0, cross=0, platformCalls=0, bad=0, checks=0;
  const check=(ok,label)=>{assert.ok(ok,label);checks++;};
  const api=async(op,fields,token,host)=>{
    calls++;assert.equal(op,'security/events');assert.equal(token,'synthetic-token');
    if(host==='tenant-b.example.test'){cross++;return {status:401,data:null};}
    if(Object.keys(fields).length===0) return {status:200,data:{events:[]}};
    bad++;
    if(bad===2&&mode==='rewrite-same-count')rows[0]=rows[0].replace(':1:',':2:');
    if(bad===2&&mode==='replace-same-count'){let p=rows[0].split(':');p[1]='F'.repeat(32);rows[0]=p.join(':');}
    return {status:400,data:bad===2&&mode==='leaking-receipt'?{foreign:'synthetic'}:null};
  };
  const sql=(query,app=false)=>{
    if(query==='SELECT DATABASE()')return mode==='wrong-schema'?'other':'crecisol_c05';
    if(query.includes('information_schema.columns'))return mode==='missing-column'?schema.replace(',context_hmac',''):schema;
    if(query.startsWith('SELECT COUNT(*)'))return String(rows.length);
    if(query.startsWith('SELECT CONCAT_WS'))return mode==='bad-projection'?'incomplete':rows.join('\n');
    if(query.startsWith('INSERT INTO c05_identity_audit')){
      const m=/VALUES\(UNHEX\('([a-f0-9]+)'\),UNHEX\('([a-f0-9]+)'\),NULL,NULL,'([^']+)',1,UNHEX\('([a-f0-9]+)'\),UTC_TIMESTAMP\(6\)\)/.exec(query);
      assert.ok(m);assert.equal(m[1],B);
      if(mode!=='missing-sentinel')rows.push([B,m[2],'NULL','NULL',Buffer.from(m[3]).toString('hex'),'1',m[4],'2026-12-11T12:00:00.123456'].map(x=>x.toUpperCase()).join(':'));
      return '';
    }
    if(query.startsWith('UPDATE')||query.startsWith('DELETE')){
      if(mode==='wrong-sql-error'&&app)throw new Error('ERROR 2002 simulated');
      if(mode==='missing-runtime-denial'&&app)return '';
      if(mode==='mutated-after-denial'&&app&&query.startsWith('UPDATE'))rows[0]=rows[0].replace(':1:',':2:');
      if(mode==='missing-trigger'&&!app)return '';
      throw new Error('ERROR '+(app?'1142':'1644')+' synthetic only');
    }
    throw new Error('unexpected fixture query');
  };
  const context={api,platform:async()=>{platformCalls++;return {status:401,data:null};},sql,check,token:'synthetic-token',B:mode==='wrong-tenant'?'bad':B};
  return {context,counts:()=>({calls,cross,platformCalls,bad,checks})};
}
const ok=fixture('valid');await verifyTenantAuditBoundary(ok.context);
const c=ok.counts();assert.equal(c.cross,1);assert.equal(c.platformCalls,1);assert.equal(c.bad,4);assert.equal(c.calls,7);assert.ok(c.checks>=25);
const mutations=['rewrite-same-count','replace-same-count','leaking-receipt','wrong-schema','missing-column','bad-projection','missing-sentinel','wrong-sql-error','missing-runtime-denial','mutated-after-denial','missing-trigger','wrong-tenant'];
for(const mode of mutations){const f=fixture(mode);await assert.rejects(()=>verifyTenantAuditBoundary(f.context), /C07-04/);}
const old="import { verifyTenantAuditBoundary } from './c05_tenant_audit_checks.mjs';\nconsole.log('synthetic');\n";
const bytes=Buffer.from(old);const expected=gitBlob(bytes);const updated=focusedSource(bytes,expected);assert.equal(updated,old.replace('c05_tenant_audit_checks','c07_04_audit_exact'));
assert.throws(()=>focusedSource(Buffer.from(old+'//changed'),expected), /C07-04/);
for(const candidate of [Buffer.from(old+old),Buffer.from('no import'),Buffer.from(old.replace('c05_tenant_audit_checks','c07_04_audit_exact'))]){
  assert.throws(()=>focusedSource(candidate,gitBlob(candidate)), /C07-04/);
}
console.log(`PASS C07-04 audit preflight: ${c.checks} successful mocked assertions, ${mutations.length} hostile fixtures and 4 invalid transforms rejected; no HTTP/MySQL`);

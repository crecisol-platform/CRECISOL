// Exact provenance of Angular URL/style bindings. No wildcard exemptions.
// A review is for the client-side sink only, never a grant of backend authority.
import { createHash } from 'node:crypto';

const HEX40 = /^[a-f0-9]{40}$/;
const HEX64 = /^[a-f0-9]{64}$/;
const ID = /^frontend\/[A-Za-z0-9_. /-]+\.html$/;
const DEP = /^frontend\/(?:src\/[A-Za-z0-9_. /-]+\.ts|package(?:-lock)?\.json)$/;
const HASH = x => createHash('sha256').update(x).digest('hex');
const RULES = new Set(['url-provenance','style-provenance']);
function need(ok,why){if(!ok)throw Error('C07-06 Angular provenance NO-GO: '+why);}
function pathOK(p,pattern){return typeof p==='string'&&pattern.test(p)&&!/[\r\n\0]/.test(p)&&!p.split('/').some(s=>!s||s==='.'||s==='..');}
function exactKeys(row,keys){return row&&typeof row==='object'&&!Array.isArray(row)&&Object.keys(row).length===keys.length&&keys.every(k=>Object.hasOwn(row,k));}
function bindingKey(x){
 need(exactKeys(x,['id','rule','offset','end','line','tag','name','valueSha256']), 'unexpected binding fields');
 need(pathOK(x.id,ID)&&RULES.has(x.rule)&&Number.isSafeInteger(x.offset)&&x.offset>=0&&Number.isSafeInteger(x.end)&&x.end>x.offset&&Number.isSafeInteger(x.line)&&x.line>0&&typeof x.valueSha256==='string'&&x.valueSha256.length===64&&HEX64.test(x.valueSha256),'invalid binding identity');
 // This review policy only admits the exact current kinds of bindings.
 need(x.rule==='url-provenance' ? x.tag==='img'&&x.name==='src' : x.tag==='div'&&['style.--brand-primary','style.--brand-accent'].includes(x.name),'unreviewed binding kind');
 return [x.id,x.rule,x.offset,x.end,x.line,x.tag,x.name,x.valueSha256].join('\0');
}
export function reconcileProvenance(reviews,ledger,rows,readExact){
 need(Array.isArray(reviews)&&ledger?.schema===1&&ledger.compiler==='22.2.4'&&ledger.typescript==='6.0.3'&&Array.isArray(ledger.entries)&&rows instanceof Map&&typeof readExact==='function','invalid ledger or manifest');
 const reviewed=new Map(),checked=new Set();
 function checkBlob(path,sha){
  need(typeof sha==='string'&&sha.length===40&&HEX40.test(sha)&&rows.get(path)===sha,'source changed: '+path);
  if(!checked.has(path)){
   const bytes=readExact(path);
   need(Buffer.isBuffer(bytes)&&createHash('sha1').update('blob '+bytes.length+'\0').update(bytes).digest('hex')===sha,'source bytes changed: '+path);
   checked.add(path);
  }
 }
 for(const entry of ledger.entries){
  need(exactKeys(entry,['binding','blob','dependencies','reason'])&&typeof entry.reason==='string'&&entry.reason.trim().length>=60&&Array.isArray(entry.dependencies)&&entry.dependencies.length>=2&&entry.dependencies.length<=10,'invalid review record');
  const k=bindingKey(entry.binding);need(!reviewed.has(k),'duplicate review record');
  checkBlob(entry.binding.id,entry.blob);
  const deps=new Set();
  for(const d of entry.dependencies){
   need(exactKeys(d,['path','blob'])&&pathOK(d.path,DEP)&&!deps.has(d.path),'invalid evidence path');
   checkBlob(d.path,d.blob);deps.add(d.path);
  }
  reviewed.set(k,entry);
 }
 const seen=new Set();
 for(const binding of reviews){
  const k=bindingKey(binding);need(!seen.has(k),'duplicate current binding');
  need(reviewed.has(k),'new or changed binding: '+binding.id+':'+binding.line);
  seen.add(k);
 }
 need(seen.size===reviewed.size,'obsolete provenance review');
 return {reviewed:seen.size,evidenceFiles:checked.size,ledgerSha256:HASH(JSON.stringify(ledger))};
}

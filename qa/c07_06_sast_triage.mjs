import assert from 'node:assert/strict';
import { pathToFileURL } from 'node:url';

// Review records apply only to the precise scanner, rule set, location and blob.
const VERSION='1.188.0';
const RULES='40b8c63f75dc7c22c8a77482d73bfb864b146f7e';
function need(ok,message){if(!ok)throw Error('C07-06 SAST NO-GO: '+message)}
const fields=['rule','path','line','end','severity','group'];
const key=x=>JSON.stringify(fields.map(f=>x[f]));
export function reconcileReviewed(findings,manifest,ledger,version,rules){
 need(version===VERSION&&rules===RULES&&ledger?.version===version&&ledger?.rules===rules&&Array.isArray(ledger.entries),'triage provenance mismatch');
 const sources=new Map(manifest.map(x=>[x.path,x]));
 need(sources.size===manifest.length,'duplicate source manifest');
 const decisions=new Map();
 for(const entry of ledger.entries){
  need(entry&&entry.group==='product-or-local-operation'&&entry.disposition==='reviewed-nonissue'&&typeof entry.reason==='string'&&entry.reason.trim().length>=40&&/^[0-9a-f]{40}$/.test(entry.blob),'invalid review record');
  need(typeof entry.rule==='string'&&typeof entry.path==='string'&&Number.isSafeInteger(entry.line)&&entry.line>0&&Number.isSafeInteger(entry.end)&&entry.end>=entry.line,'invalid review identity');
  const k=key(entry);need(!decisions.has(k),'duplicate review record');
  decisions.set(k,entry);
 }
 const reviewed=[],remaining=[];const seen=new Set();
 for(const finding of findings){
  const k=key(finding);need(!seen.has(k),'duplicate finding');seen.add(k);
  const row=decisions.get(k),source=sources.get(finding.path);
  need(source&&source.group===finding.group,'finding outside source manifest');
  if(row&&row.blob===source.sha){reviewed.push({finding,reason:row.reason});}else{remaining.push(finding);}
 }
 return {reviewed,remaining,notReproduced:[...decisions.keys()].filter(k=>!seen.has(k)).length};
}
export function selfTest(){
 const finding={rule:'fixture.rule',path:'backend/src/A.cs',line:1,end:2,severity:'ERROR',group:'product-or-local-operation'};
 const sha='a'.repeat(40),manifest=[{path:finding.path,sha,group:finding.group}];
 const entry={...finding,blob:sha,disposition:'reviewed-nonissue',reason:'Synthetic review of a fixed constant and its exact source.'};
 const ledger={version:VERSION,rules:RULES,entries:[entry]};
 const run=(f=[finding],m=manifest,l=ledger,v=VERSION,r=RULES)=>reconcileReviewed(f,m,l,v,r);
 let n=0;const test=fn=>{fn();n++};
 test(()=>assert.equal(run().reviewed.length,1));
 test(()=>assert.equal(run().remaining.length,0));
 test(()=>assert.equal(run([{...finding,line:2}]).remaining.length,1));
 test(()=>assert.equal(run([{...finding,severity:'WARNING'}]).remaining.length,1));
 test(()=>assert.equal(run([finding],[{...manifest[0],sha:'b'.repeat(40)}]).remaining.length,1));
 test(()=>assert.equal(run([]).notReproduced,1));
 test(()=>assert.throws(()=>run([finding,finding])));
 test(()=>assert.throws(()=>run([finding],[])));
 test(()=>assert.throws(()=>run([finding],[...manifest,...manifest])));
 test(()=>assert.throws(()=>run([finding],manifest,{...ledger,entries:[entry,entry]})));
 test(()=>assert.throws(()=>run([finding],manifest,{...ledger,entries:[{...entry,group:'qa-fixture'}]})));
 test(()=>assert.throws(()=>run([finding],manifest,{...ledger,entries:[{...entry,reason:'short'}]})));
 test(()=>assert.throws(()=>run([finding],manifest,ledger,'wrong')));
 test(()=>assert.throws(()=>run([finding],manifest,ledger,VERSION,'wrong')));
 return n;
}
if(process.argv[1]&&import.meta.url===pathToFileURL(process.argv[1]).href)console.log('PASS C07-06 exact triage: '+selfTest()+' controls');

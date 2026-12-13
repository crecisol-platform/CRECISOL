import assert from 'node:assert/strict';
import { pathToFileURL } from 'node:url';
import { VERSION, RULE_COMMIT as RULES } from './c07_06_sast_engine.mjs';
import { processEvidence } from './c07_06_process_review.mjs';

// Review records apply only to the precise scanner, rule set, location and blob.
function need(ok,message){if(!ok)throw Error('C07-06 SAST NO-GO: '+message)}
const groups=new Set(['product-or-local-operation','qa-fixture','configuration']);
const severities=new Set(['ERROR','WARNING','INFO','CRITICAL','HIGH','MEDIUM','LOW','INVENTORY','EXPERIMENT']);
const validPath=p=>typeof p==='string'&&p.length>0&&p.length<=4096&&!/[^A-Za-z0-9_. /-]/.test(p)&&!p.split('/').some(s=>!s||s==='.'||s==='..');
function key(x){
 need(x&&typeof x.rule==='string'&&x.rule.length>0&&x.rule.length<=300&&!/[^A-Za-z0-9_.-]/.test(x.rule)&&validPath(x.path)&&Number.isSafeInteger(x.line)&&x.line>0&&Number.isSafeInteger(x.end)&&x.end>=x.line&&severities.has(x.severity)&&groups.has(x.group),'invalid finding identity');
 // Validated fields cannot contain the NUL separator or coerce nonprimitive values.
 return [x.rule,x.path,x.line,x.end,x.severity,x.group].join('\0');
}
const QA_SCRIPT=/^qa\/[a-z0-9_]+\.py$/;
const QA_MODULE=/^qa\/[a-z0-9_]+\.mjs$/;
const HEX=/^[0-9a-f]{40}$/;
const sourceRules=new Map([
 ['robots-denied',/^frontend\/tests\/(?:institutional-harness|pattern-harness)\/index\.html$/],
 ['missing-template-string-indicator',/^frontend\/tests\/pattern-harness\/pattern-harness\.component\.ts$/],
 ['string-concat-in-list',QA_SCRIPT],
 ['no-replaceall',QA_MODULE],
 ['no-stringify-keys',QA_MODULE],
 ['is-function-without-parentheses',QA_SCRIPT],
 ['return-not-in-function',QA_SCRIPT],
 ['arbitrary-sleep',QA_SCRIPT],
 ['html-in-template-string',/^qa\/(?:c06_06_exceptional_access_checks|c07_06_mailbox_guard|c07_06_preview_guard)\.mjs$/],
 ['unknown-value-with-script-tag',/^qa\/c07_06_preview_guard\.mjs$/],
 ['use-defused-xml',/^qa\/(?:c07_06_safe_xml|test_c07_06_master_bytes)\.py$/],
]);
const sourceDeps=new Map([
 ['qa/c07_06_mailbox_guard.mjs',['qa/c05_local_persistent.mjs','qa/c07_06_mailbox_guard.test.mjs']],
 ['qa/c07_06_preview_guard.mjs',['qa/c05_operational_flow_e2e.mjs','qa/c07_06_mailbox_guard.mjs','qa/c07_06_preview_guard.test.mjs']],
 ['qa/c07_06_safe_xml.py',['qa/test_c07_06_xml_successor.py','qa/test_c07_06_master_bytes.py','qa/master_source_guard.py']],
 ['qa/test_c07_06_master_bytes.py',['qa/c07_06_safe_xml.py','qa/master_source_guard.py']],
]);
function sourceEvidence(entry){
 const paths=sourceRules.get(entry.rule);
 need(paths&&paths.test(entry.path)&&entry.dependency===undefined,'invalid source-expression review');
 const required=sourceDeps.get(entry.path)??[];
 const evidence=entry.evidence??[];
 need(Array.isArray(evidence)&&evidence.length===required.length&&evidence.every(e=>e&&typeof e.path==='string'&&typeof e.blob==='string'&&HEX.test(e.blob)&&Object.keys(e).length===2&&required.includes(e.path))&&new Set(evidence.map(e=>e.path)).size===required.length,'invalid exact source evidence');
 return evidence;
}
export function reconcileReviewed(findings,manifest,ledger,version,rules){
 need(version===VERSION&&rules===RULES&&ledger?.version===version&&ledger?.rules===rules&&Array.isArray(ledger.entries),'triage provenance mismatch');
 need(Array.isArray(findings)&&Array.isArray(manifest)&&manifest.length>0&&manifest.every(x=>x&&validPath(x.path)&&typeof x.sha==='string'&&x.sha.length===40&&HEX.test(x.sha)&&groups.has(x.group)),'invalid source manifest');
 const sources=new Map(manifest.map(x=>[x.path,x]));
 need(sources.size===manifest.length,'duplicate source manifest');
 const decisions=new Map();
 const approvedArgs=new Set(['--self-test','A','B','source']);
 for(const entry of ledger.entries){
  need(entry&&['product-or-local-operation','qa-fixture'].includes(entry.group)&&entry.disposition==='reviewed-nonissue'&&typeof entry.reason==='string'&&entry.reason.trim().length>=40&&typeof entry.blob==='string'&&HEX.test(entry.blob),'invalid review record');
  let evidence=[];
  if(entry.group==='qa-fixture'){
   if(entry.reviewKind==='source-expression'){
    evidence=sourceEvidence(entry);
   }else if(entry.reviewKind==='bounded-process'){
    evidence=processEvidence(entry);
   }else{
    const dep=entry.dependency;
    need(entry.reviewKind===undefined&&entry.evidence===undefined&&entry.rule==='dangerous-subprocess-use-audit'&&QA_SCRIPT.test(entry.path)&&dep&&typeof dep.path==='string'&&QA_SCRIPT.test(dep.path)&&typeof dep.blob==='string'&&HEX.test(dep.blob)&&Array.isArray(dep.args)&&dep.args.length<=1&&dep.args.every(a=>approvedArgs.has(a)),'invalid fixed-script review');
    evidence=[dep];
   }
  }else{need(entry.dependency===undefined&&entry.reviewKind===undefined&&entry.evidence===undefined,'unexpected product review dependency');}
  const k=key(entry);need(!decisions.has(k),'duplicate review record');
  decisions.set(k,{entry,evidence});
 }
 const reviewed=[],remaining=[];const seen=new Set();
 for(const finding of findings){
  const k=key(finding);need(!seen.has(k),'duplicate finding');seen.add(k);
  const row=decisions.get(k),source=sources.get(finding.path);
  need(source&&source.group===finding.group,'finding outside source manifest');
  const dependencyMatches=row?.evidence.every(dep=>{
   const target=sources.get(dep.path);
   return target?.sha===dep.blob&&target.group===(row.entry.reviewKind==='bounded-process'?dep.group:'qa-fixture');
  });
  if(row&&row.entry.blob===source.sha&&dependencyMatches){reviewed.push({finding,reason:row.entry.reason});}else{remaining.push(finding);}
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
 for(const bad of [{rule:'fixture.rule\n'},{path:'backend/src/../A.cs'},{path:'backend/src/A.cs\0x'},{line:'1'},{end:0},{severity:'UNKNOWN'},{group:'untrusted'},{rule:{toString:()=>finding.rule}}]){
  test(()=>assert.throws(()=>run([{...finding,...bad}])));
  test(()=>assert.throws(()=>run([finding],manifest,{...ledger,entries:[{...entry,...bad}]})));
 }
 test(()=>assert.throws(()=>run([finding],[{...manifest[0],sha:sha+'\n'}])));
 test(()=>assert.throws(()=>run([finding],[{...manifest[0],path:'../outside'}])));
 test(()=>assert.throws(()=>run(null)));
 const config={...finding,path:'.github/workflows/a.yml',group:'configuration'};
 test(()=>assert.equal(run([config],[{path:config.path,sha,group:config.group}]).remaining.length,1));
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
 const qa={...finding,rule:'dangerous-subprocess-use-audit',path:'qa/parent.py',group:'qa-fixture'};
 const child={path:'qa/child.py',sha:'c'.repeat(40),group:'qa-fixture'};
 const qaManifest=[{path:qa.path,sha,group:qa.group},child];
 const qaEntry={...qa,blob:sha,disposition:'reviewed-nonissue',reason:'Fixed interpreter and literal arguments, no shell in this fixture.',dependency:{path:child.path,blob:child.sha,args:['A']}};
 const qaLedger={...ledger,entries:[qaEntry]};
 const checkQa=(m=qaManifest,l=qaLedger,f=[qa])=>run(f,m,l);
 test(()=>assert.equal(checkQa().reviewed.length,1));
 test(()=>assert.equal(checkQa([qaManifest[0],{...child,sha:'d'.repeat(40)}]).remaining.length,1));
 test(()=>assert.equal(checkQa([qaManifest[0]]).remaining.length,1));
 test(()=>assert.equal(checkQa([qaManifest[0],{...child,group:'configuration'}]).remaining.length,1));
 test(()=>assert.equal(checkQa([{...qaManifest[0],sha:'d'.repeat(40)},child]).remaining.length,1));
 test(()=>assert.throws(()=>checkQa(qaManifest,{...qaLedger,entries:[{...qaEntry,dependency:{...qaEntry.dependency,path:'../child.py'}}]})));
 test(()=>assert.throws(()=>checkQa(qaManifest,{...qaLedger,entries:[{...qaEntry,dependency:{...qaEntry.dependency,args:['--unknown']}}]})));
 test(()=>assert.throws(()=>checkQa(qaManifest,{...qaLedger,entries:[{...qaEntry,dependency:undefined}]})));
 test(()=>assert.throws(()=>checkQa(qaManifest,{...qaLedger,entries:[{...qaEntry,rule:'different-rule'}]})));
 test(()=>assert.equal(checkQa(qaManifest,qaLedger,[{...qa,line:3,end:3}]).remaining.length,1));
 test(()=>assert.throws(()=>run([finding],manifest,{...ledger,entries:[{...entry,dependency:qaEntry.dependency}]})));
 test(()=>assert.throws(()=>run([finding],manifest,{...ledger,version:'1.188.0'})));
 const expression={...qa,rule:'no-replaceall',path:'qa/fixture.mjs',severity:'WARNING'};
 const expEntry={...entry,...expression,reviewKind:'source-expression'};
 const expManifest=[{path:expression.path,sha,group:expression.group}];
 const exp=(e=expEntry,m=expManifest,f=[expression])=>run(f,m,{...ledger,entries:[e]});
 test(()=>assert.equal(exp().reviewed.length,1));
 test(()=>assert.equal(exp(expEntry,expManifest,[{...expression,end:3}]).remaining.length,1));
 test(()=>assert.equal(exp(expEntry,[{...expManifest[0],sha:'b'.repeat(40)}]).remaining.length,1));
 test(()=>assert.throws(()=>exp({...expEntry,rule:'dangerous-subprocess-use-audit'})));
 test(()=>assert.throws(()=>exp({...expEntry,rule:'use-defused-xml'})));
 test(()=>assert.throws(()=>exp({...expEntry,path:'backend/src/fixture.mjs'})));
 test(()=>assert.throws(()=>exp({...expEntry,evidence:[{path:child.path,blob:child.sha}]})));
 test(()=>assert.throws(()=>exp({...expEntry,dependency:qaEntry.dependency})));
 test(()=>assert.throws(()=>exp({...expEntry,reviewKind:'approve-anything'})));
 test(()=>assert.throws(()=>run([finding],manifest,{...ledger,entries:[{...entry,reviewKind:'source-expression'}]})));
 const html={...expression,rule:'unknown-value-with-script-tag',path:'qa/c07_06_preview_guard.mjs'};
 const refs=sourceDeps.get(html.path).map((path,i)=>({path,blob:String(i+1).repeat(40)}));
 const htmlEntry={...expEntry,...html,evidence:refs};
 const htmlManifest=[{path:html.path,sha,group:html.group},...refs.map(({path,blob})=>({path,sha:blob,group:html.group}))];
 const preview=(e=htmlEntry,m=htmlManifest,f=[html])=>exp(e,m,f);
 test(()=>assert.equal(preview().reviewed.length,1));
 test(()=>assert.equal(preview(htmlEntry,htmlManifest.slice(0,-1)).remaining.length,1));
 test(()=>assert.equal(preview(htmlEntry,htmlManifest.map((r,i)=>i===1?{...r,sha:'f'.repeat(40)}:r)).remaining.length,1));
 test(()=>assert.equal(preview(htmlEntry,htmlManifest.map((r,i)=>i===1?{...r,group:'configuration'}:r)).remaining.length,1));
 test(()=>assert.throws(()=>preview({...htmlEntry,evidence:undefined})));
 test(()=>assert.throws(()=>preview({...htmlEntry,evidence:[refs[0],refs[0],refs[2]]})));
 test(()=>assert.throws(()=>preview({...htmlEntry,evidence:[...refs.slice(0,2),{path:'qa/unreviewed.mjs',blob:'f'.repeat(40)}]})));
 test(()=>assert.throws(()=>preview({...htmlEntry,evidence:refs.map(r=>({...r,extra:'untrusted'}))})));
 test(()=>assert.equal(preview(htmlEntry,htmlManifest,[{...html,line:5,end:5}]).remaining.length,1));
 const xml={...expression,rule:'use-defused-xml',path:'qa/c07_06_safe_xml.py',severity:'ERROR'};
 const xmlRefs=sourceDeps.get(xml.path).map((path,i)=>({path,blob:String(i+1).repeat(40)}));
 const xmlEntry={...expEntry,...xml,evidence:xmlRefs};
 const xmlManifest=[{path:xml.path,sha,group:xml.group},...xmlRefs.map(({path,blob})=>({path,sha:blob,group:xml.group}))];
 test(()=>assert.equal(exp(xmlEntry,xmlManifest,[xml]).reviewed.length,1));
 test(()=>assert.equal(exp(xmlEntry,xmlManifest.slice(0,-1),[xml]).remaining.length,1));
 test(()=>assert.throws(()=>exp({...xmlEntry,evidence:undefined},xmlManifest,[xml])));
 test(()=>assert.throws(()=>exp({...xmlEntry,path:'qa/other_xml_reader.py'},xmlManifest,[xml])));
 test(()=>assert.throws(()=>exp({...xmlEntry,rule:'use-defused-xml-parse'},xmlManifest,[xml])));
 test(()=>assert.throws(()=>exp({...xmlEntry,evidence:xmlRefs.slice(0,2)},xmlManifest,[xml])));
 const robot={...expression,rule:'robots-denied',path:'frontend/tests/pattern-harness/index.html'};
 test(()=>assert.equal(exp({...expEntry,...robot},[{path:robot.path,sha,group:robot.group}],[robot]).reviewed.length,1));
 test(()=>assert.throws(()=>exp({...expEntry,...robot,path:'frontend/src/index.html'})));
 const bounded={...qa,path:'qa/c07_03_i13_live_egress.py',line:130,end:131};
 const boundEvidence=[{path:'qa/c07_03_i11_live_composition.py',blob:'b'.repeat(40),group:'qa-fixture'},
  {path:'.github/workflows/c07-03-i13-egress.yml',blob:'c'.repeat(40),group:'configuration'}];
 const boundEntry={...entry,...bounded,reviewKind:'bounded-process',evidence:boundEvidence};
 const boundManifest=[{path:bounded.path,sha,group:bounded.group},...boundEvidence.map(({path,blob,group})=>({path,sha:blob,group}))];
 const bound=(e=boundEntry,m=boundManifest,f=[bounded])=>run(f,m,{...ledger,entries:[e]});
 test(()=>assert.equal(bound().reviewed.length,1));
 test(()=>assert.equal(bound(boundEntry,boundManifest.slice(0,-1)).remaining.length,1));
 test(()=>assert.equal(bound(boundEntry,boundManifest.map((r,i)=>i===0?{...r,sha:'f'.repeat(40)}:r)).remaining.length,1));
 test(()=>assert.equal(bound(boundEntry,boundManifest.map((r,i)=>i===1?{...r,sha:'f'.repeat(40)}:r)).remaining.length,1));
 test(()=>assert.equal(bound(boundEntry,boundManifest.map((r,i)=>i===2?{...r,group:'qa-fixture'}:r)).remaining.length,1));
 test(()=>assert.equal(bound(boundEntry,boundManifest,[{...bounded,end:132}]).remaining.length,1));
 test(()=>assert.throws(()=>bound({...boundEntry,evidence:boundEvidence.slice(1)})));
 test(()=>assert.throws(()=>bound({...boundEntry,rule:'different-rule'})));
 test(()=>assert.equal(checkQa([qaManifest[0],{...child,group:'configuration'}],{...qaLedger,entries:[{...qaEntry,dependency:{...qaEntry.dependency,group:'configuration'}}]}).remaining.length,1));
 return n;
}
if(process.argv[1]&&import.meta.url===pathToFileURL(process.argv[1]).href)console.log('PASS C07-06 exact triage: '+selfTest()+' controls');

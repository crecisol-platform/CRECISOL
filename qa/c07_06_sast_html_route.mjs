// Assign Angular template semantics to the native parser only after proof.
// No Semgrep error is ignored or converted into a successful result.
import assert from 'node:assert/strict';
import {pathToFileURL} from 'node:url';
const staticHtml=new Set(['frontend/src/index.html','frontend/src/index.production.html','frontend/tests/institutional-harness/index.html','frontend/tests/pattern-harness/index.html']);
const expected=['https-equiv','eval-detected','insecure-document-method','plaintext-http-link'];
const valid=p=>typeof p==='string'&&/^frontend\/[A-Za-z0-9_. /-]+\.html$/.test(p)&&!/[\r\n\0]/.test(p)&&!p.split('/').some(s=>!s||s==='.'||s==='..');
function need(ok,why){if(!ok)throw Error('C07-06 SAST NO-GO: '+why);}
export function assignAngular(semantic,proof,commit){
 need(typeof commit==='string'&&/^[0-9a-f]{40}$/.test(commit)&&proof?.commit===commit&&proof.compiler==='22.2.4'&&proof.typescript==='6.0.3'&&Number.isSafeInteger(proof.nativeCanaries)&&proof.nativeCanaries>=17&&proof.blocked===0&&Number.isSafeInteger(proof.reviewed)&&proof.reviewed>=0,'missing same-commit Angular native proof');
 need(Array.isArray(proof.htmlSemantics)&&proof.htmlSemantics.length===expected.length&&expected.every((x,i)=>proof.htmlSemantics[i]===x),'native HTML semantic mapping differs');
 need(Array.isArray(semantic)&&semantic.length>0&&Array.isArray(proof.external)&&proof.external.length>0,'missing Angular targets');
 const manifest=new Map(semantic.map(x=>[x.path,x]));need(manifest.size===semantic.length,'duplicate semantic manifest');
 const paths=new Set();
 for(const r of proof.external){
  need(valid(r.path)&&!staticHtml.has(r.path)&&!paths.has(r.path)&&typeof r.sha==='string'&&/^[0-9a-f]{40}$/.test(r.sha)&&manifest.get(r.path)?.sha===r.sha,'native template target identity mismatch');
  paths.add(r.path);
 }
 need(semantic.filter(r=>valid(r.path)&&!staticHtml.has(r.path)).every(r=>paths.has(r.path)), 'unassigned Angular template');
 const angular=semantic.filter(r=>paths.has(r.path)),remaining=semantic.filter(r=>!paths.has(r.path));
 need(angular.length===paths.size&&angular.length+remaining.length===semantic.length,'incomplete semantic assignment');
 return {angular,remaining};
}
export function selfTest(){
 const sha='a'.repeat(40),id='b'.repeat(40),a={path:'frontend/src/app/a.component.html',sha},b={path:'frontend/src/index.html',sha},c={path:'backend/src/A.cs',sha};
 const proof={commit:id,compiler:'22.2.4',typescript:'6.0.3',nativeCanaries:17,blocked:0,reviewed:2,htmlSemantics:expected,external:[a]};
 let n=0;const test=f=>{f();n++};const run=(p=proof,rows=[a,b,c],head=id)=>assignAngular(rows,p,head);
 test(()=>assert.deepEqual(run(),{angular:[a],remaining:[b,c]}));
 for(const patch of [{commit:sha},{compiler:'other'},{typescript:'other'},{nativeCanaries:16},{blocked:1},{reviewed:-1},{reviewed:'2'},{htmlSemantics:expected.slice(1)},{htmlSemantics:[...expected,'extra']},{external:[]},{external:[a,a]},{external:[{...a,sha:id}]},{external:[{...a,path:'frontend/src/../a.html'}]},{external:[c]},{external:[a,b]},{nativeCanaries:'17'},{external:[{...a,path:'frontend/src/missing.html'}]}])test(()=>assert.throws(()=>run({...proof,...patch})));
 test(()=>assert.throws(()=>run(proof,[a,a,b,c])));test(()=>assert.throws(()=>run(proof,[a,b,c,{path:'frontend/src/app/new.component.html',sha}])));test(()=>assert.throws(()=>run(proof,[b,c])));test(()=>assert.throws(()=>run(proof,[a,b,c],sha)));
 return n;
}
if(process.argv[1]&&import.meta.url===pathToFileURL(process.argv[1]).href)console.log('PASS C07-06 Angular semantic assignment: '+selfTest()+' controls; synthetic manifest');

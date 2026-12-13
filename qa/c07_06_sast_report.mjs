// Sanitized, fail-closed Semgrep report reconciliation.
import assert from 'node:assert/strict';
import { pathToFileURL } from 'node:url';
function need(ok,message){if(!ok)throw Error('C07-06 SAST NO-GO: '+message)}
export function normalizeScanPath(path){
 need(typeof path==='string','nontext scan path');
 const p=path.replace(/^\/src\//,'').replace(/^\.\//,'');
 need(/^[A-Za-z0-9_. /-]+$/.test(p)&&!p.startsWith('/')&&!p.split('/').some(s=>!s||s==='..'||s==='.'),'unsafe scan path');
 return p;
}
// Keep only bounded numeric coordinates for the already reconciled source path.
function errorRanges(error,path){
 if(path==='unavailable')return [];
 const detail=Array.isArray(error.type)?error.type[1]:undefined;
 const spans=[...(Array.isArray(error.spans)?error.spans.slice(0,8):[]),error.location,
  ...(Array.isArray(detail)?detail.slice(0,8):Array.isArray(detail?.spans)?detail.spans.slice(0,8):[])];
 const valid=n=>Number.isSafeInteger(n)&&n>=1&&n<=10000000;
 const ranges=[];const seen=new Set();
 for(const span of spans){
  if(!span||typeof span!=='object')continue;
  let source;try{source=normalizeScanPath(span.file??span.path??path)}catch{continue}
  if(source!==path)continue;
  const a=span.start,b=span.end;
  if(![a?.line,a?.col,b?.line,b?.col].every(valid)||b.line<a.line||(b.line===a.line&&b.col<a.col))continue;
  const key=[a.line,a.col,b.line,b.col].join(':');
  if(seen.has(key))continue;
  seen.add(key);ranges.push({line:a.line,column:a.col,endLine:b.line,endColumn:b.col});
  if(ranges.length===8)break;
 }
 return ranges;
}
export function inspectScan(report,expected,version,status){
 need(report?.version===version&&Array.isArray(report.errors)&&Array.isArray(report.results)&&Array.isArray(report.paths?.scanned),'invalid report or wrong version');
 const groups=new Map(expected.map(x=>[normalizeScanPath(x.path),x.group]));
 need(groups.size===expected.length&&groups.size>0,'invalid expected manifest');
 const scanned=report.paths.scanned.map(normalizeScanPath);
 const seen=new Set(scanned);
 const missing=[...groups.keys()].filter(p=>!seen.has(p));
 const unexpected=[...seen].filter(p=>!groups.has(p));
 const errors=report.errors.map(e=>{
  need(e&&typeof e==='object','malformed scanner error');
  const raw=Array.isArray(e.type)?e.type[0]:e.type;
  const kind=typeof raw==='string'&&/^[A-Za-z0-9_. -]{1,80}$/.test(raw)?raw:'unknown';
  let path='unavailable';
  try{const p=normalizeScanPath(e.path??e.location?.path??e.spans?.[0]?.file);if(groups.has(p))path=p}catch{}
  const ranges=errorRanges(e,path);
  return ranges.length?{kind,path,ranges}:{kind,path};
 });
 const findings=report.results.map(r=>{
  const path=normalizeScanPath(r.path);
  need(groups.has(path)&&typeof r.check_id==='string'&&/^[A-Za-z0-9_.-]{1,300}$/.test(r.check_id)&&Number.isSafeInteger(r.start?.line)&&r.start.line>0&&Number.isSafeInteger(r.end?.line)&&r.end.line>=r.start.line,'malformed finding');
  const severity=r.extra?.severity;
  need(['ERROR','WARNING','INFO','CRITICAL','HIGH','MEDIUM','LOW','INVENTORY','EXPERIMENT'].includes(severity),'unknown severity');
  return {rule:r.check_id,path,line:r.start.line,end:r.end.line,severity,group:groups.get(path)};
 });
 const complete=status===0&&errors.length===0&&missing.length===0&&unexpected.length===0&&seen.size===scanned.length;
 return {complete,scanned:seen.size,missing,unexpected:unexpected.length,duplicates:scanned.length-seen.size,errors,findings};
}
export function requireComplete(result){need(result.complete,'incomplete or failed scan');return result}
export function semanticBatches(rows){
 const result=[['csharp',rows.filter(r=>/\.cs$/i.test(r.path))],['yaml',rows.filter(r=>/\.ya?ml$/i.test(r.path))],['other',rows.filter(r=>!/\.(?:cs|ya?ml)$/i.test(r.path))]].filter(([,list])=>list.length);
 const flat=result.flatMap(([,list])=>list.map(r=>r.path));
 need(flat.length===rows.length&&new Set(flat).size===rows.length,'invalid semantic batches');
 return result;
}
export function selfTest(){
 const expected=[{path:'backend/A.cs',group:'product'},{path:'qa/a.yml',group:'fixture'}];
 const finding={path:'backend/A.cs',check_id:'rule.one',start:{line:1},end:{line:2},extra:{severity:'ERROR',message:'PRIVATE-CONTENT',lines:'PRIVATE-CONTENT'}};
 const report={version:'v',paths:{scanned:expected.map(r=>r.path)},errors:[],results:[finding]};
 const inspect=(x=report,status=0)=>inspectScan(x,expected,'v',status);
 let count=0;const test=fn=>{fn();count++};
 test(()=>assert.equal(requireComplete(inspect()).findings.length,1));
 test(()=>assert.equal(JSON.stringify(inspect()).includes('PRIVATE-CONTENT'),false));
 test(()=>{const result=inspect({...report,errors:[{type:['PartialParsing',{secret:'PRIVATE-CONTENT'}],path:'backend/A.cs',message:'PRIVATE-CONTENT'}]},3);assert.equal(result.complete,false);assert.equal(result.findings.length,1);assert.deepEqual(result.errors,[{kind:'PartialParsing',path:'backend/A.cs'}]);assert.equal(JSON.stringify(result).includes('PRIVATE-CONTENT'),false);assert.throws(()=>requireComplete(result))});
 const span={file:'/src/backend/A.cs',start:{line:3,col:2,offset:90},end:{line:4,col:7,offset:120},message:'PRIVATE-CONTENT'};
 const range={line:3,column:2,endLine:4,endColumn:7};
 const error=(fields)=>inspect({...report,errors:[{type:'PartialParsing',path:'backend/A.cs',...fields}]},3);
 test(()=>{const out=error({spans:[span,span]});assert.deepEqual(out.errors,[{kind:'PartialParsing',path:'backend/A.cs',ranges:[range]}]);assert.equal(out.complete,false);assert.equal(JSON.stringify(out).includes('PRIVATE-CONTENT'),false)});
 test(()=>assert.deepEqual(error({type:['PartialParsing',[span]]}).errors[0].ranges,[range]));
 test(()=>assert.deepEqual(error({location:{path:'backend/A.cs',start:span.start,end:span.end}}).errors[0].ranges,[range]));
 test(()=>assert.deepEqual(error({spans:[{...span,file:'qa/a.yml'},{...span,file:'../secret'},{...span,start:{line:0,col:1}},{...span,end:{line:2,col:1}},{...span,end:{line:3,col:1}},{...span,end:{line:4,col:10000001}}]}).errors,[{kind:'PartialParsing',path:'backend/A.cs'}]));
 test(()=>assert.deepEqual(error({path:'../secret',spans:[span]}).errors,[{kind:'PartialParsing',path:'unavailable'}]));
 test(()=>assert.equal(error({spans:Array.from({length:20},(_,i)=>({...span,start:{line:i+1,col:1},end:{line:i+1,col:2}}))}).errors[0].ranges.length,8));
 test(()=>assert.equal(inspect(report,3).complete,false));
 test(()=>assert.deepEqual(inspect({...report,paths:{scanned:['backend/A.cs']}}).missing,['qa/a.yml']));
 test(()=>assert.equal(inspect({...report,paths:{scanned:['backend/A.cs','qa/a.yml','qa/a.yml']}}).duplicates,1));
 test(()=>assert.equal(inspect({...report,paths:{scanned:['backend/A.cs','qa/a.yml','qa/outside.yml']}}).complete,false));
 test(()=>assert.throws(()=>inspect({...report,version:'wrong'})));
 test(()=>assert.throws(()=>inspect({...report,results:[{...finding,path:'../secret'}]})));
 test(()=>assert.throws(()=>inspect({...report,results:[{...finding,extra:{severity:'unknown'}}]})));
 test(()=>assert.throws(()=>inspect({...report,errors:[null]})));
 test(()=>assert.deepEqual(inspect({...report,errors:[{type:'ParseError',path:'../secret'}]}).errors,[{kind:'ParseError',path:'unavailable'}]));
 test(()=>assert.deepEqual(semanticBatches([...expected,{path:'frontend/a.ts'}]).map(([label,list])=>[label,list.length]),[['csharp',1],['yaml',1],['other',1]]));
 test(()=>assert.throws(()=>semanticBatches([expected[0],expected[0]])));
 return count;
}
if(process.argv[1]&&import.meta.url===pathToFileURL(process.argv[1]).href){console.log('PASS C07-06 report and batches: '+selfTest()+' controls')}

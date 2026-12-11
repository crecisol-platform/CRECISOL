#!/usr/bin/env node
// C07-06 I02: local scanner in an isolated container; no raw findings in logs.
import { spawnSync } from 'node:child_process';
import { mkdirSync, writeFileSync, readFileSync, readdirSync } from 'node:fs';
import { join, dirname } from 'node:path';
import { createHash } from 'node:crypto';
function need(v,m){if(!v)throw Error("C07-06 SAST NO-GO: "+m)}

function sourceClass(path){
 if(!/^(backend|frontend|database|qa|\.github)\//.test(path)&&!/^(?:Dockerfile|Containerfile|Makefile|\.npmrc|\.env\.example|[^/]+\.(?:sh|py|ya?ml|json|props|targets|config))$/i.test(path))return null;
 if(path==="frontend/package-lock.json")return null;
 if(!/\.(?:cs|ts|tsx|js|jsx|mjs|cjs|py|sh|bash|html|json|ya?ml|sql|csproj|props|targets|xml|config)$/i.test(path)&&!/(?:^|\/)(?:Dockerfile(?:\.[^/]+)?|Containerfile(?:\.[^/]+)?|Makefile|\.npmrc|\.env\.example)$/i.test(path))return null;
 return /^(?:backend\/src\/|frontend\/src\/|database\/(?:migrations|operations)\/)/.test(path)?"product-or-local-operation":/^(?:qa\/|backend\/tests\/|frontend\/(?:tests|security-tests)\/|database\/tests\/)/.test(path)?"qa-fixture":"configuration";
}

function parseTree(raw){
 const rows=[];
 for(const record of raw.split("\0").filter(Boolean)){
  const m=record.match(/^([0-7]{6}) (blob|tree|commit) ([0-9a-f]{40})\t(.+)$/s);
  need(m,"invalid tree entry");
  const [,mode,type,sha,path]=m;
  const group=sourceClass(path);
  if(!group)continue;
  need(type==="blob"&&["100644","100755"].includes(mode)&&/^[A-Za-z0-9_. /-]+$/.test(path)&&!path.startsWith("/")&&!path.split("/").some(s=>s===".."||s==="."||!s),"unsafe tracked target");
  rows.push({path,sha,group});
 }
 need(rows.length>0&&new Set(rows.map(r=>r.path)).size===rows.length,"empty or duplicate target manifest");
 return rows.sort((a,b)=>a.path.localeCompare(b.path));
}

function semanticLanguage(path){
 if(/\.cs$/i.test(path))return 'csharp';
 if(/\.(?:js|jsx|mjs|cjs)$/i.test(path))return 'javascript';
 if(/\.(?:ts|tsx)$/i.test(path))return 'typescript';
 if(/\.py$/i.test(path))return 'python';
 if(/\.(?:sh|bash)$/i.test(path))return 'bash';
 if(/\.ya?ml$/i.test(path))return 'yaml';
 if(/\.html$/i.test(path))return 'html';
 if(/\.json$/i.test(path))return 'json';
 if(/(?:^|\/)(?:Dockerfile|Containerfile)(?:\.[^/]+)?$/i.test(path))return 'dockerfile';
 return null;
}

function partition(rows){
 const semantic=rows.filter(r=>semanticLanguage(r.path)!==null);
 const genericOnly=rows.filter(r=>semanticLanguage(r.path)===null);
 if(semantic.length+genericOnly.length!==rows.length||new Set(rows.map(r=>r.path)).size!==rows.length)throw Error("C07-06 SAST NO-GO: invalid target partition");
 return {semantic,genericOnly};
}

function normalizeScanPath(path){
 need(typeof path==="string","nontext scan path");
 const p=path.replace(/^\/src\//,"").replace(/^\.\//,"");
 need(/^[A-Za-z0-9_. /-]+$/.test(p)&&!p.startsWith("/")&&!p.split("/").some(s=>!s||s===".."||s==="."),"unsafe scan path");
 return p;
}

function validateScan(report,expected,version,status){
 need(status===0&&report.version===version&&Array.isArray(report.errors)&&report.errors.length===0&&Array.isArray(report.results)&&Array.isArray(report.paths?.scanned),"incomplete, failed or wrong-version scan");
 const paths=new Set(report.paths.scanned.map(normalizeScanPath));
 const wanted=new Set(expected.map(x=>x.path));
 need(wanted.size===expected.length&&paths.size===wanted.size&&[...wanted].every(p=>paths.has(p)),"incomplete target coverage");
 const groups=new Map(expected.map(x=>[x.path,x.group]));
 const findings=report.results.map(r=>{
  const path=normalizeScanPath(r.path);
  need(wanted.has(path)&&typeof r.check_id==="string"&&/^[A-Za-z0-9_.-]{1,300}$/.test(r.check_id)&&Number.isSafeInteger(r.start?.line)&&r.start.line>0&&Number.isSafeInteger(r.end?.line)&&r.end.line>=r.start.line,"malformed finding");
  const severity=r.extra?.severity;
  need(["ERROR","WARNING","INFO","CRITICAL","HIGH","MEDIUM","LOW","INVENTORY","EXPERIMENT"].includes(severity),"unknown severity");
  return {rule:r.check_id,path,line:r.start.line,end:r.end.line,severity,group:groups.get(path)};
 });
 return {scanned:paths.size,findings};
}

function selfTest(){
 const sha="a".repeat(40);const tree=`100644 blob ${sha}\tbackend/src/A.cs\0`+`100755 blob ${sha}\tqa/test.sh\0`+`100644 blob ${sha}\tfrontend/package-lock.json\0`+`100644 blob ${sha}\tdocs/master.docx\0`;
 const expected=parseTree(tree);
 const report={version:"1.188.0",errors:[],paths:{scanned:["/src/backend/src/A.cs","qa/test.sh"]},results:[{check_id:"fixture.rule",path:"backend/src/A.cs",start:{line:2},end:{line:2},extra:{severity:"ERROR",message:"DO NOT EMIT",lines:"DO NOT EMIT"}}]};
 const good=validateScan(report,expected,"1.188.0",0);need(good.scanned===2&&good.findings.length===1&&!JSON.stringify(good).includes("DO NOT EMIT"),"redaction positive");
 let rejected=0;const copy=x=>JSON.parse(JSON.stringify(x));function reject(fn){try{fn()}catch{rejected++;return}throw Error("hostile SAST fixture accepted")}
 for(const change of [x=>x.version="other",x=>x.errors.push({type:"ParseError"}),x=>x.paths.scanned.pop(),x=>x.paths.scanned.push("outside.cs"),x=>x.results[0].path="outside.cs",x=>x.results[0].start.line=0,x=>x.results[0].check_id="bad\nvalue",x=>x.results[0].extra.severity="UNKNOWN",x=>delete x.results]){const x=copy(report);change(x);reject(()=>validateScan(x,expected,"1.188.0",0))}
 reject(()=>validateScan(report,expected,"1.188.0",2));reject(()=>parseTree(`120000 blob ${sha}\tbackend/src/A.cs\0`));reject(()=>parseTree(`100644 blob ${sha}\tbackend/src/../A.cs\0`));reject(()=>parseTree(tree+`100644 blob ${sha}\tbackend/src/A.cs\0`));
 const routeCases=[["backend/src/A.cs","csharp"],["frontend/src/app.ts","typescript"],["qa/tool.mjs","javascript"],["qa/tool.cjs","javascript"],["qa/test.py","python"],["qa/test.sh","bash"],[".github/workflows/a.yml","yaml"],["frontend/src/a.html","html"],["frontend/config.json","json"],["backend/Dockerfile","dockerfile"],["database/migrations/x.sql",null],["backend/app.csproj",null],[".npmrc",null],["Makefile",null],["backend/settings.config",null]];
 need(routeCases.every(([path,want])=>semanticLanguage(path)===want),"language routing");
 const routes=partition(routeCases.map(([path])=>({path})));need(routes.semantic.length===10&&routes.genericOnly.length===5,"complete partition");
 reject(()=>partition([{path:'a.cs'},{path:'a.cs'}]));
 console.log('PASS C07-06 I02 language routing: 15 cases, 10 semantic and 5 generic-only');
 return rejected;
}

const VERSION='1.188.0';
const IMAGE='semgrep/semgrep@sha256:fd7955367751400a1c38cda93a251b855bdf76fd11f6e14c3463b3b76f5ba2cc';
const RULE_COMMIT='40b8c63f75dc7c22c8a77482d73bfb864b146f7e';
const LANGS=['csharp','javascript','typescript','python','bash','yaml','html','json','dockerfile'];
const MARKER='C07_06_'+'SAST_CANARY_9D17';
function call(cmd,args,cwd,encoding='utf8',timeout=180000){
 const r=spawnSync(cmd,args,{cwd,encoding,timeout,maxBuffer:128*1024*1024,env:{...process.env,GIT_TERMINAL_PROMPT:'0'}});
 need(!r.error&&r.status===0,cmd+' failed; status='+r.status);
 return r.stdout;
}
function sha256(data){return createHash('sha256').update(data).digest('hex')}
function blob(root,id){
 const raw=call('git',['cat-file','blob',id],root,null);
 need(createHash('sha1').update('blob '+raw.length+'\0').update(raw).digest('hex')===id,'blob hash mismatch');
 return raw;
}
function stage(root,dir,rows){
 for(const r of rows){const path=join(dir,r.path);mkdirSync(dirname(path),{recursive:true});writeFileSync(path,blob(root,r.sha))}
}
function policy(){
 const generic=(id,pattern,paths)=>({id:'crecisol-c07-'+id,languages:['generic'],'pattern-regex':pattern,...(paths?{paths:{include:paths}}:{}),message:'C07-06 requires review of this static candidate',severity:'WARNING'});
 const semantic=(id,langs,pattern)=>({id:'crecisol-c07-'+id,languages:langs,pattern,message:'C07-06 requires review of this static candidate',severity:'WARNING'});
 return {rules:[
  generic('canary',MARKER),
  semantic('js-dynamic-eval',['javascript','typescript'],'eval(...)'),
  semantic('csharp-process-launch',['csharp'],'System.Diagnostics.Process.Start(...)'),
  semantic('python-dynamic-eval',['python'],'eval(...)'),
  generic('sql-global-grant','(?im)^\\s*GRANT\\s+ALL(?:\\s+PRIVILEGES)?\\b',['**/*.sql']),
  generic('privileged-ci-trigger','(?m)^\\s*pull_request_target\\s*:',['**/*.yml','**/*.yaml']),
  generic('privileged-container','(?im)^\\s*(?:privileged\\s*:\\s*true|network_mode\\s*:\\s*["\\x27]?host\\b)',['**/*.yml','**/*.yaml'])
 ]};
}
function scan(root,src,ruleDir,localPolicy,expected,reportPath,useUpstream,forceGeneric=false){
 const args=['run','--rm','--pull=never','--platform','linux/amd64','--network','none','--read-only','--cap-drop','ALL','--security-opt','no-new-privileges','--user',String(process.getuid())+':'+String(process.getgid()),'--pids-limit','256','--memory','4g','--cpus','2','--tmpfs','/tmp:rw,nosuid,nodev,size=768m','-e','HOME=/tmp','-e','SEMGREP_SETTINGS_FILE=/tmp/settings.yml','--mount','type=bind,source='+src+',target=/src,readonly','--mount','type=bind,source='+ruleDir+',target=/rules,readonly','--mount','type=bind,source='+localPolicy+',target=/policy.json,readonly','--workdir','/src','--entrypoint','semgrep',IMAGE,'scan','--metrics=off','--disable-version-check','--disable-nosem','--no-git-ignore','--no-rewrite-rule-ids','--max-target-bytes','0','--jobs','2','--timeout','30','--timeout-threshold','1','--strict','--json','--config','/policy.json'];
 if(forceGeneric)args.push('--scan-unknown-extensions');
 if(useUpstream)for(const lang of LANGS)args.push('--config','/rules/'+lang);
 args.push(...expected.map(r=>r.path));
 const r=spawnSync('docker',args,{cwd:root,encoding:'utf8',timeout:600000,maxBuffer:128*1024*1024});
 need(!r.error,'scanner execution timeout or output bound');
 let report;try{report=JSON.parse(r.stdout)}catch{throw Error('C07-06 SAST NO-GO: scanner did not emit valid JSON, status='+r.status)}
 writeFileSync(reportPath,r.stdout,{mode:0o600});
 console.log('C07-06 scanner receipt status='+r.status+' SHA256='+sha256(r.stdout)+' errors='+String(Array.isArray(report.errors)?report.errors.length:'invalid'));
 if(Array.isArray(report.errors))for(const e of report.errors.slice(0,40)){
  const kind=String(e.type??e.code??'unknown').replace(/[^A-Za-z0-9_. -]/g,'').slice(0,100);
  let path='unavailable';try{path=normalizeScanPath(e.path??e.location?.path??e.spans?.[0]?.file)}catch{}
  console.log('C07-06 scanner error class='+kind+' target='+path);
 }
 return validateScan(report,expected,VERSION,r.status);
}
function scanPartition(root,src,rules,localPolicy,genericPolicy,rows,work,label,useUpstream){
 const parts=partition(rows);
 console.log('C07-06 target partition '+label+' all='+rows.length+' semantic='+parts.semantic.length+' generic-only='+parts.genericOnly.length);
 const generic=scan(root,src,rules,genericPolicy,rows,join(work,label+'-generic.json'),false,true);
 const semantic=parts.semantic.length?scan(root,src,rules,localPolicy,parts.semantic,join(work,label+'-semantic.json'),useUpstream,false):{scanned:0,findings:[]};
 const combined=new Map();for(const f of [...generic.findings,...semantic.findings])combined.set(JSON.stringify(f),f);
 console.log('C07-06 partition coverage '+label+' generic='+generic.scanned+'/'+rows.length+' semantic='+semantic.scanned+'/'+parts.semantic.length);
 return {scanned:generic.scanned,semanticScanned:semantic.scanned,findings:[...combined.values()]};
}
function run(){
 const root=call('git',['rev-parse','--show-toplevel'],process.cwd()).trim();
 const temp=process.env.RUNNER_TEMP;need(typeof temp==='string'&&temp.startsWith('/')&&!temp.startsWith(root+'/'),'runner temp required');
 const work=join(temp,'c07-06-sast');const src=join(work,'source'),rules=join(work,'rules'),upstream=join(work,'upstream'),fixture=join(work,'fixture');
 for(const path of [src,rules,upstream,fixture])mkdirSync(path,{recursive:true});
 const actual=call('git',['rev-parse','HEAD'],root).trim();
 const rows=parseTree(call('git',['ls-tree','-r','-z','--full-tree','HEAD'],root));
 const product=rows.filter(r=>r.group==='product-or-local-operation');
 need(product.some(r=>r.path.endsWith('.cs'))&&product.some(r=>r.path.endsWith('.ts'))&&product.some(r=>r.path.endsWith('.sql')),'product layer coverage missing');
 stage(root,src,rows);
 console.log('C07-06 SAST source SHA='+actual+' targets='+rows.length+' product-or-operation='+product.length+' qa='+rows.filter(r=>r.group==='qa-fixture').length+' config='+rows.filter(r=>r.group==='configuration').length);
 const manifest=JSON.stringify(rows,null,2)+'\n';writeFileSync(join(work,'targets.json'),manifest);console.log('C07-06 SAST target manifest SHA256='+sha256(manifest));
 call('git',['init','-q'],upstream);
 call('git',['fetch','--no-tags','--depth=1','https://github.com/semgrep/semgrep-rules.git',RULE_COMMIT],upstream);
 need(call('git',['rev-parse','FETCH_HEAD'],upstream).trim()===RULE_COMMIT,'rule provenance drift');
 const ruleTree=call('git',['ls-tree','-r','-z','FETCH_HEAD','--',...LANGS],upstream);
 const counts=Object.fromEntries(LANGS.map(x=>[x,0]));
 const ruleManifest=[];
 for(const item of ruleTree.split('\0').filter(Boolean)){
  const m=item.match(/^(100644|100755) blob ([0-9a-f]{40})\t([A-Za-z0-9_. /-]+)$/);
  need(m,'unexpected external rule tree entry');
  const [,mode,id,path]=m;
  need(!path.split('/').some(s=>s==='..'||s==='.'||!s),'external rule path');
  if(!/\.ya?ml$/i.test(path))continue;
  const bytes=blob(upstream,id);
  if(!/^rules\s*:/m.test(bytes.toString('utf8')))continue;
  const lang=path.split('/')[0];need(Object.hasOwn(counts,lang),'unexpected language');
  const dest=join(rules,path);mkdirSync(dirname(dest),{recursive:true});writeFileSync(dest,bytes);counts[lang]++;ruleManifest.push([path,id]);
 }
 need(Object.values(counts).every(n=>n>0),'required rule family missing');
 console.log('C07-06 official rules '+RULE_COMMIT+' files='+JSON.stringify(counts)+' SHA256='+sha256(JSON.stringify(ruleManifest)));
 const localPolicy=join(work,'policy.json');writeFileSync(localPolicy,JSON.stringify(policy(),null,2)+'\n');
 const genericPolicy=join(work,'generic-policy.json');writeFileSync(genericPolicy,JSON.stringify({rules:policy().rules.filter(r=>r.languages.length===1&&r.languages[0]==='generic')},null,2)+'\n');
 call('docker',['pull','--platform','linux/amd64',IMAGE],root,'utf8',300000);
 const version=call('docker',['run','--rm','--pull=never','--network','none','--read-only','--cap-drop','ALL','--security-opt','no-new-privileges','--user',String(process.getuid())+':'+String(process.getgid()),'--tmpfs','/tmp:rw,nosuid,nodev,size=64m','-e','HOME=/tmp','-e','SEMGREP_SETTINGS_FILE=/tmp/settings.yml','--entrypoint','semgrep',IMAGE,'--version'],root).trim();
 need(version===VERSION,'scanner version mismatch');
 const samples={
  'a.ts':'// '+MARKER+'\nconst x=eval("0");\n',
  'b.cs':'// '+MARKER+'\nclass Fixture { void Check() { System.Diagnostics.Process.Start("fixture"); } }\n',
  'c.py':'# '+MARKER+'\nx=eval("0")\n',
  'd.sql':'-- '+MARKER+'\nGRANT ALL PRIVILEGES ON fixture.* TO fixture;\n',
  'e.yml':'# '+MARKER+'\non:\n  pull_request_target:\n',
  'f.yml':'# '+MARKER+'\nservices:\n  fixture:\n    privileged: true\n',
  'clean.ts':'export const clean = 1;\n'
 };
 for(const [path,data] of Object.entries(samples))writeFileSync(join(fixture,path),data);
 const canaries=Object.keys(samples).map(path=>({path,group:'synthetic-fixture'}));
 const proof=scanPartition(root,fixture,rules,localPolicy,genericPolicy,canaries,work,'canaries',false);
 const expectedCanaries={'a.ts':'js-dynamic-eval','b.cs':'csharp-process-launch','c.py':'python-dynamic-eval','d.sql':'sql-global-grant','e.yml':'privileged-ci-trigger','f.yml':'privileged-container'};
 for(const [path,id] of Object.entries(expectedCanaries)){
  need(proof.findings.some(r=>r.path===path&&r.rule==='crecisol-c07-'+id)&&proof.findings.some(r=>r.path===path&&r.rule==='crecisol-c07-canary'),'missing scanner canary '+id);
 }
 need(!proof.findings.some(r=>r.path==='clean.ts'),'clean fixture falsely flagged');
 console.log('PASS C07-06 I02 scanner controls: 6 detection fixtures and one clean fixture; no code executed');
 const result=scanPartition(root,src,rules,localPolicy,genericPolicy,rows,work,'actual',true);
 for(const row of result.findings)console.log('C07-06 SAST candidate '+JSON.stringify(row));
 console.log('C07-06 SAST coverage scanned='+result.scanned+' expected='+rows.length+' candidates='+result.findings.length);
 need(result.findings.length===0,'untriaged static candidates; review each by rule and path');
 console.log('PASS C07-06 I02 static scan: all selected tracked targets, no untriaged candidates; language and rule limits apply');
}
try{
 console.log('PASS C07-06 I02 report oracle: '+selfTest()+' hostile inputs rejected');
 const args=process.argv.slice(2);need(args.length===1&&['--self-test','--run'].includes(args[0]),'invalid mode');
 if(args[0]==='--run')run();
}catch(e){console.error(e instanceof Error&&e.message.startsWith('C07-06 SAST NO-GO:')?e.message:'C07-06 SAST NO-GO: malformed input or scanner failure');process.exitCode=1}

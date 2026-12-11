#!/usr/bin/env node
// SEC-02, C07-06 I01. Read-only dependency audit; no fixes or install scripts.
import { spawnSync } from 'node:child_process';
import { readFileSync, writeFileSync, mkdirSync } from 'node:fs';
import { resolve, dirname, join } from 'node:path';
import { createHash } from 'node:crypto';
function need(v,m){if(!v)throw Error("C07-06 dependency NO-GO: "+m)}

function sameSet(a,b){return a.size===b.size&&[...a].every(x=>b.has(x))}

function lockInventory(lock){
 need(lock.lockfileVersion===3&&lock.packages&&typeof lock.packages==="object","lock v3 missing");
 const rows=Object.entries(lock.packages).filter(([p])=>p);
 need(rows.length>0&&Object.hasOwn(lock.packages,""),"empty lock");
 const pairs=new Set();
 for(const [path,p] of rows){
  const name=path.split("node_modules/").at(-1);
  need(path.startsWith("node_modules/")&&/^(?:@[\w.-]+\/)?[\w.-]+$/.test(name)&&!path.split("/").includes("..")&&(!p.name||p.name===name),"unexpected package location/name");
  need(typeof p.version==="string"&&/^[0-9]+\.[0-9]+\.[0-9]+(?:[-+][\w.+-]+)?$/.test(p.version),"unexpected npm version");
  need(typeof p.resolved==="string"&&p.resolved.startsWith("https://registry.npmjs.org/")&&!p.link,"nonregistry npm source");
  need(typeof p.integrity==="string"&&/^sha512-[A-Za-z0-9+/]{86}==$/.test(p.integrity),"npm SHA512 missing");
  pairs.add(name+"@"+p.version);
 }
 return {nodes:rows.length,pairs,installScripts:rows.filter(([,p])=>p.hasInstallScript===true).length};
}

function validateBom(bom,lock){
 need(bom.bomFormat==="CycloneDX"&&Array.isArray(bom.components)&&bom.components.length>0,"CycloneDX absent");
 const pairs=new Set();
 for(const p of bom.components){
  need(typeof p.purl==="string"&&p.purl.startsWith("pkg:npm/"),"non-npm BOM item");
  let value=decodeURIComponent(p.purl.slice(8).split("?")[0].split("#")[0]);
  need(typeof p.version==="string"&&value.endsWith("@"+p.version),"BOM version mismatch");
  pairs.add(value);
 }
 need(sameSet(pairs,lock.pairs),"SBOM/lock exact package-version set mismatch");
 return {components:bom.components.length,unique:pairs.size};
}

function validateNpm(report,lock,rc){
 need(report.auditReportVersion===2&&!report.error&&report.vulnerabilities&&typeof report.vulnerabilities==="object"&&!Array.isArray(report.vulnerabilities),"npm audit unavailable");
 const counts=report.metadata?.vulnerabilities;
 const levels=["info","low","moderate","high","critical"];
 need(counts&&levels.every(k=>Number.isSafeInteger(counts[k])&&counts[k]>=0)&&counts.total===levels.reduce((n,k)=>n+counts[k],0),"npm counters");
 const tally=Object.fromEntries(levels.map(k=>[k,0]));
 for(const [name,item] of Object.entries(report.vulnerabilities)){
  need(item.name===name&&levels.includes(item.severity)&&Array.isArray(item.nodes)&&item.nodes.length>0,"npm finding schema");
  need(item.nodes.every(p=>Object.hasOwn(lock.packages,p)&&(p==="node_modules/"+name||p.endsWith("/node_modules/"+name))),"npm finding outside lock");
  tally[item.severity]++;
 }
 need(levels.every(k=>counts[k]===tally[k])&&counts.total===Object.keys(report.vulnerabilities).length,"npm finding count mismatch");
 need(rc===(counts.total===0?0:1),"npm audit exit/report mismatch");
 return counts.total;
}

function packageKey(id,version){
 need(typeof id==="string"&&/^[A-Za-z0-9_.-]{1,180}$/.test(id)&&typeof version==="string"&&/^[0-9][A-Za-z0-9.+-]{0,127}$/.test(version),"invalid NuGet identity");
 return id.toLowerCase()+"/"+version.toLowerCase();
}

function validateAssetsIdentity(assets,matches,project){
 need([3,4].includes(assets.version),"unsupported assets schema "+String(assets.version));
 need(matches(assets.project?.restore?.projectPath)&&(!assets.project?.restore?.projectUniqueName||matches(assets.project.restore.projectUniqueName))&&assets.targets&&typeof assets.targets==="object"&&!Array.isArray(assets.targets),"assets missing or foreign: "+project);
}

function validateNuget(inventory,vuln,assets,project,root){
 const normalize=s=>typeof s==="string"?s.replace(/\\/g,"/"):"";
 const matches=s=>[project,root+"/"+project].includes(normalize(s));
 const proj=obj=>{
  need(obj.version===1&&Array.isArray(obj.projects)&&obj.projects.length===1&&matches(obj.projects[0].path),"NuGet wrong/missing project report");
  return obj.projects[0];
 };
 const actual=proj(inventory),filtered=proj(vuln);
 // NuGet LockFileFormat.AliasedVersion=4 for SDK >=10.0.300; preserve v3 for older compatible SDKs.
 validateAssetsIdentity(assets,matches,project);
 const targetNames=Object.keys(assets.targets);
 need(targetNames.length===1&&targetNames[0]==="net10.0","unexpected target graph");
 const resolved=new Set();
 for(const [key,entry] of Object.entries(assets.targets["net10.0"])){
  if(entry.type==="package"){const [id,version,...rest]=key.split("/");need(!rest.length,"malformed target key");resolved.add(packageKey(id,version))}
  else need(entry.type==="project","unknown target entry");
 }
 function frames(p,negative){
  const f=p.frameworks??[];
  need(Array.isArray(f)&&f.length<=1&&(!f.length||f[0].framework==="net10.0"),"unexpected report frameworks");
  need(negative||!resolved.size||f.length===1,"inventory frameworks absent");
  const items=f.flatMap(x=>["topLevelPackages","transitivePackages"].flatMap(k=>{const r=x[k]??[];need(Array.isArray(r),"package rows missing");return r}));
  return items;
 }
 const all=frames(actual,false),bad=frames(filtered,true);
 const known=new Set(all.map(p=>packageKey(p.id,p.resolvedVersion)));
 need(known.size===all.length&&sameSet(resolved,known),"NuGet resolved graph differs from report");
 if(known.size)need(Array.isArray(vuln.sources)&&vuln.sources.some(s=>typeof s==="string"&&s.replace(/\/$/,"")==="https://api.nuget.org/v3/index.json"),"official advisory source missing");
 const findings=[];
 for(const p of bad){
  const k=packageKey(p.id,p.resolvedVersion);
  need(known.has(k)&&Array.isArray(p.vulnerabilities)&&p.vulnerabilities.length>0,"NuGet finding not in resolved graph");
  for(const v of p.vulnerabilities){
   need(typeof v.severity==="string"&&["low","moderate","high","critical"].includes(v.severity.toLowerCase()),"NuGet severity unknown");
   const url=typeof v.advisoryurl==="string"?v.advisoryurl:(typeof v.advisoryUrl==="string"?v.advisoryUrl:"");
   const id=url.match(/\/(GHSA-[A-Za-z0-9]{4}-[A-Za-z0-9]{4}-[A-Za-z0-9]{4})\/?$/)?.[1]??"unclassified-advisory";
   findings.push({package:k,severity:v.severity.toLowerCase(),advisory:id});
  }
 }
 return {packages:[...known].sort(),findings};
}

function selfTest(){
 const integrity="sha512-"+"A".repeat(86)+"==";
 const lock={lockfileVersion:3,packages:{"":{},"node_modules/@scope/demo":{version:"1.2.3",resolved:"https://registry.npmjs.org/@scope/demo/-/demo-1.2.3.tgz",integrity},"node_modules/other":{version:"2.0.0",resolved:"https://registry.npmjs.org/other/-/other-2.0.0.tgz",integrity}}};
 const npm={auditReportVersion:2,vulnerabilities:{},metadata:{vulnerabilities:{info:0,low:0,moderate:0,high:0,critical:0,total:0}}};
 const bom={bomFormat:"CycloneDX",components:[{purl:"pkg:npm/%40scope/demo@1.2.3",version:"1.2.3"},{purl:"pkg:npm/other@2.0.0",version:"2.0.0"}]};
 const root="/fixture",project="backend/src/Demo.csproj";
 const inventory={version:1,projects:[{path:root+"/"+project,frameworks:[{framework:"net10.0",topLevelPackages:[{id:"Demo",resolvedVersion:"1.2.3"}]}]}]};
 const vuln={version:1,sources:["https://api.nuget.org/v3/index.json"],projects:[{path:root+"/"+project}]};
 const assets={version:3,project:{restore:{projectPath:root+"/"+project}},targets:{"net10.0":{"Demo/1.2.3":{type:"package"},"Project/1.0.0":{type:"project"}}}};
 const copy=x=>JSON.parse(JSON.stringify(x));let rejected=0;
 function reject(fn){try{fn()}catch{rejected++;return}throw Error("hostile dependency fixture accepted")}
 need(validateBom(bom,lockInventory(lock)).unique===2&&validateNpm(npm,lock,0)===0&&validateNuget(inventory,vuln,assets,project,root).packages.length===1,"positive fixture");
 const empty=copy(assets);empty.targets["net10.0"]={};const noPackages={version:1,projects:[{path:root+"/"+project}]};need(validateNuget(noPackages,noPackages,empty,project,root).packages.length===0,"empty package graph");
 const flagged=copy(vuln);flagged.projects[0].frameworks=[{framework:"net10.0",transitivePackages:[{id:"Demo",resolvedVersion:"1.2.3",vulnerabilities:[{severity:"High",advisoryurl:"https://github.com/advisories/GHSA-abcd-efgh-ijkl"}]}]}];need(validateNuget(inventory,flagged,assets,project,root).findings.length===1,"finding preserved");
 for(const change of [x=>x.lockfileVersion=2,x=>delete x.packages[""],x=>x.packages["node_modules/other"].integrity="sha1-x",x=>x.packages["node_modules/other"].resolved="https://unknown.test/pkg",x=>x.packages["node_modules/other"].link=true]){const x=copy(lock);change(x);reject(()=>lockInventory(x))}
 for(const change of [x=>x.components.pop(),x=>x.components[0].version="0.0.0",x=>x.components[0].purl="pkg:generic/demo@1.2.3"]){const x=copy(bom);change(x);reject(()=>validateBom(x,lockInventory(lock)))}
 for(const change of [x=>x.error={message:"synthetic"},x=>x.metadata.vulnerabilities.total=1,x=>x.vulnerabilities.other={name:"other",severity:"high",nodes:["missing"]},x=>x.auditReportVersion=1]){const x=copy(npm);change(x);reject(()=>validateNpm(x,lock,0))}
 reject(()=>validateNpm(npm,lock,1));
 for(const change of [x=>x.projects=[],x=>x.projects[0].path="/wrong.csproj",x=>x.projects[0].frameworks=[],x=>x.projects[0].frameworks[0].topLevelPackages[0].resolvedVersion="9.9.9"]){const x=copy(inventory);change(x);reject(()=>validateNuget(x,vuln,assets,project,root))}
 for(const change of [x=>x.sources=[],x=>x.projects[0].frameworks=[{framework:"net9.0"}],x=>x.projects[0].frameworks=[{framework:"net10.0",topLevelPackages:[{id:"Other",resolvedVersion:"1.0.0",vulnerabilities:[{severity:"high"}]}]}]]){const x=copy(vuln);change(x);reject(()=>validateNuget(inventory,x,assets,project,root))}
 const badAssets=copy(assets);badAssets.targets["net10.0"]["Other/1.0.0"]={type:"package"};reject(()=>validateNuget(inventory,vuln,badAssets,project,root));
 const aliased=copy(assets);aliased.version=4;need(validateNuget(inventory,vuln,aliased,project,root).packages.length===1,"aliased assets fixture");
 for(const v of [2,5]){const x=copy(assets);x.version=v;reject(()=>validateNuget(inventory,vuln,x,project,root))}
 const foreign=copy(aliased);foreign.project.restore.projectUniqueName="/foreign.csproj";reject(()=>validateNuget(inventory,vuln,foreign,project,root));
 return rejected;
}

function selectNet10(raw){
 const versions=raw.split(/\r?\n/).map(s=>s.match(/^(10\.0\.(\d+)) \[[^\r\n]+\]$/)).filter(Boolean).sort((a,b)=>Number(b[2])-Number(a[2]));
 if(!versions.length)throw Error("C07-06 dependency NO-GO: stable .NET 10 SDK not installed");
 return versions[0][1];
}

function command(cmd,args,cwd,allowed=[0]){
 const r=spawnSync(cmd,args,{cwd,encoding:'utf8',maxBuffer:64*1024*1024,timeout:180000,env:{...process.env,DOTNET_CLI_TELEMETRY_OPTOUT:'1',DOTNET_NOLOGO:'1',NUGET_XMLDOC_MODE:'skip'}});
 const codes=[...new Set((String(r.stdout??'')+'\n'+String(r.stderr??'')).match(/\b(?:NU|MSB|NETSDK)\d{4}\b/g)??[])].sort();
 need(!r.error&&allowed.includes(r.status),cmd+' failed; status='+r.status+'; codes='+codes.join(','));
 return {out:r.stdout,status:r.status,codes};
}
function run(){
 const root=command('git',['rev-parse','--show-toplevel'],process.cwd()).out.trim();
 const sha=command('git',['rev-parse','HEAD'],root).out.trim();
 const temp=process.env.RUNNER_TEMP;
 need(typeof temp==='string'&&temp.startsWith('/')&&!temp.startsWith(root+'/'),'runner temp required');
 const outdir=join(temp,'c07-06-dependencies');mkdirSync(outdir,{recursive:true});
 const tracked=command('git',['ls-files','-z'],root).out.split('\0').filter(Boolean);
 need(tracked.every(p=>/^[A-Za-z0-9_./ -]+$/.test(p)&&!p.split('/').includes('..')),'unexpected tracked path');
 const manifests=tracked.filter(p=>/(?:^|\/)(?:package\.json|package-lock\.json|npm-shrinkwrap\.json|pnpm-lock\.yaml|yarn\.lock)$/i.test(p)).sort();
 need(JSON.stringify(manifests)===JSON.stringify(['frontend/package-lock.json','frontend/package.json']),'unreviewed npm manifest or lockfile');
 const projects=tracked.filter(p=>/\.csproj$/i.test(p)).sort();
 need(projects.length>0&&projects.every(p=>/^(backend|qa)\/[A-Za-z0-9_.\/-]+\.csproj$/.test(p)),'unexpected .NET project scope');
 const configs=tracked.filter(p=>/(?:^|\/)(?:nuget\.config|\.npmrc|Directory\.Build\.(?:props|targets)|Directory\.Packages\.props)$/i.test(p));
 need(configs.length===1&&configs[0]==='frontend/.npmrc','additional registry/build configuration requires review: '+configs.join(','));
 need(command('git',['rev-parse','HEAD:frontend/.npmrc'],root).out.trim()==='6c1eae3b0aa7a64db260fcead15cb9c26a859b10'&&readFileSync(join(root,'frontend/.npmrc'),'utf8')==='engine-strict=true\nsave-exact=true\nfund=false\n','npm configuration drift');
 const sdkRoot=join(outdir,'sdk');mkdirSync(sdkRoot,{recursive:true});
 const sdk=selectNet10(command('dotnet',['--list-sdks'],root).out);
 writeFileSync(join(sdkRoot,'global.json'),JSON.stringify({sdk:{version:sdk,rollForward:'disable',allowPrerelease:false}})+'\n');
 const node=process.version,npm=command('npm',['--version'],root).out.trim(),net=command('dotnet',['--version'],sdkRoot).out.trim();
 need(/^v24\./.test(node)&&net===sdk,'unexpected runtime selection');
 console.log('C07-06 exact SDK '+net+' selected by disposable global.json (no project source change)');
 console.log('C07-06 inventory SHA='+sha+' Node='+node+' npm='+npm+' dotnet='+net+' projects='+projects.length);
 const read=p=>JSON.parse(readFileSync(p,'utf8'));
 const hash=s=>createHash('sha256').update(s).digest('hex');
 const lock=read(join(root,'frontend/package-lock.json'));
 const inv=lockInventory(lock);
 const npmDir=join(root,'frontend');
 const sbom=command('npm',['sbom','--package-lock-only','--sbom-format','cyclonedx'],npmDir).out;
 const bom=validateBom(JSON.parse(sbom),inv);
 const audit=command('npm',['audit','--package-lock-only','--audit-level=low','--json','--registry=https://registry.npmjs.org'],npmDir,[0,1]);
 const npmFindings=validateNpm(JSON.parse(audit.out),lock,audit.status);
 writeFileSync(join(outdir,'npm-sbom.json'),sbom);writeFileSync(join(outdir,'npm-audit.json'),audit.out);
 const detail=command('python3',[join(root,'qa/c07_03_i18_dependency_detail.py'),join(outdir,'npm-audit.json'),join(npmDir,'package-lock.json')],root);
 process.stdout.write(detail.out);
 console.log('C07-06 npm: nodes='+inv.nodes+' unique='+bom.unique+' SBOM components='+bom.components+' install-script metadata='+inv.installScripts+' findings='+npmFindings+' SBOM SHA256='+hash(sbom));
 const reports=[];let totalFindings=npmFindings;
 for(const project of projects){
  console.log('C07-06 NuGet checking '+project);
  const manifest=readFileSync(join(root,project),'utf8');
  need(!/<(?:NuGetAuditSuppress|NuGetAuditSources|RestoreSources|RestoreAdditionalProjectSources|RestoreIgnoreFailedSources|NoWarn|WarningsNotAsErrors)\b/i.test(manifest),'review suppression/source override: '+project);
  const absoluteProject=join(root,project);
  const restore=command('dotnet',['restore',absoluteProject,'--source','https://api.nuget.org/v3/index.json','--force-evaluate','-p:NuGetAudit=true','-p:NuGetAuditMode=all','-p:NuGetAuditLevel=low','-p:TreatWarningsAsErrors=false','-warnaserror:NU1900,NU1905'],sdkRoot);
  need(!restore.codes.includes('NU1900')&&!restore.codes.includes('NU1905'),'advisory source failure');
  const inventory=command('dotnet',['list',absoluteProject,'package','--include-transitive','--format','json','--no-restore'],sdkRoot).out;
  const vuln=command('dotnet',['list',absoluteProject,'package','--vulnerable','--include-transitive','--format','json','--no-restore'],sdkRoot).out;
  const assets=read(join(root,dirname(project),'obj/project.assets.json'));
  console.log('C07-06 NuGet assets schema='+String(assets.version)+' project='+project);
  const validated=validateNuget(JSON.parse(inventory),JSON.parse(vuln),assets,project,root);
  need(!restore.codes.some(c=>['NU1901','NU1902','NU1903','NU1904'].includes(c))||validated.findings.length>0,'restore advisory missing from report');
  reports.push({project,packages:validated.packages,findings:validated.findings,inventorySha256:hash(inventory),vulnerabilitySha256:hash(vuln)});
  totalFindings+=validated.findings.length;
  console.log('C07-06 NuGet '+project+' packages='+validated.packages.length+' findings='+validated.findings.length);
  for(const row of validated.findings)console.log('C07-06 NuGet advisory '+JSON.stringify(row));
 }
 const receipt={schema:1,sha,runtime:{node,npm,dotnet:net},npm:{nodes:inv.nodes,unique:bom.unique,findings:npmFindings,sbomSha256:hash(sbom),auditSha256:hash(audit.out)},projects:reports,totalFindings};
 const encoded=JSON.stringify(receipt,null,2)+'\n';writeFileSync(join(outdir,'receipt.json'),encoded);
 console.log('C07-06 dependency receipt SHA256='+hash(encoded)+' projects='+reports.length+' findings='+totalFindings);
 need(reports.length===projects.length&&totalFindings===0,'advisories require triage before approval');
 console.log('PASS C07-06 I01 all tracked npm/NuGet dependency graphs reconciled; no reported advisories; not SAST or container image scan');
}
try{
 const rejected=selfTest();
 need(selectNet10('10.0.99 [/sdk]\n10.0.405 [/sdk]\n11.0.100 [/sdk]')==='10.0.405','SDK selection self-test');
 console.log('PASS C07-06 I01 dependency oracle: '+rejected+' hostile reports rejected; four positive controls');
 const args=process.argv.slice(2);
 need(args.length===1&&['--self-test','--run'].includes(args[0]),'invalid mode');
 if(args[0]==='--run')run();
}catch(e){console.error(e instanceof Error&&e.message.startsWith('C07-06 dependency NO-GO:')?e.message:'C07-06 dependency NO-GO: malformed report or tool failure');process.exitCode=1}

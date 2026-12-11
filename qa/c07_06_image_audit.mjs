#!/usr/bin/env node
// C07-06 I03: audit the pinned MySQL laboratory image; never start MySQL.
import {spawnSync} from 'node:child_process';
import {mkdirSync,readFileSync,writeFileSync} from 'node:fs';
import {join} from 'node:path';
import {createHash} from 'node:crypto';
const IMAGE="mysql:8.4@sha256:a81d043930e51745522bd5c430961cf8286f0a23f0a9a2a6e0108f7ea71b0902";
const SCANNER="aquasec/trivy@sha256:6fa071ef8daa2e58b90cbf1710bedca91adbb3bf98693533226f442035b836a6";
function need(v,m){if(!v)throw Error("C07-06 image NO-GO: "+m)}
function validateDb(db,now){
 const updated=Date.parse(db.UpdatedAt),next=Date.parse(db.NextUpdate);
 need(db.Version===2&&Number.isFinite(updated)&&Number.isFinite(next)&&updated<=now&&now-updated<=48*3600000&&next>=now,"missing, stale or incompatible DB");
 return {version:db.Version,updatedAt:db.UpdatedAt,nextUpdate:db.NextUpdate};
}
function validateReport(r,id){
 need(r.SchemaVersion===2&&r.ArtifactType==="container_image"&&r.Metadata?.ImageID===id,"foreign image or schema");
 need(typeof r.Metadata?.OS?.Family==="string"&&r.Metadata.OS.Family&&typeof r.Metadata.OS.Name==="string"&&r.Metadata.OS.Name&&!r.Metadata.OS.Eosl,"unidentified or EOL OS");
 need(Array.isArray(r.Results)&&r.Results.length,"missing image results");
 const levels=["UNKNOWN","LOW","MEDIUM","HIGH","CRITICAL"],counts=Object.fromEntries(levels.map(k=>[k,0]));
 let packages=0,osPackages=0,secrets=0;const advisories=[];
 for(const x of r.Results){
  need(typeof x.Target==="string"&&typeof x.Class==="string","invalid target");
  const pk=x.Packages??[],v=x.Vulnerabilities??[],s=x.Secrets??[];
  need(Array.isArray(pk)&&Array.isArray(v)&&Array.isArray(s),"invalid result structure");
  const keys=new Set();
  for(const p of pk){need(typeof p.Name==="string"&&p.Name&&typeof p.Version==="string"&&p.Version,"invalid package identity");keys.add(p.Name+"\0"+p.Version)}
  packages+=pk.length;if(x.Class==="os-pkgs")osPackages+=pk.length;
  for(const f of v){
   need(levels.includes(f.Severity)&&typeof f.VulnerabilityID==="string"&&/^[A-Za-z0-9_.:-]{1,160}$/.test(f.VulnerabilityID)&&keys.has(f.PkgName+"\0"+f.InstalledVersion),"unreconciled advisory");
   need(/^[A-Za-z0-9_.+~:@/-]{1,250}$/.test(f.PkgName)&&/^[A-Za-z0-9_.+~:@/-]{1,250}$/.test(f.InstalledVersion),"unsafe advisory identity");
   counts[f.Severity]++;advisories.push({id:f.VulnerabilityID,package:f.PkgName,installed:f.InstalledVersion,severity:f.Severity});
  }
  secrets+=s.length;
 }
 need(osPackages>0,"missing OS package inventory");
 return {packages,osPackages,counts,secrets,advisories};
}
function selfTest(){
 const id="sha256:"+"a".repeat(64),now=Date.parse("2026-12-11T12:00:00Z"),copy=x=>JSON.parse(JSON.stringify(x));
 const db={Version:2,UpdatedAt:"2026-12-11T06:00:00Z",NextUpdate:"2026-12-11T18:00:00Z"};
 const good={SchemaVersion:2,ArtifactType:"container_image",Metadata:{ImageID:id,OS:{Family:"oracle",Name:"9"}},Results:[{Target:"oracle",Class:"os-pkgs",Packages:[{Name:"fixture",Version:"1.0"}]}]};
 need(validateReport(good,id).packages===1&&validateDb(db,now).version===2,"positive fixture");
 const finding=copy(good);finding.Results[0].Vulnerabilities=[{VulnerabilityID:"CVE-2026-12345",PkgName:"fixture",InstalledVersion:"1.0",Severity:"HIGH"}];
 need(validateReport(finding,id).counts.HIGH===1,"finding lost");
 const secret=copy(good);secret.Results[0].Secrets=[{Match:"synthetic-placeholder"}];need(validateReport(secret,id).secrets===1&&!JSON.stringify(validateReport(secret,id)).includes("synthetic-placeholder"),"secret disclosure");
 let rejected=0;function reject(fn){try{fn()}catch{rejected++;return}throw Error("hostile fixture accepted")}
 for(const m of [x=>x.SchemaVersion=1,x=>x.Metadata.ImageID="sha256:"+"b".repeat(64),x=>delete x.Metadata.OS,x=>x.Metadata.OS.Eosl=true,x=>x.Results=[],x=>x.Results[0].Packages=[],x=>x.Results[0].Class="lang-pkgs",x=>x.Results[0].Vulnerabilities=[{VulnerabilityID:"CVE-2026-12345",PkgName:"foreign",InstalledVersion:"1.0",Severity:"HIGH"}],x=>x.Results[0].Secrets={},x=>x.Results[0].Vulnerabilities=[{VulnerabilityID:"CVE-2026-12345",PkgName:"fixture",InstalledVersion:"1.0",Severity:"invalid"}]]){const x=copy(good);m(x);reject(()=>validateReport(x,id))}
 for(const m of [x=>x.Version=1,x=>x.UpdatedAt="2026-12-07T00:00:00Z",x=>x.NextUpdate="2026-12-11T10:00:00Z",x=>x.UpdatedAt="2026-12-12T00:00:00Z"]){const x=copy(db);m(x);reject(()=>validateDb(x,now))}
 return rejected;
}
function cmd(name,args,options={}){
 const r=spawnSync(name,args,{encoding:'utf8',maxBuffer:96*1024*1024,timeout:600000,...options});
 need(!r.error&&r.status===0,name+' failed: '+r.status+'; no result certified');return r.stdout;
}
function run(){
 const root=cmd('git',['rev-parse','--show-toplevel']).trim(),sha=cmd('git',['rev-parse','HEAD']).trim(),temp=process.env.RUNNER_TEMP;
 need(typeof temp==='string'&&temp.startsWith('/')&&!temp.startsWith(root+'/'),'runner temp required');
 const out=join(temp,'c07-06-image'),cache=join(out,'cache');mkdirSync(cache,{recursive:true,mode:0o700});
 const tracked=cmd('git',['ls-files','-z'],{cwd:root}).split('\0').filter(Boolean);
 const manifests=tracked.filter(p=>/(?:^|\/)(?:Dockerfile(?:\.[^/]+)?|Containerfile(?:\.[^/]+)?|(?:docker-)?compose(?:\.[^/]+)?\.ya?ml|Chart\.yaml|kustomization\.ya?ml)$/i.test(p));
 const fixtures=['qa/c07_04_quota_measure.py','qa/c07_04_db_boundary.py'];
 for(const p of fixtures)need(tracked.includes(p)&&cmd('git',['show','HEAD:'+p],{cwd:root}).includes(IMAGE),'fixture pin changed');
 const candidates=tracked.filter(p=>/\.(?:py|sh|ya?ml|mjs|js|cs|json)$/i.test(p)&&!p.endsWith('package-lock.json')&&/^(?:qa|\.github\/workflows|backend|frontend|database)\//.test(p)).filter(p=>/(?:\bdocker\b|\bpodman\b|mysql:8\.4|\bimage:|\bFROM )/.test(readFileSync(join(root,p),'utf8')));
 console.log('C07-06 I03 manifest candidates='+JSON.stringify(manifests)+' runtime-reference candidates='+JSON.stringify(candidates));
 cmd('docker',['pull','--platform','linux/amd64',SCANNER]);cmd('docker',['pull','--platform','linux/amd64',IMAGE]);
 const info=JSON.parse(cmd('docker',['image','inspect',IMAGE]));
 need(Array.isArray(info)&&info.length===1&&/^sha256:[0-9a-f]{64}$/.test(info[0].Id)&&info[0].Architecture==='amd64'&&info[0].Os==='linux'&&info[0].RepoDigests?.some(x=>x.endsWith('@'+IMAGE.split('@')[1])&&/(?:^|\/)mysql@/.test(x)),'image identity mismatch');
 const id=info[0].Id,tar=join(out,'image.tar');cmd('docker',['save','-o',tar,id]);
 const restricted=['run','--rm','--read-only','--cap-drop','ALL','--security-opt','no-new-privileges','--user',process.getuid()+':'+process.getgid(),'--tmpfs','/tmp:rw,nosuid,nodev,size=1024m','-e','HOME=/tmp'];
 const mounts=['-v',cache+':/cache:rw'];
 need(/Version:\s+0\.76\.2\b/.test(cmd('docker',[...restricted,'--network','none',SCANNER,'--version'])),'unexpected scanner');
 cmd('docker',[...restricted,'--network','bridge',...mounts,SCANNER,'image','--cache-dir','/cache','--download-db-only','--skip-version-check','--no-progress']);
 const db=validateDb(JSON.parse(readFileSync(join(cache,'db','metadata.json'),'utf8')),Date.now());
 const raw=cmd('docker',[...restricted,'--network','none',...mounts,'-v',tar+':/input/image.tar:ro',SCANNER,'image','--cache-dir','/cache','--input','/input/image.tar','--offline-scan','--skip-db-update','--skip-java-db-update','--skip-version-check','--no-progress','--scanners','vuln,secret','--list-all-pkgs','--format','json','--exit-code','0']);
 const report=validateReport(JSON.parse(raw),id);
 const receipt={schema:1,sha,image:IMAGE,imageId:id,scanner:SCANNER,db,reportSha256:createHash('sha256').update(raw).digest('hex'),manifestCandidates:manifests,runtimeReferenceCandidates:candidates,...report};
 writeFileSync(join(out,'receipt.json'),JSON.stringify(receipt,null,2)+'\n',{mode:0o600});console.log('C07-06 I03 receipt '+JSON.stringify(receipt));
 need(report.secrets===0&&report.counts.HIGH===0&&report.counts.CRITICAL===0&&report.counts.UNKNOWN===0,'image findings require triage');
 console.log('PASS C07-06 I03 fixture image gate only; manifest candidates and lower severities still require review');
}
try{console.log('PASS C07-06 I03 image oracle: '+selfTest()+' hostile reports rejected; three positive controls');const args=process.argv.slice(2);need(args.length===1&&['--self-test','--run'].includes(args[0]),'invalid mode');if(args[0]==='--run')run()}catch(e){console.error(e instanceof Error&&e.message.startsWith('C07-06 image NO-GO:')?e.message:'C07-06 image NO-GO: malformed report or tool failure');process.exitCode=1}

// Offline SAST Docker boundary: explicit daemon, private config, fixed image.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { accessSync, chmodSync, constants, lstatSync, mkdirSync, mkdtempSync, realpathSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { isAbsolute, join, relative, sep } from 'node:path';
import { tmpdir } from 'node:os';
import { pathToFileURL } from 'node:url';
import { IMAGE } from './c07_06_sast_engine.mjs';

export const LANGS=['csharp','javascript','typescript','python','bash','yaml','html','json','dockerfile'];
function need(ok,why){if(!ok)throw Error('C07-06 SAST NO-GO: '+why)}
function inside(root,path){
 const rel=relative(root,path);
 return rel!==''&&rel!=='..'&&!rel.startsWith('..'+sep)&&!isAbsolute(rel);
}
function safeLocalPath(work,path,kind){
 need(typeof path==='string'&&isAbsolute(path)&&!/[\0\r\n,]/.test(path)&&inside(work,path),'unsafe scanner mount path');
 const st=lstatSync(path);
 need(realpathSync(path)===path&&!st.isSymbolicLink()&&(kind==='directory'?st.isDirectory():st.isFile()),'scanner mount identity drift');
 return path;
}
export function newWork(root,temp){
 need(typeof temp==='string'&&isAbsolute(temp)&&!/[\0\r\n,]/.test(temp),'runner temp required');
 const r=realpathSync(root),t=realpathSync(temp);
 need(t===temp&&t!==r&&!inside(r,t)&&lstatSync(t).isDirectory(),'runner temp must be outside checkout');
 const work=mkdtempSync(join(t,'crecisol-sast-'));
 chmodSync(work,0o700);
 return work;
}
const DOCKER='/usr/bin/docker';
function verifyDockerExecutable(path,owner){
 need(typeof path==='string'&&isAbsolute(path)&&!/[\0\r\n]/.test(path),'unsafe Docker executable path');
 const st=lstatSync(path);
 need(st.isFile()&&!st.isSymbolicLink()&&realpathSync(path)===path&&st.uid===owner&&(st.mode&0o7022)===0,'untrusted Docker executable');
 accessSync(path,constants.X_OK);
}
export function scannerDocker(work){
 need(arguments.length===1,'Docker executable override forbidden');
 return scannerDockerAt(work,DOCKER,0);
}
// Private seam for the subprocess self-test; runtime always uses the fixed system path.
function scannerDockerAt(work,executable,owner){
 const st=lstatSync(work);
 need(st.isDirectory()&&!st.isSymbolicLink()&&realpathSync(work)===work&&(st.mode&0o7777)===0o700&&st.uid===process.getuid(),'private scanner workspace required');
 verifyDockerExecutable(executable,owner);
 const cfg=join(work,'docker-config');mkdirSync(cfg,{mode:0o700});
 const env={PATH:'/usr/bin:/bin',HOME:cfg,LANG:'C',LC_ALL:'C'};
 const base=['--host','unix:///var/run/docker.sock','--config',cfg];
 const exec=(args,timeout)=>{
  const current=lstatSync(cfg);
  need(current.isDirectory()&&!current.isSymbolicLink()&&realpathSync(cfg)===cfg&&current.uid===process.getuid()&&(current.mode&0o7777)===0o700,'Docker config identity drift');
  const workspace=lstatSync(work);
  need(workspace.isDirectory()&&!workspace.isSymbolicLink()&&realpathSync(work)===work&&workspace.uid===process.getuid()&&(workspace.mode&0o7777)===0o700,'scanner workspace identity drift');
  verifyDockerExecutable(executable,owner);
  return spawnSync(executable,[...base,...args],{cwd:work,env,stdio:['ignore','pipe','pipe'],encoding:'utf8',timeout,maxBuffer:128*1024*1024});
 };
 const common=['run','--rm','--pull=never','--network','none','--read-only','--cap-drop','ALL','--security-opt','no-new-privileges','--user',String(process.getuid())+':'+String(process.getgid())];
 const settings=['-e','HOME=/tmp','-e','SEMGREP_SETTINGS_FILE=/tmp/settings.yml'];
 return {
  pull:()=>exec(['pull','--platform','linux/amd64',IMAGE],300000),
  version:()=>exec([...common,'--platform','linux/amd64','--tmpfs','/tmp:rw,nosuid,nodev,size=64m',...settings,'--entrypoint','semgrep',IMAGE,'--version'],180000),
  scan:({src,ruleDir,localPolicy,paths,useUpstream,forceGeneric})=>{
   need(typeof useUpstream==='boolean'&&typeof forceGeneric==='boolean'&&!(useUpstream&&forceGeneric),'invalid scanner policy mode');
   need(Array.isArray(paths)&&paths.length>0&&new Set(paths).size===paths.length&&paths.every(p=>typeof p==='string'&&/^[A-Za-z0-9_. /-]+$/.test(p)&&!p.startsWith('-')&&!p.split('/').some(s=>!s||s==='.'||s==='..')),'unsafe scanner target paths');
   const mount=(p,target,kind)=>['--mount','type=bind,source='+safeLocalPath(work,p,kind)+',target='+target+',readonly'];
   const args=[...common,'--platform','linux/amd64','--pids-limit','256','--memory','4g','--cpus','2','--tmpfs','/tmp:rw,nosuid,nodev,size=768m',...settings,...mount(src,'/src','directory'),...mount(ruleDir,'/rules','directory'),...mount(localPolicy,'/policy.json','file'),'--workdir','/src','--entrypoint','semgrep',IMAGE,'scan','--metrics=off','--disable-version-check','--disable-nosem','--no-git-ignore','--no-rewrite-rule-ids','--max-target-bytes','0','--jobs','2','--timeout','30','--timeout-threshold','1','--strict','--json','--config','/policy.json'];
   if(forceGeneric)args.push('--scan-unknown-extensions');
   if(useUpstream)for(const lang of LANGS)args.push('--config','/rules/'+lang);
   return exec([...args,...paths],600000);
  }
 };
}

export function selfTest(){
 const root=mkdtempSync(join(tmpdir(),'crecisol-sast-root-'));
 const outside=mkdtempSync(join(tmpdir(),'crecisol-sast-test-'));
 const original={...process.env};let n=0;
 const test=fn=>{fn();n++};
 try{
  test(()=>assert.throws(()=>newWork(root,root)));
  test(()=>assert.throws(()=>newWork(root,'relative')));
  const work=newWork(root,outside),bin=join(outside,'bin');mkdirSync(bin,{mode:0o700});
  test(()=>assert.equal(lstatSync(work).mode&0o777,0o700));
  test(()=>assert.throws(()=>scannerDocker(outside+'/missing')));
  // Exercise actual child process and environment transport with a fake executable.
  const executable=join(outside,'trusted-docker-fixture');
  writeFileSync(executable,'#!'+process.execPath+'\nconsole.log(JSON.stringify({args:process.argv.slice(2),env:process.env,cwd:process.cwd()}));\n',{mode:0o700});
  writeFileSync(join(bin,'docker'),'#!/bin/sh\nexit 99\n',{mode:0o700});
  const uid=process.getuid();
  test(()=>assert.throws(()=>scannerDocker(work,executable)));
  test(()=>assert.throws(()=>verifyDockerExecutable('relative',uid)));
  test(()=>assert.throws(()=>verifyDockerExecutable(outside+'/missing',uid)));
  test(()=>assert.throws(()=>verifyDockerExecutable(outside,uid)));
  test(()=>assert.throws(()=>verifyDockerExecutable(executable,uid===0?1:0)));
  const linked=join(outside,'linked');symlinkSync(executable,linked);
  test(()=>assert.throws(()=>verifyDockerExecutable(linked,uid)));
  for(const mode of [0o720,0o702,0o4700,0o2700,0o1700,0o600]){
   chmodSync(executable,mode);test(()=>assert.throws(()=>verifyDockerExecutable(executable,uid)));
  }
  chmodSync(executable,0o700);
  test(()=>assert.doesNotThrow(()=>verifyDockerExecutable(executable,uid)));
  chmodSync(work,0o2700);test(()=>assert.throws(()=>scannerDockerAt(work,executable,uid)));chmodSync(work,0o700);
  Object.assign(process.env,{PATH:bin+':'+original.PATH,DOCKER_HOST:'tcp://fixture.test:2376',DOCKER_CONTEXT:'foreign',DOCKER_CONFIG:'/foreign',DOCKER_TLS_VERIFY:'1',DOCKER_CERT_PATH:'/foreign',DOCKER_API_VERSION:'1.0',GITHUB_TOKEN:'synthetic',HTTP_PROXY:'http://fixture.test'});
  const docker=scannerDockerAt(work,executable,uid);const parse=x=>{assert.equal(x.status,0);assert.equal(x.error,undefined);return JSON.parse(x.stdout)};
  const pull=parse(docker.pull()),version=parse(docker.version());
  test(()=>assert.deepEqual(pull.args,['--host','unix:///var/run/docker.sock','--config',join(work,'docker-config'),'pull','--platform','linux/amd64',IMAGE]));
  test(()=>assert.deepEqual(Object.keys(pull.env).sort(),['HOME','LANG','LC_ALL','PATH']));
  test(()=>assert.equal(pull.env.PATH,'/usr/bin:/bin'));
  test(()=>assert.equal(pull.cwd,work));
  test(()=>assert.equal(pull.env.HOME,join(work,'docker-config')));
  test(()=>assert.ok(version.args.includes('--pull=never')&&version.args[version.args.indexOf('--network')+1]==='none'&&version.args.at(-1)==='--version'));
  test(()=>assert.throws(()=>scannerDockerAt(work,executable,uid)));
  const src=join(work,'source'),ruleDir=join(work,'rules'),localPolicy=join(work,'policy.json');mkdirSync(src);mkdirSync(ruleDir);writeFileSync(localPolicy,'{}');
  const opts={src,ruleDir,localPolicy,paths:['qa/a.py','frontend/a.html'],useUpstream:true,forceGeneric:false};
  const scan=parse(docker.scan(opts));
  test(()=>assert.deepEqual(scan.args.slice(-2),opts.paths));
  test(()=>assert.ok(scan.args.includes('--strict')&&scan.args.includes('--disable-nosem')&&scan.args.includes('--read-only')));
  test(()=>assert.ok(LANGS.every(l=>scan.args.includes('/rules/'+l))));
  test(()=>assert.equal(scan.args.filter(a=>a.startsWith('type=bind,')).length,3));
  test(()=>assert.ok(scan.args.filter(a=>a.startsWith('type=bind,')).every(a=>a.endsWith(',readonly')&&!a.includes('docker.sock'))));
  test(()=>assert.ok(parse(docker.scan({...opts,useUpstream:false,forceGeneric:true})).args.includes('--scan-unknown-extensions')));
  for(const patch of [{paths:[]},{paths:['a','a']},{paths:['../a']},{paths:['--config']},{paths:['/absolute']},{paths:['a\n']},{src:root},{localPolicy:ruleDir},{useUpstream:'true'},{forceGeneric:true}])test(()=>assert.throws(()=>docker.scan({...opts,...patch})));
  chmodSync(executable,0o720);test(()=>assert.throws(()=>docker.version()));chmodSync(executable,0o700);
  chmodSync(work,0o755);test(()=>assert.throws(()=>docker.version()));chmodSync(work,0o700);
  chmodSync(join(work,'docker-config'),0o2700);test(()=>assert.throws(()=>docker.version()));
  chmodSync(join(work,'docker-config'),0o755);
  test(()=>assert.throws(()=>docker.version()));
  return n;
 }finally{
  for(const k of Object.keys(process.env))if(!(k in original))delete process.env[k];Object.assign(process.env,original);
  rmSync(root,{recursive:true,force:true});rmSync(outside,{recursive:true,force:true});
 }
}
if(process.argv[1]&&import.meta.url===pathToFileURL(process.argv[1]).href)console.log('PASS C07-06 scanner Docker boundary: '+selfTest()+' controls; fake Docker executable only');

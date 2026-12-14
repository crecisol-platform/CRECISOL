#!/usr/bin/env python3
"""Branch-bound MySQL rebuild and independent scan. No image approval or publication."""
from datetime import datetime, timedelta, timezone
import hashlib
import json
import os
from pathlib import Path
import re
import secrets
import subprocess
import sys
import tempfile
import time

BRANCH = 'feature/c07-06-i03-mysql-probe'
REPO = 'crecisol-platform/CRECISOL'
REPO_ID = '1450414592'
DIGEST = re.compile(r'sha256:[0-9a-f]{64}\Z')
GOSU_SOURCE = '29b939aa5bd4dc588af765b8248f6e39150d2565'
SEVERITIES = ('UNKNOWN', 'LOW', 'MEDIUM', 'HIGH', 'CRITICAL')
GO_DEPS = {'stdlib': 'v1.27.5', 'golang.org/x/sys': 'v0.50.0', 'github.com/moby/sys/user': 'v0.4.1', 'github.com/tianon/gosu': '1.20'}


class Blocked(ValueError):
    pass


def need(ok, reason):
    if not ok:
        raise Blocked(reason)


def digest(x):
    return isinstance(x, str) and DIGEST.fullmatch(x) is not None


def authorized(env):
    return (env.get('GITHUB_ACTIONS') == 'true' and env.get('RUNNER_OS') == 'Linux' and
            env.get('RUNNER_ENVIRONMENT') == 'github-hosted' and env.get('GITHUB_REPOSITORY') == REPO and
            env.get('GITHUB_REPOSITORY_ID') == REPO_ID and env.get('GITHUB_EVENT_NAME') == 'push' and
            env.get('GITHUB_REF') == 'refs/heads/'+BRANCH and re.fullmatch(r'[0-9a-f]{40}',env.get('GITHUB_SHA','')) is not None)


def identity(info, iid):
    need(digest(iid) and info['Id']==iid and info['Os']=='linux' and info['Architecture']=='amd64' and
         info.get('RepoDigests') in (None,[]), 'local MySQL identity')
    layers=info['RootFS']
    need(layers['Type']=='layers' and isinstance(layers['Layers'],list) and layers['Layers'] and all(digest(x) for x in layers['Layers']), 'local MySQL layers')
    labels=info['Config']['Labels']
    need(labels.get('io.crecisol.qa.status')=='unapproved' and labels.get('io.crecisol.qa.gosu-source')==GOSU_SOURCE, 'local MySQL provenance')
    need(info['Config']['Entrypoint']==['docker-entrypoint.sh'] and info['Config']['Cmd']==['mysqld'], 'entrypoint drift')
    return {'Id':iid,'Os':'linux','Architecture':'amd64','RepoDigests':[],'RootFS':layers}


def coverage(rows, rpms):
    found={}; expected={**rpms,**GO_DEPS}
    for row in rows:
        for pkg in row['Packages']:
            name=pkg['Name']; version=pkg['Version']; release=pkg.get('Release','')
            if row['Class']=='os-pkgs':
                need(name!='mysql-shell','mysql-shell remains installed')
                if name not in rpms:
                    continue
                forms={version,version+'-'+release} if release else {version}
                value=rpms[name] if rpms[name] in forms else None
            elif row['Class']=='lang-pkgs' and row['Type']=='gobinary' and row['Target']=='usr/local/bin/gosu' and name in GO_DEPS:
                value=version
                if name=='github.com/tianon/gosu' and version in ('v1.20','1.20.0','v1.20.0'):
                    value='1.20'
            else:
                continue
            need(name not in found,'duplicate required MySQL package')
            found[name]=value
    result={name:'missing' if name not in found else 'match' if found[name]==v else 'mismatch' for name,v in expected.items()}
    return result


def validate_report(report, receipt, summary, parts, rpms):
    from datetime import datetime
    def stamp(x):
        value=datetime.fromisoformat(x.replace('Z','+00:00')); need(value.tzinfo is not None,'timestamp timezone'); return value.astimezone(timezone.utc)
    iid=receipt['inspect']['Id']; layers=receipt['inspect']['RootFS']['Layers']
    need(receipt['reference']==iid and digest(iid) and receipt['inspect']['RepoDigests']==[] and
         summary['issues']=={'receipt.inspect.RepoDigests:invalid':1},'local-only report schema')
    db=receipt['database']; start,end=stamp(receipt['started_at']),stamp(receipt['finished_at']); updated,expiry=stamp(db['UpdatedAt']),stamp(db['NextUpdate'])
    need(receipt['exit_status']==0 and receipt['version']=='0.77.0' and receipt['platform']=='linux/amd64' and digest(db['digest']) and
         updated<=start<=end<=expiry and start-updated<=timedelta(hours=24) and end-start<=timedelta(hours=1),'scan provenance or freshness')
    need(type(report['SchemaVersion']) is int and report['SchemaVersion']==2 and report['Trivy']['Version']=='0.77.0' and
         report['ArtifactType']=='container_image' and report['ArtifactName']==receipt['artifact_name']=='/scan/image.tar' and start<=stamp(report['CreatedAt'])<=end,'report identity')
    meta=report['Metadata']; c=meta['ImageConfig']
    need(meta['ImageID']==iid and meta['DiffIDs']==layers and c['rootfs']['diff_ids']==layers and c['rootfs']['type']=='layers' and
         c['os']=='linux' and c['architecture']=='amd64' and not meta.get('RepoDigests') and meta['OS']['Family']=='oracle' and meta['OS'].get('EOSL',False) is False,'image or OS drift')
    rows=report['Results']; need(len(rows)==len(parts)==summary['unverified_targets'],'target count')
    seen=set(); findings=[]; packages=0
    for row,part in zip(rows,parts):
        key=(row['Target'],row['Class'],row['Type']); need(key not in seen and row['Class'] in ('os-pkgs','lang-pkgs') and not row.get('ExperimentalModifiedFindings'),'unsupported or duplicate target'); seen.add(key)
        if row['Class']=='os-pkgs': need(row['Type']=='oracle','OS target mismatch')
        need(not part['missing'] and not part['unresolved'] and part['packages']==part['versioned_packages']==len(row['Packages']) and len(part['matched'])==len(row.get('Vulnerabilities',[])),'partial package evidence')
        packages+=part['packages']; findings.extend(part['matched'])
    counts={s:sum(f['severity']==s for f in findings) for s in SEVERITIES}
    need(packages==summary['unverified_package_records'] and len(findings)==summary['unverified_advisory_records'] and counts==summary['unverified_reported_counts'],'report count mismatch')
    checked=coverage(rows,rpms)
    return {'coverage':checked,'packages':packages,'counts':counts,'findings':findings}


def prove_local(work, iid, official_ref, docker):
    from c07_06_image_mysql_credentials import credentials, launch_args, inspect_identity, query_args, success, json_one, cleanup, HEX
    need(digest(iid),'invalid local runtime identity')
    nonce=secrets.token_hex(12)
    with tempfile.TemporaryDirectory(prefix='mysql-local-proof-',dir=work) as tmp:
        folder=Path(tmp).resolve(); directory=folder/'credentials'; cidfile=folder/'cid'; credentials(directory)
        try:
            args=launch_args(official_ref,nonce,directory,cidfile)
            need(args[-1]==official_ref,'unexpected launch template'); args[-1]=iid
            result=docker(args,90); container=success(result,'local MySQL start failed').decode('ascii').strip()
            need(HEX.fullmatch(container) and cidfile.read_text(encoding='ascii').strip()==container,'container ID mismatch')
            inspect_identity(json_one(docker(['container','inspect',container],30)),nonce,container,iid,directory)
            deadline=time.monotonic()+180
            while True:
                need(time.monotonic()<deadline,'local MySQL readiness timeout')
                pid=docker(['exec','--user','0:0',container,'cat','/proc/1/comm'],10)
                if pid.returncode==0 and pid.stdout.strip()==b'mysqld':
                    ready=docker(query_args(container,'SELECT 1'),10)
                    if ready.returncode==0 and ready.stdout.strip()==b'1': break
                time.sleep(2)
            hosts=success(docker(query_args(container,"SELECT Host FROM mysql.user WHERE User='root' ORDER BY Host"),30),'root host query failed')
            need(hosts.strip()==b'localhost','root not localhost')
            denied=docker(query_args(container,'SELECT 1',False),10)
            need(denied.returncode!=0 and b'ERROR 1045 (28000)' in denied.stderr,'empty credential not demonstrably rejected')
            need(success(docker(query_args(container,'SELECT 1'),30),'authenticated recheck failed').strip()==b'1','authenticated result mismatch')
        finally:
            cleanup(lambda args:docker(args,30),nonce,cidfile)
    print('PASS I03 local MySQL credential proof; localhost, socket, rejected empty password and cleanup; NOT migration approval',flush=True)


def run_probe():
    from c07_06_image_mysql_candidate import prepare, PreparationError, GOSU_COMMIT, MYSQL, RPM_TARGETS
    from c07_06_image_trivy_probe import trusted, build_args
    from c07_06_image_transport import environment, command, _run_process, verify_executable
    from c07_06_image_run import image_identity, verify_archive, db_identity, scanner_args, file_sha, SCANNER
    from c07_06_image_report import load
    from c07_06_image_schema import summarize_schema
    from c07_06_image_package_evidence import reconcile_packages
    need(authorized(os.environ),'only authorized MySQL diagnostic branch')
    root=Path(__file__).resolve().parents[1]; temp=Path(os.environ['RUNNER_TEMP']).resolve(strict=True)
    need(temp.is_dir() and not temp.is_relative_to(root),'invalid runner temp'); os.umask(0o077)
    with tempfile.TemporaryDirectory(prefix='crecisol-mysql-probe-',dir=temp) as d:
        work=Path(d); config=work/'docker-config'; config.mkdir(mode=0o700); cache=work/'cache'; cache.mkdir(mode=0o700)
        env=environment(work,config); git_env={**env,'GIT_CONFIG_NOSYSTEM':'1','GIT_CONFIG_GLOBAL':'/dev/null','GIT_TERMINAL_PROMPT':'0','GIT_NO_REPLACE_OBJECTS':'1'}
        def call(stage,argv,timeout=300,output=None,custom_env=None,build=False):
            print('I03 MySQL stage: '+stage,flush=True); trusted(argv[0])
            result=_run_process(argv,work,custom_env or env,timeout,64*1024**2 if output else 4*1024**2,4*1024**2,output)
            if result.returncode:
                if build:
                    for line in result.stderr.decode('utf-8','replace').splitlines()[-25:]:
                        print('I03 MySQL build detail: '+''.join(c if 32<=ord(c)<127 else '?' for c in line[:280]).replace('::',': :'),flush=True)
                print('I03 MySQL command failure '+json.dumps({'stage':stage,'status':result.returncode,'stderr_sha256':hashlib.sha256(result.stderr).hexdigest()}),flush=True)
            need(result.returncode==0,'stage failed: '+stage); return result.stdout
        def raw_docker(args,timeout=30):
            verify_executable(); return _run_process(command(config,args),work,env,timeout,4*1024**2,4*1024**2)
        def cli(stage,args,timeout=300,output=None):
            verify_executable(); return call(stage,command(config,args),timeout,output)
        src=work/'upstream'; src.mkdir(mode=0o700)
        call('git-init',['/usr/bin/git','-C',str(src),'init','-q'],custom_env=git_env)
        call('git-fetch',['/usr/bin/git','-C',str(src),'fetch','--depth=1','--no-tags','https://github.com/tianon/gosu.git',GOSU_COMMIT],custom_env=git_env)
        go=work/'go.tar.gz'; call('go-download',['/usr/bin/curl','--fail','--silent','--show-error','--location','--proto','=https','--proto-redir','=https','--max-redirs','3','--max-filesize','104857600','--max-time','180','--output',str(go),'https://go.dev/dl/go1.27.5.linux-amd64.tar.gz'])
        print('I03 MySQL stage: context-prepare',flush=True)
        try:
            prepare(root,src,go,work/'context')
        except PreparationError as error:
            raise Blocked('context preparation: '+str(error)) from error
        except ValueError as error:
            # Only fixed local helper messages are safe to emit. Unknown errors stay opaque.
            known = {'invalid source identity', 'upstream source identity mismatch', 'repository-local attributes are not allowed', 'untrusted Git executable', 'invalid expected digest', 'invalid input file', 'input exceeds bound', 'input digest mismatch'}
            raise Blocked('context preparation: '+(str(error) if str(error) in known else type(error).__name__)) from error
        verify_executable(); call('build',build_args(config,work),900,custom_env={**env,'DOCKER_BUILDKIT':'1'},build=True)
        idfile=work/'image-id'; need(idfile.is_file() and not idfile.is_symlink() and idfile.stat().st_size<=80,'missing local image ID'); iid=idfile.read_text(encoding='ascii').strip(); need(digest(iid),'invalid local image ID')
        inspected=load(cli('candidate-inspect',['image','inspect',iid])); need(isinstance(inspected,list) and len(inspected)==1,'ambiguous inspect'); ident=identity(inspected[0],iid)
        archive=work/'image.tar'; cli('candidate-save',['image','save','--output',str(archive),iid],600); archive_sha=verify_archive(archive,ident)
        print('I03 MySQL candidate '+json.dumps({'image_id':iid,'layers':ident['RootFS']['Layers'],'archive_sha256':archive_sha},sort_keys=True),flush=True)
        cli('official-pull',['pull','--platform','linux/amd64',SCANNER]); upstream=load(cli('official-inspect',['image','inspect',SCANNER])); need(isinstance(upstream,list) and len(upstream)==1,'ambiguous scanner'); scanner=image_identity(upstream[0],SCANNER)
        cli('db-download',scanner_args(cache)); db=db_identity(cache); raw_path=work/'report.json'; start=datetime.now(timezone.utc).isoformat()
        with raw_path.open('xb') as out: cli('official-scan',scanner_args(cache,archive),900,out)
        end=datetime.now(timezone.utc).isoformat(); need(file_sha(archive)==archive_sha and db_identity(cache)==db,'scan inputs drifted')
        raw=raw_path.read_bytes(); report=load(raw); receipt={'scanner':SCANNER,'scanner_id':scanner['Id'],'version':'0.77.0','exit_status':0,'reference':iid,'platform':'linux/amd64','artifact_name':'/scan/image.tar','started_at':start,'finished_at':end,'inspect':ident,'database':db,'report_sha256':hashlib.sha256(raw).hexdigest()}
        summary=summarize_schema(report,receipt); print('I03 MySQL schema '+json.dumps(summary,sort_keys=True),flush=True)
        need(summary['issues']=={'receipt.inspect.RepoDigests:invalid':1},'local-only schema mismatch')
        parts=[reconcile_packages(row,i) for i,row in enumerate(report['Results'])]; result=validate_report(report,receipt,summary,parts,RPM_TARGETS)
        print('I03 MySQL diagnostic report '+json.dumps({'image_id':iid,'scanner_id':scanner['Id'],'database':db,'report_sha256':receipt['report_sha256'],**{k:v for k,v in result.items() if k!='findings'}},sort_keys=True),flush=True)
        for row in result['findings']: print('I03 MySQL finding '+json.dumps(row,ensure_ascii=True),flush=True)
        need(all(v=='match' for v in result['coverage'].values()) and not result['findings'],'candidate vulnerability or package mismatch')
        prove_local(work,iid,MYSQL,raw_docker)
        print('PASS I03 MySQL diagnostic; zero reported findings and local credential proof; NOT certification',flush=True)


def self_test():
    from copy import deepcopy
    n=0
    def check(x):
        nonlocal n; need(x,'self-test failed'); n+=1
    def reject(fn):
        nonlocal n
        try: fn()
        except (Blocked,KeyError,TypeError,ValueError): n+=1; return
        raise AssertionError('invalid fixture accepted')
    env={'GITHUB_ACTIONS':'true','RUNNER_OS':'Linux','RUNNER_ENVIRONMENT':'github-hosted','GITHUB_REPOSITORY':REPO,'GITHUB_REPOSITORY_ID':REPO_ID,'GITHUB_EVENT_NAME':'push','GITHUB_REF':'refs/heads/'+BRANCH,'GITHUB_SHA':'a'*40}
    check(authorized(env))
    for k,v in [('GITHUB_REPOSITORY','other/repo'),('GITHUB_REPOSITORY_ID','1'),('GITHUB_REF','refs/heads/dev'),('GITHUB_EVENT_NAME','pull_request'),('RUNNER_ENVIRONMENT','self-hosted'),('GITHUB_SHA','bad')]: check(not authorized({**env,k:v}))
    h=lambda c:'sha256:'+c*64
    info={'Id':h('a'),'Os':'linux','Architecture':'amd64','RepoDigests':[],'RootFS':{'Type':'layers','Layers':[h('b')]},'Config':{'Labels':{'io.crecisol.qa.status':'unapproved','io.crecisol.qa.gosu-source':GOSU_SOURCE},'Entrypoint':['docker-entrypoint.sh'],'Cmd':['mysqld']}}
    ident=identity(info,h('a')); check(ident['Id']==h('a'))
    for patch in ({'Id':h('c')},{'RepoDigests':['fake']},{'Architecture':'arm64'},{'RootFS':{'Type':'layers','Layers':[]}},{'Config':{'Labels':{}}}): reject(lambda patch=patch:identity({**info,**patch},h('a')))
    rpms={'openssl':'3.5.10-1.el9'}; rows=[{'Class':'os-pkgs','Target':'oracle','Type':'oracle','Packages':[{'Name':'openssl','Version':'3.5.10','Release':'1.el9'}]},{'Class':'lang-pkgs','Target':'usr/local/bin/gosu','Type':'gobinary','Packages':[{'Name':k,'Version':v} for k,v in GO_DEPS.items()]}]
    check(set(coverage(rows,rpms).values())=={'match'})
    for val in ('v1.20','1.20.0','v1.20.0'):
        copy=deepcopy(rows); copy[1]['Packages'][-1]['Version']=val; check(set(coverage(copy,rpms).values())=={'match'})
    copy=deepcopy(rows); copy[1]['Packages'][-1]['Version']=''; check(coverage(copy,rpms)['github.com/tianon/gosu']=='mismatch')
    for target in ('elsewhere','/usr/local/bin/gosu','usr/local/bin/gosu.bak','usr/local/bin/../bin/gosu','other/usr/local/bin/gosu','usr//local/bin/gosu'):
        copy=deepcopy(rows); copy[1]['Target']=target; check(coverage(copy,rpms)['stdlib']=='missing')
    copy=deepcopy(rows); copy[1]['Type']='python-pkg'; check(coverage(copy,rpms)['stdlib']=='missing')
    copy=deepcopy(rows); copy[0]['Packages'].append({'Name':'mysql-shell','Version':'1'}); reject(lambda:coverage(copy,rpms))
    copy=deepcopy(rows); copy[0]['Packages'].append(copy[0]['Packages'][0]); reject(lambda:coverage(copy,rpms))
    t='2026-12-14T17:00:00Z'; receipt={'reference':h('a'),'inspect':ident,'exit_status':0,'version':'0.77.0','platform':'linux/amd64','artifact_name':'/scan/image.tar','started_at':t,'finished_at':t,'database':{'digest':h('d'),'UpdatedAt':t,'NextUpdate':'2026-12-14T18:00:00Z'}}
    report={'SchemaVersion':2,'Trivy':{'Version':'0.77.0'},'ArtifactType':'container_image','ArtifactName':'/scan/image.tar','CreatedAt':t,'Metadata':{'ImageID':h('a'),'DiffIDs':[h('b')],'ImageConfig':{'rootfs':{'type':'layers','diff_ids':[h('b')]},'os':'linux','architecture':'amd64'},'OS':{'Family':'oracle','Name':'9.9'}},'Results':rows}
    summary={'issues':{'receipt.inspect.RepoDigests:invalid':1},'unverified_targets':2,'unverified_package_records':5,'unverified_advisory_records':0,'unverified_reported_counts':dict.fromkeys(SEVERITIES,0)}; parts=[{'missing':[],'unresolved':[],'matched':[],'packages':i,'versioned_packages':i} for i in (1,4)]
    check(validate_report(report,receipt,summary,parts,rpms)['packages']==5)
    for patch in ({'issues':{}},{'unverified_package_records':6},{'unverified_advisory_records':1}): reject(lambda patch=patch:validate_report(report,receipt,{**summary,**patch},parts,rpms))
    reject(lambda:validate_report(report,{**receipt,'reference':h('f')},summary,parts,rpms))
    reject(lambda:validate_report({**report,'Metadata':{**report['Metadata'],'ImageID':h('f')}},receipt,summary,parts,rpms))
    reject(lambda:validate_report(report,receipt,summary,[{**parts[0],'missing':[{}]},parts[1]],rpms))
    print(f'PASS I03 MySQL diagnostic: {n} synthetic authorization, identity, package and report controls; no Docker')


if __name__=='__main__':
    if sys.argv[1:]==['--self-test']: self_test()
    elif sys.argv[1:]==['--run']:
        try: run_probe()
        except Blocked as error:
            print('I03 MySQL NO-GO: '+str(error),file=sys.stderr); sys.exit(1)
        except (ValueError,KeyError,TypeError,OSError,subprocess.SubprocessError) as error:
            print('I03 MySQL NO-GO: '+type(error).__name__+' at last fixed stage',file=sys.stderr); sys.exit(1)
    else: sys.exit('invalid diagnostic mode')

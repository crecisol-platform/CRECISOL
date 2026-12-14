#!/usr/bin/env python3
"""Isolated diagnostic build and dual scan; never changes the certified image gate."""
from collections import Counter
from datetime import datetime, timedelta, timezone
import hashlib
import json
import os
from pathlib import Path
import re
import stat
import subprocess
import sys
import tempfile

BRANCH = 'feature/c07-06-i03-trivy-probe'
BASE = '7da1e84e8d2e88b3784075faf91b0b90e349b9c1'
REPO = 'crecisol-platform/CRECISOL'
REPO_ID = '1450414592'
DIGEST = re.compile(r'sha256:[0-9a-f]{64}\Z')
EXPECTED = {'libcrypto3': '3.5.10-r0', 'libssl3': '3.5.10-r0',
            'stdlib': 'v1.27.5', 'golang.org/x/net': 'v0.64.0',
            'golang.org/x/crypto': 'v0.60.0', 'github.com/aquasecurity/trivy': '0.77.0'}
SEVERITIES = ('UNKNOWN', 'LOW', 'MEDIUM', 'HIGH', 'CRITICAL')
VERSION = '0.77.0'
ARTIFACT = '/scan/image.tar'


class ProbeError(ValueError):
    pass


def need(ok, why):
    if not ok:
        raise ProbeError(why)


def digest(x):
    return isinstance(x, str) and DIGEST.fullmatch(x) is not None


def authorized(env):
    return (env.get('GITHUB_ACTIONS') == 'true' and env.get('RUNNER_OS') == 'Linux' and
            env.get('RUNNER_ENVIRONMENT') == 'github-hosted' and
            env.get('GITHUB_REPOSITORY') == REPO and env.get('GITHUB_REPOSITORY_ID') == REPO_ID and
            env.get('GITHUB_EVENT_NAME') == 'push' and env.get('GITHUB_REF') == 'refs/heads/' + BRANCH and
            re.fullmatch(r'[0-9a-f]{40}', env.get('GITHUB_SHA', '')) is not None)


def trusted(path):
    p = Path(path)
    s = p.lstat()
    need(p.resolve(strict=True) == p and stat.S_ISREG(s.st_mode) and s.st_uid == 0 and
         not s.st_mode & 0o7022 and os.access(p, os.X_OK), 'untrusted executable')
    return str(p)


def build_args(config, work):
    return ['/usr/bin/docker', '--host', 'unix:///var/run/docker.sock', '--config', str(config),
            'build', '--platform', 'linux/amd64', '--pull', '--no-cache', '--progress=plain',
            '--iidfile', str(work/'image-id'), '--file', str(work/'context/Dockerfile'), str(work/'context')]


def identity(info, iid):
    need(digest(iid) and info['Id'] == iid and info['Os'] == 'linux' and
         info['Architecture'] == 'amd64' and info.get('RepoDigests') in (None, []), 'local image identity')
    root = info['RootFS']
    need(root['Type'] == 'layers' and isinstance(root['Layers'], list) and root['Layers'] and
         all(digest(x) for x in root['Layers']), 'local image layers')
    labels = info['Config']['Labels']
    need(labels.get('io.crecisol.qa.status') == 'unapproved' and
         labels.get('org.opencontainers.image.revision') == '4443afacf0ed5869ea54462418ba06d9aaecdc0d', 'local image provenance')
    return {'Id': iid, 'Os': 'linux', 'Architecture': 'amd64', 'RepoDigests': [], 'RootFS': root}


def stamp(value):
    t = datetime.fromisoformat(value.replace('Z', '+00:00'))
    need(t.tzinfo is not None, 'timestamp lacks timezone')
    return t.astimezone(timezone.utc)


def metadata(report, receipt, summary):
    # The registry gate requires a nonempty RepoDigests. This separate local-only
    # receipt truthfully has none; it accepts exactly that schema discrepancy.
    # No synthetic registry reference, no changes to the official reconciler.
    need(receipt['reference'] == receipt['inspect']['Id'] and digest(receipt['reference']) and
         receipt['inspect']['RepoDigests'] == [] and summary['issues'] ==
         {'receipt.inspect.RepoDigests:invalid': 1}, 'local-only schema mismatch')
    need(receipt['exit_status'] == 0 and receipt['version'] == VERSION and
         receipt['platform'] == 'linux/amd64' and digest(receipt['scanner_id']), 'scanner receipt mismatch')
    db = receipt['database']
    start, end = stamp(receipt['started_at']), stamp(receipt['finished_at'])
    updated, expiry = stamp(db['UpdatedAt']), stamp(db['NextUpdate'])
    need(digest(db['digest']) and updated <= start <= end <= expiry and
         start-updated <= timedelta(hours=24) and end-start <= timedelta(hours=1), 'stale database')
    need(type(report['SchemaVersion']) is int and report['SchemaVersion'] == 2 and
         report['Trivy']['Version'] == VERSION and report['ArtifactType'] == 'container_image' and
         report['ArtifactName'] == receipt['artifact_name'] == ARTIFACT and
         start <= stamp(report['CreatedAt']) <= end, 'report identity')
    meta = report['Metadata']
    config = meta['ImageConfig']
    layers = receipt['inspect']['RootFS']['Layers']
    need(meta['ImageID'] == receipt['reference'] and meta['DiffIDs'] == layers and
         config['rootfs']['diff_ids'] == layers and config['rootfs']['type'] == 'layers' and
         config['os'] == 'linux' and config['architecture'] == 'amd64' and
         not meta.get('RepoDigests') and meta['OS']['Family'] == 'alpine' and
         meta['OS'].get('EOSL', False) is False, 'report image mismatch')


def required_version(row, pkg):
    name, version = pkg['Name'], pkg['Version']
    if row['Class'] == 'os-pkgs' and name in ('libcrypto3', 'libssl3'):
        return name, version
    if row['Class'] == 'lang-pkgs' and row['Type'] == 'gobinary' and row['Target'] == 'usr/local/bin/trivy' and name in EXPECTED and name not in ('libcrypto3', 'libssl3'):
        if name == 'github.com/aquasecurity/trivy' and version == 'v0.77.0':
            version = '0.77.0'
        return name, version
    return None


def evidence(report, parts, summary):
    targets = report['Results']
    need(len(targets) == len(parts) == summary['unverified_targets'], 'target count')
    packages, findings, seen, expected = [], [], set(), {}
    for row, part in zip(targets, parts):
        key = (row['Target'], row['Class'], row['Type'])
        need(key not in seen and not row.get('ExperimentalModifiedFindings') and
             row['Class'] in ('os-pkgs', 'lang-pkgs'), 'target duplicate, modified or unsupported')
        seen.add(key)
        if row['Class'] == 'os-pkgs':
            need(row['Type'] == 'alpine', 'unexpected OS package type')
        need(not part['missing'] and not part['unresolved'] and
             part['packages'] == part['versioned_packages'] == len(row['Packages']) and
             len(part['matched']) == len(row.get('Vulnerabilities', [])), 'incomplete package evidence')
        findings.extend(part['matched'])
        for pkg in row['Packages']:
            name, version = pkg['Name'], pkg['Version']
            packages.append((*key, name, version, pkg.get('Release', ''), pkg.get('Epoch', 0), pkg.get('ID', '')))
            required = required_version(row, pkg)
            if required is not None:
                key_name, key_version = required
                need(key_name not in expected, 'duplicate required dependency')
                expected[key_name] = key_version
    coverage = {name: ('missing' if name not in expected else 'match' if expected[name] == version else 'mismatch') for name, version in EXPECTED.items()}
    print('I03 required version coverage '+json.dumps(coverage,sort_keys=True),flush=True)
    need(expected == EXPECTED, 'corrected dependency coverage or version mismatch')
    counts = {s: sum(f['severity'] == s for f in findings) for s in SEVERITIES}
    need(len(packages) == summary['unverified_package_records'] and
         len(findings) == summary['unverified_advisory_records'] and
         counts == summary['unverified_reported_counts'], 'report count mismatch')
    canonical = lambda rows: sorted(json.dumps(x, sort_keys=True, ensure_ascii=True) for x in rows)
    return {'packages': len(packages), 'counts': counts, 'findings': findings,
            'inventory_sha256': hashlib.sha256(json.dumps(canonical(packages)).encode()).hexdigest(),
            'findings_sha256': hashlib.sha256(json.dumps(canonical(findings)).encode()).hexdigest()}


def run_probe():
    from c07_06_image_trivy_candidate import prepare, SOURCE_COMMIT
    from c07_06_image_transport import environment, command, _run_process, verify_executable
    from c07_06_image_run import image_identity, verify_archive, db_identity, scanner_args, file_sha, SCANNER
    from c07_06_image_report import load
    from c07_06_image_schema import summarize_schema
    from c07_06_image_package_evidence import reconcile_packages
    need(authorized(os.environ), 'only authorized diagnostic branch')
    root = Path(__file__).resolve().parents[1]
    temp = Path(os.environ['RUNNER_TEMP']).resolve(strict=True)
    need(temp.is_dir() and not temp.is_relative_to(root), 'runner temp')
    os.umask(0o077)
    with tempfile.TemporaryDirectory(prefix='crecisol-i03-probe-', dir=temp) as d:
        work = Path(d)
        config = work/'docker-config'; config.mkdir(mode=0o700)
        cache = work/'cache'; cache.mkdir(mode=0o700)
        env = environment(work, config)
        git_env = {**env, 'GIT_CONFIG_NOSYSTEM':'1', 'GIT_CONFIG_GLOBAL':'/dev/null',
                   'GIT_TERMINAL_PROMPT':'0', 'GIT_NO_REPLACE_OBJECTS':'1'}
        def call(stage, argv, timeout=300, output=None, custom_env=None, build=False):
            print('I03 diagnostic stage: '+stage, flush=True)
            trusted(argv[0])
            result = _run_process(argv, work, custom_env or env, timeout,
                                  64*1024**2 if output is not None else 4*1024**2, 4*1024**2, output)
            if result.returncode and build:
                for line in result.stderr.decode('utf-8', 'replace').splitlines()[-20:]:
                    safe = ''.join(ch if 32 <= ord(ch) < 127 else '?' for ch in line[:280]).replace('::', ': :')
                    print('I03 build detail: '+safe, flush=True)
            if result.returncode:
                print('I03 command failure '+json.dumps({'stage':stage,'exit_status':result.returncode,'stderr_sha256':hashlib.sha256(result.stderr).hexdigest()},sort_keys=True),flush=True)
            need(result.returncode == 0, 'stage failed: '+stage)
            return result.stdout
        def cli(stage, args, timeout=300, output=None):
            verify_executable()
            return call(stage, command(config,args), timeout, output)
        src = work/'upstream'; src.mkdir(mode=0o700)
        call('git-init', ['/usr/bin/git','-C',str(src),'init','-q'], custom_env=git_env)
        call('git-fetch', ['/usr/bin/git','-C',str(src),'fetch','--depth=1','--no-tags',
                           'https://github.com/aquasecurity/trivy.git',SOURCE_COMMIT], custom_env=git_env)
        go = work/'go.tar.gz'
        call('go-download', ['/usr/bin/curl','--fail','--silent','--show-error','--location',
                            '--proto','=https','--proto-redir','=https','--max-redirs','3',
                            '--max-filesize','104857600','--max-time','180','--output',str(go),
                            'https://go.dev/dl/go1.27.5.linux-amd64.tar.gz'])
        print('I03 diagnostic stage: context-prepare',flush=True)
        prepare(src, go, work/'context')
        print('I03 context ready; official source and toolchain hash verified', flush=True)
        verify_executable()
        call('build', build_args(config,work), timeout=900, custom_env={**env,'DOCKER_BUILDKIT':'1'}, build=True)
        idfile = work/'image-id'
        need(idfile.is_file() and not idfile.is_symlink() and idfile.stat().st_size <= 80, 'missing build ID')
        iid = idfile.read_text(encoding='ascii').strip()
        need(digest(iid), 'invalid build ID')
        inspected = load(cli('candidate-inspect',['image','inspect',iid]))
        need(isinstance(inspected,list) and len(inspected)==1, 'ambiguous local inspect')
        ident = identity(inspected[0],iid)
        archive = work/'image.tar'
        cli('candidate-save',['image','save','--output',str(archive),iid],600)
        print('I03 diagnostic stage: archive-verify',flush=True)
        archive_sha = verify_archive(archive,ident)
        print('I03 local candidate identity '+json.dumps({'id':iid,'archive_sha256':archive_sha,'layers':ident['RootFS']['Layers']},sort_keys=True),flush=True)
        cli('official-pull',['pull','--platform','linux/amd64',SCANNER])
        official = load(cli('official-inspect',['image','inspect',SCANNER]))
        need(isinstance(official,list) and len(official)==1, 'ambiguous official inspect')
        scanner = image_identity(official[0],SCANNER)
        cli('db-download',scanner_args(cache))
        database = db_identity(cache)
        def scan(label, ref, scanner_id):
            args = scanner_args(cache,archive)
            need(args.count(SCANNER)==1, 'scanner command drift')
            args[args.index(SCANNER)] = ref
            raw_path = work/(label+'.json')
            start = datetime.now(timezone.utc).isoformat()
            with raw_path.open('xb') as out:
                cli(label,args,900,out)
            end = datetime.now(timezone.utc).isoformat()
            print('I03 diagnostic stage: '+label+'-preservation',flush=True)
            need(file_sha(archive)==archive_sha and db_identity(cache)==database, 'scan input changed')
            print('I03 diagnostic stage: '+label+'-schema',flush=True)
            raw = raw_path.read_bytes()
            report = load(raw)
            receipt = {'scanner':ref,'scanner_id':scanner_id,'version':VERSION,'exit_status':0,'reference':iid,
                       'platform':'linux/amd64','artifact_name':ARTIFACT,'started_at':start,'finished_at':end,
                       'inspect':ident,'database':database,'report_sha256':hashlib.sha256(raw).hexdigest()}
            summary = summarize_schema(report,receipt)
            print('I03 diagnostic schema '+json.dumps({'label':label,**summary},sort_keys=True),flush=True)
            print('I03 diagnostic stage: '+label+'-metadata',flush=True)
            metadata(report,receipt,summary)
            print('I03 diagnostic stage: '+label+'-packages',flush=True)
            parts = [reconcile_packages(row,index) for index,row in enumerate(report['Results'])]
            print('I03 diagnostic stage: '+label+'-coverage',flush=True)
            result = evidence(report,parts,summary)
            print('I03 diagnostic report '+json.dumps({'label':label,'image_id':iid,'scanner_id':scanner_id,
                  'database':database,'report_sha256':receipt['report_sha256'],**{k:v for k,v in result.items() if k!='findings'}},sort_keys=True),flush=True)
            for finding in result['findings']:
                print('I03 diagnostic finding '+json.dumps({'label':label,**finding},ensure_ascii=True),flush=True)
            return result
        a = scan('official-scan',SCANNER,scanner['Id'])
        need(not a['findings'], 'official scanner found candidate vulnerabilities')
        b = scan('candidate-scan',iid,iid)
        need(a==b or (a['inventory_sha256']==b['inventory_sha256'] and a['findings_sha256']==b['findings_sha256'] and a['counts']==b['counts']), 'scanner compatibility mismatch')
        need(not a['findings'] and not b['findings'], 'candidate still has findings')
        print('PASS I03 local Trivy diagnostic; zero reported findings on both scans; NOT certification',flush=True)


def self_test():
    from copy import deepcopy
    n = 0
    def check(x):
        nonlocal n
        need(x,'test failed')
        n += 1
    def reject(fn):
        nonlocal n
        try: fn()
        except (ValueError,KeyError,TypeError,OSError): n += 1; return
        raise AssertionError('invalid fixture accepted')
    env={'GITHUB_ACTIONS':'true','RUNNER_OS':'Linux','RUNNER_ENVIRONMENT':'github-hosted','GITHUB_REPOSITORY':REPO,
         'GITHUB_REPOSITORY_ID':REPO_ID,'GITHUB_EVENT_NAME':'push','GITHUB_REF':'refs/heads/'+BRANCH,'GITHUB_SHA':'a'*40}
    check(authorized(env))
    for patch in ({'GITHUB_REPOSITORY':'foreign/repo'},{'GITHUB_REPOSITORY_ID':'1'},{'GITHUB_REF':'refs/heads/dev'},
                  {'GITHUB_EVENT_NAME':'pull_request'},{'RUNNER_ENVIRONMENT':'self-hosted'},{'GITHUB_SHA':'x'}):
        check(not authorized({**env,**patch}))
    args=build_args(Path('/tmp/work/docker-config'),Path('/tmp/work'))
    check(args[-1]=='/tmp/work/context' and '--no-cache' in args and '--pull' in args and '--push' not in args)
    h=lambda x:'sha256:'+x*64
    info={'Id':h('a'),'Os':'linux','Architecture':'amd64','RepoDigests':[], 'RootFS':{'Type':'layers','Layers':[h('b')]},
          'Config':{'Labels':{'io.crecisol.qa.status':'unapproved','org.opencontainers.image.revision':'4443afacf0ed5869ea54462418ba06d9aaecdc0d'}}}
    ident=identity(info,h('a')); check(ident['RepoDigests']==[])
    for patch in ({'Id':h('c')},{'RepoDigests':['fake@'+h('a')]},{'Architecture':'arm64'}, {'RootFS':{'Type':'layers','Layers':[]}}, {'Config':{'Labels':{}}}):
        reject(lambda patch=patch:identity({**info,**patch},h('a')))
    t='2026-12-14T12:00:00Z'
    receipt={'reference':h('a'),'inspect':ident,'exit_status':0,'version':VERSION,'platform':'linux/amd64','scanner_id':h('c'),
             'artifact_name':ARTIFACT,'started_at':t,'finished_at':t,'database':{'digest':h('d'),'UpdatedAt':t,'NextUpdate':'2026-12-14T13:00:00Z'}}
    report={'SchemaVersion':2,'Trivy':{'Version':VERSION},'ArtifactType':'container_image','ArtifactName':ARTIFACT,'CreatedAt':t,
            'Metadata':{'ImageID':h('a'),'DiffIDs':[h('b')],'ImageConfig':{'rootfs':{'type':'layers','diff_ids':[h('b')]},
                        'os':'linux','architecture':'amd64'},'OS':{'Family':'alpine','Name':'3.24'}},
            'Results':[{'Target':'fixture alpine','Class':'os-pkgs','Type':'alpine','Packages':[{'Name':k,'Version':EXPECTED[k]} for k in ('libcrypto3','libssl3')]},
                       {'Target':'usr/local/bin/trivy','Class':'lang-pkgs','Type':'gobinary','Packages':[{'Name':k,'Version':EXPECTED[k]} for k in ('stdlib','golang.org/x/net','golang.org/x/crypto','github.com/aquasecurity/trivy')]}]}
    summary={'issues':{'receipt.inspect.RepoDigests:invalid':1},'unverified_targets':2,'unverified_package_records':6,
             'unverified_advisory_records':0,'unverified_reported_counts':dict.fromkeys(SEVERITIES,0)}
    parts=[{'missing':[],'unresolved':[],'matched':[],'packages':i,'versioned_packages':i} for i in (2,4)]
    metadata(report,receipt,summary); check(evidence(report,parts,summary)['packages']==6)
    for patch in ({'issues':{}},{'issues':{'receipt.inspect.RepoDigests:invalid':1,'report.other:missing':1}}):
        reject(lambda patch=patch:metadata(report,receipt,{**summary,**patch}))
    for patch in ({'reference':h('e')},{'scanner_id':'mutable'},{'artifact_name':'other'},{'database':{**receipt['database'],'UpdatedAt':'2026-12-01T00:00:00Z'}}):
        reject(lambda patch=patch:metadata(report,{**receipt,**patch},summary))
    for patch in ({'ImageID':h('e')},{'DiffIDs':[h('e')]},{'RepoDigests':['fake@'+h('a')]},{'OS':{'Family':'alpine','EOSL':True}}):
        reject(lambda patch=patch:metadata({**report,'Metadata':{**report['Metadata'],**patch}},receipt,summary))
    for change in (lambda r:r['Results'][0]['Packages'][0].update(Version='3.5.9-r2'),
                   lambda r:r['Results'][1]['Packages'][0].update(Version='v1.27.4'),
                   lambda r:r['Results'][1].update(Target='wrong'),lambda r:r['Results'][0].update(ExperimentalModifiedFindings=[{}]),
                   lambda r:r['Results'].append(r['Results'][0])):
        r=deepcopy(report); change(r); reject(lambda:evidence(r,parts,summary))
    reject(lambda:evidence(report,[{**parts[0],'missing':[{}]},parts[1]],summary))
    reject(lambda:evidence(report,parts,{**summary,'unverified_package_records':7}))
    for v in ('0.77.0','v0.77.0'):
        r=deepcopy(report); r['Results'][1]['Packages'][-1]['Version']=v; check(evidence(r,parts,summary)['packages']==6)
    for v in ('', '(devel)', '0.76.0'):
        r=deepcopy(report); r['Results'][1]['Packages'][-1]['Version']=v; reject(lambda:evidence(r,parts,summary))
    r=deepcopy(report); r['Results'][1]['Packages'][-1]['Name']='other'; reject(lambda:evidence(r,parts,summary))
    for target in ('/usr/local/bin/trivy','usr/local/bin/../bin/trivy','usr/local/bin/trivy.bak','other/usr/local/bin/trivy','usr/local/bin/trivy/','usr//local/bin/trivy'):
        r=deepcopy(report); r['Results'][1]['Target']=target; reject(lambda:evidence(r,parts,summary))
    r=deepcopy(report); r['Results'][1]['Type']='python-pkg'; reject(lambda:evidence(r,parts,summary))
    print(f'PASS I03 diagnostic: {n} synthetic authorization, identity, metadata and coverage controls; no Docker')


if __name__ == '__main__':
    if sys.argv[1:] == ['--self-test']:
        self_test()
    elif sys.argv[1:] == ['--run']:
        try:
            run_probe()
        except ProbeError as error:
            # ProbeError is raised only by local fixed assertions, not scanner content.
            print('I03 diagnostic NO-GO: '+str(error)+'; no image approved',file=sys.stderr)
            sys.exit(1)
        except (ValueError, OSError, KeyError, TypeError, subprocess.SubprocessError) as error:
            print('I03 diagnostic NO-GO: '+type(error).__name__+' at last fixed stage; no image approved',file=sys.stderr)
            sys.exit(1)
    else:
        sys.exit('invalid diagnostic mode')

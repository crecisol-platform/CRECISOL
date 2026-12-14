#!/usr/bin/env python3
"""I03 Semgrep laboratory successor; exact upstream core, patched Python manifest."""
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import tomllib
import zipfile
from email.parser import BytesParser
from datetime import datetime, timezone

BRANCH = 'feature/c07-06-i03-semgrep-probe'
REPO = 'crecisol-platform/CRECISOL'
REPO_ID = '1450414592'
SOURCE = 'aa20ece06c260b325a7c0657bd6da380d87b1711'
TREE = '9c595c3c4bd63b06db8a7d5a72baf9b1a51e63a0'
MANIFEST = 'a39069301725e9110d8d621e46eb90da5ac830c0'
BASE = 'docker.io/semgrep/semgrep@sha256:5884bd496a9a72a5f30c6660970c19ee1925b2ef9df24b677ca579e8e2de6b8f'
# Alpine 3.23 has tree-sitter 0.25; the official core needs SONAME 0.26.
# Use one signed stable series throughout, never mix APKs from branches.
ALPINE = 'docker.io/library/alpine@sha256:0f49f331d9212aff11b932863be4eb01cdf962969aa86dab7d1ee21ac6f5f52b'
ALPINE_SERIES = '3.24'
NATIVE_PINS = {'python3':'3.14.11-r0', 'libcrypto3':'3.5.10-r0', 'libssl3':'3.5.10-r0',
               'libdw':'0.195-r0', 'libelf':'0.195-r0', 'tree-sitter':'0.26.7-r0'}
APK_PINS = ' '.join(f'{name}={version}' for name,version in NATIVE_PINS.items())
PINS = {
    'mcp': ('1.30.0', '666edb5009503e1047c9d60346a756f94b261f05cc2625f23d41c728ffc484d0'),
    'wcmatch': ('11.2', '952bab83c75c233836007a69550a3a8753cf06964c1eb3b84ff11ad5bff1c272'),
    'setuptools': ('84.1.0', '5231689c6ac8156cd155cfb98c3fd6fb252c3e7e9bd3d78b64d3c55f132624c9'),
    'wheel': ('0.46.2', '33ae60725d69eaa249bc1982e739943c23b34b58d51f1cb6253453773aca6e65'),
}
REQUIRED = {'semgrep': '1.189.0', **{k:v[0] for k,v in PINS.items() if k!='wheel'}}
DIGEST = re.compile(r'sha256:[0-9a-f]{64}\Z')
CORE_LOOKUP = ("from semgrep.console_scripts.entrypoint import find_semgrep_core_path; from pathlib import Path; import os; "
               "p=Path(find_semgrep_core_path()).resolve(strict=True); "
               "assert p.is_absolute() and p.is_file() and p.name=='semgrep-core' and os.access(p,os.X_OK); "
               "assert p.open('rb').read(4)==bytes.fromhex('7f454c46'); ")
CORE_COPY = CORE_LOOKUP + "import shutil; shutil.copyfile(p,'/tmp/crecisol-core'); os.chmod('/tmp/crecisol-core',0o755)"
CORE_HASH = CORE_LOOKUP + "import hashlib; print(hashlib.file_digest(p.open('rb'),'sha256').hexdigest())"
DOCKERFILE = f'''FROM {BASE} AS upstream
RUN --network=none python3 -c "{CORE_COPY}"
FROM {ALPINE} AS alpine-base
RUN --network=none test "$(cut -d. -f1,2 /etc/alpine-release)" = '{ALPINE_SERIES}' && test "$(apk --print-arch)" = x86_64 && printf '%s\\n' 'https://dl-cdn.alpinelinux.org/alpine/v{ALPINE_SERIES}/main' 'https://dl-cdn.alpinelinux.org/alpine/v{ALPINE_SERIES}/community' > /etc/apk/repositories
FROM alpine-base AS native-inventory
RUN apk add --no-cache binutils python3
COPY --from=upstream /tmp/crecisol-core /tmp/core
COPY probe.py /tmp/probe.py
RUN --network=none LC_ALL=C readelf -dW /tmp/core > /tmp/core-dynamic.txt && python3 -I /tmp/probe.py --native-deps /tmp/core-dynamic.txt /tmp/core-sonames
FROM alpine-base AS runtime
COPY --from=native-inventory /tmp/core-sonames /tmp/core-sonames
RUN set -eu; set --; while IFS= read -r soname; do set -- "$@" "so:$soname"; done < /tmp/core-sonames; test "$#" -gt 0; apk upgrade --no-cache; apk add --no-cache git bash ca-certificates libstdc++ {APK_PINS} "$@"; rm /tmp/core-sonames
COPY --from=upstream /tmp/crecisol-core /usr/local/bin/semgrep-core
RUN --network=none python3 -c "import sys; assert sys.version_info[:2] == (3, 14)" && /usr/local/bin/semgrep-core -version
FROM runtime AS builder
RUN apk add --no-cache py3-pip
WORKDIR /build
COPY source.tar probe.py /build/
RUN --network=none mkdir source wheels pins && tar -xf source.tar -C source && python3 probe.py --patch source/cli/pyproject.toml && python3 probe.py --pins pins.txt
RUN python3 -m pip --isolated download --index-url https://pypi.org/simple --only-binary=:all: --no-deps --require-hashes -r pins.txt -d pins
RUN python3 -m venv --without-pip /build/tools && python3 -m pip --isolated --python /build/tools/bin/python install --index-url https://pypi.org/simple --only-binary=:all: /build/pins/setuptools-*.whl /build/pins/wheel-*.whl
RUN --network=none python3 -m pip --isolated --python /build/tools/bin/python wheel --no-deps --no-build-isolation --wheel-dir /build/wheels /build/source/cli
RUN printf '%s\\n' 'jaraco.context==6.1.0' > constraints.txt && python3 -m pip --isolated wheel --index-url https://pypi.org/simple --only-binary=:all: --constraint constraints.txt --wheel-dir /build/wheels /build/wheels/semgrep-*.whl /build/pins/mcp-*.whl /build/pins/wcmatch-*.whl /build/pins/setuptools-*.whl
RUN --network=none python3 probe.py --lock /build/wheels /build/runtime.lock && python3 -m venv --without-pip /opt/semgrep && python3 -m pip --isolated --python /opt/semgrep/bin/python install --no-index --find-links /build/wheels --require-hashes -r /build/runtime.lock && python3 -m pip --isolated --python /opt/semgrep/bin/python check
FROM runtime
COPY --from=builder /opt/semgrep /opt/semgrep
COPY --from=builder /build/runtime.lock /usr/local/share/crecisol-semgrep.lock
COPY --from=builder /build/source/LICENSE /usr/local/share/crecisol-semgrep-LICENSE
RUN --network=none ln -s semgrep-core /usr/local/bin/osemgrep && test ! -e /usr/bin/git-lfs && test ! -e /usr/bin/ssh
ENV PATH=/opt/semgrep/bin:/usr/local/bin:/usr/bin:/bin SEMGREP_IN_DOCKER=1 SEMGREP_USER_AGENT_APPEND=Docker
LABEL io.crecisol.qa.status="unapproved" org.opencontainers.image.revision="{SOURCE}"
WORKDIR /src
RUN --network=none python -c "import semgrep.commands.mcp; from mcp.server.fastmcp import FastMCP; from semgrep.target_manager import TargetManager; import importlib.metadata as m; assert m.version('mcp') == '1.30.0' and m.version('wcmatch') == '11.2'" && semgrep --version | grep -Fx '1.189.0' && pysemgrep --version | grep -Fx '1.189.0'
CMD ["semgrep", "--help"]
'''


def need(ok, why):
    if not ok:
        raise ValueError(why)


def native_dependencies(text):
    # Read DT_NEEDED entries from the exact extracted upstream ELF, not a guessed
    # library list. Alpine's signed repository resolves each so: capability.
    names=[]
    for line in text.splitlines():
        if '(NEEDED)' not in line:
            continue
        match=re.fullmatch(r'\s*0x[0-9a-fA-F]+\s+\(NEEDED\)\s+Shared library: \[([A-Za-z0-9_+.-]+\.so(?:\.[A-Za-z0-9_+.-]+)*)\]\s*',line)
        need(match is not None,'invalid native dependency name')
        names.append(match[1])
    need(0<len(names)<=128 and len(set(names))==len(names),'empty or ambiguous native dependency inventory')
    need(not any('..' in name or name.startswith(('.', '-')) for name in names),'unsafe native dependency name')
    return sorted(names)


def sha(data):
    return hashlib.sha256(data).hexdigest()


def blob(data):
    return hashlib.sha1(('blob '+str(len(data))+'\0').encode()+data).hexdigest()


def patch_manifest(path, expected=MANIFEST):
    raw=path.read_bytes()
    need(blob(raw)==expected,'upstream manifest identity mismatch')
    before=tomllib.loads(raw.decode()); after=raw
    need(before['project']['name']=='semgrep' and before['project']['version']=='1.189.0','upstream package identity')
    for old,new in ((b'"mcp==1.29.0"',b'"mcp==1.30.0"'),(b'"wcmatch~=8.3"',b'"wcmatch==11.2"')):
        need(after.count(old)==1,'dependency anchor mismatch')
        after=after.replace(old,new)
        deps=before['project']['dependencies']; need(deps.count(old[1:-1].decode())==1,'unexpected dependency list'); deps[deps.index(old[1:-1].decode())]=new[1:-1].decode()
    need(tomllib.loads(after.decode())==before,'unexpected manifest change')
    path.write_bytes(after)


def normalize(name):
    need(re.fullmatch(r'[A-Za-z0-9][A-Za-z0-9_.-]*',name or ''),'invalid wheel package name')
    return re.sub(r'[-_.]+','-',name).lower()


def lock_wheels(directory, output, pins=PINS, required=REQUIRED):
    records={}
    for path in sorted(directory.iterdir()):
        need(path.is_file() and not path.is_symlink() and path.suffix=='.whl','unexpected wheelhouse entry')
        with zipfile.ZipFile(path) as wheel:
            names=[n for n in wheel.namelist() if re.fullmatch(r'[^/]+\.dist-info/METADATA',n)]
            need(len(names)==1,'ambiguous wheel metadata')
            meta=BytesParser().parsebytes(wheel.read(names[0]))
        need(len(meta.get_all('Name',[]))==len(meta.get_all('Version',[]))==1,'invalid wheel identity')
        name=normalize(meta['Name']); version=meta['Version']
        need(re.fullmatch(r'[A-Za-z0-9][A-Za-z0-9.+!_-]*',version or '') and name not in records,'invalid or duplicate wheel version')
        digest=sha(path.read_bytes())
        if name in pins: need((version,digest)==pins[name],'published wheel hash or version mismatch')
        need(name not in ('pip','wheel'),'build-only packaging tool in runtime')
        records[name]=(version,digest)
    need(all(records.get(k,('',''))[0]==v for k,v in required.items()),'required wheel missing or incorrect')
    output.write_text(''.join(f'{k}=={v} --hash=sha256:{h}\n' for k,(v,h) in sorted(records.items())),encoding='ascii')
    return records


def scan_inventory(report, parts, summary):
    rows=report['Results']; seen=set(); versions={}; native_versions={}; findings=[]; n=0; os_targets=0
    need(len(rows)==len(parts)==summary['unverified_targets'],'target count')
    for row,part in zip(rows,parts):
        key=(row['Target'],row['Class'],row['Type'])
        need(key not in seen and row['Class'] in ('os-pkgs','lang-pkgs') and not row.get('ExperimentalModifiedFindings'),'unexpected target'); seen.add(key)
        if row['Class']=='os-pkgs':
            need(row['Type']=='alpine','unexpected operating system'); os_targets+=1
        need(not part['missing'] and not part['unresolved'] and part['packages']==part['versioned_packages']==len(row['Packages']) and len(part['matched'])==len(row.get('Vulnerabilities',[])),'incomplete package evidence')
        n+=part['packages']; findings.extend(part['matched'])
        for pkg in row['Packages']:
            name=pkg['Name']; version=pkg['Version']
            need(name!='git-lfs' and row['Target']!='usr/bin/git-lfs','Git LFS remains in runtime')
            if name in NATIVE_PINS and row['Class']=='os-pkgs':
                need(name not in native_versions,'duplicate required native dependency'); native_versions[name]=version
            if name in REQUIRED and row['Class']=='lang-pkgs':
                need(name not in versions,'duplicate required dependency'); versions[name]=version
    counts={s:sum(x['severity']==s for x in findings) for s in ('UNKNOWN','LOW','MEDIUM','HIGH','CRITICAL')}
    need(n==summary['unverified_package_records'] and len(findings)==summary['unverified_advisory_records'] and counts==summary['unverified_reported_counts'],'report count mismatch')
    need(versions==REQUIRED,'Python package coverage mismatch')
    need(os_targets==1 and native_versions==NATIVE_PINS,'native package coverage or version mismatch')
    return n,counts,findings


def fixtures(folder):
    samples={'a.py':'# I03_CANARY\nx=eval("0")\n','clean.py':'x=1\n','b.ts':'// I03_CANARY\nconst x=eval("0");\n',
             'b.cs':'// I03_CANARY\nclass Fixture(int value) {\n  string Label { get; set; } = """fixture""";\n  void Check(Fixture? other) {\n    other?.Label = "changed";\n#if FIXTURE\n    System.Diagnostics.Process.Start("fixture-one");\n#else\n    System.Diagnostics.Process.Start("fixture-two");\n#endif\n  }\n}\n',
             'nested/selected/ok.py':'# I03_CANARY\nx=1\n','nested/selected/excluded/no.py':'# I03_CANARY\nx=1\n','nested/other.py':'# I03_CANARY\nx=1\n'}
    for p,s in samples.items():
        dest=folder/p; dest.parent.mkdir(parents=True,exist_ok=True); dest.write_text(s)
    def rule(id,langs,pattern,**kw):
        return {'id':id,'languages':langs,'message':'I03 fixture','severity':'WARNING',**kw,**pattern}
    rules=[rule('marker',['generic'],{'pattern-regex':'I03_CANARY'}),rule('python-eval',['python'],{'pattern':'eval(...)'}),rule('js-eval',['typescript'],{'pattern':'eval(...)'}),rule('csharp-process',['csharp'],{'pattern':'System.Diagnostics.Process.Start(...)'}),rule('path-selection',['generic'],{'pattern-regex':'I03_CANARY'},paths={'include':['**/selected/**/*.py'],'exclude':['**/excluded/**']})]
    expected={(p,'marker',1) for p in samples if p!='clean.py'}|{('a.py','python-eval',2),('b.ts','js-eval',2),('b.cs','csharp-process',7),('b.cs','csharp-process',9),('nested/selected/ok.py','path-selection',1)}
    return sorted(samples),{'rules':rules},expected


def scan_result(report, paths, expected):
    need(report['version']=='1.189.0' and report['errors']==[],'SAST version or errors')
    def norm(p): return p.removeprefix('/src/')
    scanned=[norm(p) for p in report['paths']['scanned']]
    need(len(scanned)==len(paths) and set(scanned)==set(paths),'incomplete SAST target coverage')
    found=[(norm(x['path']),x['check_id'],x['start']['line']) for x in report['results']]
    need(len(found)==len(set(found)) and set(found)==expected,'SAST canary or path filtering mismatch')
    return sorted((norm(x['path']),x['check_id'],x['start']['line'],x['start']['col'],x['end']['line'],x['end']['col'],x['extra']['severity']) for x in report['results'])


def run_probe():
    from c07_06_image_trivy_candidate import verify_source, git_env
    from c07_06_image_trivy_probe import trusted, build_args, metadata
    from c07_06_image_transport import environment, command, _run_process, verify_executable
    from c07_06_image_run import image_identity, verify_archive, db_identity, scanner_args, file_sha, SCANNER
    from c07_06_image_report import load
    from c07_06_image_schema import summarize_schema
    from c07_06_image_package_evidence import reconcile_packages
    env=os.environ
    need(env.get('GITHUB_ACTIONS')=='true' and env.get('RUNNER_ENVIRONMENT')=='github-hosted' and env.get('RUNNER_OS')=='Linux' and env.get('GITHUB_REPOSITORY')==REPO and env.get('GITHUB_REPOSITORY_ID')==REPO_ID and env.get('GITHUB_REF')=='refs/heads/'+BRANCH and env.get('GITHUB_EVENT_NAME')=='push' and re.fullmatch('[0-9a-f]{40}',env.get('GITHUB_SHA','')),'unauthorized diagnostic')
    root=Path(__file__).resolve().parents[1]; temp=Path(env['RUNNER_TEMP']).resolve(strict=True)
    need(temp.is_dir() and not temp.is_relative_to(root),'unsafe runner temp'); os.umask(0o077)
    with tempfile.TemporaryDirectory(prefix='crecisol-semgrep-',dir=temp) as tmp:
        work=Path(tmp); cfg=work/'docker-config'; cfg.mkdir(); cache=work/'cache'; cache.mkdir(); context=work/'context'; context.mkdir(); source=work/'upstream'; source.mkdir()
        transport=environment(work,cfg)
        def call(stage,args,timeout=300,output=None,custom_env=None):
            print('I03 Semgrep stage: '+stage,flush=True); trusted(args[0]); result=_run_process(args,work,custom_env or transport,timeout,64*1024**2 if output else 4*1024**2,4*1024**2,output)
            if result.returncode:
                for line in result.stderr.decode('utf-8','replace').splitlines()[-12:]: print('I03 Semgrep detail: '+''.join(c if 32<=ord(c)<127 else '?' for c in line[:280]).replace('::',': :'),flush=True)
            need(result.returncode==0,'failed stage: '+stage); return result.stdout
        def docker(stage,args,timeout=300,output=None):
            verify_executable(); return call(stage,command(cfg,args),timeout,output)
        docker('baseline-pull',['pull','--platform','linux/amd64',BASE]); image_identity(load(docker('baseline-inspect',['image','inspect',BASE]))[0],BASE)
        common=['run','--rm','--pull=never','--platform','linux/amd64','--network','none','--read-only','--cap-drop','ALL','--security-opt','no-new-privileges','--user',f'{os.getuid()}:{os.getgid()}','--tmpfs','/tmp:rw,nosuid,nodev,size=768m','-e','HOME=/tmp','-e','SEMGREP_SETTINGS_FILE=/tmp/settings.yml']
        def core(ref):
            raw=docker('core-hash',[*common,'--entrypoint','python3',ref,'-c',CORE_HASH]).decode('ascii').strip()
            need(re.fullmatch('[0-9a-f]{64}',raw),'invalid official core hash'); return raw
        baseline_core=core(BASE)
        src=work/'fixture'; src.mkdir(); paths,policy,expected=fixtures(src); policy_path=work/'policy.json'; policy_path.write_text(json.dumps(policy))
        def scan(ref, legacy):
            args=[*common,'--pids-limit','256','--memory','4g','--cpus','2','--mount',f'type=bind,source={src},target=/src,readonly','--mount',f'type=bind,source={policy_path},target=/policy.json,readonly','--workdir','/src','--entrypoint','semgrep',ref,*(['--legacy'] if legacy else []),'scan','--metrics=off','--disable-version-check','--disable-nosem','--no-git-ignore','--no-rewrite-rule-ids','--max-target-bytes','0','--jobs','2','--timeout','30','--timeout-threshold','1','--strict','--json','--config','/policy.json',*paths]
            return scan_result(load(docker('legacy-canaries' if legacy else 'default-canaries',args,300)),paths,expected)
        baseline={legacy:scan(BASE,legacy) for legacy in (False,True)}
        print('I03 Semgrep baseline passed both canary sets; core sha256='+baseline_core,flush=True)
        g=git_env(work); call('git-init',['/usr/bin/git','-C',str(source),'init','-q'],custom_env=g)
        call('git-fetch',['/usr/bin/git','-C',str(source),'fetch','--depth=1','--no-tags','https://github.com/semgrep/semgrep.git',SOURCE],600,custom_env=g)
        verify_source(source,work,SOURCE,TREE)
        with (context/'source.tar').open('xb') as out:
            call('source-archive',['/usr/bin/git','-C',str(source),'-c','core.attributesFile=/dev/null','archive','--format=tar',SOURCE,'cli/src','cli/pyproject.toml','cli/setup.py','cli/MANIFEST.in','cli/LICENSE','cli/README.md','README.md','LICENSE'],120,out,g)
        (context/'probe.py').write_bytes(Path(__file__).read_bytes()); (context/'Dockerfile').write_text(DOCKERFILE,encoding='ascii')
        verify_executable(); call('build',build_args(cfg,work),900,custom_env={**transport,'DOCKER_BUILDKIT':'1'})
        iid=(work/'image-id').read_text().strip(); need(DIGEST.fullmatch(iid),'invalid local image ID')
        info=load(docker('candidate-inspect',['image','inspect',iid])); need(len(info)==1,'ambiguous inspect'); i=info[0]
        need(i['Id']==iid and i['Os']=='linux' and i['Architecture']=='amd64' and not i.get('RepoDigests') and i['Config']['Labels']['io.crecisol.qa.status']=='unapproved' and i['Config']['Labels']['org.opencontainers.image.revision']==SOURCE,'local identity mismatch')
        ident={'Id':iid,'Os':'linux','Architecture':'amd64','RepoDigests':[],'RootFS':i['RootFS']}; archive=work/'image.tar'; docker('candidate-save',['image','save','--output',str(archive),iid],600); archive_sha=verify_archive(archive,ident)
        print('I03 Semgrep identity '+json.dumps({'image_id':iid,'archive_sha256':archive_sha,'layers':ident['RootFS']['Layers']},sort_keys=True),flush=True)
        docker('scanner-pull',['pull','--platform','linux/amd64',SCANNER]); scanner=image_identity(load(docker('scanner-inspect',['image','inspect',SCANNER]))[0],SCANNER); docker('db-download',scanner_args(cache)); db=db_identity(cache)
        raw_path=work/'report.json'; start=datetime.now(timezone.utc).isoformat()
        with raw_path.open('xb') as out: docker('image-scan',scanner_args(cache,archive),900,out)
        end=datetime.now(timezone.utc).isoformat(); need(file_sha(archive)==archive_sha and db_identity(cache)==db,'scan inputs changed')
        raw=raw_path.read_bytes(); report=load(raw); receipt={'scanner':SCANNER,'scanner_id':scanner['Id'],'version':'0.77.0','exit_status':0,'reference':iid,'platform':'linux/amd64','artifact_name':'/scan/image.tar','started_at':start,'finished_at':end,'inspect':ident,'database':db,'report_sha256':sha(raw)}
        summary=summarize_schema(report,receipt); print('I03 Semgrep schema '+json.dumps(summary,sort_keys=True),flush=True); metadata(report,receipt,summary)
        need(re.fullmatch(r'3\.24(?:\.[0-9]+)?',report['Metadata']['OS']['Name']),'unexpected Alpine release')
        n,counts,findings=scan_inventory(report,[reconcile_packages(row,k) for k,row in enumerate(report['Results'])],summary)
        print('I03 Semgrep scan '+json.dumps({'image_id':iid,'report_sha256':sha(raw),'database':db,'packages':n,'counts':counts},sort_keys=True),flush=True)
        for finding in findings: print('I03 Semgrep finding '+json.dumps(finding,ensure_ascii=True),flush=True)
        need(not findings,'candidate vulnerabilities')
        need(core(iid)==baseline_core,'Semgrep core differs from official image')
        lock=docker('runtime-lock',[*common,'--entrypoint','cat',iid,'/usr/local/share/crecisol-semgrep.lock']); lines=lock.decode('ascii').splitlines()
        need(lines and all(re.fullmatch(r'[a-z0-9-]+==[A-Za-z0-9.+!_-]+ --hash=sha256:[0-9a-f]{64}',line) for line in lines),'invalid runtime lock receipt')
        print('I03 Semgrep runtime lock sha256='+sha(lock),flush=True)
        for line in lines: print('I03 Semgrep locked '+line,flush=True)
        for legacy in (False,True):
            need(baseline[legacy]==scan(iid,legacy),'baseline/candidate SAST result mismatch')
        print('PASS I03 Semgrep diagnostic: exact official core, zero image findings, equivalent default/legacy canaries; NOT certification',flush=True)


def self_test():
    from copy import deepcopy
    n=0
    def check(x):
        nonlocal n; need(x,'test failure'); n+=1
    def reject(fn):
        nonlocal n
        try: fn()
        except (ValueError,KeyError,OSError): n+=1; return
        raise AssertionError('unsafe input accepted')
    with tempfile.TemporaryDirectory() as d:
        root=Path(d); p=root/'pyproject.toml'; raw=b'[project]\nname="semgrep"\nversion="1.189.0"\ndependencies=["mcp==1.29.0", "wcmatch~=8.3", "requests~=2.22"]\n'; p.write_bytes(raw)
        patch_manifest(p,blob(raw)); check(tomllib.loads(p.read_text())['project']['dependencies']==['mcp==1.30.0','wcmatch==11.2','requests~=2.22']); reject(lambda:patch_manifest(p,blob(raw)))
        p.write_bytes(raw.replace(b'mcp==1.29.0',b'mcp==1.28.0')); reject(lambda:patch_manifest(p,blob(p.read_bytes())))
        w=root/'wheels'; w.mkdir(); out=root/'lock'; wp=w/'mcp-1.30.0-py3-none-any.whl'
        with zipfile.ZipFile(wp,'w') as z: z.writestr('mcp-1.30.0.dist-info/METADATA','Name: mcp\nVersion: 1.30.0\n')
        h=sha(wp.read_bytes()); check(lock_wheels(w,out,{'mcp':('1.30.0',h)},{'mcp':'1.30.0'})['mcp']==('1.30.0',h)); check(out.read_text()==f'mcp==1.30.0 --hash=sha256:{h}\n'); reject(lambda:lock_wheels(w,out,{'mcp':('1.30.0','0'*64)},{'mcp':'1.30.0'})); reject(lambda:lock_wheels(w,out,{}, {'mcp':'1.29.0'})); (w/'duplicate.whl').write_bytes(wp.read_bytes()); reject(lambda:lock_wheels(w,out,{},{})); (w/'duplicate.whl').unlink(); (w/'bad.txt').write_text('x'); reject(lambda:lock_wheels(w,out,{},{}))
        folder=root/'fixture'; folder.mkdir(); paths,policy,expected=fixtures(folder); check(len(paths)==7 and len(policy['rules'])==5)
        report={'version':'1.189.0','errors':[],'paths':{'scanned':paths},'results':[{'path':p,'check_id':r,'start':{'line':l,'col':1},'end':{'line':l,'col':2},'extra':{'severity':'WARNING'}} for p,r,l in expected]}; check(len(scan_result(report,paths,expected))==11)
        for patch in ({'version':'other'},{'errors':[{}]},{'paths':{'scanned':paths[:-1]}},{'results':report['results'][:-1]},{'results':report['results']+[report['results'][0]]}): reject(lambda patch=patch:scan_result({**report,**patch},paths,expected))
        rows=[{'Class':'lang-pkgs','Type':'python-pkg','Target':'Python','Packages':[{'Name':k,'Version':v} for k,v in REQUIRED.items()]},
              {'Class':'os-pkgs','Type':'alpine','Target':'Alpine','Packages':[{'Name':k,'Version':v} for k,v in NATIVE_PINS.items()]}]
        def clean_receipt(items):
            return [{'missing':[],'unresolved':[],'packages':len(row['Packages']),'versioned_packages':len(row['Packages']),'matched':[]} for row in items], {'unverified_targets':len(items),'unverified_package_records':sum(len(row['Packages']) for row in items),'unverified_advisory_records':0,'unverified_reported_counts':dict.fromkeys(('UNKNOWN','LOW','MEDIUM','HIGH','CRITICAL'),0)}
        def inventory(items):
            parts,summary=clean_receipt(items); return scan_inventory({'Results':items},parts,summary)
        parts,summary=clean_receipt(rows); check(inventory(rows)[0]==len(REQUIRED)+len(NATIVE_PINS)); bad=deepcopy(rows); bad[0]['Packages'][0]['Version']='0'; reject(lambda:inventory(bad)); reject(lambda:scan_inventory({'Results':rows},[{**parts[0],'missing':[{}]},parts[1]],summary)); reject(lambda:scan_inventory({'Results':rows},parts,{**summary,'unverified_package_records':0}))
        reject(lambda:inventory(rows[:1])); reject(lambda:inventory(rows[1:])); bad=deepcopy(rows); bad[1]['Packages'][-1]['Version']='0.25.10-r0'; reject(lambda:inventory(bad))
        bad=deepcopy(rows); bad[1]['Packages'].pop(); reject(lambda:inventory(bad)); bad=deepcopy(rows); bad[1]['Packages'].append(bad[1]['Packages'][0].copy()); reject(lambda:inventory(bad))
        bad=deepcopy(rows); bad.append({**deepcopy(rows[1]),'Target':'Other OS'}); reject(lambda:inventory(bad))
        # Real subprocesses use the same official lookup expression with a synthetic package.
        pkg=root/'semgrep'/'console_scripts'; pkg.mkdir(parents=True); (pkg/'__init__.py').write_text(''); (pkg.parent/'__init__.py').write_text('')
        engine=root/'semgrep-core'; engine.write_bytes(bytes.fromhex('7f454c46')+b'fixture'); engine.chmod(0o755)
        (pkg/'entrypoint.py').write_text('def find_semgrep_core_path(): return '+repr(str(engine))+'\n')
        env={**os.environ,'PYTHONPATH':str(root)}
        r=subprocess.run([sys.executable,'-c',CORE_HASH],env=env,capture_output=True,check=True,text=True); check(r.stdout.strip()==sha(engine.read_bytes()))
        engine.write_bytes(b'not elf'); r=subprocess.run([sys.executable,'-c',CORE_HASH],env=env,capture_output=True); check(r.returncode!=0)
        engine.write_bytes(bytes.fromhex('7f454c46')); engine.chmod(0o600); r=subprocess.run([sys.executable,'-c',CORE_HASH],env=env,capture_output=True); check(r.returncode!=0)
        # Actual host ELF, parsed from readelf output; Alpine package resolution is CI-only.
        real=subprocess.run(['/usr/bin/readelf','-dW',sys.executable],capture_output=True,text=True,check=True,env={**os.environ,'LC_ALL':'C'}).stdout if Path('/usr/bin/readelf').is_file() else None
        if real is not None: check(bool(native_dependencies(real)))
        sample=' 0x0000000000000001 (NEEDED) Shared library: [libdw.so.1]\n 0x0000000000000001 (NEEDED) Shared library: [libelf.so.1]\n'
        check(native_dependencies(sample)==['libdw.so.1','libelf.so.1'])
        for bad in ('',sample+sample,sample.replace('libdw.so.1','../libdw.so.1'),sample.replace('libdw.so.1','-bad.so'),sample.replace('libdw.so.1','libdw.so.1;id'),sample.replace('libdw.so.1','libdw.so..1')):
            reject(lambda bad=bad:native_dependencies(bad))
        check('so:$soname' in DOCKERFILE and APK_PINS in DOCKERFILE and 'tree-sitter=0.26.7-r0' in APK_PINS)
        check(DOCKERFILE.count(f'FROM {ALPINE} AS alpine-base')==1 and DOCKERFILE.count('FROM alpine-base AS ')==2)
        check('v3.24/main' in DOCKERFILE and 'v3.24/community' in DOCKERFILE and 'v3.23/' not in DOCKERFILE and '--allow-untrusted' not in DOCKERFILE)
        check(DOCKERFILE.index('/usr/local/bin/semgrep-core -version')<DOCKERFILE.index('FROM runtime AS builder'))
        check(DOCKERFILE.count('COPY --from=upstream /tmp/crecisol-core /usr/local/bin/semgrep-core')==1)
        for line in DOCKERFILE.splitlines():
            if line.startswith('RUN '): subprocess.run(['/bin/sh','-n'],input=line.removeprefix('RUN ').removeprefix('--network=none ').encode(),check=True); n+=1
    print(f'PASS Semgrep candidate: {n} local controls; no image build or real scan')


if __name__=='__main__':
    args=sys.argv[1:]
    if args==['--self-test']: self_test()
    elif len(args)==3 and args[0]=='--native-deps':
        Path(args[2]).write_text(''.join(name+'\n' for name in native_dependencies(Path(args[1]).read_text(encoding='ascii'))),encoding='ascii')
    elif len(args)==2 and args[0]=='--patch': patch_manifest(Path(args[1]))
    elif len(args)==2 and args[0]=='--pins': Path(args[1]).write_text(''.join(f'{k}=={v} --hash=sha256:{h}\n' for k,(v,h) in PINS.items()))
    elif len(args)==3 and args[0]=='--lock': lock_wheels(Path(args[1]),Path(args[2]))
    elif args==['--run']: run_probe()
    else: sys.exit('invalid diagnostic mode')

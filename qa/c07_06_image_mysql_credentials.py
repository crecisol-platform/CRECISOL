#!/usr/bin/env python3
"""I03: prove an isolated MySQL root-password-file migration on disposable CI.

No fixture is migrated by this proof. No image is approved by it. The only
credential is generated for a new container and is never emitted or put in argv.
"""
from pathlib import Path
import json
import os
import re
import secrets
import stat
import subprocess
import sys
import tempfile
import time

SOCKET = 'unix:///var/run/docker.sock'
MOUNT = '/run/crecisol-qa-credentials'
LABEL = 'io.crecisol.qa.credential-proof'
MYSQL_REFS = frozenset((
    'docker.io/library/mysql@sha256:a81d043930e51745522bd5c430961cf8286f0a23f0a9a2a6e0108f7ea71b0902',
    'docker.io/library/mysql@sha256:d749cff259216c79bc22f77d1f1cbbe8a4673cfa22d9ad810fa4119b03e183e1',
))
HEX = re.compile(r'[0-9a-f]{64}\Z')
NONCE = re.compile(r'[0-9a-f]{24}\Z')
PATH = re.compile(r'/[A-Za-z0-9_./-]+\Z')


def need(ok, reason):
    if not ok:
        raise ValueError('I03 MySQL credential proof: ' + reason)


def private_file(path, data):
    flags = os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW
    fd = os.open(path, flags, 0o600)
    with os.fdopen(fd, 'wb') as stream:
        stream.write(data)


def credentials(directory):
    directory.mkdir(mode=0o700)
    need(directory.resolve() == directory and PATH.fullmatch(str(directory)) is not None,
         'unsafe credential directory')
    need(stat.S_IMODE(directory.stat().st_mode) == 0o700, 'credential directory permissions')
    secret = secrets.token_hex(32).encode('ascii')
    private_file(directory/'password', secret + b'\n')
    private_file(directory/'client.cnf', b'[client]\nuser=root\npassword=' + secret + b'\n')
    for name in ('password', 'client.cnf'):
        info = (directory/name).lstat()
        need(stat.S_ISREG(info.st_mode) and stat.S_IMODE(info.st_mode) == 0o600 and
             info.st_uid == os.getuid(), 'credential file permissions')


def launch_args(reference, nonce, directory, cidfile):
    need(reference in MYSQL_REFS and isinstance(nonce, str) and NONCE.fullmatch(nonce), 'unapproved image or identity')
    for path in (directory, cidfile):
        need(path.is_absolute() and path.resolve() == path and PATH.fullmatch(str(path)) is not None,
             'unsafe mount or container identity path')
    return ['run', '--pull', 'never', '--platform', 'linux/amd64', '--rm', '-d',
            '--network', 'none', '--pids-limit', '512', '--memory', '2g', '--name', 'crecisol-i03-root-' + nonce,
            '--label', LABEL + '=' + nonce, '--cidfile', str(cidfile),
            '--mount', 'type=bind,source=' + str(directory) + ',target=' + MOUNT + ',readonly',
            '-e', 'MYSQL_ROOT_HOST=localhost', '-e', 'MYSQL_ROOT_PASSWORD_FILE=' + MOUNT + '/password',
            reference]


def query_args(container, sql, authenticated=True):
    need(isinstance(container, str) and HEX.fullmatch(container), 'unsafe container identity')
    need(sql in ('SELECT 1', "SELECT Host FROM mysql.user WHERE User='root' ORDER BY Host"), 'unapproved query')
    auth = ['--defaults-file=' + MOUNT + '/client.cnf', '--no-login-paths'] if authenticated else ['--no-defaults', '--no-login-paths', '--skip-password']
    return ['exec', '--user', '0:0', container, 'mysql', *auth, '--protocol=socket',
            '-uroot', '--connect-timeout=5', '--batch', '--skip-column-names', '-e', sql]


def inspect_identity(info, nonce, container, image_id, directory):
    need(info['Id'] == container and info['Image'] == image_id and
         info['Name'] == '/crecisol-i03-root-' + nonce, 'container identity drift')
    config, host = info['Config'], info['HostConfig']
    need(config['Labels'].get(LABEL) == nonce, 'container label drift')
    env = config['Env']
    need(isinstance(env, list) and all(isinstance(e, str) and '=' in e for e in env), 'invalid environment inventory')
    pairs = [e.split('=', 1) for e in env]
    values = dict(pairs)
    need(len(values) == len(pairs) and values.get('MYSQL_ROOT_HOST') == 'localhost' and
         values.get('MYSQL_ROOT_PASSWORD_FILE') == MOUNT + '/password' and
         not any(k in values for k in ('MYSQL_ROOT_PASSWORD', 'MYSQL_ALLOW_EMPTY_PASSWORD', 'MYSQL_RANDOM_ROOT_PASSWORD')),
         'insecure root configuration')
    need(host['NetworkMode'] == 'none' and host['Privileged'] is False and
         host['PublishAllPorts'] is False and not host.get('PortBindings') and
         host['PidsLimit'] == 512 and host['Memory'] == 2*1024**3, 'network, privilege or resource drift')
    mounts = info['Mounts']
    secret = [m for m in mounts if m.get('Destination') == MOUNT]
    need(len(secret) == 1 and secret[0]['Type'] == 'bind' and secret[0]['Source'] == str(directory) and
         secret[0]['RW'] is False and [m for m in mounts if m.get('Type') == 'bind'] == secret,
         'credential mount drift')
    return True


def execute(config, work, args, timeout=30):
    # Docker endpoint and configuration are fixed; do not inherit service tokens.
    env = {k:v for k,v in os.environ.items() if k in ('PATH', 'HOME', 'TMPDIR', 'LANG', 'LC_ALL')}
    result = subprocess.run(['docker', '--host', SOCKET, '--config', str(config), *args],
                            cwd=work, env=env, stdin=subprocess.DEVNULL,
                            capture_output=True, timeout=timeout, check=False)
    need(len(result.stdout) <= 4*1024**2 and len(result.stderr) <= 4*1024**2, 'Docker response limit')
    return result


def success(result, reason):
    need(result.returncode == 0, reason)
    return result.stdout


def json_one(result):
    data = json.loads(success(result, 'container inspect failed'))
    need(isinstance(data, list) and len(data) == 1 and isinstance(data[0], dict), 'ambiguous container identity')
    return data[0]


def cleanup(docker, nonce, cidfile):
    name = 'crecisol-i03-root-' + nonce
    # Resolve by the unique label, never delete a container based only on a name.
    rows = success(docker(['ps', '-aq', '--no-trunc', '--filter', 'label=' + LABEL + '=' + nonce]), 'cleanup inventory failed').decode('ascii').splitlines()
    need(len(rows) <= 1 and all(HEX.fullmatch(c) for c in rows), 'cleanup identity ambiguity')
    if rows:
        container = rows[0]
        if cidfile.exists():
            need(cidfile.read_text(encoding='ascii').strip() == container, 'cleanup cid mismatch')
        info = json_one(docker(['container', 'inspect', container]))
        need(info['Id'] == container and info['Name'] == '/' + name and info['Config']['Labels'].get(LABEL) == nonce,
             'cleanup ownership mismatch')
        success(docker(['rm', '-f', '-v', container]), 'container cleanup failed')
    final = success(docker(['ps', '-aq', '--no-trunc', '--filter', 'label=' + LABEL + '=' + nonce]), 'cleanup confirmation failed')
    need(not final.strip(), 'container remains after cleanup')


def authorized(env):
    return (env.get('GITHUB_ACTIONS') == 'true' and env.get('RUNNER_OS') == 'Linux' and
            env.get('RUNNER_ENVIRONMENT') == 'github-hosted' and
            env.get('GITHUB_REPOSITORY') == 'crecisol-platform/CRECISOL' and
            ((env.get('GITHUB_EVENT_NAME') == 'pull_request' and env.get('GITHUB_BASE_REF') == 'dev') or
             (env.get('GITHUB_EVENT_NAME') == 'push' and env.get('GITHUB_REF') == 'refs/heads/dev')))


def prove(work, config, reference, image_id):
    need(authorized(os.environ), 'only authorized disposable CI')
    need(reference in MYSQL_REFS and isinstance(image_id, str) and image_id.startswith('sha256:') and HEX.fullmatch(image_id[7:]), 'unapproved image identity')
    nonce = secrets.token_hex(12)
    with tempfile.TemporaryDirectory(prefix='mysql-root-proof-', dir=work) as tmp:
        folder = Path(tmp).resolve()
        directory, cidfile = folder/'credentials', folder/'cid'
        credentials(directory)
        docker = lambda args, timeout=30: execute(config, work, args, timeout)
        try:
            result = docker(launch_args(reference, nonce, directory, cidfile), 90)
            container = success(result, 'credential fixture launch failed').decode('ascii').strip()
            need(HEX.fullmatch(container) and cidfile.read_text(encoding='ascii').strip() == container, 'launch identity mismatch')
            inspect_identity(json_one(docker(['container', 'inspect', container])), nonce, container, image_id, directory)
            deadline = time.monotonic() + 180
            while True:
                need(time.monotonic() < deadline, 'MySQL readiness timeout')
                # PID1 must be the final server, not the temporary bootstrap.
                pid = docker(['exec', '--user', '0:0', container, 'cat', '/proc/1/comm'], 10)
                if pid.returncode == 0 and pid.stdout.strip() == b'mysqld':
                    ready = docker(query_args(container, 'SELECT 1'), 10)
                    if ready.returncode == 0 and ready.stdout.strip() == b'1':
                        break
                time.sleep(2)
            host = success(docker(query_args(container, "SELECT Host FROM mysql.user WHERE User='root' ORDER BY Host")), 'root host query failed')
            need(host.strip() == b'localhost', 'root is not localhost-only')
            denied = docker(query_args(container, 'SELECT 1', False), 10)
            need(denied.returncode != 0 and b'ERROR 1045 (28000)' in denied.stderr, 'empty root password not demonstrably denied')
            need(success(docker(query_args(container, 'SELECT 1')), 'authenticated recheck failed').strip() == b'1', 'authenticated recheck mismatch')
        finally:
            cleanup(docker, nonce, cidfile)
    return {'reference':reference, 'image_id':image_id, 'network':'none', 'root_host':'localhost',
            'password_file_authenticated':True, 'empty_password_denied':True, 'cleanup_verified':True,
            'fixture_migration_authorized':False, 'image_approved':False}


def self_test():
    from copy import deepcopy
    from types import SimpleNamespace
    count = 0
    def check(ok):
        nonlocal count
        if not ok: raise AssertionError('credential self-test failed')
        count += 1
    def reject(fn):
        try: fn()
        except (ValueError, OSError): check(True); return
        raise AssertionError('unsafe credential plan accepted')
    ref = sorted(MYSQL_REFS)[0]
    nonce, container, image_id = 'a'*24, 'b'*64, 'sha256:'+'c'*64
    with tempfile.TemporaryDirectory(prefix='crecisol-root-test-') as tmp:
        root = Path(tmp).resolve()
        first, second, cid = root/'first', root/'second', root/'cid'
        credentials(first); credentials(second)
        password = (first/'password').read_bytes().strip()
        check(len(password)==64 and HEX.fullmatch(password.decode('ascii')) is not None)
        check(password != (second/'password').read_bytes().strip())
        check((first/'client.cnf').read_bytes() == b'[client]\nuser=root\npassword='+password+b'\n')
        check(stat.S_IMODE(first.stat().st_mode)==0o700)
        check(all(stat.S_IMODE((first/name).stat().st_mode)==0o600 for name in ('password','client.cnf')))
        reject(lambda:credentials(first))
        args = launch_args(ref, nonce, first, cid)
        check(args[args.index('--pull')+1]=='never' and args[args.index('--network')+1]=='none')
        check(args[args.index('--platform')+1]=='linux/amd64' and args[-1]==ref)
        check('MYSQL_ROOT_HOST=localhost' in args and 'MYSQL_ROOT_PASSWORD_FILE='+MOUNT+'/password' in args)
        check(password.decode('ascii') not in json.dumps(args))
        check(args[args.index('--mount')+1].endswith(',readonly'))
        reject(lambda:launch_args('mysql:8.4',nonce,first,cid))
        reject(lambda:launch_args(ref,'bad;name',first,cid))
        reject(lambda:launch_args(ref,nonce,root/'bad,source',cid))
        yes = query_args(container,'SELECT 1'); no = query_args(container,'SELECT 1',False)
        check(yes[yes.index('mysql')+1]=='--defaults-file='+MOUNT+'/client.cnf')
        check(no[no.index('mysql')+1]=='--no-defaults' and '--skip-password' in no)
        check(password.decode('ascii') not in json.dumps([yes,no]))
        reject(lambda:query_args('bad','SELECT 1'))
        reject(lambda:query_args(container,'DROP DATABASE fixture'))
        info = {'Id':container,'Image':image_id,'Name':'/crecisol-i03-root-'+nonce,
                'Config':{'Labels':{LABEL:nonce},'Env':['MYSQL_ROOT_HOST=localhost','MYSQL_ROOT_PASSWORD_FILE='+MOUNT+'/password']},
                'HostConfig':{'NetworkMode':'none','Privileged':False,'PublishAllPorts':False,'PortBindings':{},'PidsLimit':512,'Memory':2*1024**3},
                'Mounts':[{'Destination':MOUNT,'Type':'bind','Source':str(first),'RW':False}]}
        check(inspect_identity(info,nonce,container,image_id,first))
        for change in (lambda x:x.update(Image='bad'), lambda x:x['Config']['Labels'].update({LABEL:'bad'}),
                       lambda x:x['Config']['Env'].append('MYSQL_ROOT_PASSWORD=fixture'),
                       lambda x:x['Config']['Env'].append('MYSQL_ALLOW_EMPTY_PASSWORD=yes'),
                       lambda x:x['Config']['Env'].append('MYSQL_ROOT_HOST=%'),
                       lambda x:x['HostConfig'].update(NetworkMode='host'),
                       lambda x:x['HostConfig'].update(Privileged=True),
                       lambda x:x['HostConfig'].update(PublishAllPorts=True),
                       lambda x:x['HostConfig'].update(PidsLimit=0),
                       lambda x:x['HostConfig'].update(Memory=0),
                       lambda x:x['Mounts'][0].update(RW=True),
                       lambda x:x['Mounts'].append({'Type':'bind','Source':'/other'})):
            altered=deepcopy(info); change(altered); reject(lambda:inspect_identity(altered,nonce,container,image_id,first))
        cid.write_text(container,encoding='ascii')
        def response(data=b'',status=0): return SimpleNamespace(stdout=data,stderr=b'',returncode=status)
        calls=[]
        def fake(args):
            calls.append(args)
            if args[0]=='ps': return response((container+'\n').encode() if len(calls)==1 else b'')
            if args[0]=='container': return response(json.dumps([info]).encode())
            if args[0]=='rm': return response()
            raise AssertionError('unexpected cleanup command')
        cleanup(fake,nonce,cid)
        check(calls[2]==['rm','-f','-v',container] and len(calls)==4)
        calls.clear(); cid.write_text('d'*64,encoding='ascii')
        reject(lambda:cleanup(fake,nonce,cid)); check(all(c[0]!='rm' for c in calls))
        reject(lambda:cleanup(lambda _:response(b'private',1),nonce,cid))
        from unittest.mock import patch
        env={'GITHUB_ACTIONS':'true','RUNNER_OS':'Linux','RUNNER_ENVIRONMENT':'github-hosted',
             'GITHUB_REPOSITORY':'crecisol-platform/CRECISOL','GITHUB_EVENT_NAME':'pull_request','GITHUB_BASE_REF':'dev'}
        check(authorized(env))
        check(authorized({**env,'GITHUB_EVENT_NAME':'push','GITHUB_REF':'refs/heads/dev'}))
        for patch_env in ({'GITHUB_REPOSITORY':'other/repo'},{'RUNNER_ENVIRONMENT':'self-hosted'},
                          {'GITHUB_BASE_REF':'main'},{'GITHUB_EVENT_NAME':'workflow_dispatch'}):
            check(not authorized({**env,**patch_env}))
        state = {}
        def fake_execute(config,work,args,timeout):
            cmd=args[0]
            if cmd=='run':
                identity=args[args.index('--label')+1].split('=',1)[1]
                cid_path=Path(args[args.index('--cidfile')+1]);cid_path.write_text(container,encoding='ascii')
                source=args[args.index('--mount')+1].split(',')[1].split('=',1)[1]
                state.update(active=True,nonce=identity,info=deepcopy(info))
                state['info']['Config']['Labels'][LABEL]=identity
                state['info']['Name']='/crecisol-i03-root-'+identity
                state['info']['Mounts'][0]['Source']=source
                if state.get('wrong_image'): state['info']['Image']='sha256:'+'f'*64
                return response(container.encode()+b'\n')
            if cmd=='container': return response(json.dumps([state['info']]).encode())
            if cmd=='ps': return response(container.encode()+b'\n' if state.get('active') else b'')
            if cmd=='rm': state['active']=False;return response()
            if cmd=='exec':
                if 'cat' in args: return response(b'mysqld\n')
                if '--skip-password' in args:
                    return response(b'1\n') if state.get('accept_empty') else SimpleNamespace(stdout=b'',stderr=b'ERROR 1045 (28000)',returncode=1)
                if args[-1].startswith('SELECT Host'): return response(b'localhost\n')
                return response(b'1\n')
            raise AssertionError('unexpected fixture command')
        with patch.dict(os.environ,env,clear=True), patch(__name__+'.execute',side_effect=fake_execute):
            proof=prove(root,root,ref,image_id)
            check(proof['empty_password_denied'] and proof['cleanup_verified'] and not proof['image_approved'])
            check(not state['active'])
            state['accept_empty']=True
            reject(lambda:prove(root,root,ref,image_id)); check(not state['active'])
            state['accept_empty']=False; state['wrong_image']=True
            reject(lambda:prove(root,root,ref,image_id)); check(not state['active'])
    print(f'PASS C07-06 I03 MySQL credential proof preflight: {count} controls; no Docker executed')


if __name__ == '__main__':
    if sys.argv[1:] != ['--self-test']:
        sys.exit(2)
    self_test()

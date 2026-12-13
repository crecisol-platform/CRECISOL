#!/usr/bin/env python3
"""Bound Docker CLI transport for disposable, authorized CRECISOL image audits."""
import os
from pathlib import Path
import re
import selectors
import stat
import subprocess
import sys
import tempfile
import time

DOCKER = Path('/usr/bin/docker')
SOCKET = 'unix:///var/run/docker.sock'
METADATA_LIMIT = 4 * 1024**2
REPORT_LIMIT = 64 * 1024**2
CHUNK = 65536
PATH = re.compile(r'/[A-Za-z0-9_./-]+\Z')
OPERATIONS = frozenset((('pull',), ('run',), ('exec',), ('ps',), ('rm',),
                        ('image', 'inspect'), ('image', 'save'), ('container', 'inspect')))


def need(ok, reason):
    if not ok:
        raise ValueError('I03 transport: ' + reason)


def authorized(env):
    return (env.get('GITHUB_ACTIONS') == 'true' and env.get('RUNNER_OS') == 'Linux' and
            env.get('RUNNER_ENVIRONMENT') == 'github-hosted' and
            env.get('GITHUB_REPOSITORY') == 'crecisol-platform/CRECISOL' and
            ((env.get('GITHUB_EVENT_NAME') == 'pull_request' and env.get('GITHUB_BASE_REF') == 'dev') or
             (env.get('GITHUB_EVENT_NAME') == 'push' and env.get('GITHUB_REF') == 'refs/heads/dev')))


def private_directory(path):
    need(isinstance(path, Path) and path.is_absolute() and path.resolve(strict=True) == path and
         PATH.fullmatch(str(path)) is not None, 'noncanonical work path')
    info = path.lstat()
    need(stat.S_ISDIR(info.st_mode) and info.st_uid == os.getuid() and
         stat.S_IMODE(info.st_mode) == 0o700, 'unsafe private directory')


def environment(work, config):
    private_directory(work)
    need(config == work/'docker-config', 'unexpected configuration path')
    private_directory(config)
    # No host home, tokens, proxy settings, Docker contexts or inherited PATH.
    return {'PATH':'/usr/bin:/bin', 'HOME':str(work), 'TMPDIR':str(work),
            'LANG':'C', 'LC_ALL':'C'}


def command(config, args):
    need(isinstance(args, (list, tuple)) and 1 <= len(args) <= 256 and
         all(type(a) is str and len(a) <= 8192 and '\0' not in a for a in args),
         'invalid Docker arguments')
    operation = tuple(args[:2]) if args[0] in ('image', 'container') else tuple(args[:1])
    need(operation in OPERATIONS, 'unapproved Docker operation')
    need(len(args) > len(operation), 'missing operation arguments')
    empty = [i for i, arg in enumerate(args) if arg == '']
    need(not empty or (operation == ('run',) and len(empty) == 1 and empty[0] > 0 and
                       args[empty[0]-1] == '--ignorefile'), 'unexpected empty argument')
    return [str(DOCKER), '--host', SOCKET, '--config', str(config), *args]


def verify_executable():
    info = DOCKER.lstat()
    need(DOCKER.resolve(strict=True) == DOCKER and stat.S_ISREG(info.st_mode) and
         info.st_uid == 0 and not info.st_mode & 0o022 and os.access(DOCKER, os.X_OK),
         'untrusted Docker executable')


def _run_process(argv, cwd, env, timeout, stdout_limit, stderr_limit, output=None):
    """Stream bounded output; on failure stop the client and reap it."""
    need(type(timeout) is int and 1 <= timeout <= 900, 'invalid timeout')
    need(type(stdout_limit) is int and 0 < stdout_limit <= REPORT_LIMIT and
         type(stderr_limit) is int and 0 < stderr_limit <= METADATA_LIMIT, 'invalid output bound')
    if output is not None:
        info = os.fstat(output.fileno())
        need(stat.S_ISREG(info.st_mode) and info.st_uid == os.getuid() and
             stat.S_IMODE(info.st_mode) == 0o600 and info.st_size == 0 and output.tell() == 0,
             'unsafe report output')
    deadline = time.monotonic() + timeout
    streams = {0:bytearray(), 1:bytearray()}
    counts = [0, 0]
    limits = [stdout_limit, stderr_limit]

    def remaining():
        value = deadline - time.monotonic()
        need(value > 0, 'client timeout')
        return value

    with subprocess.Popen(argv, cwd=cwd, env=env, stdin=subprocess.DEVNULL,
                          stdout=subprocess.PIPE, stderr=subprocess.PIPE, close_fds=True) as process:
        try:
            with selectors.DefaultSelector() as selector:
                selector.register(process.stdout, selectors.EVENT_READ, 0)
                selector.register(process.stderr, selectors.EVENT_READ, 1)
                while selector.get_map():
                    events = selector.select(remaining())
                    need(bool(events), 'client timeout')
                    for key, _ in events:
                        data = os.read(key.fileobj.fileno(), CHUNK)
                        if not data:
                            selector.unregister(key.fileobj)
                            continue
                        index = key.data
                        counts[index] += len(data)
                        need(counts[index] <= limits[index], 'client output limit')
                        if index == 0 and output is not None:
                            need(output.write(data) == len(data), 'short report write')
                        else:
                            streams[index].extend(data)
            try:
                status = process.wait(timeout=remaining())
            except subprocess.TimeoutExpired:
                raise ValueError('I03 transport: client timeout') from None
            if output is not None:
                output.flush()
            return subprocess.CompletedProcess(argv, status, bytes(streams[0]), bytes(streams[1]))
        finally:
            if process.poll() is None:
                process.kill()
                process.wait(timeout=10)


def execute(config, work, args, timeout=30, output=None):
    need(authorized(os.environ), 'only authorized disposable CI')
    env = environment(work, config)
    argv = command(config, args)
    verify_executable()
    return _run_process(argv, work, env, timeout,
                        REPORT_LIMIT if output is not None else METADATA_LIMIT,
                        METADATA_LIMIT, output)


def self_test():
    from unittest.mock import patch
    count = 0

    def check(ok):
        nonlocal count
        need(ok, 'self-test failed')
        count += 1

    def reject(fn, exceptions=(ValueError, OSError)):
        try:
            fn()
        except exceptions:
            check(True)
            return
        raise AssertionError('unsafe transport input accepted')

    context = {'GITHUB_ACTIONS':'true', 'RUNNER_OS':'Linux', 'RUNNER_ENVIRONMENT':'github-hosted',
               'GITHUB_REPOSITORY':'crecisol-platform/CRECISOL', 'GITHUB_EVENT_NAME':'pull_request',
               'GITHUB_BASE_REF':'dev'}
    check(authorized(context))
    check(authorized({**context, 'GITHUB_EVENT_NAME':'push', 'GITHUB_REF':'refs/heads/dev'}))
    for patch_values in ({'GITHUB_ACTIONS':'false'}, {'RUNNER_ENVIRONMENT':'self-hosted'},
                         {'RUNNER_OS':'Windows'}, {'GITHUB_REPOSITORY':'other/repo'},
                         {'GITHUB_BASE_REF':'main'}, {'GITHUB_EVENT_NAME':'workflow_dispatch'}):
        check(not authorized({**context, **patch_values}))
    with tempfile.TemporaryDirectory(prefix='crecisol-transport-') as temp:
        work = Path(temp).resolve()
        config = work/'docker-config'
        config.mkdir(mode=0o700)
        env = environment(work, config)
        check(set(env) == {'PATH','HOME','TMPDIR','LANG','LC_ALL'})
        check(env['PATH'] == '/usr/bin:/bin' and env['HOME'] == env['TMPDIR'] == str(work))
        with patch.dict(os.environ, {**context, 'PATH':'/foreign', 'HOME':'/foreign',
                                    'GITHUB_TOKEN':'synthetic', 'DOCKER_CONTEXT':'foreign',
                                    'HTTP_PROXY':'http://fixture.invalid', 'LD_PRELOAD':'foreign'}, clear=True):
            check(environment(work, config) == env)
            with patch(__name__+'.verify_executable') as verify, patch(__name__+'._run_process') as run:
                execute(config, work, ['image','inspect','fixture'])
                check(verify.call_count == 1 and run.call_count == 1)
                call = run.call_args.args
                check(call[0] == ['/usr/bin/docker','--host',SOCKET,'--config',str(config),'image','inspect','fixture'])
                check(call[1:6] == (work,env,30,METADATA_LIMIT,METADATA_LIMIT))
        with patch.dict(os.environ, {}, clear=True):
            reject(lambda: execute(config, work, ['image','inspect','fixture']))
        for args in ([], ['system','prune'], ['--host','foreign'], ['image','rm','fixture'],
                     ['container','run','fixture'], ['exec'], ['run','\0'], ['pull',1], ['pull','x'*8193]):
            reject(lambda args=args: command(config,args))
        check(command(config,['run','fixture','--ignorefile',''])[-1] == '')
        reject(lambda: command(config,['pull','']))
        reject(lambda: command(config,['run','fixture','--other','']))
        reject(lambda: command(config,['run','fixture','--ignorefile','','--ignorefile','']))
        check(command(config,['run','fixture'])[0] == str(DOCKER))
        reject(lambda: environment(work,work))
        config.chmod(0o755)
        reject(lambda: environment(work,config))
        config.chmod(0o700)
        foreign = work/'other'
        foreign.mkdir(mode=0o700)
        config.rmdir()
        config.symlink_to(foreign, target_is_directory=True)
        reject(lambda: environment(work,config))
        config.unlink()
        config.mkdir(mode=0o700)

        # Real local child I/O; no Docker, no image code, no network.
        def child(code, timeout=5, a=1024, b=1024, output=None):
            return _run_process([sys.executable,'-I','-c',code],work,env,timeout,a,b,output)
        result = child("import sys;sys.stdout.buffer.write(b'out');sys.stderr.buffer.write(b'err');sys.exit(7)")
        check((result.returncode,result.stdout,result.stderr) == (7,b'out',b'err'))
        result = child("import os;os.write(1,b'x'*1024);os.write(2,b'y'*1024)")
        check(len(result.stdout) == len(result.stderr) == 1024)
        reject(lambda: child("import os;os.write(1,b'x'*1025)"))
        reject(lambda: child("import os;os.write(2,b'y'*1025)"))
        reject(lambda: child("import time;time.sleep(3)",timeout=1))
        reject(lambda: child("import os,time;os.close(1);os.close(2);time.sleep(3)",timeout=1))
        reject(lambda: child('pass',timeout=True))
        reject(lambda: child('pass',a=REPORT_LIMIT+1))
        reject(lambda: child('pass',b=METADATA_LIMIT+1))
        report = work/'report.json'
        with os.fdopen(os.open(report,os.O_WRONLY|os.O_CREAT|os.O_EXCL,0o600),'wb') as out:
            result = child("import os;os.write(1,b'payload')",output=out)
            check(result.stdout == b'' and result.returncode == 0)
        check(report.read_bytes() == b'payload')
        with report.open('ab') as out:
            reject(lambda: child('pass',output=out))
        report.unlink()
        with os.fdopen(os.open(report,os.O_WRONLY|os.O_CREAT|os.O_EXCL,0o600),'wb') as out:
            reject(lambda: child("import os;os.write(1,b'x'*1025)",output=out))
        check(report.stat().st_size <= 1024)
        report.chmod(0o644)
        with report.open('wb') as out:
            reject(lambda: child('pass',output=out))
    print(f'PASS C07-06 I03 bounded transport: {count} controls; real local child I/O, no Docker')


if __name__ == '__main__':
    need(sys.argv[1:] == ['--self-test'], 'only self-test is a CLI mode')
    self_test()

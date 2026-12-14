#!/usr/bin/env python3
"""Prepare a lab-only MySQL 8.4 successor; no network, build or approval here."""
import os
from pathlib import Path
import re
import stat
import subprocess
import sys
import tempfile

MYSQL = 'docker.io/library/mysql@sha256:d749cff259216c79bc22f77d1f1cbbe8a4673cfa22d9ad810fa4119b03e183e1'
GO_BUILDER = 'ghcr.io/aquasecurity/trivy@sha256:6c905f47039ccead7e05e9c452b9a880e02d5a410d7eb6b70fa71fd9f7f54a36'
GOSU_COMMIT = '29b939aa5bd4dc588af765b8248f6e39150d2565'
GOSU_TREE = '5c69cec164871648ddb14c59192c831b3884ae65'
GO_SHA256 = '174b28eaedab04ef98bf14ee72d24122d14f66fcde618c76028b61d9f88fff91'
SOURCE_COMMIT = '7da1e84e8d2e88b3784075faf91b0b90e349b9c1'
RPM_TARGETS = {
    'glib2':'2.68.4-29.el9_9.2', 'libzstd':'1.5.5-1.el9_9.1',
    'openssl':'3.5.10-1.0.1.el9_9', 'openssl-libs':'3.5.10-1.0.1.el9_9',
    'rpm':'4.16.1.3-45.el9_9', 'rpm-libs':'4.16.1.3-45.el9_9', 'zstd':'1.5.5-1.el9_9.1',
}
# Literal inventory only; dynamic command construction still requires runtime review.
RUNTIME_PATHS = ('backend', 'frontend', 'database', 'qa', '.github')
# Match executable/package tokens, not application identifiers such as MySqlSharedTenantResourceReader.
SHELL_PATTERN = r'(^|[^[:alnum:]_])mysql(sh|[-_]shell)([^[:alnum:]_]|$)'


class PreparationError(ValueError):
    pass


def need(ok, why):
    if not ok:
        raise PreparationError(why)


def trusted_git():
    git = Path('/usr/bin/git')
    s = git.lstat()
    need(git.resolve(strict=True)==git and stat.S_ISREG(s.st_mode) and s.st_uid==0 and
         not s.st_mode & 0o7022 and os.access(git,os.X_OK), 'unsafe Git executable')
    return str(git)


def no_shell_reference(root, commit):
    need(root.is_absolute() and root.resolve(strict=True)==root and root.is_dir() and
         re.fullmatch('[0-9a-f]{40}',commit), 'invalid CRECISOL source identity')
    with tempfile.TemporaryDirectory(prefix='crecisol-mysql-grep-') as home:
        env={'PATH':'/usr/bin:/bin','HOME':home,'LC_ALL':'C','GIT_CONFIG_NOSYSTEM':'1',
             'GIT_CONFIG_GLOBAL':'/dev/null','GIT_NO_REPLACE_OBJECTS':'1','GIT_TERMINAL_PROMPT':'0'}
        prefix=[trusted_git(),'-C',str(root),'-c','core.hooksPath=/dev/null']
        def run(args):
            return subprocess.run([*prefix,*args],env=env,stdin=subprocess.DEVNULL,
                                  capture_output=True,timeout=90,check=False)
        r=run(['rev-parse','--verify',commit+'^{commit}'])
        need(r.returncode==0 and r.stdout.decode('ascii').strip()==commit,'missing committed source')
        r=run(['ls-tree','-r','--name-only','-z',commit,'--',*RUNTIME_PATHS])
        paths=r.stdout.split(b'\0')
        need(r.returncode==0 and all(any(p.startswith((name+'/').encode()) for p in paths)
                                     for name in RUNTIME_PATHS),'incomplete runtime path inventory')
        r=run(['grep','--no-textconv','-I','-i','-l','-E',SHELL_PATTERN,commit,'--',*RUNTIME_PATHS])
        print(f'I03 MySQL prepare inventory: grep status={r.returncode}; matches={len(r.stdout.splitlines())}; stderr_present={bool(r.stderr)}', flush=True)
        need(r.returncode==1 and not r.stdout and not r.stderr,'MySQL Shell literal usage or Git error; do not remove package')


def recipe():
    pins=' '.join(f'{name}-{version}.x86_64' for name,version in RPM_TARGETS.items())
    checks=' \\\n    && '.join(f'test "$(rpm -q --qf \'%{{VERSION}}-%{{RELEASE}}.%{{ARCH}}\\n\' {name})" = \'{version}.x86_64\''
                              for name,version in RPM_TARGETS.items())
    return f'''FROM {GO_BUILDER} AS gosu-builder
RUN apk --no-cache add libcrypto3=3.5.10-r0 libssl3=3.5.10-r0 \\
    && installed="$(apk info --exists 'libcrypto3=3.5.10-r0' 'libssl3=3.5.10-r0')" \\
    && test "$installed" = "$(printf '%s\\n' libcrypto3 libssl3)"
WORKDIR /build
COPY go.tar.gz gosu.tar /build/
RUN --network=none echo '{GO_SHA256}  go.tar.gz' | sha256sum -c - \\
    && mkdir /opt/toolchain /build/source \\
    && tar -xzf go.tar.gz -C /opt/toolchain \\
    && tar -xf gosu.tar -C /build/source
ENV PATH=/opt/toolchain/go/bin:/usr/bin:/bin GOENV=off GOTOOLCHAIN=local GOWORK=off CGO_ENABLED=0 GOOS=linux GOARCH=amd64 GOPROXY=https://proxy.golang.org GOSUMDB=sum.golang.org GOPRIVATE= GONOPROXY= GONOSUMDB= GOINSECURE= GOMODCACHE=/build/modcache GOCACHE=/build/gocache
WORKDIR /build/source
RUN --network=none test "$(go env GOVERSION)" = go1.27.5 \\
    && printf '%s\\n\\n%s\\n' 'package main' 'const Version = "1.20"' > /build/expected-version.go \\
    && cmp version.go /build/expected-version.go \\
    && printf '%s\\n\\n%s\\n' 'package main' 'var Version = "1.20"' > version.go \\
    && go mod edit -go=1.26.0 -require=golang.org/x/sys@v0.50.0 \\
    && cp go.mod /build/expected.mod
RUN go mod download golang.org/x/sys@v0.50.0 github.com/moby/sys/user@v0.4.1 \\
    && go list -mod=mod -deps . >/dev/null \\
    && go mod verify && cmp go.mod /build/expected.mod \\
    && grep -Eq '^golang\\.org/x/sys v0\\.50\\.0 h1:' go.sum \\
    && grep -Eq '^github\\.com/moby/sys/user v0\\.4\\.1 h1:' go.sum \\
    && cp go.sum /build/expected.sum
RUN --network=none go build -mod=readonly -trimpath -buildvcs=false -ldflags '-d -w -X main.Version=1.20' -o /build/gosu . \\
    && cmp go.mod /build/expected.mod && cmp go.sum /build/expected.sum \\
    && go tool nm /build/gosu | grep -E 'main\\.Version\\.str$' \\
    && go version -m /build/gosu > /build/gosu-buildinfo \\
    && grep -Eq '^/build/gosu:[[:space:]]+go1\\.27\\.5$' /build/gosu-buildinfo \\
    && grep -Eq '^[[:space:]]+dep[[:space:]]+github\\.com/moby/sys/user[[:space:]]+v0\\.4\\.1[[:space:]]+h1:' /build/gosu-buildinfo \\
    && grep -Eq '^[[:space:]]+dep[[:space:]]+golang\\.org/x/sys[[:space:]]+v0\\.50\\.0[[:space:]]+h1:' /build/gosu-buildinfo \\
    && ! grep -Eq '^[[:space:]]+=>' /build/gosu-buildinfo
FROM {MYSQL}
RUN microdnf --disablerepo='*' --enablerepo=ol9_baseos_latest --setopt=ol9_baseos_latest.gpgcheck=1 --setopt=install_weak_deps=0 install -y {pins} \\
    && {checks} \\
    && microdnf clean all
# mysql-shell is removed only after host-side committed-source inventory succeeds.
# RPM dependency checks are mandatory; core clients and entrypoint stay byte-identical.
RUN --network=none set -eu; \\
    rpm -q mysql-community-server-minimal; \\
    test "$(rpm -q --qf '%{{VERSION}}-%{{RELEASE}}\\n' mysql-shell)" = '8.4.10-1.el9'; \\
    sha256sum "$(command -v mysql)" "$(command -v mysqld)" "$(command -v mysqldump)" "$(command -v mysqladmin)" /usr/local/bin/docker-entrypoint.sh > /tmp/core.sha256; \\
    rpm -e --test mysql-shell; \\
    rpm -e mysql-shell; \\
    if rpm -q mysql-shell; then exit 1; fi; \\
    if command -v mysqlsh; then exit 1; fi; \\
    sha256sum -c /tmp/core.sha256; \\
    rm /tmp/core.sha256
COPY --from=gosu-builder /build/gosu /usr/local/bin/gosu
COPY --from=gosu-builder /build/gosu-buildinfo /usr/local/share/crecisol-gosu-buildinfo.txt
ENV GOSU_VERSION=1.20
LABEL io.crecisol.qa.status="unapproved" io.crecisol.qa.gosu-source="{GOSU_COMMIT}" io.crecisol.qa.gosu-version-stamp="local-variable-preserves-1.20"
RUN --network=none set -eu; \\
    test "$(stat -c '%a:%u:%g' /usr/local/bin/gosu)" = 755:0:0; \\
    gosu --version | grep -F '1.20 (go1.27.5 on linux/amd64; gc)'; \\
    test "$(gosu mysql id -u)" = 999; \\
    test "$(gosu mysql id -g)" = 999; \\
    mysqld --version | grep -F '8.4.'; mysql --version | grep -F '8.4.'; mysqldump --version | grep -F '8.4.'
'''


def prepare(root, gosu_repo, go_archive, output):
    from c07_06_image_trivy_candidate import verify_source, copy_verified, git_env
    print('I03 MySQL prepare: committed runtime inventory', flush=True)
    no_shell_reference(root,SOURCE_COMMIT)
    print('I03 MySQL prepare: committed runtime inventory passed', flush=True)
    need(gosu_repo.is_absolute() and gosu_repo.resolve(strict=True)==gosu_repo and gosu_repo.is_dir(), 'invalid gosu source')
    need(output.is_absolute() and output.parent.resolve(strict=True)==output.parent and
         not output.is_relative_to(root) and not output.is_relative_to(gosu_repo) and
         not output.exists() and not output.is_symlink(), 'unsafe output')
    parent=output.parent.lstat()
    need(stat.S_ISDIR(parent.st_mode) and parent.st_uid==os.getuid() and
         stat.S_IMODE(parent.st_mode)==0o700,'nonprivate output parent')
    os.umask(0o077)
    with tempfile.TemporaryDirectory(prefix='.mysql-context-',dir=output.parent) as tmp:
        staging=Path(tmp); context=staging/'context'; context.mkdir(mode=0o700)
        print('I03 MySQL prepare: upstream identity', flush=True)
        verify_source(gosu_repo,staging,GOSU_COMMIT,GOSU_TREE)
        print('I03 MySQL prepare: toolchain hash', flush=True)
        copy_verified(go_archive,context/'go.tar.gz',GO_SHA256)
        print('I03 MySQL prepare: archive pinned source', flush=True)
        archive=context/'gosu.tar'
        with archive.open('xb') as stream:
            subprocess.run([trusted_git(),'-C',str(gosu_repo),'-c','core.hooksPath=/dev/null',
                            '-c','core.attributesFile=/dev/null','archive','--format=tar',GOSU_COMMIT],
                           env=git_env(staging),stdin=subprocess.DEVNULL,stdout=stream,stderr=subprocess.DEVNULL,
                           timeout=60,check=True)
        need(0<archive.stat().st_size<=32*1024**2,'invalid gosu archive size')
        (context/'Dockerfile').write_text(recipe(),encoding='ascii')
        need(not output.exists() and not output.is_symlink(),'output appeared')
        context.rename(output)


def self_test():
    n=0
    def check(ok):
        nonlocal n
        need(ok,'self-test failed'); n+=1
    def reject(fn):
        nonlocal n
        try: fn()
        except (ValueError,OSError,subprocess.SubprocessError): n+=1; return
        raise AssertionError('unsafe input accepted')
    d=recipe()
    check(d.count('FROM '+MYSQL)==1 and d.count('FROM '+GO_BUILDER)==1)
    check('const Version = "1.20"' in d and 'var Version = "1.20"' in d and 'cmp version.go /build/expected-version.go' in d)
    check('-X main.Version=1.20' in d and 'go tool nm /build/gosu' in d)
    for k,v in RPM_TARGETS.items():
        check(k+'-'+v+'.x86_64' in d and f" {k})\" = '{v}.x86_64'" in d)
    check('--setopt=ol9_baseos_latest.gpgcheck=1' in d and '--nogpgcheck' not in d and '--nodeps' not in d)
    check('rpm -e --test mysql-shell' in d and 'sha256sum -c /tmp/core.sha256' in d)
    check('RUN --network=none go build -mod=readonly' in d and 'GOSUMDB=sum.golang.org' in d)
    check('status="unapproved"' in d and 'go.tar.gz gosu.tar' in d and 'COPY --from=gosu-builder /build/gosu /usr/local/bin/gosu' in d)
    for cmd in re.findall(r'^RUN (.*(?:\\\n[^\n]*)*)',d,re.M):
        # Extracting complete shell commands is done below; no Docker is invoked.
        check(bool(cmd))
    logical=d.replace('\\\n',' ')
    commands=[x.removeprefix('RUN ').removeprefix('--network=none ') for x in logical.splitlines() if x.startswith('RUN ')]
    for cmd in commands:
        subprocess.run(['/bin/sh','-n'],input=cmd.encode(),check=True); n+=1
    with tempfile.TemporaryDirectory() as tmp:
        root=Path(tmp).resolve()
        def git(*args): return subprocess.run([trusted_git(),'-C',str(root),*args],capture_output=True,check=True).stdout.decode().strip()
        git('init','-q'); git('config','user.name','Fixture'); git('config','user.email','fixture@example.test')
        for folder in RUNTIME_PATHS:
            p=root/folder; p.mkdir(); (p/'fixture.txt').write_text('mysql --version\n')
        # Reproduce the three false matches observed on the committed project inventory.
        (root/'backend'/'Reader.cs').write_text('public sealed class MySqlSharedTenantResourceReader(string? trustedConnectionString)\n')
        (root/'backend'/'Test.cs').write_text('Check(typeof(MySqlSharedTenantResourceReader).Assembly.GetName().Name ==\nvar real = new MySqlSharedTenantResourceReader(dsn);\n')
        (root/'qa'/'audit.py').write_text('"reader": ROOT / "backend/src/Crecisol.Infrastructure/Tenancy/MySqlSharedTenantResourceReader.cs",\n"MySqlSharedTenantResourceReader" not in api and\n')
        git('add','.'); git('commit','-qm','safe'); safe=git('rev-parse','HEAD')
        previous=git('grep','-i','-l','-E','mysqlsh|mysql[-_]shell',safe,'--',*RUNTIME_PATHS)
        check(len(previous.splitlines())==3)
        no_shell_reference(root,safe); check(True)
        for i, case in enumerate(('MySQLSH --sql','/usr/bin/mysqlsh --version','"mysqlsh"','mysqlsh.exe',
                                  'microdnf install mysql-shell','mysql_shell','MYSQL-SHELL-8.4',
                                  'docker exec db mysqlsh -e x','Process.Start("mysqlsh")',
                                  '/usr/local/bin/mysqlsh; true','mysqlsh','(MYSQLSH)',
                                  'MySqlSharedTenantResourceReader; mysqlsh --version')):
            (root/'qa/fixture.txt').write_text(case+'\n'); git('add','.'); git('commit','-qm',f'unsafe-{i}')
            reject(lambda:no_shell_reference(root,git('rev-parse','HEAD')))
        no_shell_reference(root,safe); check(True)
        reject(lambda:no_shell_reference(root,'f'*40))
        (root/'backend/fixture.txt').unlink(); git('add','.'); git('commit','-qm','missing')
        reject(lambda:no_shell_reference(root,git('rev-parse','HEAD')))
    print(f'PASS MySQL candidate: {n} local recipe, syntax and real synthetic-Git controls; no RPM, Docker or Go build')


if __name__=='__main__':
    if sys.argv[1:]==['--self-test']:
        self_test()
    elif len(sys.argv)==6 and sys.argv[1]=='--prepare':
        prepare(*(Path(x) for x in sys.argv[2:]))
        print('Prepared UNAPPROVED MySQL build context')
    else:
        sys.exit('invalid MySQL candidate mode')

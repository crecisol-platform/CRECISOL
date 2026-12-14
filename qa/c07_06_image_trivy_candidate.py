#!/usr/bin/env python3
"""Prepare a private, offline-input build context for a lab-only Trivy successor.

No network access, Docker invocation, registry publication or approval occurs here.
The resulting Dockerfile has a separate dependency-fetch stage and an offline build.
"""
import hashlib
import os
from pathlib import Path
import re
import stat
import subprocess
import sys
import tempfile

SOURCE_COMMIT = '4443afacf0ed5869ea54462418ba06d9aaecdc0d'
SOURCE_TREE = '2a5c9d5e1989515acf26f823902d230853229f6f'
GO_SHA256 = '174b28eaedab04ef98bf14ee72d24122d14f66fcde618c76028b61d9f88fff91'
GO_MAX_BYTES = 100 * 1024**2
SOURCE_MAX_BYTES = 512 * 1024**2
GIT = Path('/usr/bin/git')
# Source is pinned by Git object identity; Go downloads are authenticated by sumdb.
# Retain the original image as base; upgrade the two signed Alpine packages before
# any module fetch. The build never mounts CRECISOL or the Docker socket.
DOCKERFILE = '''FROM ghcr.io/aquasecurity/trivy@sha256:6c905f47039ccead7e05e9c452b9a880e02d5a410d7eb6b70fa71fd9f7f54a36 AS patched-base
RUN apk --no-cache add libcrypto3=3.5.10-r0 libssl3=3.5.10-r0 \\
    && installed="$(apk info --exists 'libcrypto3=3.5.10-r0' 'libssl3=3.5.10-r0')" \\
    && test "$installed" = "$(printf '%s\\n' libcrypto3 libssl3)"
FROM patched-base AS builder
WORKDIR /build
COPY go.tar.gz source.tar /build/
RUN --network=none echo '174b28eaedab04ef98bf14ee72d24122d14f66fcde618c76028b61d9f88fff91  go.tar.gz' | sha256sum -c - \\
    && mkdir /opt/toolchain /build/source \\
    && tar -xzf go.tar.gz -C /opt/toolchain \\
    && tar -xf source.tar -C /build/source
ENV PATH=/opt/toolchain/go/bin:/usr/bin:/bin GOENV=off GOTOOLCHAIN=local GOWORK=off CGO_ENABLED=0 GOOS=linux GOARCH=amd64 GOPROXY=https://proxy.golang.org GOSUMDB=sum.golang.org GOPRIVATE= GONOPROXY= GONOSUMDB= GOINSECURE= GOMODCACHE=/build/modcache GOCACHE=/build/gocache
WORKDIR /build/source
RUN --network=none test "$(go env GOVERSION)" = go1.27.5 \\
    && go mod edit -require=golang.org/x/net@v0.64.0 -require=golang.org/x/crypto@v0.60.0 \\
    && cp go.mod /build/expected.mod
RUN go mod download golang.org/x/net@v0.64.0 golang.org/x/crypto@v0.60.0 \\
    && go list -mod=mod -deps ./cmd/trivy/ >/dev/null \\
    && go mod verify && cmp go.mod /build/expected.mod \\
    && grep -Eq '^golang\\.org/x/net v0\\.64\\.0 h1:' go.sum \\
    && grep -Eq '^golang\\.org/x/crypto v0\\.60\\.0 h1:' go.sum \\
    && cp go.sum /build/expected.sum
RUN --network=none go build -mod=readonly -trimpath -buildvcs=false \\
    -ldflags '-w -X github.com/aquasecurity/trivy/pkg/version/app.ver=0.77.0' \\
    -o /build/trivy ./cmd/trivy/ \\
    && cmp go.mod /build/expected.mod && cmp go.sum /build/expected.sum \\
    && go tool nm /build/trivy | grep -E 'github\\.com/aquasecurity/trivy/pkg/version/app\\.ver\\.str$' \\
    && go version -m /build/trivy > /build/buildinfo \\
    && grep -Eq '^/build/trivy:[[:space:]]+go1\\.27\\.5$' /build/buildinfo \\
    && grep -Eq '^[[:space:]]+dep[[:space:]]+golang\\.org/x/net[[:space:]]+v0\\.64\\.0[[:space:]]+h1:' /build/buildinfo \\
    && grep -Eq '^[[:space:]]+dep[[:space:]]+golang\\.org/x/crypto[[:space:]]+v0\\.60\\.0[[:space:]]+h1:' /build/buildinfo \\
    && ! grep -Eq '^[[:space:]]+=>' /build/buildinfo
FROM patched-base
COPY --from=builder /build/trivy /usr/local/bin/trivy
COPY --from=builder /build/buildinfo /usr/local/share/crecisol-trivy-buildinfo.txt
LABEL org.opencontainers.image.vendor="CRECISOL laboratory candidate; not an Aqua release" \\
      org.opencontainers.image.revision="4443afacf0ed5869ea54462418ba06d9aaecdc0d" \\
      io.crecisol.qa.status="unapproved"
RUN --network=none trivy --version | grep -Fx 'Version: 0.77.0'
'''


def need(ok, why):
    if not ok:
        raise ValueError(why)


def trusted_git():
    info = GIT.lstat()
    need(GIT.resolve(strict=True) == GIT and stat.S_ISREG(info.st_mode) and
         info.st_uid == 0 and not info.st_mode & 0o7022 and os.access(GIT, os.X_OK),
         'untrusted Git executable')


def git_env(home):
    return {'PATH': '/usr/bin:/bin', 'HOME': str(home), 'LC_ALL': 'C',
            'GIT_CONFIG_NOSYSTEM': '1', 'GIT_CONFIG_GLOBAL': '/dev/null',
            'GIT_NO_REPLACE_OBJECTS': '1', 'GIT_TERMINAL_PROMPT': '0',
            'GIT_ATTR_NOSYSTEM': '1'}


def git_read(repo, home, args):
    trusted_git()
    return subprocess.run([str(GIT), '-C', str(repo), '-c', 'core.hooksPath=/dev/null', '-c', 'core.attributesFile=/dev/null', *args],
                          env=git_env(home), stdin=subprocess.DEVNULL, capture_output=True,
                          timeout=30, check=True).stdout.decode('ascii').strip()


def verify_source(repo, home, commit, tree):
    need(re.fullmatch('[0-9a-f]{40}', commit) and re.fullmatch('[0-9a-f]{40}', tree),
         'invalid source identity')
    need(git_read(repo, home, ['rev-parse', '--verify', commit+'^{commit}']) == commit and
         git_read(repo, home, ['rev-parse', '--verify', commit+'^{tree}']) == tree,
         'upstream source identity mismatch')
    git_dir = Path(git_read(repo, home, ['rev-parse', '--absolute-git-dir']))
    info = git_dir/'info/attributes'
    need(not info.exists() and not info.is_symlink(), 'repository-local attributes are not allowed')
    # Verify reachable Git objects, not only the displayed SHA.
    git_read(repo, home, ['fsck', '--strict', '--no-reflogs', commit])
    # Only the pinned object is archived, never the caller's working files.


def copy_verified(source, dest, expected, max_bytes=GO_MAX_BYTES):
    need(re.fullmatch('[0-9a-f]{64}', expected) and max_bytes > 0, 'invalid expected digest')
    digest = hashlib.sha256()
    count = 0
    with os.fdopen(os.open(source, os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK), 'rb') as src:
        info = os.fstat(src.fileno())
        need(stat.S_ISREG(info.st_mode) and 0 < info.st_size <= max_bytes, 'invalid input file')
        with dest.open('xb') as out:
            while data := src.read(65536):
                count += len(data)
                need(count <= max_bytes, 'input exceeds bound')
                digest.update(data)
                out.write(data)
    need(count == info.st_size and digest.hexdigest() == expected, 'input digest mismatch')


def prepare(repo, go_archive, output, commit=SOURCE_COMMIT, tree=SOURCE_TREE, go_hash=GO_SHA256):
    need(repo.is_absolute() and repo.resolve(strict=True) == repo and repo.is_dir(), 'invalid source directory')
    need(output.is_absolute() and output.parent.resolve(strict=True) == output.parent and
         not output.is_relative_to(repo) and not output.exists() and not output.is_symlink(),
         'output must be new and outside source')
    parent_info = output.parent.lstat()
    need(stat.S_ISDIR(parent_info.st_mode) and parent_info.st_uid == os.getuid() and
         stat.S_IMODE(parent_info.st_mode) == 0o700, 'output parent must be private')
    # Atomic staging beside output. Errors remove all staging files and never publish a context.
    with tempfile.TemporaryDirectory(prefix='.crecisol-trivy-', dir=output.parent) as tmp:
        staging = Path(tmp)
        context = staging/'context'
        context.mkdir(mode=0o700)
        verify_source(repo, staging, commit, tree)
        copy_verified(go_archive, context/'go.tar.gz', go_hash)
        archive = context/'source.tar'
        trusted_git()
        with archive.open('xb') as stream:
            subprocess.run([str(GIT), '-C', str(repo), '-c', 'core.hooksPath=/dev/null',
                            '-c', 'core.attributesFile=/dev/null', 'archive', '--format=tar', commit], env=git_env(staging),
                           stdin=subprocess.DEVNULL, stdout=stream, stderr=subprocess.DEVNULL,
                           check=True, timeout=120)
        need(0 < archive.stat().st_size <= SOURCE_MAX_BYTES, 'source archive exceeds bound')
        (context/'Dockerfile').write_text(DOCKERFILE, encoding='ascii')
        # A private parent is required; rename must never overwrite another context.
        need(not output.exists() and not output.is_symlink(), 'output appeared during preparation')
        context.rename(output)


def self_test():
    n = 0
    def check(condition):
        nonlocal n
        need(condition, 'test failure')
        n += 1
    def reject(fn):
        nonlocal n
        try:
            fn()
        except (ValueError, OSError, subprocess.SubprocessError):
            n += 1
            return
        raise AssertionError('invalid candidate accepted')
    with tempfile.TemporaryDirectory() as temp:
        root = Path(temp).resolve()
        repo = root/'source'
        repo.mkdir()
        for args in (['init','-q'], ['config','user.name','Fixture'], ['config','user.email','fixture@example.test']):
            subprocess.run([str(GIT),'-C',str(repo),*args],check=True,capture_output=True)
        (repo/'go.mod').write_text('module example.test/fixture\n')
        subprocess.run([str(GIT),'-C',str(repo),'add','go.mod'],check=True)
        subprocess.run([str(GIT),'-C',str(repo),'commit','-qm','fixture'],check=True)
        commit = git_read(repo,root,['rev-parse','HEAD'])
        tree = git_read(repo,root,['rev-parse','HEAD^{tree}'])
        payload = b'fixture archive only; not a Go release'
        go = root/'go.tar.gz'
        go.write_bytes(payload)
        digest = hashlib.sha256(payload).hexdigest()
        # Real Git archive, SHA-256, file creation and negative tests; no Docker or network.
        (repo/'go.mod').write_text('uncommitted change\n')
        (repo/'untracked').write_text('must not enter context')
        out = root/'context'
        prepare(repo,go,out,commit,tree,digest)
        check(set(x.name for x in out.iterdir()) == {'source.tar','go.tar.gz','Dockerfile'})
        check(stat.S_IMODE(out.stat().st_mode)==0o700 and (out/'go.tar.gz').read_bytes()==payload)
        import tarfile
        with tarfile.open(out/'source.tar') as t:
            check(t.getnames()==['go.mod'] and t.extractfile('go.mod').read()==b'module example.test/fixture\n')
        check((out/'Dockerfile').read_text()==DOCKERFILE)
        reject(lambda: prepare(repo,go,out,commit,tree,digest))
        reject(lambda: prepare(repo,go,root/'wrong-tree',commit,'0'*40,digest))
        reject(lambda: prepare(repo,go,root/'wrong-commit','0'*40,tree,digest))
        reject(lambda: prepare(repo,go,root/'wrong-sha',commit,tree,'0'*64))
        check(not (root/'wrong-sha').exists() and not list(root.glob('.crecisol-trivy-*')))
        reject(lambda: prepare(repo,go,repo/'out',commit,tree,digest))
        link=root/'link'; link.symlink_to(go)
        reject(lambda: prepare(repo,link,root/'bad-link',commit,tree,digest))
        reject(lambda: copy_verified(go,root/'too-big',digest,max_bytes=1))
        attrs=repo/'.git/info/attributes'; attrs.write_text('go.mod export-ignore\n')
        reject(lambda: prepare(repo,go,root/'bad-attributes',commit,tree,digest))
        attrs.unlink()
        root.chmod(0o755)
        reject(lambda: prepare(repo,go,root/'public-parent',commit,tree,digest))
        root.chmod(0o700)
        # Corrupt the committed blob in place; rev-parse alone still resolves HEAD.
        object_id=git_read(repo,root,['rev-parse',commit+':go.mod'])
        object_path=repo/'.git/objects'/object_id[:2]/object_id[2:]
        object_path.chmod(0o600)
        object_path.write_bytes(b'invalid object')
        reject(lambda: prepare(repo,go,root/'bad-object',commit,tree,digest))
        check(not (root/'bad-object').exists() and not list(root.glob('.crecisol-trivy-*')))
        check('RUN --network=none go build -mod=readonly' in DOCKERFILE and 'GOSUMDB=sum.golang.org' in DOCKERFILE)
        check('libcrypto3=3.5.10-r0 libssl3=3.5.10-r0' in DOCKERFILE and 'status="unapproved"' in DOCKERFILE)
        check('golang.org/x/net@v0.64.0' in DOCKERFILE and 'golang.org/x/crypto@v0.60.0' in DOCKERFILE)
    print(f'PASS Trivy candidate preparation: {n} controls; real Git and filesystem, no actual build')


if __name__ == '__main__':
    if sys.argv[1:] == ['--self-test']:
        self_test()
    elif len(sys.argv) == 5 and sys.argv[1] == '--prepare':
        # This command consumes already retrieved upstream files; never fetches them.
        os.umask(0o077)
        prepare(*(Path(x) for x in sys.argv[2:]))
        print('Prepared UNAPPROVED build context; no image or CVE evidence generated')
    else:
        sys.exit('usage: --self-test | --prepare /absolute/upstream-git /absolute/go.tar.gz /absolute/new-context')

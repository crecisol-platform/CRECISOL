#!/usr/bin/env python3
"""Inventory container references and launch sites in committed sources; not a CVE scan."""
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile

import yaml

from c07_06_image_config import discover

NAME = r'[a-z0-9][a-z0-9._/-]*(?::[0-9]+/[a-z0-9._/-]+)?'
REF = re.compile(rf'^(?:{NAME})(?::[A-Za-z0-9_][A-Za-z0-9_.-]{{0,127}})?(?:@sha256:[a-f0-9]{{64}})?$')
PIN = re.compile(rf'(?<![A-Za-z0-9_./-])({NAME}(?::[A-Za-z0-9_.-]+)?@sha256:[a-f0-9]{{64}})(?![A-Za-z0-9])')
LAUNCH = re.compile(r'\b(?:docker|podman)\s+(?:(?:container|image)\s+)?(?:run|pull|build|create|compose)\b|[\'\"](?:docker|podman)[\'\"]\s*,\s*\[\s*[\'\"](?:run|pull|build|create|compose)[\'\"]', re.I)
EXT = {'.sh', '.bash', '.py', '.js', '.mjs', '.cjs', '.ts', '.tsx', '.jsx', '.yml', '.yaml', '.json', '.ps1', '.cs'}


def require(ok, message):
    if not ok:
        raise ValueError(message)


def git(root, *args):
    result = subprocess.run(['git', *args], cwd=root, capture_output=True, timeout=120)
    require(result.returncode == 0, 'git read failed')
    return result.stdout


def source(path):
    p = Path(path)
    return p.suffix.lower() in EXT or re.fullmatch(r'(?:Dockerfile|Containerfile)(?:\..+)?', p.name, re.I) is not None or p.name == 'Makefile'


def image(value):
    require(isinstance(value, str) and value, 'nontext image reference')
    if value.startswith('docker://'):
        value = value[9:]
    if not REF.fullmatch(value):
        return {'state': 'unresolved', 'reference': None}
    return {'state': 'pinned' if '@sha256:' in value else 'mutable', 'reference': value}


class UniqueLoader(yaml.BaseLoader):
    pass


def unique_mapping(loader, node):
    result = {}
    for key_node, value_node in node.value:
        key = loader.construct_object(key_node)
        require(isinstance(key, str) and key not in result, 'duplicate or invalid YAML key')
        result[key] = loader.construct_object(value_node)
    return result


UniqueLoader.add_constructor('tag:yaml.org,2002:map', unique_mapping)


def inspect(path, text):
    refs, launches = [], []
    def add(value, location):
        refs.append({'location': location, **image(value)})
    for number, line in enumerate(text.splitlines(), 1):
        for match in PIN.finditer(line):
            add(match[1], f'line:{number}')
        if re.fullmatch(r'(?:Dockerfile|Containerfile)(?:\..+)?', Path(path).name, re.I):
            match = re.match(r'^\s*FROM\s+(?:--platform=\S+\s+)?(\S+)', line, re.I)
            if match:
                add(match[1], f'from:{number}')
    # Retain line locations across continuation and multiline argument arrays.
    flattened = text.replace('\\\n', ' \n')
    for match in LAUNCH.finditer(flattened):
        line_start = flattened.rfind('\n', 0, match.start()) + 1
        if flattened[line_start:match.start()].lstrip().startswith('#'):
            continue
        launches.append({'line': flattened.count('\n', 0, match.start()) + 1, 'state': 'review-required'})
    if path.startswith('.github/workflows/') and Path(path).suffix.lower() in {'.yml', '.yaml'}:
        doc = yaml.load(text, Loader=UniqueLoader)
        require(isinstance(doc, dict) and isinstance(doc.get('jobs'), dict), 'invalid workflow structure')
        for job, body in doc['jobs'].items():
            require(isinstance(body, dict), 'invalid workflow job')
            if 'container' in body:
                config = body['container']
                add(config.get('image') if isinstance(config, dict) else config, f'job:{job}:container')
            services = body.get('services', {})
            require(isinstance(services, dict), 'invalid services map')
            for service, config in services.items():
                require(isinstance(config, dict), 'invalid service configuration')
                add(config.get('image'), f'job:{job}:service:{service}')
            for index, step in enumerate(body.get('steps', [])):
                require(isinstance(step, dict), 'invalid workflow step')
                uses = step.get('uses', '')
                if isinstance(uses, str) and uses.startswith('docker://'):
                    add(uses, f'job:{job}:step:{index}:uses')
    return {'references': refs, 'launch_sites': launches, 'config_candidates': discover(text)}


def inventory(root, ref):
    commit = git(root, 'rev-parse', '--verify', '--end-of-options', ref + '^{commit}').decode().strip()
    require(re.fullmatch(r'[a-f0-9]{40}', commit), 'invalid commit id')
    raw = git(root, 'ls-tree', '-r', '-z', '--full-tree', commit)
    files = []
    seen = set()
    for record in raw.split(b'\0'):
        if not record:
            continue
        meta, name = record.split(b'\t', 1)
        mode, kind, blob = meta.decode('ascii').split()
        path = name.decode('utf-8', errors='strict')
        if not source(path):
            continue
        require(kind == 'blob' and mode in {'100644', '100755'} and path not in seen, 'unsafe source entry')
        seen.add(path)
        data = git(root, 'cat-file', 'blob', blob)
        require(len(data) <= 16 * 1024 * 1024 and hashlib.sha1(f'blob {len(data)}\0'.encode() + data).hexdigest() == blob, 'invalid source bytes')
        result = inspect(path, data.decode('utf-8-sig', errors='strict'))
        files.append({'path': path, 'blob': blob, **result})
    require(files, 'empty source inventory')
    return {'schema': 1, 'commit': commit, 'files': sorted(files, key=lambda x: x['path'])}


def self_test():
    pinned = 'mysql:8.4@sha256:' + 'a' * 64
    assert image(pinned)['state'] == 'pinned'
    assert image('mysql:8.4')['state'] == 'mutable'
    assert image('${IMAGE}')['state'] == 'unresolved'
    assert image('mysql@sha256:bad')['state'] == 'unresolved'
    assert image('docker://'+pinned)['reference'] == pinned
    sample = inspect('qa/test.sh', f'IMAGE="{pinned}"\ndocker run --rm "$IMAGE"\n# docker pull ignore\n')
    assert len(sample['references']) == 1 and sample['launch_sites'] == [{'line': 2, 'state': 'review-required'}]
    assert inspect('qa/test.sh', 'docker run --privileged fixture')['config_candidates'] == [{'line': 1, 'rule': 'privileged', 'state': 'review-required'}]
    workflow = f'jobs:\n  test:\n    container: ubuntu:24.04\n    services:\n      db:\n        image: {pinned}\n    steps:\n      - uses: docker://alpine:3\n'
    found = inspect('.github/workflows/test.yml', workflow)
    assert sorted(x['state'] for x in found['references'] if x['location'].startswith('job:')) == ['mutable', 'mutable', 'pinned']
    assert inspect('Dockerfile', 'FROM --platform=linux/amd64 ${BASE}\n')['references'][0]['state'] == 'unresolved'
    assert inspect('qa/test.mjs', "run('docker', [\n 'run', image]);\n")['launch_sites'] == [{'line': 1, 'state': 'review-required'}]
    assert inspect('qa/test.sh', 'docker \\\n run image\n')['launch_sites'] == [{'line': 1, 'state': 'review-required'}]
    try:
        inspect('.github/workflows/duplicate.yml', 'jobs:\n  x: {}\n  x: {}\n')
    except ValueError:
        pass
    else:
        raise AssertionError('duplicate YAML job accepted')
    with tempfile.TemporaryDirectory() as tmp:
        root = Path(tmp)
        git(root, 'init', '-q'); git(root, 'config', 'user.name', 'Fixture'); git(root, 'config', 'user.email', 'fixture@example.test')
        (root / 'test.sh').write_text(f'IMAGE="{pinned}"\n', encoding='utf-8')
        git(root, 'add', 'test.sh'); git(root, 'commit', '-qm', 'fixture')
        (root / 'test.sh').write_text('changed working copy', encoding='utf-8')
        (root / 'untracked.sh').write_text('docker run untracked', encoding='utf-8')
        report = inventory(root, 'HEAD')
        assert len(report['files']) == 1 and report['files'][0]['references'][0]['reference'] == pinned
    print('PASS C07-06 I03 inventory: 13 controls including real Git blob preservation')


if __name__ == '__main__':
    try:
        if sys.argv[1:] == ['--self-test']:
            self_test()
        else:
            require(len(sys.argv) == 4 and sys.argv[1] == '--inventory', 'invalid arguments')
            root = Path(git(Path.cwd(), 'rev-parse', '--show-toplevel').decode().strip()).resolve()
            target = Path(sys.argv[3]).resolve()
            require(not target.is_relative_to(root), 'report must be outside checkout')
            result = inventory(root, sys.argv[2])
            data = (json.dumps(result, ensure_ascii=False, indent=2) + '\n').encode()
            fd = os.open(target, os.O_WRONLY | os.O_CREAT | os.O_EXCL, 0o600)
            with os.fdopen(fd, 'wb') as out:
                out.write(data)
            print(f"C07-06 I03 inventory files={len(result['files'])} references={sum(len(x['references']) for x in result['files'])} review-sites={sum(len(x['launch_sites']) for x in result['files'])} config-candidates={sum(len(x['config_candidates']) for x in result['files'])} SHA256={hashlib.sha256(data).hexdigest()}; NOT a vulnerability scan")
    except Exception:
        print('C07-06 I03 inventory NO-GO: invalid input or runtime failure', file=sys.stderr)
        sys.exit(1)

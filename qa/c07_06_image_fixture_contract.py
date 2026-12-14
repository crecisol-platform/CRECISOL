#!/usr/bin/env python3
"""Static contract for migrated MySQL fixtures; runtime evidence remains mandatory."""
import hashlib
from pathlib import Path
import re
import shlex
import sys

ROOT = Path(__file__).resolve().parents[1]
HELPER = 'database/tests/c07_06_fixture_root.sh'
HELPER_BLOB = '0d2bc823ac535057f2db6003f4bf4ad0e153b1ce'
IMAGE = 'mysql:8.4@sha256:a81d043930e51745522bd5c430961cf8286f0a23f0a9a2a6e0108f7ea71b0902'
# (container variable, socket bind, database env, root client call count)
FIXTURES = {
    'database/tests/c06_04_abac_mysql.sh': ('NAME', False, True, 2),
    'database/tests/c06_06_exceptional_mysql.sh': ('NAME', False, True, 2),
    'database/tests/c06_07_privacy_mysql.sh': ('NAME', False, True, 2),
    'database/tests/c06_08_scoped_query_mysql.sh': ('NAME', False, True, 2),
    'database/tests/c06_09_delivery_mysql.sh': ('NAME', False, True, 2),
    'database/tests/c06_10_offensive_mysql.sh': ('NAME', False, True, 2),
    'database/tests/c01_03_mysql_smoke.sh': ('CONTAINER', False, True, 2),
    'database/tests/c01_04_api_mysql_smoke.sh': ('CONTAINER', True, True, 3),
    'database/tests/c03_04_revision_reader_smoke.sh': ('CONTAINER', True, True, 3),
    'database/tests/c03_07_outbox_mysql_smoke.sh': ('CONTAINER', True, True, 3),
    'qa/c01_07_real_stack.sh': ('CONTAINER', True, True, 3),
    'database/tests/c04_02_application_schema_smoke.sh': ('CONTAINER', False, True, 2),
    'database/tests/c04_02_shared_integrity_smoke.sh': ('CONTAINER', False, True, 3),
    'database/tests/c04_08_lifecycle_smoke.sh': ('CONTAINER', False, True, 2),
    'database/tests/c04_09_guarded_smoke.sh': ('CONTAINER', False, False, 4),
    'database/tests/c04_09_migration_smoke.sh': ('CONTAINER', False, False, 1),
    'database/tests/c04_10_isolation_smoke.sh': ('NAME', False, False, 4),
    'database/tests/c04_11_offensive_sql.sh': ('NAME', False, False, 4),
    'database/tests/c04_07_idempotency_smoke.sh': ('CONTAINER', False, True, 2),
    'database/tests/c05_02_invitation_atomic_smoke.sh': ('NAME', False, True, 2),
}
CLIENT = '--defaults-file=/run/crecisol-qa-credentials/client.cnf --no-login-paths --protocol=socket'
SOURCE = 'source "$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd -P)/'
CREDENTIALS = ['--cidfile', '$CRECISOL_QA_ROOT_DIR/cid', '--label',
               '$CRECISOL_QA_ROOT_LABEL=${CRECISOL_QA_ROOT_DIR##*.}', '--mount',
               'type=bind,source=${CRECISOL_QA_ROOT_DIR},target=/run/crecisol-qa-credentials,readonly',
               '-e', 'MYSQL_ROOT_HOST=localhost', '-e',
               'MYSQL_ROOT_PASSWORD_FILE=/run/crecisol-qa-credentials/password']


def need(ok, why):
    if not ok:
        raise AssertionError('I03 fixture contract: ' + why)


def verify_helper(root):
    path = root / HELPER
    need(path.is_file() and not path.is_symlink() and path.resolve().is_relative_to(root.resolve()),
         'unsafe helper path')
    raw = path.read_bytes()
    need(hashlib.sha1(f'blob {len(raw)}\0'.encode() + raw, usedforsecurity=False).hexdigest() == HELPER_BLOB,
         'reviewed helper bytes changed')


def validate_fixture(path, body):
    need(path in FIXTURES, 'unknown migrated fixture')
    variable, socket, database, count = FIXTURES[path]
    name = '"$' + variable + '"'
    helper = ('../database/tests/' if path.startswith('qa/') else '') + 'c07_06_fixture_root.sh'
    source = SOURCE + helper + '"'
    create = 'crecisol_qa_root_create ' + name
    prove = 'crecisol_qa_root_prove\n' + variable + '="$CRECISOL_QA_ROOT_ID"'
    def line_at(command):
        matches = list(re.finditer(r'^' + re.escape(command) + r'$', body, re.M))
        need(len(matches) == 1, 'missing or duplicate active command')
        return matches[0].start()

    setup, loaded, trapped, created, proven = map(line_at, ('set -euo pipefail', source,
                                                            'trap cleanup EXIT', create, prove))
    need(setup < loaded < trapped < created < proven, 'setup, trap or proof ordering')
    cleanup = re.search(r'^cleanup\(\) \{\s*local status=\$\?.*?exit "\$status"\s*;?\s*\}', body, re.M | re.S)
    need(cleanup is not None, 'cleanup must preserve original exit status')
    cleanup_call = 'crecisol_qa_root_cleanup' + (' restore-socket-owner' if socket else '') + ' || status=1'
    need(cleanup_call in cleanup[0] and body.count('crecisol_qa_root_cleanup') == 1 and
         re.search(r'\bdocker\s+rm\b', body) is None, 'cleanup must delegate to owned ID')
    if socket:
        socket_setup = line_at('crecisol_qa_socket_create')
        need(trapped < socket_setup < created and body.count('crecisol_qa_socket_create') == 1,
             'private socket must be created after trap and before root fixture')
        socket_cleanup = 'crecisol_qa_socket_cleanup || status=1'
        need(cleanup[0].count(socket_cleanup) == 1 and body.count('crecisol_qa_socket_cleanup') == 1 and
             cleanup[0].index(cleanup_call) < cleanup[0].index(socket_cleanup),
             'socket cleanup must follow owned container cleanup')
        need(re.search(r'(?m)^\s*(?:export\s+)?SOCKET_DIR\s*=', body) is None,
             'fixture must not override private socket directory')
    else:
        need('crecisol_qa_socket_create' not in body and 'crecisol_qa_socket_cleanup' not in body,
             'unexpected socket lifecycle')
    need('MYSQL_ALLOW_EMPTY_PASSWORD' not in body and 'MYSQL_RANDOM_ROOT_PASSWORD' not in body and
         re.search(r'\bMYSQL_ROOT_PASSWORD=', body) is None, 'unsafe root credential')
    flat = body.replace('\\\n', ' ')
    launches = list(re.finditer(r'^docker run [^\n]+$', flat, re.M))
    need(len(launches) == 1, 'one explicit launch required')
    prefix = ['docker', 'run', '--rm', '-d', '--network', 'none', '--name', '$' + variable]
    alternate = ['docker', 'run', '--rm', '--network', 'none', '-d', '--name', '$' + variable]
    suffix = (['-v', '$SOCKET_DIR:/var/run/mysqld'] if socket else []) + CREDENTIALS
    if database:
        suffix += ['-e', 'MYSQL_DATABASE=$DB']
    args = shlex.split(launches[0][0])
    need(any(args == base + suffix + [image, '>/dev/null']
             for base in (prefix, alternate) for image in (IMAGE, '$IMAGE')), 'launch options drift')
    if '$IMAGE' in args:
        line_at('IMAGE="' + IMAGE + '"')
        need(len(re.findall(r'^IMAGE=', body, re.M)) == 1, 'image pin drift')
    need(flat.index(create) < launches[0].start() and launches[0].end() < flat.index(prove),
         'launch/proof ordering')
    calls = list(re.finditer(r'\bdocker exec(?: -i)?(?: --user 0:0)? '+re.escape(name)+
                            r' (?:mysql|mysqldump)\s+[^\n]*?(?<![\w-])-u(?: +)?root\b', body))
    mentions = re.findall(r'\b(?:mysql|mysqldump)\s+[^\n]*?(?<![\w-])-u(?: +)?root\b', body)
    need(len(calls) == len(mentions) == count, 'root client count drift')
    for call in calls:
        need(re.fullmatch(r'docker exec(?: -i)? --user 0:0 '+re.escape(name)+r' (?:mysql|mysqldump) '+
                          re.escape(CLIENT)+r'(?: --default-character-set=utf8mb4)? -u(?: +)?root', call[0]) is not None,
             'root client must use private option file')


def require_private_fixture(root, path, body):
    verify_helper(root)
    validate_fixture(path, body)


def self_test(root):
    verify_helper(root)
    controls = 0
    for path, (variable, socket, _, _) in FIXTURES.items():
        body = (root / path).read_text(encoding='utf-8')
        validate_fixture(path, body)
        controls += 1
        name = '"$' + variable + '"'
        helper = SOURCE + ('../database/tests/' if path.startswith('qa/') else '') + 'c07_06_fixture_root.sh"'
        launch = re.search(r'^docker run --rm (?:-d --network none|--network none -d) --name ', body, re.M)
        need(launch is not None, 'launch mutation anchor absent')
        launch = launch[0]
        mutations = (
            (helper, '# '+helper),
            ('crecisol_qa_root_create '+name, '# crecisol_qa_root_create '+name),
            ('crecisol_qa_root_prove\n', '# crecisol_qa_root_prove\n'),
            ('trap cleanup EXIT', 'true'),
            ('local status=$?', 'local status=0'),
            ('crecisol_qa_root_cleanup'+(' restore-socket-owner' if socket else ''), 'true'),
            (launch, launch.replace('--network none', '--network bridge')),
            (launch, launch.replace('--network none', '--network none --privileged')),
            ('MYSQL_ROOT_HOST=localhost', 'MYSQL_ROOT_HOST=%'),
            ('MYSQL_ROOT_PASSWORD_FILE=/run/crecisol-qa-credentials/password', 'MYSQL_ALLOW_EMPTY_PASSWORD=yes'),
            ('target=/run/crecisol-qa-credentials,readonly', 'target=/run/crecisol-qa-credentials'),
            ('--cidfile', '--name'),
            (CLIENT, '--no-defaults'),
        )
        mutations += ((body, body + '\ndocker exec -e MYSQL_PWD=x '+name+' mysql -uroot -e "SELECT 1"\n'),)
        if socket:
            mutations += (
                ('crecisol_qa_socket_create\n', ''),
                ('crecisol_qa_socket_create\n', 'crecisol_qa_socket_create\ncrecisol_qa_socket_create\n'),
                ('trap cleanup EXIT\ncrecisol_qa_socket_create', 'crecisol_qa_socket_create\ntrap cleanup EXIT'),
                ('crecisol_qa_socket_cleanup || status=1', 'true'),
                ('crecisol_qa_socket_cleanup || status=1', 'crecisol_qa_socket_cleanup || status=1\n  crecisol_qa_socket_cleanup || status=1'),
                ('trap cleanup EXIT', 'SOCKET_DIR="foreign"\ntrap cleanup EXIT'),
                ('crecisol_qa_root_cleanup restore-socket-owner || status=1\n  crecisol_qa_socket_cleanup || status=1',
                 'crecisol_qa_socket_cleanup || status=1\n  crecisol_qa_root_cleanup restore-socket-owner || status=1'),
            )
        for old, new in mutations:
            need(old in body, 'mutation anchor absent: '+path)
            try:
                validate_fixture(path, body.replace(old, new, 1))
            except (AssertionError, ValueError):
                controls += 1
            else:
                raise AssertionError('unsafe mutation accepted: '+path+' '+old)
    print(f'PASS C07-06 I03 fixture source contract: {controls} controls; no runtime claims')


if __name__ == '__main__':
    need(sys.argv[1:] == ['--self-test'], 'invalid invocation')
    self_test(ROOT)

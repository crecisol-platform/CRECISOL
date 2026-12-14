#!/usr/bin/env python3
"""Exact I03 successor scope; preserve I02 as historical evidence, never a current PASS."""
from functools import lru_cache
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[1]
BASE = '960bed0d986b66a955950f7dd1f509a8c2f80658'
TREE = 'b00f534a6b71ac99280b7c79b13ec3abde7f7ddc'
REPO = 'crecisol-platform/CRECISOL'
REPO_ID = '1450414592'
BRANCH = 'feature/c07-06-i03-image-inventory'
MODIFIED = (
    'database/tests/c06_04_abac_mysql.sh',
    'qa/c07_06_sast_process.mjs',
    'database/tests/c06_06_exceptional_mysql.sh',
    'database/tests/c06_07_privacy_mysql.sh',
    'database/tests/c06_08_scoped_query_mysql.sh',
    'database/tests/c06_09_delivery_mysql.sh',
    'database/tests/c06_10_offensive_mysql.sh',
    'qa/c05_operational_flow_e2e.mjs',
    'qa/c05_01_preparation_audits.py',
    'qa/c06_02_role_model_audit.py',
    'qa/c06_03_context_audits.py',
    'qa/c06_04_abac_audits.py',
    'qa/c06_05_stepup_audits.py',
    'qa/c06_06_exceptional_scope.py',
    'qa/c06_07_privacy_audits.py',
    'qa/c06_07_privacy_scope.py',
    'qa/c06_08_query_scope.py',
    'qa/c06_09_delivery_scope.py',
    'qa/c06_10_offensive_scope.py',
    'qa/c06_11_delegated_role_scope.py',
    'qa/c07_03_i13_scope.py',
    'qa/c07_06_i02_regression_scope.py',
    '.github/workflows/c01-07-regression.yml',
    '.github/workflows/c03-07-outbox.yml',
    '.github/workflows/c05-02-invitations.yml',
    '.github/workflows/c05-02-mysql-ledger.yml',
    '.github/workflows/c07-06-sast.yml',
    'database/tests/c01_03_mysql_smoke.sh',
    'database/tests/c01_04_api_mysql_smoke.sh',
    'database/tests/c03_04_revision_reader_smoke.sh',
    'database/tests/c03_07_outbox_mysql_smoke.sh',
    'database/tests/c04_02_application_schema_smoke.sh',
    'database/tests/c04_02_shared_integrity_smoke.sh',
    'database/tests/c04_07_idempotency_smoke.sh',
    'database/tests/c04_08_lifecycle_smoke.sh',
    'database/tests/c04_09_guarded_smoke.sh',
    'database/tests/c04_09_migration_smoke.sh',
    'database/tests/c04_10_isolation_smoke.sh',
    'database/tests/c04_11_offensive_sql.sh',
    'database/tests/c05_02_invitation_atomic_smoke.sh',
    'qa/c01_03_three_audits.py',
    'qa/c01_07_real_stack.sh',
    'qa/c04_01_mysql_startup_audits.py',
    'qa/c04_02_preparation_audits.py',
    'qa/c04_07_idempotency_audits.py',
    'qa/c04_08_lifecycle_audits.py',
    'qa/c04_10_artifact_audits.py',
    'qa/c04_11_offensive_audits.py',
    'qa/c04_12_integral_audits.py',
    'qa/c05_02_invitations_audits.py',
    'qa/c05_02_mysql_adapter_audits.py',
    'qa/c05_sha1_exclusive_audits.py',
    'qa/c07_06_process_review.mjs',
    'qa/c07_06_sast.mjs',
)
ADDED = (
    'qa/c07_06_factor_replacement_capture.mjs',
    'qa/c07_06_factor_wire.test.mjs',
    '.github/workflows/c07-06-images.yml',
    'database/tests/c07_06_fixture_root.sh',
    'docs/c07/C07_06_I03_PREPARACION.md',
    'docs/c07/C07_06_I03_SAST_TRIAGE.json',
    'docs/c07/C07_06_I03_TRIAGE.json',
    'qa/c07_06_image_config.py',
    'qa/c07_06_image_fixture_contract.py',
    'qa/c07_06_image_fixture_root_test.sh',
    'qa/c07_06_image_inventory.py',
    'qa/c07_06_image_layer.py',
    'qa/c07_06_image_mysql_credentials.py',
    'qa/c07_06_image_package_evidence.py',
    'qa/c07_06_image_report.py',
    'qa/c07_06_image_review.py',
    'qa/c07_06_image_run.py',
    'qa/c07_06_image_schema.py',
    'qa/c07_06_image_successor_scope.py',
    'qa/c07_06_image_transport.py',
    'qa/c07_06_image_trivy_candidate.py',
)
EXPECTED = {**dict.fromkeys(MODIFIED, 'M'), **dict.fromkeys(ADDED, 'A')}
PINS = {
    'database/tests/c06_04_abac_mysql.sh': 'bae0e276e0a27889ae3ddecbdee3f2b6fc56e8cd',
    'database/tests/c06_06_exceptional_mysql.sh': 'e5ae0727ced15d0d40407c9062be9219e65f449f',
    'database/tests/c06_07_privacy_mysql.sh': 'c528a62d3138a517e9f485a0c0b77ef534f84e15',
    'database/tests/c06_08_scoped_query_mysql.sh': 'd332d17fc4f47ab0442d29248f6b72561d8bd58d',
    'database/tests/c06_09_delivery_mysql.sh': 'f9ebe052f064ff235dc60e7adeadd12e9ded0125',
    'database/tests/c06_10_offensive_mysql.sh': 'ddac42e297a80ec85f0ca8c47d7050a665a1b91e',
    'database/tests/c01_03_mysql_smoke.sh': 'da1380bab3e6f099a1fdd6d2c4d0398363f9ceb1',
    'database/tests/c01_04_api_mysql_smoke.sh': '78d5b5d24823663c35d7d5e056507c79fa1331fa',
    'database/tests/c03_04_revision_reader_smoke.sh': '2dd4e467267badd4ac54b3eb6e06c45e03de8fa7',
    'database/tests/c03_07_outbox_mysql_smoke.sh': 'fc158feb5c83861e24841210397e157b43fb7f5e',
    'qa/c01_07_real_stack.sh': '5f8ec78f999477f595c8048d949c683ab142fe69',
    'database/tests/c04_02_application_schema_smoke.sh': '986b8c4cd82dc9e83c2ff0dad9575de52f0e539c',
    'database/tests/c04_02_shared_integrity_smoke.sh': '9a54ad222ccd148e41392968659305c67a66d103',
    'database/tests/c04_07_idempotency_smoke.sh': '8e2ca4c8b9beccb899029fe898846cf0a21bb045',
    'database/tests/c04_08_lifecycle_smoke.sh': '70fed40f904c03a719d581b255c6be654e59fe11',
    'database/tests/c04_09_guarded_smoke.sh': 'd8763e9edf89d3ec10bdc00dd31ef1d5972b0e29',
    'database/tests/c04_09_migration_smoke.sh': '84fedb27b1b5a2deee903e2ca8cd6de091638462',
    'database/tests/c04_10_isolation_smoke.sh': '348bfe8cbe307d44554b5ddf830ae7bf5f826a45',
    'database/tests/c04_11_offensive_sql.sh': '9d1a97e7de5b507ce107d14f3a3ec642c78b5eff',
    'database/tests/c05_02_invitation_atomic_smoke.sh': '3dfa1055a5ed7e2e5b44c33188ffa215fc6e8a3d',
    'database/tests/c07_06_fixture_root.sh': '0d2bc823ac535057f2db6003f4bf4ad0e153b1ce',
    'qa/c07_06_image_fixture_contract.py': '8db509a7e2255e863f83f18a8d1f829abf6b7d5e',
}


# Exact reviewed routing successors; historical I02 is replayed at its immutable tree.
REGRESSION_PINS = {
    'qa/c07_06_image_trivy_candidate.py': '65bd0958a4845f290279f9e49eebe659690a1945',
    'qa/c07_06_sast_process.mjs': '7ede74188ce3b9f07b0fe50c5a465b2376fdab59',
    'qa/c05_operational_flow_e2e.mjs': '2ee162fa4088a378b07dc9fc816ed3f819fa0584',
    'qa/c07_06_factor_replacement_capture.mjs': 'a5440a7423435af853139bdedb359691c88fe759',
    'qa/c07_06_factor_wire.test.mjs': 'd596d97c585a9acc4186abc52d5e2898479c6765',
    'qa/c05_01_preparation_audits.py': '164a8e77ea2b970b4e2e14da6213840a28c98dd8',
    'qa/c06_02_role_model_audit.py': '073a84a3a50ab394e5302eba178f791e9ee8884c',
    'qa/c06_03_context_audits.py': '36beffdfa3d8a5c62f9aca0fc160bd4fb2b7b213',
    'qa/c06_04_abac_audits.py': '32fed037ad9735a95d91706db54d459deb69e4c1',
    'qa/c06_05_stepup_audits.py': 'd5337c9d398821c532573dcbe9ac57b622b28082',
    'qa/c06_06_exceptional_scope.py': 'a7f574c3dee30e7c55fcb77fda70e6e4ca7b9a50',
    'qa/c06_07_privacy_audits.py': '25f5f7fe33fc1db59885a804bba05d05a3671457',
    'qa/c06_07_privacy_scope.py': '0e674ae3e47fd05e1486c32328e440f5385b0531',
    'qa/c06_08_query_scope.py': '8d1c96d887aa61834a4e4ff349750dd223385cdb',
    'qa/c06_09_delivery_scope.py': 'b3e263eaa03e725d91aefef351959ced32b10096',
    'qa/c06_10_offensive_scope.py': 'ae63c07135b9ec0d519c3343a77b3fb3f9a834f4',
    'qa/c06_11_delegated_role_scope.py': 'a823cb82fb6c6d21aca59ce7a089c77d256b57b4',
    'qa/c07_03_i13_scope.py': '94967b574f6ba6fb4392512f0122513bddcd0c57',
    'qa/c07_06_i02_regression_scope.py': 'e055e2c254a4a9f8ec3bc7a69ba1689d8377c78b',
    '.github/workflows/c05-02-invitations.yml': '470968ae5ac6a701d6eb45a929d351461065e58c',
}


def need(ok, why):
    if not ok:
        raise AssertionError('I03 successor scope NO-GO: ' + why)


def git(root, *args):
    r = subprocess.run(['git', '-C', str(root), '-c', 'core.hooksPath=/dev/null', *args],
                       capture_output=True, timeout=120, check=False)
    need(r.returncode == 0, 'git operation failed: ' + args[0])
    return r.stdout


def rev(root, spec):
    value = git(root, 'rev-parse', '--verify', spec).decode('ascii').strip()
    need(re.fullmatch(r'[0-9a-f]{40}', value) is not None, 'invalid object identity')
    return value


def check_event(root, env, base, head, candidate):
    need(env.get('GITHUB_ACTIONS') == 'true' and env.get('RUNNER_ENVIRONMENT') == 'github-hosted' and
         env.get('GITHUB_REPOSITORY') == REPO and env.get('GITHUB_REPOSITORY_ID') == REPO_ID and
         env.get('GITHUB_SHA') == head, 'wrong hosted identity or tested SHA')
    event = env.get('GITHUB_EVENT_NAME')
    if event == 'pull_request':
        need(env.get('GITHUB_BASE_REF') == 'dev' and env.get('GITHUB_HEAD_REF') == BRANCH and
             rev(root, 'origin/dev') == base, 'wrong PR refs or baseline')
        data = json.loads(Path(env['GITHUB_EVENT_PATH']).read_text(encoding='utf-8'))['pull_request']
        for endpoint, sha, ref in (('base', base, 'dev'), ('head', candidate, BRANCH)):
            e = data[endpoint]
            need(e['sha'] == sha and e['ref'] == ref and str(e['repo']['id']) == REPO_ID and
                 e['repo']['full_name'] == REPO, 'wrong PR endpoint identity')
    elif event == 'push':
        need(env.get('GITHUB_REF') == 'refs/heads/dev', 'wrong push destination')
    else:
        raise AssertionError('I03 successor scope NO-GO: unsupported event')


def verify(root, base, tree, expected, pins, env):
    need(rev(root, base + '^{tree}') == tree, 'wrong approved tree')
    head = rev(root, 'HEAD')
    parents = git(root, 'rev-list', '--parents', '-n', '1', head).decode('ascii').split()
    need(len(parents) == 3 and parents[0] == head and parents[1] == base, 'wrong merge parents')
    candidate = parents[2]
    need(rev(root, head + '^{tree}') == rev(root, candidate + '^{tree}') and
         git(root, 'merge-base', base, candidate).decode('ascii').strip() == base,
         'candidate merge tree or ancestry drift')
    check_event(root, env, base, head, candidate)
    raw = git(root, 'diff', '--name-status', '-z', '--no-renames', base, head)
    need(raw.endswith(b'\0'), 'missing exact delta')
    parts = raw[:-1].split(b'\0')
    need(len(parts) % 2 == 0, 'malformed delta')
    actual = {}
    for i in range(0, len(parts), 2):
        status, path = parts[i].decode('ascii'), parts[i+1].decode('utf-8')
        need(path not in actual, 'duplicate delta')
        actual[path] = status
    need(actual == expected, 'exact path/status drift')
    git(root, 'diff', '--cached', '--quiet', head, '--')
    for path, status in actual.items():
        entry = git(root, 'ls-tree', head, '--', path).decode('utf-8').split('\t', 1)[0].split()
        need(len(entry) == 3 and entry[0] in ('100644', '100755') and entry[1] == 'blob', 'unsafe file mode')
        if status == 'M':
            old = git(root, 'ls-tree', base, '--', path).decode('utf-8').split('\t', 1)[0].split()
            need(old[:2] == entry[:2], 'existing mode drift')
        source = root / path
        need(source.is_file() and not source.is_symlink() and source.resolve().is_relative_to(root.resolve()), 'unsafe source path')
        need(git(root, 'hash-object', '--no-filters', '--', path).decode('ascii').strip() == entry[2], 'changed working bytes')
        if path in pins:
            need(entry[2] == pins[path], 'reviewed fixture blob drift')
    need(set(pins).issubset(actual), 'missing reviewed fixture')
    return sorted(actual)


def current():
    need(len(EXPECTED) == 75 and len(PINS) == 22 and len(REGRESSION_PINS) == 20 and
         not set(PINS).intersection(REGRESSION_PINS), 'invalid exact scope manifest')
    paths = verify(ROOT, BASE, TREE, EXPECTED, {**PINS, **REGRESSION_PINS}, os.environ)
    from c07_06_source_guard import snapshot
    snapshot(ROOT)
    from c07_06_image_fixture_contract import FIXTURES, require_private_fixture
    need(len(FIXTURES) == 20 and set(FIXTURES).issubset(PINS), 'fixture binding drift')
    for path in FIXTURES:
        require_private_fixture(ROOT, path, (ROOT / path).read_text(encoding='utf-8'))
    print('PASS I03 exact successor scope: 75 paths, 20 private-root fixtures, pinned regression routes; historical replay separate', flush=True)
    return paths


def require_current_paths(paths):
    need(len(paths) == len(EXPECTED) and set(paths) == set(EXPECTED), 'exact I03 caller paths')
    verified = current()
    need(len(verified) == len(paths) and set(verified) == set(paths), 'I03 caller/current scope mismatch')
    return paths


def replay_i02():
    current()
    _replay_i02_tree()


@lru_cache(maxsize=1)
def _replay_i02_tree():
    # Run the original exact I02 guard at its approved integrated tree, not with a relaxed pin.
    # This is historical evidence only. The caller must separately scan current HEAD.
    with tempfile.TemporaryDirectory(prefix='crecisol-i03-i02-') as tmp:
        checkout = Path(tmp) / 'tree'
        git(ROOT, 'worktree', 'add', '--detach', str(checkout), BASE)
        try:
            need(rev(checkout, 'HEAD') == BASE and rev(checkout, 'HEAD^{tree}') == TREE, 'historical tree drift')
            env = os.environ.copy()
            for key in tuple(env):
                if key.startswith('GITHUB_') or key.startswith('RUNNER_'):
                    env.pop(key)
            for script, mode in (('qa/c07_06_i02_regression_scope.py', '--current'),
                                 ('qa/test_c07_06_xml_successor.py', '--current')):
                result = subprocess.run([sys.executable, '-B', str(checkout / script), mode], cwd=checkout,
                                        env=env, timeout=360, check=False)
                need(result.returncode == 0, 'historical I02 proof rejected')
        finally:
            git(ROOT, 'worktree', 'remove', '--force', str(checkout))
    print('PASS I03 historical I02 replay on approved tree; current SAST still required', flush=True)


def self_test():
    count = 0
    with tempfile.TemporaryDirectory(prefix='crecisol-i03-scope-test-') as tmp:
        root = Path(tmp) / 'repo'
        root.mkdir()
        git(root, 'init', '-q', '-b', 'dev')
        git(root, 'config', 'user.name', 'Synthetic fixture')
        git(root, 'config', 'user.email', 'fixture@example.test')
        (root / 'existing').write_text('old\n')
        git(root, 'add', '--', 'existing')
        git(root, 'commit', '-qm', 'base')
        base, tree = rev(root, 'HEAD'), rev(root, 'HEAD^{tree}')
        git(root, 'update-ref', 'refs/remotes/origin/dev', base)
        git(root, 'checkout', '-qb', BRANCH)
        (root / 'existing').write_text('new\n')
        (root / 'added').write_text('fixture\n')
        git(root, 'add', '--', 'existing', 'added')
        git(root, 'commit', '-qm', 'candidate')
        candidate = rev(root, 'HEAD')
        git(root, 'checkout', '-q', 'dev')
        git(root, 'merge', '-q', '--no-ff', '-m', 'merge', candidate)
        head = rev(root, 'HEAD')
        expected = {'existing': 'M', 'added': 'A'}
        pins = {'existing': rev(root, 'HEAD:existing'), 'added': rev(root, 'HEAD:added')}
        event_path = Path(tmp) / 'event.json'
        repo = {'id': int(REPO_ID), 'full_name': REPO}
        data = {'pull_request': {'base': {'sha': base, 'ref': 'dev', 'repo': repo},
                                 'head': {'sha': candidate, 'ref': BRANCH, 'repo': repo}}}
        event_path.write_text(json.dumps(data))
        env = {'GITHUB_ACTIONS': 'true', 'RUNNER_ENVIRONMENT': 'github-hosted',
               'GITHUB_REPOSITORY': REPO, 'GITHUB_REPOSITORY_ID': REPO_ID,
               'GITHUB_SHA': head, 'GITHUB_EVENT_NAME': 'pull_request',
               'GITHUB_HEAD_REF': BRANCH, 'GITHUB_BASE_REF': 'dev', 'GITHUB_EVENT_PATH': str(event_path)}
        def run(**kw):
            return verify(root, kw.get('base', base), kw.get('tree', tree),
                          kw.get('expected', expected), kw.get('pins', pins), kw.get('env', env))
        def reject(**kw):
            nonlocal count
            try:
                run(**kw)
            except (AssertionError, ValueError, KeyError):
                count += 1
                return
            raise AssertionError('unsafe successor scope accepted')
        need(run() == ['added', 'existing'], 'valid PR rejected')
        count += 1
        push = {**env, 'GITHUB_EVENT_NAME': 'push', 'GITHUB_REF': 'refs/heads/dev'}
        need(run(env=push) == ['added', 'existing'], 'valid push rejected')
        count += 1
        for key, value in (('GITHUB_REPOSITORY', 'other/repo'), ('GITHUB_REPOSITORY_ID', '0'),
                           ('GITHUB_SHA', candidate), ('GITHUB_BASE_REF', 'main'), ('GITHUB_HEAD_REF', 'other'),
                           ('RUNNER_ENVIRONMENT', 'self-hosted'), ('GITHUB_EVENT_NAME', 'workflow_dispatch'),
                           ('GITHUB_ACTIONS', 'false')):
            reject(env={**env, key: value})
        reject(env={**push, 'GITHUB_REF': 'refs/heads/main'})
        reject(tree='a' * 40)
        reject(expected={'existing': 'M'})
        reject(expected={'existing': 'M', 'added': 'M'})
        reject(pins={**pins, 'added': 'a' * 40})
        reject(pins={**pins, 'missing': 'a' * 40})
        bad = json.loads(json.dumps(data))
        bad['pull_request']['head']['repo']['id'] = 0
        event_path.write_text(json.dumps(bad))
        reject()
        event_path.write_text(json.dumps(data))
        (root / 'added').write_text('tampered\n')
        reject()
        git(root, 'checkout', '--', 'added')
        (root / 'added').unlink()
        (root / 'added').symlink_to(root / 'existing')
        reject()
        git(root, 'checkout', '--', 'added')
        (root / 'existing').write_text('staged\n')
        git(root, 'add', '--', 'existing')
        reject()
        git(root, 'reset', '--hard', head)
        git(root, 'checkout', '--detach', candidate)
        reject(env={**env, 'GITHUB_SHA': candidate})
    from unittest.mock import patch
    caller = sorted(EXPECTED)
    with patch(__name__ + '.current', return_value=caller) as verified:
        need(require_current_paths(caller) == caller and verified.call_count == 1, 'valid caller rejected')
        count += 1
        for bad in (caller[:-1], caller + [caller[0]], caller + ['backend/src/unreviewed.cs'],
                    caller + ['database/migrations/unreviewed.sql'], []):
            try:
                require_current_paths(bad)
            except AssertionError:
                count += 1
            else:
                raise AssertionError('unsafe caller accepted')
        need(verified.call_count == 1, 'invalid caller reached expensive verification')
        count += 1
    with patch(__name__ + '.current', return_value=caller[:-1]):
        try:
            require_current_paths(caller)
        except AssertionError:
            count += 1
        else:
            raise AssertionError('unverified caller accepted')
    print(f'PASS I03 successor scope: {count} controls over real synthetic Git merge and adversarial inputs')


if __name__ == '__main__':
    need(sys.argv[1:] in (['--current'], ['--replay-i02'], ['--self-test']), 'invalid invocation')
    {'--current': current, '--replay-i02': replay_i02, '--self-test': self_test}[sys.argv[1]]()

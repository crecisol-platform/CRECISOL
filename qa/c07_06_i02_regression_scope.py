#!/usr/bin/env python3
"""C07-06 I02 exact successor scope and immutable historical regression replay."""
from functools import lru_cache
import os
from pathlib import Path
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[1]
BASE = '9071c84f3d2927a6d2f80e1d5ef5917a2a67aaef'
TREE = 'fa7bf9172f23524ebea94f5bb0b124092d212714'
I19_CANDIDATE = '8a7d6cb1bf93b1c8b30f9c5cd9e90455b78a6e17'
I19_MERGE = 'c28b1d66ae8daf47e70a2d300e94ccc003bbc17c'
I19_TREE = '268516d0a7b43b74c330541a42b1395f744cfd4c'
MARKER = 'docs/c07/C07_06_I02_SAST.md'
DIRECT = ('qa/c06_02_role_model_audit.py', 'qa/c06_03_context_audits.py',
          'qa/c06_04_abac_audits.py', 'qa/c06_05_stepup_audits.py')
SCOPES = ('qa/c06_06_exceptional_scope.py', 'qa/c06_07_privacy_scope.py',
          'qa/c06_08_query_scope.py', 'qa/c06_09_delivery_scope.py', 'qa/c06_10_offensive_scope.py')
PRIVACY = 'qa/c06_07_privacy_audits.py'
DELEGATION = 'qa/c06_11_delegated_role_scope.py'
COMMENT = '    # Explicit sequential successor: preserve every other historical audit.\n'
DISPATCH = '    if "' + MARKER + '" in changed:\n        from c07_06_i02_regression_scope import require_current_paths\n        return require_current_paths(changed)\n'
DELEGATION_DISPATCH = DISPATCH.replace('changed', 'paths')
HISTORY = 'def reviewed_c07_successor_history():\n'
HISTORY_ROUTE = ('    if (ROOT/"' + MARKER + '").is_file():\n'
                 '        from c07_06_i02_regression_scope import verify_historical_i19\n'
                 '        verify_historical_i19()\n'
                 '        return "e54ef0d837958555445198f1e802382ddbc73652"\n')
OLD_MAIN = ('    need(os.environ.get("GITHUB_EVENT_NAME")=="pull_request" and os.environ.get("GITHUB_BASE_REF")=="dev","only draft candidate PR to dev")\n'
            '    paths=git("diff","--name-only",BASE,end).splitlines()\n'
            '    require_exact(paths)\n'
            '    pr_paths=require_exact(git("diff","--name-only","origin/dev...HEAD").splitlines())\n')
NEW_MAIN = ('    paths=git("diff","--name-only",BASE,end).splitlines()\n'
            '    require_exact(paths)\n'
            '    if (ROOT/"' + MARKER + '").is_file():\n'
            '        from c07_06_i02_regression_scope import current_paths\n'
            '        pr_paths=require_exact(current_paths())\n'
            '    else:\n'
            '        need(os.environ.get("GITHUB_EVENT_NAME")=="pull_request" and os.environ.get("GITHUB_BASE_REF")=="dev","only draft candidate PR to dev")\n'
            '        pr_paths=require_exact(git("diff","--name-only","origin/dev...HEAD").splitlines())\n')
OLD_ROLE = '    current=(ROOT/"qa/c06_02_role_model_audit.py").read_text(encoding="utf-8").strip()\n'
NEW_ROLE = ('    if (ROOT/"' + MARKER + '").is_file():\n'
            '        from c07_06_i02_regression_scope import historical_route_text\n'
            '        current=historical_route_text("qa/c06_02_role_model_audit.py").strip()\n'
            '    else:\n        ' + OLD_ROLE.lstrip())
PRIVACY_END = '"docs/c06/C06_10_ESPECIFICACION.md","docs/c06/C06_11_DELEGACION_EFECTIVA_DISENO_Y_POLITICA.md")) else "HEAD"'
C05 = 'qa/c05_sha1_exclusive_audits.py'
C05_ANCHOR = ' ensure(bool(paths), "empty current change scope")\n'
C05_DISPATCH = (C05_ANCHOR + ' if "' + MARKER + '" in paths:\n'
                '  from c07_06_i02_regression_scope import require_current_paths\n'
                '  return len(require_current_paths(paths))\n')
C05_REVIEWED = {
    'qa/c07_06_process_review.mjs': 'e39e59d316c43d6788ece8dd02c535a3dafbe703',
    'qa/c07_03_i37_mysql_readiness.py': '2ca1bf62e33dc069557427f1c1521c15617942ed',
    'qa/c03_09_local_baseline.py': 'fb9f7ebcc321f37d1b679647f4b4061fc460ccd0',
    'qa/test_c03_09_local_baseline.py': 'd4ea4022120bd92a28305a1048c57bc384057d1b',
    'qa/c07_06_angular_provenance.mjs': 'fddb8b88e4463e224122af989d835419818a8ae3',
    'qa/c07_06_angular_provenance.test.mjs': '5601a664d6586368fdf25779d02db2d9a2d76175',
    'docs/c07/C07_06_I02_ANGULAR_PROVENANCE.json': 'b4c5640c861972f04cda6f49f2bf2d11f9c13ba6',
    'qa/c07_06_sast_html_rules.py': 'd94f7c14c6df24f4a19def50a92cd9ddae5bcd85',
    'qa/c07_06_sast_html_route.mjs': '975340609ea6721f82b0c94fed221a361dad0ed5',
    'qa/c03_10_integral_audits.py': '91adddbcc94aac8a7eb86d2d5c77b494ec2818c1',
    'qa/c07_06_sast_native.py': '112772d83124ffe2071bcfce422e409ce9b9d0ea',
    'qa/c07_06_sast_triage.mjs': 'b56f82876b18b3c6662a24e46f77620273c27cab',
    'qa/c07_06_angular_guard.mjs': '704c607979b46348772ca3b91399b5115d3361c6',
    'qa/c07_06_angular_guard.test.mjs': '76c9f15ca8781eaf1886c14a93d09c067424bbdc',
    'qa/master_source_guard.py': 'fc6e60b47929a63d611abca7005ad94a1d128719',
    'qa/test_c07_06_master_bytes.py': 'f97cd96c09f67af2c47eaf60091708b67dd84d5b',
    '.github/workflows/c07-01-requirements.yml': '61adb240400ec3ad3acc1153edeb45a33256f4f6',
    '.github/workflows/c07-02-design.yml': '7426486f44e3efd3bca9cd795515c36738a33fd0',
    'database/tests/c06_11_owner_ceiling_storage_fixture.sh': '203854449124ce14cfefbad749c8148ec0cf017c',
    'database/tests/c04_07_idempotency_smoke.sh': '90c787c63dbee3556b5cda5010ab2b78cf1f01d9',
    'qa/c07_06_sast.mjs': '12508052438ebe6144edf9e571b307942ab8315c',
    'qa/c07_06_sast_process.mjs': 'f804b1194f6929a72d061053fdf3f3a41bb22a12',
    '.github/workflows/c05-01-preparation.yml': 'a55aaac9ba5c1a779d4e63777194e2d2a7b1cce3',
    '.github/workflows/c05-institutional-ui-audits.yml': 'b51812add8f31261d88aded5308734e69e4ca441',
    'qa/c05_local_persistent.mjs': '706481e566f0c1582a75765f95299c868224c0df',
    'qa/c05_operational_flow_e2e.mjs': '2d7e9fb2b35d17698254b971be0f0bf5fcc79327',
    'qa/c07_06_mailbox_guard.mjs': '004c4c9c7543ecd79f087ef45dbb111765578497',
    'qa/c07_06_mailbox_guard.test.mjs': 'd4103e5ee733ecf9369d334ef316ec6fb1c57110',
    'qa/c07_06_preview_guard.mjs': '99924d1df1df97e623a206c74279ba121839d9bb',
    'qa/c07_06_preview_guard.test.mjs': '3434656a997661d9085b74eefc82528e29f91e8e',
}
XML_ROUTES = {
    "qa/c01_06_logo_candidate.py": (("import xml.etree.ElementTree as ET\n", "import c07_06_safe_xml as ET\n"),
        ("ET.fromstring(z.read(\"word/document.xml\"))", "ET.from_zip(z, \"word/document.xml\")"),
        ("ET.fromstring(z.read(\"word/_rels/document.xml.rels\"))", "ET.from_zip(z, \"word/_rels/document.xml.rels\")"),),
    "qa/c01_verify_source.py": (("import xml.etree.ElementTree as ET\n", "import c07_06_safe_xml as ET\n"),
        ("ET.fromstring(package.read('word/document.xml'))", "ET.from_zip(package, 'word/document.xml')"),),
    "qa/c02_01_source.py": (("import xml.etree.ElementTree as ET\n", "import c07_06_safe_xml as ET\n"),
        ("ET.fromstring(archive.read(\"word/document.xml\"))", "ET.from_zip(archive, \"word/document.xml\")"),),
    "qa/c03_01_source.py": (("import xml.etree.ElementTree as ET\n", "import c07_06_safe_xml as ET\n"),
        ("ET.fromstring(doc.read(\"word/document.xml\"))", "ET.from_zip(doc, \"word/document.xml\")"),
        ("ET.fromstring(project.read_text(encoding=\"utf-8\"))", "ET.parse(project).getroot()"),),
    "qa/c03_03_application_audits.py": (("import xml.etree.ElementTree as ET\n", "import c07_06_safe_xml as ET\n"),),
}
XML_ROUTES.update({
    "qa/c03_02_domain_audits.py": (("import xml.etree.ElementTree as ET\n", "import c07_06_safe_xml as ET\n"),),
    "qa/c03_04_infrastructure_audits.py": (("import xml.etree.ElementTree as ET\n", "import c07_06_safe_xml as ET\n"),),
    "qa/c03_05_api_audits.py": (("import xml.etree.ElementTree as ET\n", "import c07_06_safe_xml as ET\n"), ("ET.fromstring(read(TEST_PROJECT))", "ET.parse(TEST_PROJECT).getroot()"),),
    "qa/c03_06_module_audits.py": (("import xml.etree.ElementTree as ET\n", "import c07_06_safe_xml as ET\n"), ("ET.fromstring(read(CS_PROJ))", "ET.parse(CS_PROJ).getroot()"),),
    "qa/c03_07_outbox_audits.py": (("import xml.etree.ElementTree as ET\n", "import c07_06_safe_xml as ET\n"),),
    "qa/c03_08_local_config_audits.py": (("import xml.etree.ElementTree as ET\n", "import c07_06_safe_xml as ET\n"),),
    "qa/c04_01_normative_inventory.py": (("import xml.etree.ElementTree as ET\n", "import c07_06_safe_xml as ET\n"), ("ET.fromstring(z.read(\"word/document.xml\"))", "ET.from_zip(z, \"word/document.xml\")"),),
    "qa/c04_01_preparation_audits.py": (("import xml.etree.ElementTree as ET\n", "import c07_06_safe_xml as ET\n"), ("ET.fromstring(z.read(\"word/document.xml\"))", "ET.from_zip(z, \"word/document.xml\")"),),
    "qa/c05_01_preparation_audits.py": (("import xml.etree.ElementTree as ET\n", "import c07_06_safe_xml as ET\n"), ("ET.fromstring(z.read(\"word/document.xml\"))", "ET.from_zip(z, \"word/document.xml\")"),),
    "qa/c06_01_permissions_catalog_audit.py": (("import xml.etree.ElementTree as ET\n", "import c07_06_safe_xml as ET\n"), ("ET.fromstring(z.read(\"word/document.xml\"))", "ET.from_zip(z, \"word/document.xml\")"),),
    "qa/c07_01_requirements_audit.py": (("import xml.etree.ElementTree as ET\n", "import c07_06_safe_xml as ET\n"), ("ET.fromstring(z.read(\"word/document.xml\"))", "ET.from_zip(z, \"word/document.xml\")"),),
    "qa/commercial_master_audits.py": (("from xml.etree import ElementTree as ET\n", "import c07_06_safe_xml as ET\n"), ("ET.fromstring(z.read(\"word/document.xml\"))", "ET.from_zip(z, \"word/document.xml\")"),),
})
XML_ROUTES["qa/c05_01_preparation_audits.py"] += (
    ("    event_name = os.environ.get(\"GITHUB_EVENT_NAME\", \"\")\n", "    successor = (ROOT / \"docs/c07/C07_06_I02_SAST.md\").is_file()\n    if successor:\n        from c07_06_i02_regression_scope import current_paths\n        current_paths()\n    event_name = os.environ.get(\"GITHUB_EVENT_NAME\", \"\")\n"),
    ("        require(base.get(\"ref\") == \"dev\" and\n                head.get(\"ref\") == \"feature/c05-01-preparacion-identidad-20261112\",\n                \"Unexpected PR base/head refs\")", "        expected_head = (\"feature/c07-06-i02-sast\" if successor else\n                         \"feature/c05-01-preparacion-identidad-20261112\")\n        require(base.get(\"ref\") == \"dev\" and head.get(\"ref\") == expected_head,\n                \"Unexpected PR base/head refs\")"),
)
XML_ROUTES["qa/c07_01_requirements_audit.py"] += (
    ("def check_scope(matrix):\n", "def check_scope(matrix):\n    if (ROOT / \"docs/c07/C07_06_I02_SAST.md\").is_file():\n        from c07_06_i02_regression_scope import verify_historical_c07_01\n        verify_historical_c07_01()\n        return\n"),
)
XML_ROUTES['qa/c07_02_design_audit.py'] = (("def verify_scope(d):\n", "def verify_scope(d):\n    if (ROOT / \"docs/c07/C07_06_I02_SAST.md\").is_file():\n        from c07_06_i02_regression_scope import verify_historical_c07_02\n        verify_historical_c07_02()\n        return\n"),)
XML_ROUTES['qa/c07_03_i13_scope.py'] = (
    ("import xml.etree.ElementTree as ET\n", "import c07_06_safe_xml as ET\n"),
    ("    for path in PATHS:\n        need(git(\"rev-parse\", first + \":\" + path) == git(\"rev-parse\", \"HEAD:\" + path),\n             \"I13 audit drift requires explicit review \" + path)\n", "    for path in PATHS:\n        original = git(\"rev-parse\", first + \":\" + path)\n        current = git(\"rev-parse\", \"HEAD:\" + path)\n        if (path == \"qa/c07_03_i13_scope.py\" and original != current and\n                (ROOT / \"docs/c07/C07_06_I02_SAST.md\").is_file()):\n            from c07_06_i02_regression_scope import BASE as successor_base, current_paths\n            need(git(\"rev-parse\", successor_base + \":\" + path) == original,\n                 \"I13 original auditor differs from approved successor baseline\")\n            need(path in current_paths(), \"I13 bounded XML successor not verified\")\n        else:\n            need(original == current, \"I13 audit drift requires explicit review \" + path)\n"),
)
ROUTES = {**XML_ROUTES, C05: ((C05_ANCHOR, C05_DISPATCH),),
          **{p: ((COMMENT, COMMENT + DISPATCH),) for p in DIRECT},
          **{p: (('def require_exact(changed):\n', 'def require_exact(changed):\n' + DISPATCH),) for p in SCOPES},
          PRIVACY: ((PRIVACY_END, PRIVACY_END.replace(')) else', ',"' + MARKER + '")) else')),),
          DELEGATION: (('def require_exact(paths):\n', 'def require_exact(paths):\n' + DELEGATION_DISPATCH),
                       (HISTORY, HISTORY + HISTORY_ROUTE), (OLD_MAIN, NEW_MAIN), (OLD_ROLE, NEW_ROLE))}
MODIFIED = frozenset((*ROUTES, 'qa/c07_03_i37_mysql_readiness.py', 'qa/c03_09_local_baseline.py', 'qa/test_c03_09_local_baseline.py', 'qa/master_source_guard.py', 'qa/c03_10_integral_audits.py', '.github/workflows/c05-institutional-ui-audits.yml',
                      '.github/workflows/c05-01-preparation.yml',
                      'qa/c05_local_persistent.mjs', 'qa/c05_operational_flow_e2e.mjs',
                      '.github/workflows/c07-01-requirements.yml', '.github/workflows/c07-02-design.yml',
                      'database/tests/c06_11_owner_ceiling_storage_fixture.sh', 'database/tests/c04_07_idempotency_smoke.sh'))
ADDED = frozenset(('qa/c07_06_angular_provenance.mjs', 'qa/c07_06_angular_provenance.test.mjs', 'docs/c07/C07_06_I02_ANGULAR_PROVENANCE.json', 'qa/c07_06_sast_html_rules.py', 'qa/c07_06_sast_html_route.mjs',
                   'qa/c07_06_angular_guard.mjs', 'qa/c07_06_angular_guard.test.mjs',
                   'qa/test_c07_06_master_bytes.py', '.github/workflows/c07-06-sast.yml', MARKER, 'docs/c07/C07_06_I02_TRIAGE.json',
                   'qa/c07_06_mailbox_guard.mjs', 'qa/c07_06_mailbox_guard.test.mjs',
                   'qa/c07_06_preview_guard.mjs', 'qa/c07_06_preview_guard.test.mjs',
                   'qa/c07_06_sast.mjs', 'qa/c07_06_sast_engine.mjs', 'qa/c07_06_sast_native.py',
                   'qa/c07_06_sast_report.mjs', 'qa/c07_06_sast_triage.mjs', 'qa/c07_06_process_review.mjs',
                   'qa/c07_06_i02_regression_scope.py', 'qa/c07_06_safe_xml.py',
                   'qa/test_c07_06_xml_successor.py', 'qa/c07_06_sast_process.mjs'))
EXPECTED = {**dict.fromkeys(MODIFIED, 'M'), **dict.fromkeys(ADDED, 'A')}


def need(ok, reason):
    if not ok:
        raise AssertionError('C07-06 I02 regression scope NO-GO: ' + reason)


def git(root, *args):
    result = subprocess.run(['git', '-C', str(root), '-c', 'core.hooksPath=/dev/null', *args],
                            capture_output=True, timeout=120, check=False)
    need(result.returncode == 0, 'Git operation failed: ' + args[0])
    return result.stdout


def rev(root, ref):
    return git(root, 'rev-parse', '--verify', ref).decode('ascii').strip()


def delta(root, base):
    raw = git(root, 'diff', '--name-status', '-z', '--no-renames', base, 'HEAD')
    need(not raw or raw.endswith(b'\0'), 'invalid Git delta')
    parts = raw.split(b'\0')[:-1]
    need(len(parts) % 2 == 0, 'malformed Git delta')
    result = {}
    for offset in range(0, len(parts), 2):
        state, path = parts[offset].decode('ascii'), parts[offset+1].decode('utf-8')
        need(path not in result, 'duplicate Git delta')
        result[path] = state
    return result


def transform(path, original):
    for before, after in ROUTES[path]:
        before, after = before.encode(), after.encode()
        need(original.count(before) == 1, 'historic route anchor drift: ' + path)
        original = original.replace(before, after, 1)
    return original


def verify_delta(root, base, tree, expected, env):
    need(rev(root, base+'^{tree}') == tree and git(root, 'merge-base', base, 'HEAD').decode().strip() == base,
         'wrong approved baseline')
    event = env.get('GITHUB_EVENT_NAME')
    head = rev(root, 'HEAD')
    if event in ('pull_request', 'push'):
        parents = git(root, 'rev-list', '--parents', '-n', '1', 'HEAD').decode().split()
        need(len(parents) == 3 and parents[0] == head and parents[1] == base and
             rev(root, 'HEAD^{tree}') == rev(root, parents[2]+'^{tree}'), 'candidate/merge tree drift')
        need(env.get('GITHUB_SHA') == head, 'runner SHA mismatch')
        if event == 'pull_request':
            need(env.get('GITHUB_BASE_REF') == 'dev' and rev(root, 'origin/dev') == base, 'wrong PR base')
        else:
            need(env.get('GITHUB_REF') == 'refs/heads/dev', 'wrong push branch')
    else:
        need(event is None, 'unsupported event')
    actual = delta(root, base)
    need(actual == expected, 'exact current path/status drift')
    for path, state in actual.items():
        row = git(root, 'ls-tree', 'HEAD', '--', path).decode('utf-8').split('\t', 1)[0].split()
        need(len(row) == 3 and row[0] in ('100644', '100755') and row[1] == 'blob', 'unsafe changed file mode')
        if state == 'M':
            old = git(root, 'ls-tree', base, '--', path).decode('utf-8').split('\t', 1)[0].split()
            need(old[:2] == row[:2], 'changed existing file mode')
    return sorted(actual)


def verify_pinned(root, expected):
    for path, sha in expected.items():
        source = root/path
        need(source.is_file() and not source.is_symlink() and source.resolve().is_relative_to(root.resolve()),
             'unsafe reviewed C05 source: ' + path)
        need(rev(root, 'HEAD:'+path) == sha and git(root, 'hash-object', '--no-filters', '--', path).decode('ascii').strip() == sha,
             'reviewed C05 source drift: ' + path)
    return len(expected)


def _i03_active():
    return (ROOT / 'docs/c07/C07_06_I03_PREPARACION.md').is_file()


def historical_i02_paths():
    if _i03_active():
        from c07_06_image_successor_scope import replay_i02
        replay_i02()
        return sorted(EXPECTED)
    return current_paths()


def current_paths():
    if _i03_active():
        from c07_06_image_successor_scope import current
        return current()
    paths = verify_delta(ROOT, BASE, TREE, EXPECTED, os.environ)
    for path in ROUTES:
        original = git(ROOT, 'show', BASE+':'+path)
        expected = transform(path, original)
        compile(expected, path, 'exec')
        need(git(ROOT, 'show', 'HEAD:'+path) == expected and (ROOT/path).read_bytes() == expected,
             'historical auditor changed beyond exact routing: ' + path)
    verify_pinned(ROOT, C05_REVIEWED)
    verify_pinned(ROOT, {'qa/c07_06_safe_xml.py': 'a14f10b9adb9286780dd79109f405336ee56185b',
                         'qa/test_c07_06_xml_successor.py': '5287cbe5bf6ed25ad44fdf8949bfc1addd3ca5ee'})
    return paths


def require_current_paths(paths):
    if _i03_active():
        from c07_06_image_successor_scope import require_current_paths as require_i03
        return require_i03(paths)
    need(len(paths) == len(EXPECTED) and set(paths) == set(EXPECTED), 'exact successor paths')
    need(set(current_paths()) == set(paths), 'caller/current scope mismatch')
    return paths


def historical_route_text(path):
    need(path in ROUTES, 'unapproved historical route request')
    historical_i02_paths()
    return git(ROOT, 'show', BASE+':'+path).decode('utf-8')


def replay(root, candidate, merge, tree, base, audit):
    if root.resolve() == ROOT.resolve():
        approved = {
            'qa/c07_03_i19_scope.py': (I19_CANDIDATE, I19_MERGE, I19_TREE),
            'qa/c07_01_requirements_audit.py': ('d7b88b6ddc299e1e3fad205684055790fd616fe6', '8e4997332507c3cb8baf0e6a33df28ae8c78b9c0', '2805db1e34f2aeef1dd7d265ca8d5ab8b7fdb3a3'),
            'qa/c07_02_design_audit.py': ('55d5aa545651d1a64af0e71098b69a1283f0ea91', '076533f104c0d82b96de4c6db522dda07afe46ba', '3eda4dddc9c76095c8175e4926117dd42ab25f90'),
        }
        need(base == BASE and approved.get(audit) == (candidate, merge, tree), 'unapproved historical replay')
    else:
        need(audit in ('qa/audit.py', 'qa/missing.py'), 'unapproved replay fixture')
    need(git(root, 'merge-base', merge, base).decode().strip() == merge and
         rev(root, merge+'^2') == candidate and rev(root, merge+'^{tree}') == tree and
         rev(root, candidate+'^{tree}') == tree, 'historical candidate/integration identity mismatch')
    env = os.environ.copy()
    for name in ('GITHUB_EVENT_NAME', 'GITHUB_BASE_REF', 'GITHUB_HEAD_REF', 'GITHUB_REF', 'GITHUB_SHA'):
        env.pop(name, None)
    with tempfile.TemporaryDirectory(prefix='crecisol-i02-history-') as tmp:
        checkout = Path(tmp)/'tree'
        git(root, 'worktree', 'add', '--detach', str(checkout), candidate)
        try:
            need(rev(checkout, 'HEAD') == candidate and rev(checkout, 'HEAD^{tree}') == tree,
                 'historical checkout mismatch')
            script = checkout/audit
            need(script.is_file() and not script.is_symlink() and script.resolve() == script,
                 'unsafe historical replay source')
            row = git(checkout, 'ls-tree', 'HEAD', '--', audit).decode('ascii').split('\t', 1)[0].split()
            need(len(row) == 3 and row[0] in ('100644', '100755') and row[1] == 'blob',
                 'historical replay source mode')
            need(git(checkout, 'hash-object', '--no-filters', '--', audit).decode('ascii').strip() == row[2],
                 'historical replay source bytes changed')
            result = subprocess.run([sys.executable, str(script), 'C'], cwd=checkout, env=env,
                                    timeout=360, check=False)
            need(result.returncode == 0, 'historical replay failed')
        finally:
            git(root, 'worktree', 'remove', '--force', str(checkout))


@lru_cache(maxsize=1)
def replay_i19():
    replay(ROOT, I19_CANDIDATE, I19_MERGE, I19_TREE, BASE, 'qa/c07_03_i19_scope.py')


def verify_historical_i19():
    historical_i02_paths()
    for path in ('frontend/src', 'backend/src', 'database/migrations', 'database/operations',
                 'frontend/package.json', 'frontend/package-lock.json', 'docs/MASTER_REFERENCE.md',
                 'docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.docx', 'docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.pdf',
                 'qa/c07_03_i19_scope.py'):
        need(rev(ROOT, I19_MERGE+':'+path) == rev(ROOT, BASE+':'+path) == rev(ROOT, 'HEAD:'+path),
             'protected historical source drift: ' + path)
    replay_i19()
    print('PASS C07-06: verified live scope and original I19/I16 historical replay', flush=True)


def verify_historical_c07_01():
    historical_i02_paths()
    replay(ROOT, 'd7b88b6ddc299e1e3fad205684055790fd616fe6',
           '8e4997332507c3cb8baf0e6a33df28ae8c78b9c0',
           '2805db1e34f2aeef1dd7d265ca8d5ab8b7fdb3a3', BASE,
           'qa/c07_01_requirements_audit.py')
    print('PASS C07-06: verified live scope and original C07-01 documentary audit C replay', flush=True)


def verify_historical_c07_02():
    historical_i02_paths()
    replay(ROOT, '55d5aa545651d1a64af0e71098b69a1283f0ea91',
           '076533f104c0d82b96de4c6db522dda07afe46ba',
           '3eda4dddc9c76095c8175e4926117dd42ab25f90', BASE,
           'qa/c07_02_design_audit.py')
    print('PASS C07-06: verified live scope and original C07-02 design audit C replay', flush=True)


def self_test():
    count = 0
    def check(ok):
        nonlocal count
        need(ok, 'self-test assertion'); count += 1
    def reject(fn):
        nonlocal count
        try:
            fn()
        except AssertionError:
            count += 1; return
        raise AssertionError('hostile scope accepted')
    for path, pairs in ROUTES.items():
        raw = ''.join(old for old, _ in pairs).encode()
        check(transform(path, raw) == ''.join(new for _, new in pairs).encode())
        reject(lambda: transform(path, b'unexpected'))
    reject(lambda: require_current_paths([]))
    reject(lambda: require_current_paths([*EXPECTED, next(iter(EXPECTED))]))
    reject(lambda: require_current_paths([*EXPECTED, 'backend/src/unreviewed.cs']))
    with tempfile.TemporaryDirectory() as tmp:
        root = Path(tmp)
        git(root, 'init', '-q', '-b', 'dev')
        git(root, 'config', 'user.name', 'Fixture'); git(root, 'config', 'user.email', 'fixture@example.test')
        (root/'qa').mkdir(); (root/'qa/audit.py').write_text('import os,sys\nassert sys.argv[1:]==["C"] and "GITHUB_EVENT_NAME" not in os.environ\n')
        (root/'a').write_text('old'); git(root, 'add', '.'); git(root, 'commit', '-qm', 'base')
        base = rev(root, 'HEAD'); tree = rev(root, 'HEAD^{tree}')
        git(root, 'branch', 'origin/dev', base); git(root, 'checkout', '-qb', 'feature')
        (root/'a').write_text('new'); (root/'b').write_text('added')
        git(root, 'add', '.'); git(root, 'commit', '-qm', 'candidate')
        candidate = rev(root, 'HEAD'); candidate_tree = rev(root, 'HEAD^{tree}')
        expected = {'a':'M', 'b':'A'}
        check(verify_delta(root, base, tree, expected, {}) == ['a','b'])
        pins = {p:rev(root, 'HEAD:'+p) for p in ('a','b')}
        check(verify_pinned(root, pins) == 2)
        reject(lambda: verify_pinned(root, {**pins, 'a':'0'*40}))
        (root/'a').write_text('changed working copy')
        reject(lambda: verify_pinned(root, pins))
        (root/'a').write_text('new')
        (root/'b').unlink(); (root/'b').symlink_to('a')
        reject(lambda: verify_pinned(root, pins))
        (root/'b').unlink(); (root/'b').write_text('added')
        check(verify_pinned(root, pins) == 2)
        reject(lambda: verify_delta(root, base, tree, {'a':'M'}, {}))
        reject(lambda: verify_delta(root, base, tree, {'a':'A','b':'A'}, {}))
        reject(lambda: verify_delta(root, base, '0'*40, expected, {}))
        reject(lambda: verify_delta(root, base, tree, expected, {'GITHUB_EVENT_NAME':'workflow_dispatch'}))
        git(root, 'checkout', '-q', 'dev'); git(root, 'merge', '--no-ff', '-qm', 'merge', 'feature')
        merge = rev(root, 'HEAD'); pr = {'GITHUB_EVENT_NAME':'pull_request','GITHUB_BASE_REF':'dev','GITHUB_SHA':merge}
        post = {'GITHUB_EVENT_NAME':'push','GITHUB_REF':'refs/heads/dev','GITHUB_SHA':merge}
        check(verify_delta(root, base, tree, expected, pr) == ['a','b'])
        check(verify_delta(root, base, tree, expected, post) == ['a','b'])
        reject(lambda: verify_delta(root, base, tree, expected, {**pr,'GITHUB_BASE_REF':'main'}))
        reject(lambda: verify_delta(root, base, tree, expected, {**post,'GITHUB_REF':'refs/heads/main'}))
        reject(lambda: verify_delta(root, base, tree, expected, {**pr,'GITHUB_SHA':candidate}))
        replay(root, candidate, merge, candidate_tree, merge, 'qa/audit.py')
        check(git(root, 'worktree', 'list', '--porcelain').count(b'worktree ') == 1)
        reject(lambda: replay(root, candidate, merge, '0'*40, merge, 'qa/audit.py'))
        reject(lambda: replay(root, candidate, merge, candidate_tree, merge, 'qa/missing.py'))
        reject(lambda: replay(root, candidate, merge, candidate_tree, merge, 'qa/unreviewed.py'))
        check(git(root, 'worktree', 'list', '--porcelain').count(b'worktree ') == 1)
        (root/'c').write_text('unexpected'); git(root, 'add', '.'); git(root, 'commit', '-qm', 'extra')
        reject(lambda: verify_delta(root, base, tree, expected, {}))
        (root/'a').write_text('committed change'); git(root, 'add', 'a'); git(root, 'commit', '-qm', 'changed reviewed source')
        reject(lambda: verify_pinned(root, pins))
    print(f'PASS C07-06 I02 regression scope: {count} controls; real Git fixtures and historical replay')


if __name__ == '__main__':
    need(sys.argv[1:] in (['--self-test'], ['--current']), 'invalid mode')
    if sys.argv[1:] == ['--self-test']:
        self_test()
    else:
        print('PASS C07-06 I02 exact current scope: '+str(len(current_paths())))

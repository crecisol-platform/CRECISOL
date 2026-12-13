#!/usr/bin/env python3
"""Exact subset routing for a pinned Semgrep rule inventory.

Only four reviewed HTML-language rules are assigned to the native Angular
parser. Every other rule is retained byte-for-byte, including generic HTML
rules. Semgrep remains responsible for interpreting its own rule files.
"""
from hashlib import sha1, sha256
import json
from pathlib import Path
import re
import sys
from tempfile import TemporaryDirectory
import yaml

HTML_RULES = {
    'html/correctness/https-equiv.yaml': ('03a97b571954f96e7143af513f7fd2c851533406', 'https-equiv'),
    'html/security/audit/eval-detected.yaml': ('586057f7cce49291c56c379c4a0bdba40c243ed0', 'eval-detected'),
    'html/security/audit/insecure-document-method.yaml': ('8c0b9d361edd5c5db252743fb93e42347c264c69', 'insecure-document-method'),
    'html/security/plaintext-http-link.yaml': ('2ec997c98627a275885683108a77bd4e0d1efc8a', 'plaintext-http-link'),
}
HTML_GENERIC = {
    'html/best-practice/robots-denied.yaml': ('8a002a7264f1a1b3539b47418829a77523dc955c', 'robots-denied'),
    'html/security/audit/missing-integrity.yaml': ('120e46657afbe45608ec5fd1e196e58026768de7', 'missing-integrity'),
}
RULE_INVENTORY = 'e7fd4db764f3eb29014dbd43b0d967539073c0c091a43108c359a6b1101f4e15'
COUNTS = {'csharp':52,'javascript':173,'typescript':30,'python':337,'bash':6,'yaml':131,'html':6,'json':4,'dockerfile':37}


class RouteError(ValueError):
    """Diagnostic labels are fixed by this program, never raw rule contents."""


def need(ok, reason):
    if not ok:
        raise RouteError(reason)


def blob(data):
    return sha1(f'blob {len(data)}\0'.encode('ascii') + data).hexdigest()


def verify_html(data, digest, identity, language):
    need(digest == identity[0], 'html-blob-identity')
    doc = yaml.safe_load(data)
    need(isinstance(doc, dict) and isinstance(doc.get('rules'), list) and len(doc['rules']) == 1,
         'html-rule-shape')
    rule = doc['rules'][0]
    need(isinstance(rule, dict) and rule.get('id') == identity[1] and rule.get('languages') == [language],
         'html-rule-language-or-id')


def stage(source, destination, inventory, expected_html, expected_generic, expected_digest, counts=None):
    need(source.is_dir() and not source.is_symlink() and source.resolve() == source, 'source-directory')
    need(destination.parent == source.parent and not destination.exists() and not destination.is_symlink(),
         'output-directory')
    need(isinstance(inventory, list) and inventory, 'empty-inventory')
    raw = json.dumps(inventory, ensure_ascii=False, separators=(',', ':')).encode('utf-8')
    need(sha256(raw).hexdigest() == expected_digest, 'manifest-digest')
    need(expected_html and expected_generic and not set(expected_html).intersection(expected_generic), 'html-mapping')
    expected = {**expected_html, **expected_generic}
    paths, html_seen = set(), set()
    payloads = []
    actual_counts = dict.fromkeys(COUNTS, 0)
    total = 0
    for row in inventory:
        need(isinstance(row, list) and len(row) == 2, 'inventory-row')
        path, digest = row
        need(isinstance(path, str) and re.fullmatch(r'[A-Za-z0-9_. /-]+\.ya?ml', path, re.I) and
             not path.startswith('/') and not any(x in ('', '.', '..') for x in path.split('/')) and
             path.split('/')[0] in COUNTS and path not in paths and
             isinstance(digest, str) and re.fullmatch(r'[a-f0-9]{40}', digest), 'inventory-identity')
        paths.add(path)
        family = path.split('/')[0]
        actual_counts[family] += 1
        file = source / path
        need(file.is_file() and not file.is_symlink() and file.resolve() == file and file.stat().st_size <= 2*1024*1024,
             'rule-file-identity')
        data = file.read_bytes()
        total += len(data)
        need(total <= 32*1024*1024 and blob(data) == digest, 'rule-byte-identity')
        if family == 'html':
            need(path in expected, 'unmapped-html-file')
            language = 'html' if path in expected_html else 'generic'
            verify_html(data, digest, expected[path], language)
            html_seen.add(path)
        # Never parse or rewrite another language's config in Python. All of
        # its original bytes go to Semgrep, whose strict report must pass.
        if path not in expected_html:
            payloads.append((path, data, digest))
    actual = {p.relative_to(source).as_posix() for p in source.rglob('*') if p.is_file()}
    need(actual == paths and not any(p.is_symlink() for p in source.rglob('*')), 'source-tree')
    need(html_seen == set(expected), 'incomplete-html-family')
    need(counts is None or actual_counts == counts, 'family-counts')
    destination.mkdir(mode=0o700)
    for path, data, digest in payloads:
        target = destination / path
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(data)
        need(blob(target.read_bytes()) == digest, 'output-byte-identity')
    need({p.relative_to(destination).as_posix() for p in destination.rglob('*') if p.is_file()} == paths-set(expected_html),
         'output-tree')
    return len(paths), len(payloads), len(expected_generic)


def self_test():
    n = 0
    def check(ok):
        nonlocal n
        assert ok
        n += 1
    def reject(fn, reason):
        nonlocal n
        try:
            fn()
        except RouteError as exc:
            assert str(exc) == reason, (str(exc), reason)
            n += 1
            return
        raise AssertionError('unsafe HTML route accepted')
    with TemporaryDirectory(prefix='crecisol-html-rules-') as temp:
        root = Path(temp).resolve()
        source = root/'rules'; source.mkdir()
        def fixture(path, data):
            target = source/path; target.parent.mkdir(parents=True, exist_ok=True);target.write_bytes(data)
            return [path, blob(data)]
        def rule(name, lang):
            return f'rules:\n- id: {name}\n  languages: [{lang}]\n  pattern: example\n'.encode()
        a = fixture('html/semantic.yaml', rule('fixture-html', 'html'))
        b = fixture('html/generic.yaml', rule('fixture-generic', 'generic'))
        # A rule can use YAML features that PyYAML does not construct. This
        # synthetic input proves byte preservation, not Semgrep validity.
        c = fixture('python/other.yaml', b'rules:\n- !fixture {id: x, languages: [python]}\n')
        d = fixture('typescript/other.yaml', rule('fixture-extra', 'html'))
        rows = [a,b,c,d]; mapping = {a[0]:(a[1],'fixture-html')}; generic = {b[0]:(b[1],'fixture-generic')}
        digest = lambda x: sha256(json.dumps(x, separators=(',', ':')).encode()).hexdigest()
        def run(label, data=rows, rules=mapping, raw=generic, pin=None, counts=None):
            return stage(source, root/label, data, rules, raw, digest(data) if pin is None else pin, counts)
        check(run('ok') == (4,3,1))
        for p in (b,c,d):
            check((root/'ok'/p[0]).read_bytes() == (source/p[0]).read_bytes())
        check(not (root/'ok'/a[0]).exists())
        reject(lambda:run('wrong-digest', pin='0'*64), 'manifest-digest')
        reject(lambda:run('duplicate',rows+[a]), 'inventory-identity')
        reject(lambda:run('missing',rows[:-1]), 'source-tree')
        reject(lambda:run('wrong-hash',[[a[0],'0'*40],b,c,d]), 'rule-byte-identity')
        reject(lambda:run('wrong-rule',rules={a[0]:(a[1],'other')}), 'html-rule-language-or-id')
        reject(lambda:run('wrong-generic',raw={b[0]:(b[1],'other')}), 'html-rule-language-or-id')
        reject(lambda:run('wrong-pin',rules={a[0]:('0'*40,'fixture-html')}), 'html-blob-identity')
        reject(lambda:run('missing-map',rules={}), 'html-mapping')
        reject(lambda:run('overlap',rules={**mapping,**generic}), 'html-mapping')
        reject(lambda:run('path-traversal',rows+[['html/../outside.yaml','0'*40]]), 'inventory-identity')
        reject(lambda:run('ok'), 'output-directory')
        reject(lambda:run('counts',counts=COUNTS), 'family-counts')
        e = fixture('html/new.yaml',rule('unmapped','html'))
        reject(lambda:run('new-html',rows+[e]), 'unmapped-html-file')
        (source/e[0]).unlink()
        altered = fixture('html/semantic.yaml', rule('fixture-html','html, generic'))
        reject(lambda:run('mixed-language',[altered,b,c,d],{a[0]:(altered[1],'fixture-html')}), 'html-rule-language-or-id')
        a = fixture('html/semantic.yaml', rule('fixture-html','html'))
        (source/b[0]).unlink();(source/b[0]).symlink_to(source/c[0])
        reject(lambda:run('symlink'), 'rule-file-identity')
        (source/b[0]).unlink(); b = fixture('html/generic.yaml',rule('fixture-generic','generic'))
        (source/'unexpected').write_text('extra'); reject(lambda:run('extra'), 'source-tree')
        (source/'unexpected').unlink()
        (source/a[0]).unlink(); reject(lambda:run('missing-file'), 'rule-file-identity')
    print(f'PASS C07-06 exact HTML rule routing: {n} controls; real YAML and files, synthetic rules')


if __name__ == '__main__':
    try:
        if sys.argv[1:] == ['--self-test']:
            self_test()
        else:
            need(len(sys.argv) == 5 and sys.argv[1] == '--route', 'invalid-mode')
            source, dest, manifest = [Path(arg) for arg in sys.argv[2:]]
            need(manifest.is_file() and not manifest.is_symlink() and manifest.parent == source.parent and
                 manifest.stat().st_size <= 1024*1024, 'manifest-file')
            n, kept, generic = stage(source, dest, json.loads(manifest.read_text(encoding='utf-8')),
                                     HTML_RULES, HTML_GENERIC, RULE_INVENTORY, COUNTS)
            print(f'PASS C07-06 HTML language route: {n} exact pinned rule files; {kept} retained for Angular raw scan; 4 native HTML semantics; {generic} generic HTML files retained')
    except RouteError as exc:
        print('C07-06 HTML rule route NO-GO: '+str(exc), flush=True)
        sys.exit(1)
    except (ValueError, OSError, yaml.YAMLError):
        print('C07-06 HTML rule route NO-GO: invalid-manifest-yaml-or-filesystem', flush=True)
        sys.exit(1)

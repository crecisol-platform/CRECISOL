#!/usr/bin/env python3
"""Verify the exact pinned rule inventory and route only Angular HTML semantics.

The four HTML-language rules are covered by stricter native Angular policy.
All generic rules and all other rule files remain byte-identical. The original
full rule directory stays unchanged for every non-Angular target.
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
# SHA256 of the complete path/blob inventory from pinned commit 40b8c63f... .
RULE_INVENTORY = 'e7fd4db764f3eb29014dbd43b0d967539073c0c091a43108c359a6b1101f4e15'
FAMILIES = {'csharp', 'javascript', 'typescript', 'python', 'bash', 'yaml', 'html', 'json', 'dockerfile'}


def need(ok, why):
    if not ok:
        raise ValueError('C07-06 HTML rule route NO-GO: ' + why)


def blob(data):
    return sha1(f'blob {len(data)}\0'.encode('ascii') + data).hexdigest()


def stage(source, destination, inventory, expected_html, expected_digest):
    need(source.is_dir() and not source.is_symlink() and source.resolve() == source,
         'unsafe rule source directory')
    need(destination.parent == source.parent and not destination.exists() and not destination.is_symlink(),
         'unsafe or existing output directory')
    need(isinstance(inventory, list) and inventory, 'empty rule inventory')
    raw = json.dumps(inventory, ensure_ascii=False, separators=(',', ':')).encode('utf-8')
    need(sha256(raw).hexdigest() == expected_digest, 'rule manifest identity changed')
    paths = set()
    html = set()
    payloads = []
    generic = 0
    total = 0
    for row in inventory:
        need(isinstance(row, list) and len(row) == 2, 'invalid rule row')
        path, digest = row
        need(isinstance(path, str) and re.fullmatch(r'[A-Za-z0-9_. /-]+\.ya?ml', path) and
             not path.startswith('/') and not any(x in ('', '.', '..') for x in path.split('/')) and
             path.split('/')[0] in FAMILIES and path not in paths and
             isinstance(digest, str) and re.fullmatch(r'[a-f0-9]{40}', digest), 'unsafe rule identity')
        paths.add(path)
        file = source / path
        need(file.is_file() and not file.is_symlink() and file.resolve() == file and file.stat().st_size <= 2*1024*1024,
             'unsafe rule file: ' + path)
        data = file.read_bytes()
        total += len(data)
        need(total <= 32*1024*1024 and blob(data) == digest, 'rule bytes differ: ' + path)
        doc = yaml.safe_load(data)
        need(isinstance(doc, dict) and isinstance(doc.get('rules'), list) and doc['rules'], 'rule shape: ' + path)
        html_rows = []
        for rule in doc['rules']:
            need(isinstance(rule, dict) and isinstance(rule.get('id'), str) and isinstance(rule.get('languages'), list) and
                 rule['languages'] and all(isinstance(x, str) for x in rule['languages']), 'rule language inventory: ' + path)
            langs = [lang.lower() for lang in rule['languages']]
            if 'generic' in langs:
                generic += 1
            if 'html' in langs:
                html_rows.append(rule)
        if html_rows:
            need(path in expected_html and len(doc['rules']) == len(html_rows) == 1 and
                 html_rows[0]['languages'] == ['html'] and
                 (digest, html_rows[0]['id']) == expected_html[path], 'unmapped HTML rule: ' + path)
            html.add(path)
        else:
            need(path not in expected_html, 'expected HTML rule missing: ' + path)
            payloads.append((path, data))
    actual = {p.relative_to(source).as_posix() for p in source.rglob('*') if p.is_file()}
    need(actual == paths and not any(p.is_symlink() for p in source.rglob('*')), 'rule source tree differs')
    need(html == set(expected_html) and generic > 0, 'incomplete language routing')
    destination.mkdir(mode=0o700)
    for path, data in payloads:
        target = destination / path
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(data)
    need({p.relative_to(destination).as_posix() for p in destination.rglob('*') if p.is_file()} == paths-html,
         'rule output tree differs')
    return len(paths), len(payloads), generic


def self_test():
    count = 0
    def check(ok):
        nonlocal count
        assert ok
        count += 1
    def reject(fn):
        nonlocal count
        try:
            fn()
        except (ValueError, yaml.YAMLError):
            count += 1
            return
        raise AssertionError('unsafe HTML route accepted')
    with TemporaryDirectory(prefix='crecisol-html-rules-') as temp:
        root = Path(temp).resolve()
        source = root/'rules'; source.mkdir()
        def fixture(path, lang, name):
            data = f'rules:\n- id: {name}\n  languages: [{lang}]\n  pattern: example\n'.encode()
            target = source/path; target.parent.mkdir(parents=True, exist_ok=True);target.write_bytes(data)
            return [path, blob(data)]
        a = fixture('html/semantic.yaml', 'html', 'fixture-html')
        b = fixture('html/generic.yaml', 'generic', 'fixture-generic')
        c = fixture('python/other.yaml', 'python', 'fixture-python')
        rows = [a,b,c]; mapping = {a[0]:(a[1],'fixture-html')}
        digest = lambda x: sha256(json.dumps(x, separators=(',', ':')).encode()).hexdigest()
        def run(label, data=rows, rules=mapping, pin=None):
            return stage(source, root/label, data, rules, digest(data) if pin is None else pin)
        check(run('ok') == (3,2,1))
        check((root/'ok'/b[0]).read_bytes() == (source/b[0]).read_bytes())
        check((root/'ok'/c[0]).read_bytes() == (source/c[0]).read_bytes())
        check(not (root/'ok'/a[0]).exists())
        reject(lambda:run('wrong-digest', pin='0'*64))
        reject(lambda:run('duplicate',rows+[a]))
        reject(lambda:run('missing',rows[:-1]))
        reject(lambda:run('wrong-hash',[[a[0],'0'*40],b,c]))
        reject(lambda:run('wrong-rule',rules={a[0]:(a[1],'other')}))
        reject(lambda:run('unknown-rule',rules={}))
        reject(lambda:run('unexpected-mapping',rules={**mapping,b[0]:(b[1],'fixture-generic')}))
        reject(lambda:run('path-traversal',rows+[['html/../outside.yaml','0'*40]]))
        reject(lambda:run('ok'))
        d = fixture('python/html-hidden.yaml','html','unmapped')
        reject(lambda:run('new-html',rows+[d]))
        (source/d[0]).unlink()
        altered = fixture('html/semantic.yaml','html, generic','fixture-html')
        reject(lambda:run('mixed-language',[altered,b,c],{a[0]:(altered[1],'fixture-html')}))
        a = fixture('html/semantic.yaml','html','fixture-html')
        (source/b[0]).unlink();(source/b[0]).symlink_to(source/c[0])
        reject(lambda:run('symlink'))
    print(f'PASS C07-06 exact HTML rule routing: {count} controls; real YAML and files, synthetic rules')


if __name__ == '__main__':
    try:
        if sys.argv[1:] == ['--self-test']:
            self_test()
        else:
            need(len(sys.argv) == 5 and sys.argv[1] == '--route', 'invalid mode')
            source, dest, manifest = [Path(arg) for arg in sys.argv[2:]]
            n, kept, generic = stage(source, dest, json.loads(manifest.read_text(encoding='utf-8')), HTML_RULES, RULE_INVENTORY)
            print(f'PASS C07-06 HTML language route: {n} exact pinned rule files; {kept} retained for Angular raw scan; 4 native HTML semantics; {generic} generic rules retained')
    except (ValueError, OSError, yaml.YAMLError) as exc:
        print('C07-06 HTML rule route NO-GO: rule inventory, parser or file validation failed', file=sys.stderr)
        sys.exit(1)

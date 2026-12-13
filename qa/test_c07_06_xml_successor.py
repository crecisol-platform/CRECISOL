#!/usr/bin/env python3
"""Targeted QA XML successor proof; does not certify historical audits or SAST."""
import ast
import hashlib
from pathlib import Path
import sys
from tempfile import TemporaryDirectory
from zipfile import ZipFile
import c07_06_safe_xml as safe_xml

ROOT = Path(__file__).resolve().parents[1]
READERS = {
    'c03_02_domain_audits.py': ('fromstring',),
    'c03_04_infrastructure_audits.py': ('fromstring', 'fromstring'),
    'c03_05_api_audits.py': ('parse',),
    'c03_06_module_audits.py': ('parse',),
    'c03_07_outbox_audits.py': ('fromstring',),
    'c03_08_local_config_audits.py': ('fromstring',),
    'c04_01_normative_inventory.py': ('from_zip',),
    'c04_01_preparation_audits.py': ('from_zip',),
    'c05_01_preparation_audits.py': ('from_zip',),
    'c06_01_permissions_catalog_audit.py': ('from_zip',),
    'c07_01_requirements_audit.py': ('from_zip',),
    'commercial_master_audits.py': ('from_zip',),
}
PROJECTS = (
    'backend/src/Crecisol.Domain/Crecisol.Domain.csproj',
    'backend/src/Crecisol.Infrastructure/Crecisol.Infrastructure.csproj',
    'backend/src/Crecisol.Application/Crecisol.Application.csproj',
    'backend/tests/Crecisol.Api.ContractsTests/Crecisol.Api.ContractsTests.csproj',
    'backend/tests/Crecisol.Api.ModuleTests/Crecisol.Api.ModuleTests.csproj',
    'backend/tests/Crecisol.Outbox.ContractsTests/Crecisol.Outbox.ContractsTests.csproj',
    'backend/tests/Crecisol.LocalConfig.ContractsTests/Crecisol.LocalConfig.ContractsTests.csproj',
)
WORD = 'docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.docx'
WORD_SHA = 'ea5afc89e74915a9b18b9753ddb832f4be8e5d00f5e66b0f008e02e03476444c'
W = '{http://schemas.openxmlformats.org/wordprocessingml/2006/main}'


def need(ok, label):
    if not ok:
        raise AssertionError('C07-06 XML successor NO-GO: ' + label)


def verify_source(source, filename, expected):
    tree = ast.parse(source, filename=filename)
    compile(tree, filename, 'exec')
    aliases = []
    calls = []
    for node in ast.walk(tree):
        if isinstance(node, ast.Import):
            for alias in node.names:
                need(not alias.name.startswith('xml.etree'), 'raw XML import')
                if alias.asname == 'ET':
                    aliases.append(alias.name)
        elif isinstance(node, ast.ImportFrom):
            need(not (node.module or '').startswith('xml.etree'), 'raw XML import')
            need(not any(alias.asname == 'ET' or alias.name == 'ET' for alias in node.names), 'foreign ET alias')
        elif isinstance(node, ast.Name) and node.id == 'ET':
            need(not isinstance(node.ctx, (ast.Store, ast.Del)), 'ET alias reassignment')
        elif isinstance(node, ast.Call) and isinstance(node.func, ast.Attribute):
            owner = node.func.value
            if not isinstance(owner, ast.Name) or owner.id != 'ET':
                continue
            name = node.func.attr
            need(name in ('fromstring', 'parse', 'from_zip') and not node.keywords, 'unexpected parser call')
            need(len(node.args) == (2 if name == 'from_zip' else 1), 'parser arity')
            if name == 'from_zip':
                member = node.args[1]
                need(isinstance(member, ast.Constant) and member.value == 'word/document.xml', 'unexpected ZIP member')
            calls.append(name)
    need(aliases == ['c07_06_safe_xml'], 'missing or duplicate safe XML binding')
    need(sorted(calls) == sorted(expected), 'parser call inventory drift')


def self_test():
    count = 0
    expressions = {'fromstring': 'ET.fromstring(data)', 'parse': 'ET.parse(path).getroot()',
                   'from_zip': 'ET.from_zip(z, "word/document.xml")'}
    for path, names in READERS.items():
        text = 'import c07_06_safe_xml as ET\n' + '\n'.join(expressions[n] for n in names)
        verify_source(text, path, names)
        count += 1
    negatives = (
        ('import xml.etree.ElementTree as ET\nET.fromstring(data)', ('fromstring',)),
        ('import c07_06_safe_xml as ET\nET.fromstring(z.read("word/document.xml"))', ('from_zip',)),
        ('import c07_06_safe_xml as ET\nET.from_zip(z, member)', ('from_zip',)),
        ('import c07_06_safe_xml as ET\nET = other\nET.fromstring(data)', ('fromstring',)),
        ('import c07_06_safe_xml as ET\nET.fromstring(data, parser=other)', ('fromstring',)),
        ('import c07_06_safe_xml as ET\nET.fromstring(data)\nET.fromstring(other)', ('fromstring',)),
    )
    for text, expected in negatives:
        try:
            verify_source(text, 'fixture.py', expected)
        except AssertionError:
            count += 1
            continue
        raise AssertionError('unsafe reader accepted')
    project = '<Project><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup><ItemGroup><ProjectReference Include="fixture.csproj"/></ItemGroup></Project>'
    document = '<w:document xmlns:w="' + W[1:-1] + '"><w:body><w:p><w:r><w:t>fixture &amp; text</w:t></w:r></w:p></w:body></w:document>'
    with TemporaryDirectory(prefix='crecisol-xml-successor-') as tmp:
        root = Path(tmp)
        path = root / 'fixture.csproj'
        path.write_text(project, encoding='utf-8')
        parsed = safe_xml.parse(path).getroot()
        need(parsed.findtext('.//TargetFramework') == 'net10.0', 'project TFM')
        count += 1
        need([r.attrib['Include'] for r in safe_xml.fromstring(project).findall('.//ProjectReference')] == ['fixture.csproj'], 'project reference')
        count += 1
        doc = root / 'fixture.docx'
        with ZipFile(doc, 'w') as z:
            z.writestr('word/document.xml', document)
        with ZipFile(doc) as z:
            body = safe_xml.from_zip(z, 'word/document.xml').find(W + 'body')
            need(body is not None and body.find('.//' + W + 't').text == 'fixture & text', 'namespace and text')
            count += 1
        for data in ('<!DOCTYPE Project><Project/>', '<!DOCTYPE a [<!ENTITY e "fixture">]><a>&e;</a>'):
            try:
                safe_xml.fromstring(data)
            except safe_xml.ParseError:
                count += 1
                continue
            raise AssertionError('hostile XML accepted')
    print(f'PASS C07-06 XML successor: {count} synthetic-source and real-parser fixture controls')


def current():
    for name, expected in READERS.items():
        source = ROOT / 'qa' / name
        need(source.is_file() and not source.is_symlink(), 'unsafe reader path')
        verify_source(source.read_text(encoding='utf-8'), name, expected)
    for name in PROJECTS:
        project = safe_xml.parse(ROOT / name).getroot()
        need(project.tag == 'Project' and project.findtext('.//TargetFramework') == 'net10.0', 'actual project TFM or XML')
    word = ROOT / WORD
    need(word.is_file() and word.stat().st_size == 1353343, 'canonical Word size')
    need(hashlib.sha256(word.read_bytes()).hexdigest() == WORD_SHA, 'canonical Word identity')
    with ZipFile(word) as z:
        root = safe_xml.from_zip(z, 'word/document.xml')
        need(root.find(W + 'body') is not None and len(list(root.iter(W + 'p'))) > 0, 'canonical Word body')
    print('PASS C07-06 XML successor: 12 real source bindings, 7 real project XML files, approved Word member')


if __name__ == '__main__':
    need(sys.argv[1:] in (['--self-test'], ['--current']), 'invalid mode')
    self_test()
    if sys.argv[1:] == ['--current']:
        current()

#!/usr/bin/env python3
"""Bounded XML reader for local QA project files and OOXML members.

Only the standard library is used. A rejecting parser target forbids DTDs
before the document tree is returned; no external resources are resolved.
Do not use this module as a general-purpose XML or ZIP extraction service.
"""
from pathlib import Path
import sys
import tempfile
import zipfile
from xml.etree import ElementTree as _et

Element = _et.Element
ParseError = _et.ParseError
MAX_BYTES = 32 * 1024 * 1024
MAX_DEPTH = 128
MAX_NODES = 500_000
MAX_ATTRIBUTES = 256


class _BoundedBuilder(_et.TreeBuilder):
    def __init__(self, depth, nodes, attributes):
        super().__init__()
        self.depth = 0
        self.nodes = 0
        self.max_depth = depth
        self.max_nodes = nodes
        self.max_attributes = attributes

    def doctype(self, name, pubid, system):
        raise ParseError('DTD is forbidden in QA XML')

    def start(self, tag, attrs):
        self.depth += 1
        self.nodes += 1
        if (self.depth > self.max_depth or self.nodes > self.max_nodes or
                len(attrs) > self.max_attributes):
            raise ParseError('QA XML structural limit exceeded')
        return super().start(tag, attrs)

    def end(self, tag):
        value = super().end(tag)
        self.depth -= 1
        return value


def _parse(data, limit=MAX_BYTES, depth=MAX_DEPTH, nodes=MAX_NODES,
           attributes=MAX_ATTRIBUTES):
    if not isinstance(data, (bytes, str)) or len(data) > limit:
        raise ParseError('QA XML input limit or type')
    if isinstance(data, str):
        try:
            size = len(data.encode('utf-8'))
        except UnicodeError as error:
            raise ParseError('Invalid QA XML Unicode') from error
        if size > limit:
            raise ParseError('QA XML input limit')
    parser = _et.XMLParser(target=_BoundedBuilder(depth, nodes, attributes))
    return _et.fromstring(data, parser=parser)


def fromstring(data):
    return _parse(data)


def tostring(element, encoding='utf-8'):
    if not isinstance(element, Element) or encoding not in ('utf-8', 'unicode'):
        raise ParseError('Invalid QA XML serialization')
    data = _et.tostring(element, encoding=encoding)
    _parse(data)  # No DTD, invalid XML or structural overrun may be re-parsed.
    return data


def canonicalize_element(element):
    # Preserve the original C14N output, only after bounded validation.
    return _et.canonicalize(tostring(element, encoding='unicode'))


def _read_bounded(stream, limit):
    data = stream.read(limit + 1)
    if not isinstance(data, bytes) or len(data) > limit:
        raise ParseError('QA XML input limit or type')
    return data


def parse(path):
    # Accept filesystem paths only, never a URL, stream or custom parser.
    source = Path(path)
    if not source.is_file():
        raise ParseError('QA XML source is not a regular file')
    with source.open('rb') as stream:
        return _et.ElementTree(fromstring(_read_bounded(stream, MAX_BYTES)))


def from_zip(archive, member):
    matches = [info for info in archive.infolist() if info.filename == member]
    if (len(matches) != 1 or matches[0].is_dir() or
            matches[0].flag_bits & 1 or not 0 <= matches[0].file_size <= MAX_BYTES):
        raise ParseError('QA XML ZIP member missing, ambiguous, encrypted or oversized')
    with archive.open(matches[0], 'r') as stream:
        data = _read_bounded(stream, MAX_BYTES)
    if len(data) != matches[0].file_size:
        raise ParseError('QA XML ZIP member size mismatch')
    return fromstring(data)


def self_test():
    import io
    import warnings
    count = 0

    def check(ok):
        nonlocal count
        if not ok:
            raise AssertionError('QA XML positive control failed')
        count += 1

    def reject(fn):
        nonlocal count
        try:
            fn()
        except (ParseError, zipfile.BadZipFile, OSError):
            count += 1
            return
        raise AssertionError('Unsafe XML accepted')

    normal = '<w:document xmlns:w="urn:word"><w:p x="1">a &amp; b</w:p><w:p>c</w:p></w:document>'
    root = fromstring(normal)
    check(root.tag == '{urn:word}document')
    check(canonicalize_element(root) == _et.canonicalize(_et.tostring(root, encoding='unicode')))
    check(fromstring(tostring(root)).tag == root.tag)
    reject(lambda: tostring('not-an-element'))
    reject(lambda: tostring(root, encoding='utf-16'))
    check(root.find('{urn:word}p').text == 'a & b')
    check(root.find('{urn:word}p').get('x') == '1')
    check(len(root.findall('{urn:word}p')) == 2)
    check(fromstring(normal.encode('utf-16')).tag == root.tag)
    check(fromstring(b'\xef\xbb\xbf<a/>').tag == 'a')
    check(fromstring('<a><!-- harmless --><![CDATA[<!DOCTYPE x>]]></a>').text == '<!DOCTYPE x>')
    for source in ('<!DOCTYPE a><a/>', '<!DOCTYPE a SYSTEM "file:///fixture"><a/>',
                   '<!DOCTYPE a [<!ENTITY e "synthetic">]><a>&e;</a>',
                   '<!DOCTYPE a [<!ENTITY e SYSTEM "file:///fixture">]><a>&e;</a>',
                   '<!DOCTYPE a [<!ENTITY % e SYSTEM "file:///fixture">%e;]><a/>'):
        for data in (source, source.encode('utf-8'), source.encode('utf-16')):
            reject(lambda: fromstring(data))
    reject(lambda: fromstring('<a>&unknown;</a>'))
    reject(lambda: fromstring('<a><b></a>'))
    reject(lambda: _parse(b'<a/>', limit=3))
    reject(lambda: _parse('<a>\u00e9</a>', limit=8))
    reject(lambda: _parse('<a><b><c/></b></a>', depth=2))
    reject(lambda: _parse('<a><b/><b/></a>', nodes=2))
    reject(lambda: _parse('<a x="1" y="2"/>', attributes=1))
    reject(lambda: fromstring(42))
    reject(lambda: fromstring('<a>\ud800</a>'))
    reject(lambda: _read_bounded(io.BytesIO(b'12345'), 4))
    with tempfile.TemporaryDirectory(prefix='crecisol-xml-fixture-') as tmp:
        project = Path(tmp) / 'fixture.csproj'
        project.write_text('<Project><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>', encoding='utf-8')
        check(parse(project).findtext('./PropertyGroup/TargetFramework') == 'net10.0')
        project.write_text('<!DOCTYPE Project><Project/>', encoding='utf-8')
        reject(lambda: parse(project))
        reject(lambda: parse(Path(tmp) / 'missing.xml'))
        document = Path(tmp) / 'fixture.docx'
        with zipfile.ZipFile(document, 'w', compression=zipfile.ZIP_DEFLATED) as archive:
            archive.writestr('word/document.xml', normal)
            archive.writestr('word/hostile.xml', '<!DOCTYPE a><a/>')
        with zipfile.ZipFile(document) as archive:
            check(from_zip(archive, 'word/document.xml').tag == root.tag)
            reject(lambda: from_zip(archive, 'word/hostile.xml'))
            reject(lambda: from_zip(archive, 'word/missing.xml'))
        with warnings.catch_warnings():
            warnings.simplefilter('ignore', UserWarning)
            with zipfile.ZipFile(document, 'a') as archive:
                archive.writestr('word/document.xml', '<other/>')
        with zipfile.ZipFile(document) as archive:
            reject(lambda: from_zip(archive, 'word/document.xml'))
    print(f'PASS C07-06 bounded QA XML: {count} controls (real parser, synthetic input)')


if __name__ == '__main__':
    if sys.argv[1:] != ['--self-test']:
        sys.exit(2)
    self_test()

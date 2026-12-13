#!/usr/bin/env python3
"""Synthetic Word shape and actual bounded parser; no canonical master access."""
from hashlib import sha256
from io import BytesIO
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest.mock import patch
from xml.etree import ElementTree as legacy
from zipfile import ZipFile
import c07_06_safe_xml as safe
import master_source_guard as guard


def test():
    n = 0
    def check(ok):
        nonlocal n
        assert ok
        n += 1
    def reject(fn):
        nonlocal n
        try:
            fn()
        except (AssertionError, safe.ParseError):
            n += 1
            return
        raise AssertionError('hostile master fixture accepted')
    w = guard.W
    root = legacy.Element(w+'document')
    body = legacy.SubElement(root, w+'body')
    for i in range(1687):
        para = legacy.SubElement(body, w+'p')
        if i < 37:
            legacy.SubElement(legacy.SubElement(para,w+'pPr'),w+'pStyle',{w+'val':'Heading1'})
        legacy.SubElement(legacy.SubElement(para,w+'r'),w+'t').text = f'{i+1:02d}. Fixture' if i<37 else 'Fixture'
    for i in range(189):
        legacy.SubElement(body,w+'tbl')
    prefix = list(body)
    h=sha256()
    for element in prefix:
        h.update(legacy.canonicalize(legacy.tostring(element,encoding='unicode')).encode('utf-8'))
    check(guard.legacy_fingerprint(prefix)==h.hexdigest())
    ids=[f'COM-{i:03d}' for i in range(1,15)]+[f'COM-T{i:02d}' for i in range(1,19)]
    for i in range(82):
        p=legacy.SubElement(body,w+'p')
        legacy.SubElement(legacy.SubElement(p,w+'r'),w+'t').text=ids[i] if i<len(ids) else 'Appendix fixture'
    legacy.SubElement(body,w+'sectPr')
    xml=legacy.tostring(root,encoding='utf-8')
    logo=b'synthetic logo bytes';pdf=b'synthetic PDF placeholder'
    buffer=BytesIO()
    with ZipFile(buffer,'w') as archive:
        archive.writestr('word/document.xml',xml)
        archive.writestr('word/media/image1.png',logo)
    data=buffer.getvalue()
    with TemporaryDirectory(prefix='crecisol-master-fixture-') as tmp:
        p=Path(tmp);word=p/'fixture.docx';pd=p/'fixture.pdf';ref=p/'reference.md'
        word.write_bytes(data);pd.write_bytes(pdf)
        values={'WORD':word,'PDF':pd,'REFERENCE':ref,'CURRENT_WORD_SHA':sha256(data).hexdigest(),
                'CURRENT_PDF_SHA':sha256(pdf).hexdigest(),'CURRENT_WORD_BLOB':guard.git_blob_sha(data),
                'CURRENT_PDF_BLOB':guard.git_blob_sha(pdf),'HISTORICAL_BODY_FINGERPRINT':h.hexdigest(),
                'HISTORICAL_LOGO_SHA':sha256(logo).hexdigest()}
        ref.write_text('\n'.join([guard.HISTORICAL_WORD_SHA,guard.HISTORICAL_PDF_SHA,*[v for v in values.values() if isinstance(v,str)]]))
        with patch.multiple(guard,**values):
            check(guard.verified_word_bytes()==data)
            check(guard.canonical_active_word())
            guard.self_test();n+=3  # Existing mutation, missing ID, and forged blob gates.
            reject(lambda: guard.validate_document_xml(b'<!DOCTYPE a><a/>'))
            reject(lambda: guard.validate_document_xml(xml.replace(b'COM-T18',b'COM-TXX')))
            reject(lambda: guard.validate_document_xml(xml.replace(b'01. Fixture',b'01. altered')))
            original=guard.verified_word_bytes
            def changed_after_verification():
                verified=original();word.write_bytes(b'tampered after read');return verified
            with patch.object(guard,'verified_word_bytes',side_effect=changed_after_verification):
                check(guard.canonical_active_word())  # Only the verified in-memory ZIP is consumed.
            reject(guard.canonical_active_word)
            word.write_bytes(data)
            link=p/'link.docx';link.symlink_to(word)
            with patch.object(guard,'WORD',link):reject(guard.verified_word_bytes)
            pd.write_bytes(b'mutated');reject(guard.canonical_active_word)
            pd.write_bytes(pdf);ref.write_text('missing pins');reject(guard.canonical_active_word)
    print(f'PASS C07-06 master verified bytes: {n} controls; synthetic master shape and real XML parser only')


if __name__=='__main__':
    test()

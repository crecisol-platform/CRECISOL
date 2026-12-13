#!/usr/bin/env python3
"""Reconcile Trivy 0.77.0 image JSON with a separately captured scan receipt.

Preparation only: the caller must obtain the inspect and DB metadata from the
isolated runner, validate the registry digest, and execute the pinned scanner.
A JSON receipt is not a signature or proof that a scan actually ran.
"""
from copy import deepcopy
from datetime import datetime, timedelta, timezone
import hashlib
import json
import re
import sys
from pathlib import Path

from c07_06_image_schema import SEVERITIES, token, require_schema, schema_failure, ReportSchemaError
from c07_06_image_package_evidence import MISSING_VERSION, reconcile_packages, partial_summary

VERSION = '0.77.0'
SCANNER = 'ghcr.io/aquasecurity/trivy@sha256:6c905f47039ccead7e05e9c452b9a880e02d5a410d7eb6b70fa71fd9f7f54a36'
DIGEST = re.compile(r'sha256:[0-9a-f]{64}\Z')
REFERENCE = re.compile(r'[a-z0-9][a-z0-9._/-]+@sha256:[0-9a-f]{64}\Z')


def need(ok, reason):
    if not ok:
        raise ValueError(reason)


def stamp(value):
    need(isinstance(value, str), 'missing timestamp')
    result = datetime.fromisoformat(value.replace('Z', '+00:00'))
    need(result.tzinfo is not None, 'timezone required')
    return result.astimezone(timezone.utc)


def digest(value):
    return isinstance(value, str) and DIGEST.fullmatch(value) is not None


def unique_object(pairs):
    result = {}
    for k, v in pairs:
        need(k not in result, 'duplicate JSON key')
        result[k] = v
    return result


def reject_constant(_):
    raise ValueError('nonstandard JSON constant')


def load(raw):
    need(len(raw) <= 64 * 1024 * 1024, 'report too large')
    return json.loads(raw, object_pairs_hook=unique_object, parse_constant=reject_constant)


def reconcile(raw, receipt):
    report = load(raw)
    schema = None
    try:
        require_schema(report, receipt)
    except ReportSchemaError as error:
        if set(error.summary['issues']) != {MISSING_VERSION}:
            raise
        schema = error.summary
    need(receipt['scanner'] == SCANNER and receipt['version'] == VERSION and receipt['exit_status'] == 0, 'scanner provenance or status')
    need(receipt['report_sha256'] == hashlib.sha256(raw).hexdigest(), 'report hash mismatch')
    reference = receipt['reference']
    need(isinstance(reference, str) and REFERENCE.fullmatch(reference), 'unpinned image')
    image = receipt['inspect']
    need(image['Os'] == 'linux' and image['Architecture'] == 'amd64' and receipt['platform'] == 'linux/amd64', 'wrong image platform')
    need(digest(image['Id']) and reference in image['RepoDigests'] and all(REFERENCE.fullmatch(x) for x in image['RepoDigests']), 'inspect identity mismatch')
    layers = image['RootFS']['Layers']
    need(image['RootFS']['Type'] == 'layers' and isinstance(layers, list) and layers and all(digest(x) for x in layers), 'invalid inspected layers')
    start, end = stamp(receipt['started_at']), stamp(receipt['finished_at'])
    db = receipt['database']
    updated, next_update = stamp(db['UpdatedAt']), stamp(db['NextUpdate'])
    need(digest(db['digest']) and updated <= start <= end <= next_update and start - updated <= timedelta(hours=24) and end - start <= timedelta(hours=1), 'stale DB or invalid scan interval')
    need(report['SchemaVersion'] == 2 and type(report['SchemaVersion']) is int and report['Trivy']['Version'] == VERSION and report['ArtifactType'] == 'container_image', 'wrong report schema, version or type')
    need(report['ArtifactName'] == receipt['artifact_name'] and token(report['ArtifactName']), 'wrong scanned artifact')
    need(start <= stamp(report['CreatedAt']) <= end, 'report outside scan interval')
    meta = report['Metadata']
    config = meta['ImageConfig']
    need(meta['ImageID'] == image['Id'] and meta['DiffIDs'] == layers and config['rootfs']['diff_ids'] == layers and config['rootfs']['type'] == 'layers', 'report image/layer drift')
    need(config['os'] == 'linux' and config['architecture'] == 'amd64', 'report platform mismatch')
    need(token(meta['OS']['Family']) and token(meta['OS']['Name']) and not meta['OS'].get('EOSL', False), 'unknown or unsupported OS')
    # Tar input may omit RepoDigests; identity is additionally bound to the
    # independently captured inspect ID and ordered uncompressed layer hashes.
    if meta.get('RepoDigests'):
        need(reference in meta['RepoDigests'], 'report repository digest mismatch')
    seen = set()
    findings = []
    parts = []
    count = 0
    os_count = 0
    targets = report['Results']
    need(isinstance(targets, list) and targets, 'missing scan results')
    for target_index, result in enumerate(targets):
        target, kind, family = result['Target'], result['Class'], result['Type']
        need(token(target) and token(family) and kind in ('os-pkgs', 'lang-pkgs'), 'unsupported scan target')
        key = (target, kind, family)
        need(key not in seen, 'duplicate scan target')
        seen.add(key)
        need(not result.get('ExperimentalModifiedFindings'), 'filtered or modified findings')
        part = reconcile_packages(result, target_index, allow_missing_version=schema is not None)
        parts.append(part)
        count += part['packages']
        if kind == 'os-pkgs':
            need(family == meta['OS']['Family'], 'OS package family mismatch')
            os_count += part['packages']
        findings.extend(part['matched'])
    need(os_count > 0 and count >= os_count, 'no OS package coverage')
    identity = {'reference': reference, 'platform': receipt['platform'], 'image_id': image['Id'], 'report_sha256': receipt['report_sha256'], 'database_digest': db['digest']}
    if schema is not None:
        # Never promote partial evidence to a successful image receipt.
        raise ReportSchemaError(partial_summary(schema, parts, identity))
    return {**identity, 'targets': len(targets), 'packages': count, 'os_packages': os_count, 'counts': {s: sum(f['severity'] == s for f in findings) for s in SEVERITIES}, 'findings': findings}


def self_test():
    h = lambda c: 'sha256:' + c * 64
    ref = 'docker.io/library/fixture@' + h('a')
    time = '2026-12-12T12:00:00Z'
    receipt = {'scanner': SCANNER, 'version': VERSION, 'exit_status': 0, 'reference': ref, 'platform': 'linux/amd64', 'artifact_name': 'fixture.tar', 'started_at': time, 'finished_at': '2026-12-12T12:02:00Z', 'inspect': {'Os': 'linux', 'Architecture': 'amd64', 'Id': h('b'), 'RepoDigests': [ref], 'RootFS': {'Type': 'layers', 'Layers': [h('c')]}}, 'database': {'digest': h('d'), 'UpdatedAt': '2026-12-12T11:00:00Z', 'NextUpdate': '2026-12-12T18:00:00Z'}}
    report = {'SchemaVersion': 2, 'Trivy': {'Version': VERSION}, 'ArtifactName': 'fixture.tar', 'ArtifactType': 'container_image', 'CreatedAt': time, 'Metadata': {'ImageID': h('b'), 'DiffIDs': [h('c')], 'OS': {'Family': 'alpine', 'Name': '3.24'}, 'ImageConfig': {'os': 'linux', 'architecture': 'amd64', 'rootfs': {'type': 'layers', 'diff_ids': [h('c')]}}}, 'Results': [{'Target': 'fixture (alpine 3.24)', 'Class': 'os-pkgs', 'Type': 'alpine', 'Packages': [{'ID': 'fixture@1', 'Name': 'fixture', 'Version': '1'}]}]}
    def check(r=report, e=receipt, hash_ok=True):
        raw = json.dumps(r).encode()
        e = deepcopy(e)
        e['report_sha256'] = hashlib.sha256(raw).hexdigest() if hash_ok else '0'*64
        return reconcile(raw, e)
    assert check()['os_packages'] == 1
    assert not check()['findings']
    hit = deepcopy(report)
    hit['Results'][0]['Vulnerabilities'] = [{'PkgID': 'fixture@1', 'PkgName': 'fixture', 'InstalledVersion': '1', 'VulnerabilityID': 'CVE-2099-0001', 'Severity': 'HIGH', 'FixedVersion': '2', 'Description': 'DO NOT EMIT'}]
    assert check(hit)['counts']['HIGH'] == 1
    assert 'DO NOT EMIT' not in json.dumps(check(hit))
    mutations = [
        lambda r,e: e.update(exit_status=1),
        lambda r,e: e.update(scanner='trivy:latest'),
        lambda r,e: e.update(reference='fixture:latest'),
        lambda r,e: e['inspect'].update(RepoDigests=[]),
        lambda r,e: e['inspect'].update(Architecture='arm64'),
        lambda r,e: e['database'].update(UpdatedAt='2026-12-01T00:00:00Z'),
        lambda r,e: e['database'].update(NextUpdate='2026-12-12T11:59:00Z'),
        lambda r,e: r.update(SchemaVersion=1),
        lambda r,e: r['Trivy'].update(Version='0.1'),
        lambda r,e: r.update(ArtifactName='other.tar'),
        lambda r,e: r.update(CreatedAt='2026-12-11T12:00:00Z'),
        lambda r,e: r['Metadata'].update(ImageID=h('e')),
        lambda r,e: r['Metadata'].update(DiffIDs=[h('e')]),
        lambda r,e: r['Metadata']['ImageConfig'].update(architecture='arm64'),
        lambda r,e: r['Metadata']['OS'].update(EOSL=True),
        lambda r,e: r.update(Results=[]),
        lambda r,e: r['Results'][0].update(Packages=[]),
        lambda r,e: r['Results'].append(deepcopy(r['Results'][0])),
        lambda r,e: r['Results'][0].update(ExperimentalModifiedFindings=[{}]),
        lambda r,e: r['Results'][0]['Vulnerabilities'][0].update(PkgName='other'),
        lambda r,e: r['Results'][0]['Vulnerabilities'][0].update(InstalledVersion='9'),
        lambda r,e: r['Results'][0]['Vulnerabilities'][0].update(Severity='NONE'),
        lambda r,e: r['Metadata'].pop('OS'),
        lambda r,e: r['Results'][0]['Packages'][0].pop('Version'),
        lambda r,e: r['Results'][0]['Packages'][0].pop('Name'),
        lambda r,e: r['Results'][0]['Vulnerabilities'][0].pop('Severity'),
        lambda r,e: e.update(exit_status=False),
    ]
    for mutate in mutations:
        r,e = deepcopy(hit),deepcopy(receipt)
        mutate(r,e)
        try: check(r,e)
        except ValueError: continue
        raise AssertionError('unsafe report accepted')
    invalid = [lambda: check(hash_ok=False), lambda: load(b'{"a":1,"a":2}'),
               lambda: load(b'{"a":NaN}'), lambda: load(b'{"a":Infinity}'),
               lambda: load(b'{"a":-Infinity}')]
    for fn in invalid:
        try: fn()
        except ValueError: continue
        raise AssertionError('unsafe report accepted')
    missing = deepcopy(hit)
    missing['Results'][0]['Packages'].append({'Name':'PRIVATE-CONTENT'})
    del missing['Results'][0]['Packages'][0]['Version']
    try: check(missing)
    except ValueError as error:
        evidence = schema_failure(error)
        assert evidence['issues'] == {'report.Results[].Packages[].Version:missing':2}
        assert evidence['unverified_package_records'] == 2 and evidence['unverified_reported_counts']['HIGH'] == 1
        assert 'PRIVATE-CONTENT' not in json.dumps(evidence)
    else: raise AssertionError('incomplete package evidence accepted')
    partial = deepcopy(hit)
    partial['Results'][0]['Packages'].append({'Name':'PRIVATE-CONTENT'})
    def rejected(r=partial, e=receipt, hash_ok=True):
        try: check(r,e,hash_ok)
        except ValueError as error: return schema_failure(error)
        raise AssertionError('partial scan was accepted')
    evidence = rejected()
    assert evidence['image_identity_verified'] and evidence['scan_complete'] is False
    assert evidence['matched_advisory_records'] == 1 and evidence['unresolved_advisory_records'] == 0
    assert evidence['partial_image_identity']['reference'] == ref and evidence['versioned_package_records'] == 1
    assert 'PRIVATE-CONTENT' not in json.dumps(evidence)
    assert not rejected(hash_ok=False)
    for mutate in (lambda r,e: r['Metadata'].update(ImageID=h('e')),
                   lambda r,e: e['database'].update(UpdatedAt='2026-12-01T00:00:00Z'),
                   lambda r,e: e.update(version='other'),
                   lambda r,e: r['Results'][0]['Vulnerabilities'][0].update(PkgName='other')):
        r,e = deepcopy(partial),deepcopy(receipt)
        mutate(r,e)
        assert not rejected(r,e)
    r=deepcopy(partial); r['Results'][0]['Packages'][-1].pop('Name')
    assert 'image_identity_verified' not in rejected(r)
    r=deepcopy(partial); r['Results'][0]['Packages'][-1]['Name']='fixture'
    evidence=rejected(r)
    assert evidence['unresolved_advisory_records']==1 and not evidence['partial_matched_findings']
    r=deepcopy(partial); del r['Results'][0]['Vulnerabilities']
    assert rejected(r)['scan_complete'] is False
    r=deepcopy(partial); r['Results'][0]['Packages'][-1].update(Name='fixture',ID='fixture@2')
    assert rejected(r)['matched_advisory_records']==1
    print(f'PASS C07-06 I03 image report: {len(mutations)+len(invalid)+18} controls; synthetic reports only')


if __name__ == '__main__':
    try:
        if sys.argv[1:] == ['--self-test']:
            self_test()
        else:
            need(len(sys.argv) == 4 and sys.argv[1] == '--reconcile', 'invalid mode')
            result = reconcile(Path(sys.argv[2]).read_bytes(), load(Path(sys.argv[3]).read_bytes()))
            print(json.dumps(result, ensure_ascii=True, sort_keys=True))
            need(not result['findings'], 'untriaged image vulnerabilities')
    except Exception as error:
        evidence = schema_failure(error)
        print('C07-06 I03 image report NO-GO: ' + (json.dumps(evidence, sort_keys=True) if evidence else 'incomplete, mismatched or untriaged evidence'), file=sys.stderr)
        sys.exit(1)

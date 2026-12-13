#!/usr/bin/env python3
"""Reconcile package evidence without pretending that an absent version is known."""
import hashlib
import json
import sys

from c07_06_image_schema import SEVERITIES, token

MISSING_VERSION = 'report.Results[].Packages[].Version:missing'


def need(ok, reason):
    if not ok:
        raise ValueError(reason)


def versions(pkg):
    v = pkg['Version']
    release = pkg.get('Release', '')
    epoch = pkg.get('Epoch', 0)
    need(token(v) and (release == '' or token(release)) and type(epoch) is int and epoch >= 0, 'bad package version')
    forms = {v, v + '-' + release} if release else {v}
    if epoch:
        forms = forms | {str(epoch) + ':' + x for x in forms}
    return forms


def fingerprint(value):
    return hashlib.sha256(value.encode('utf-8')).hexdigest()


def reconcile_packages(result, target_index, allow_missing_version=False):
    """Caller first verifies schema, image, layers, scanner, hash and DB identity.

    An unversioned package never contributes to a verified match. Findings that
    could refer to it stay unresolved even when another versioned row matches.
    """
    need(type(target_index) is int and target_index >= 0 and type(allow_missing_version) is bool, 'invalid package evidence mode')
    target, kind = result['Target'], result['Class']
    need(token(target) and kind in ('os-pkgs', 'lang-pkgs'), 'unsupported scan target')
    packages = result.get('Packages')
    need(isinstance(packages, list) and packages, 'package inventory missing')
    known, unknown, missing = {}, {}, []
    for index, pkg in enumerate(packages):
        name = pkg['Name']
        pid = pkg.get('ID', '')
        need(token(name) and (pid == '' or token(pid)), 'invalid package identity')
        if 'Version' not in pkg:
            need(allow_missing_version, 'package version missing')
            unknown.setdefault(name, []).append(pid)
            missing.append({'target_index':target_index, 'package_index':index,
                            'class':kind, 'name_sha256':fingerprint(name),
                            'id_sha256':fingerprint(pid) if pid else None})
        else:
            known.setdefault(name, []).append((pid, versions(pkg)))
    matched, unresolved = [], []
    vulnerabilities = result.get('Vulnerabilities', [])
    need(isinstance(vulnerabilities, list), 'invalid vulnerability list')
    for vuln in vulnerabilities:
        name, installed, vid, severity = (vuln[k] for k in ('PkgName', 'InstalledVersion', 'VulnerabilityID', 'Severity'))
        pid, fixed = vuln.get('PkgID', ''), vuln.get('FixedVersion', '')
        need(all(token(x) for x in (name, installed, vid)) and severity in SEVERITIES and
             (pid == '' or token(pid)), 'invalid vulnerability identity')
        need(fixed == '' or token(fixed), 'invalid fixed version')
        finding = {'target':target, 'class':kind, 'package':name, 'installed':installed,
                   'id':vid, 'severity':severity, 'fixed':fixed}
        ambiguous = any(not pid or not other or other == pid for other in unknown.get(name, []))
        if ambiguous:
            unresolved.append(finding)
        else:
            need(any(installed in pv and (not pid or other == pid) for other, pv in known.get(name, [])),
                 'vulnerability not reconciled to package')
            matched.append(finding)
    need(len(matched) + len(unresolved) == len(vulnerabilities), 'advisory reconciliation mismatch')
    return {'packages':len(packages), 'versioned_packages':len(packages)-len(missing),
            'missing':missing, 'matched':matched, 'unresolved':unresolved}


def partial_summary(schema, parts, identity):
    """Build a NO-GO receipt. Never return a normal successful scan result."""
    missing = [row for part in parts for row in part['missing']]
    matched = [row for part in parts for row in part['matched']]
    unresolved = [row for part in parts for row in part['unresolved']]
    need(bool(missing) and schema['issues'] == {MISSING_VERSION:len(missing)}, 'partial version count mismatch')
    need(len(parts) == schema['unverified_targets'] and
         sum(part['packages'] for part in parts) == schema['unverified_package_records'] and
         len(matched) + len(unresolved) == schema['unverified_advisory_records'], 'partial evidence count mismatch')
    counts = lambda rows: {s:sum(row['severity'] == s for row in rows) for s in SEVERITIES}
    matched_counts, unresolved_counts = counts(matched), counts(unresolved)
    need({s:matched_counts[s]+unresolved_counts[s] for s in SEVERITIES} == schema['unverified_reported_counts'],
         'partial severity count mismatch')
    unresolved_redacted = [{'class':row['class'], 'severity':row['severity'],
                            'target_sha256':fingerprint(row['target']), 'name_sha256':fingerprint(row['package']),
                            'version_sha256':fingerprint(row['installed']), 'advisory_sha256':fingerprint(row['id'])}
                           for row in unresolved]
    return {**schema, 'image_identity_verified':True, 'scan_complete':False,
            'partial_image_identity':identity, 'versioned_package_records':sum(part['versioned_packages'] for part in parts),
            'missing_version_packages':missing, 'matched_advisory_counts':matched_counts,
            'unresolved_advisory_counts':unresolved_counts, 'matched_advisory_records':len(matched),
            'unresolved_advisory_records':len(unresolved), 'partial_matched_findings':matched,
            'partial_unresolved_findings':unresolved_redacted}


def self_test():
    from copy import deepcopy
    known = {'Name':'fixture','Version':'1','ID':'fixture@1'}
    unknown = {'Name':'PRIVATE-CONTENT','ID':'unknown-id'}
    advisory = {'PkgName':'fixture','InstalledVersion':'1','VulnerabilityID':'CVE-FIXTURE','Severity':'HIGH','PkgID':'fixture@1'}
    row = {'Target':'fixture','Class':'lang-pkgs','Packages':[known], 'Vulnerabilities':[advisory]}
    count = 0
    def check(ok):
        nonlocal count
        need(ok, 'package evidence self-test failed')
        count += 1
    def reject(fn):
        try: fn()
        except ValueError: check(True); return
        raise AssertionError('invalid package evidence accepted')
    def run(r=row, allow=True):
        return reconcile_packages(r,0,allow)
    check(len(run()['matched']) == 1 and not run()['unresolved'])
    incomplete = deepcopy(row); incomplete['Packages'].append(unknown)
    part = run(incomplete)
    check(part['packages'] == 2 and part['versioned_packages'] == 1)
    check(len(part['matched']) == 1 and not part['unresolved'] and len(part['missing']) == 1)
    check('PRIVATE-CONTENT' not in json.dumps(part['missing']))
    check(part['missing'][0]['name_sha256'] == fingerprint(unknown['Name']))
    reject(lambda:run(incomplete,False))
    r = deepcopy(incomplete); r['Packages'][1]['Version']=''; reject(lambda:run(r))
    r = deepcopy(row); r['Packages'].append({'Name':'fixture','ID':'fixture@2'}); check(len(run(r)['matched']) == 1)
    r['Vulnerabilities'][0].pop('PkgID'); check(len(run(r)['unresolved']) == 1 and not run(r)['matched'])
    r = deepcopy(row); r['Packages'].append({'Name':'fixture'}); check(len(run(r)['unresolved']) == 1)
    r = deepcopy(row); r['Packages'].append({'Name':'fixture','ID':'fixture@1'}); check(len(run(r)['unresolved']) == 1)
    r = deepcopy(incomplete); r['Vulnerabilities'][0].update(PkgName='PRIVATE-CONTENT',PkgID='unknown-id'); check(len(run(r)['unresolved']) == 1)
    r = deepcopy(incomplete); r['Vulnerabilities'][0].update(PkgName='unrelated'); reject(lambda:run(r))
    r = deepcopy(incomplete); r['Vulnerabilities'][0].update(InstalledVersion='wrong'); reject(lambda:run(r))
    r = deepcopy(row); r['Packages'][0].update(Release='r1',Epoch=2); r['Vulnerabilities'][0].update(InstalledVersion='2:1-r1'); check(len(run(r)['matched'])==1)
    r = deepcopy(row); r['Vulnerabilities'][0].update(PkgID='wrong'); reject(lambda:run(r))
    r = deepcopy(row); r['Vulnerabilities'][0].update(Severity='NONE'); reject(lambda:run(r))
    reject(lambda:reconcile_packages(row,True,True))
    reject(lambda:reconcile_packages(row,0,'true'))
    schema={'issues':{MISSING_VERSION:1},'unverified_targets':1,'unverified_package_records':2,
            'unverified_advisory_records':1,'unverified_reported_counts':{s:int(s=='HIGH') for s in SEVERITIES}}
    summary=partial_summary(schema,[part],{'fixture':'identity'})
    check(summary['image_identity_verified'] and summary['scan_complete'] is False and summary['matched_advisory_records']==1)
    check(summary['unresolved_advisory_records']==0 and summary['versioned_package_records']==1)
    check('PRIVATE-CONTENT' not in json.dumps(summary))
    reject(lambda:partial_summary({**schema,'issues':{MISSING_VERSION:2}},[part],{}))
    reject(lambda:partial_summary({**schema,'unverified_package_records':3},[part],{}))
    reject(lambda:partial_summary({**schema,'unverified_advisory_records':2},[part],{}))
    reject(lambda:partial_summary({**schema,'unverified_targets':2},[part],{}))
    reject(lambda:partial_summary({**schema,'unverified_reported_counts':dict.fromkeys(SEVERITIES,0)},[part],{}))
    reject(lambda:partial_summary(schema,[run()],{}))
    r = deepcopy(incomplete); r['Vulnerabilities'][0].update(PkgName='PRIVATE-CONTENT',PkgID='unknown-id')
    summary=partial_summary(schema,[run(r)],{})
    check(summary['unresolved_advisory_records']==1 and not summary['partial_matched_findings'])
    check('PRIVATE-CONTENT' not in json.dumps(summary) and summary['partial_unresolved_findings'][0]['name_sha256']==fingerprint(unknown['Name']))
    print(f'PASS C07-06 I03 package evidence: {count} controls; incomplete scans remain NO-GO')


if __name__ == '__main__':
    if sys.argv[1:] != ['--self-test']:
        sys.exit(2)
    self_test()

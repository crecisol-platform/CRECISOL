#!/usr/bin/env python3
"""Bounded structural evidence for a pinned Trivy image report; never a clearance."""
from collections import Counter
import json
import sys

SEVERITIES = ('UNKNOWN', 'LOW', 'MEDIUM', 'HIGH', 'CRITICAL')


def token(value):
    return isinstance(value, str) and 0 < len(value) <= 1024 and all(32 <= ord(c) < 127 for c in value)


def string_or_empty(value):
    return value == '' or token(value)


def nonempty_list(value):
    return isinstance(value, list) and bool(value)


def string_list(value):
    return isinstance(value, list) and all(token(item) for item in value)


def nonempty_string_list(value):
    return string_list(value) and bool(value)


def integer(value):
    return type(value) is int


def summarize_schema(report, receipt):
    """All labels are fixed by code. No target names, package text or raw keys leave this function."""
    issues = Counter()
    reported_counts = dict.fromkeys(SEVERITIES, 0)
    packages = advisories = targets = 0

    def field(obj, name, prefix, valid, optional=False):
        label = prefix + '.' + name
        if name not in obj:
            if not optional:
                issues[label + ':missing'] += 1
            return None
        value = obj[name]
        if not valid(value):
            issues[label + ':invalid'] += 1
            return None
        return value

    def mapping(obj, prefix):
        if not isinstance(obj, dict):
            issues[prefix + ':invalid'] += 1
            return None
        return obj

    def texts(obj, prefix, names):
        for name in names:
            field(obj, name, prefix, token)

    r = mapping(receipt, 'receipt')
    if r is not None:
        texts(r, 'receipt', ('scanner', 'version', 'report_sha256', 'reference', 'platform',
                             'artifact_name', 'started_at', 'finished_at'))
        field(r, 'exit_status', 'receipt', integer)
        image = field(r, 'inspect', 'receipt', lambda v: isinstance(v, dict))
        if image is not None:
            texts(image, 'receipt.inspect', ('Os', 'Architecture', 'Id'))
            field(image, 'RepoDigests', 'receipt.inspect', nonempty_string_list)
            root = field(image, 'RootFS', 'receipt.inspect', lambda v: isinstance(v, dict))
            if root is not None:
                field(root, 'Type', 'receipt.inspect.RootFS', token)
                field(root, 'Layers', 'receipt.inspect.RootFS', nonempty_string_list)
        db = field(r, 'database', 'receipt', lambda v: isinstance(v, dict))
        if db is not None:
            texts(db, 'receipt.database', ('digest', 'UpdatedAt', 'NextUpdate'))

    r = mapping(report, 'report')
    if r is not None:
        field(r, 'SchemaVersion', 'report', integer)
        texts(r, 'report', ('ArtifactName', 'ArtifactType', 'CreatedAt'))
        trivy = field(r, 'Trivy', 'report', lambda v: isinstance(v, dict))
        if trivy is not None:
            field(trivy, 'Version', 'report.Trivy', token)
        meta = field(r, 'Metadata', 'report', lambda v: isinstance(v, dict))
        if meta is not None:
            field(meta, 'ImageID', 'report.Metadata', token)
            field(meta, 'DiffIDs', 'report.Metadata', nonempty_string_list)
            field(meta, 'RepoDigests', 'report.Metadata', string_list, optional=True)
            os = field(meta, 'OS', 'report.Metadata', lambda v: isinstance(v, dict))
            if os is not None:
                texts(os, 'report.Metadata.OS', ('Family', 'Name'))
                field(os, 'EOSL', 'report.Metadata.OS', lambda v: type(v) is bool, optional=True)
            config = field(meta, 'ImageConfig', 'report.Metadata', lambda v: isinstance(v, dict))
            if config is not None:
                texts(config, 'report.Metadata.ImageConfig', ('os', 'architecture'))
                root = field(config, 'rootfs', 'report.Metadata.ImageConfig', lambda v: isinstance(v, dict))
                if root is not None:
                    field(root, 'type', 'report.Metadata.ImageConfig.rootfs', token)
                    field(root, 'diff_ids', 'report.Metadata.ImageConfig.rootfs', nonempty_string_list)
        results = field(r, 'Results', 'report', nonempty_list)
        for item in results or []:
            targets += 1
            result = mapping(item, 'report.Results[]')
            if result is None:
                continue
            texts(result, 'report.Results[]', ('Target', 'Class', 'Type'))
            inventory = field(result, 'Packages', 'report.Results[]', nonempty_list)
            for item in inventory or []:
                packages += 1
                pkg = mapping(item, 'report.Results[].Packages[]')
                if pkg is None:
                    continue
                texts(pkg, 'report.Results[].Packages[]', ('Name', 'Version'))
                field(pkg, 'Release', 'report.Results[].Packages[]', string_or_empty, optional=True)
                field(pkg, 'Epoch', 'report.Results[].Packages[]', lambda v: integer(v) and v >= 0, optional=True)
                field(pkg, 'ID', 'report.Results[].Packages[]', string_or_empty, optional=True)
            vulnerabilities = field(result, 'Vulnerabilities', 'report.Results[]', lambda v: isinstance(v, list), optional=True)
            for item in vulnerabilities or []:
                advisories += 1
                vuln = mapping(item, 'report.Results[].Vulnerabilities[]')
                if vuln is None:
                    continue
                texts(vuln, 'report.Results[].Vulnerabilities[]', ('PkgName', 'InstalledVersion', 'VulnerabilityID'))
                severity = field(vuln, 'Severity', 'report.Results[].Vulnerabilities[]', lambda v: isinstance(v, str) and v in SEVERITIES)
                if severity is not None:
                    reported_counts[severity] += 1
                field(vuln, 'FixedVersion', 'report.Results[].Vulnerabilities[]', string_or_empty, optional=True)
                field(vuln, 'PkgID', 'report.Results[].Vulnerabilities[]', string_or_empty, optional=True)
    return {'issues': dict(sorted(issues.items())), 'unverified_targets': targets,
            'unverified_package_records': packages, 'unverified_advisory_records': advisories,
            'unverified_reported_counts': reported_counts}


class ReportSchemaError(ValueError):
    def __init__(self, summary):
        super().__init__('report schema incomplete')
        self.summary = summary


def require_schema(report, receipt):
    summary = summarize_schema(report, receipt)
    if summary['issues']:
        raise ReportSchemaError(summary)


def schema_failure(error):
    if isinstance(error, ReportSchemaError):
        return {'reason': 'report-schema-incomplete', **error.summary}
    return {}


def self_test():
    from copy import deepcopy
    receipt = {'scanner':'fixture','version':'v','report_sha256':'hash','reference':'ref','platform':'linux/amd64',
               'artifact_name':'fixture.tar','started_at':'now','finished_at':'now','exit_status':0,
               'inspect':{'Os':'linux','Architecture':'amd64','Id':'id','RepoDigests':['ref'],
                          'RootFS':{'Type':'layers','Layers':['diff']}},
               'database':{'digest':'db','UpdatedAt':'now','NextUpdate':'later'}}
    package = {'Name':'fixture','Version':'1'}
    advisory = {'PkgName':'fixture','InstalledVersion':'1','VulnerabilityID':'CVE-FIXTURE','Severity':'HIGH'}
    target = {'Target':'fixture','Class':'os-pkgs','Type':'alpine','Packages':[package], 'Vulnerabilities':[advisory]}
    report = {'SchemaVersion':2,'Trivy':{'Version':'v'},'ArtifactName':'fixture.tar','ArtifactType':'container_image',
              'CreatedAt':'now','Metadata':{'OS':{'Family':'alpine','Name':'3'},'ImageID':'id','DiffIDs':['diff'],
                                          'ImageConfig':{'os':'linux','architecture':'amd64','rootfs':{'type':'layers','diff_ids':['diff']}}},
              'Results':[target]}
    count = 0
    def check(ok):
        nonlocal count
        if not ok:
            raise AssertionError('schema self-test failed')
        count += 1
    def rejected(r, e, expected):
        try:
            require_schema(r,e)
        except ReportSchemaError as error:
            evidence = schema_failure(error)
            check(evidence['issues'] == expected and evidence['reason'] == 'report-schema-incomplete')
            return evidence
        raise AssertionError('invalid schema accepted')
    require_schema(report, receipt); check(summarize_schema(report,receipt)['unverified_reported_counts']['HIGH']==1)
    r=deepcopy(report); del r['Results'][0]['Vulnerabilities']; require_schema(r,receipt); check(summarize_schema(r,receipt)['unverified_advisory_records']==0)
    r=deepcopy(report); r['Metadata']['RepoDigests']=[]; require_schema(r,receipt); check(not summarize_schema(r,receipt)['issues'])
    for path, label in [(('Metadata','OS'), 'report.Metadata.OS'), (('Metadata','ImageID'),'report.Metadata.ImageID'),
                        (('Metadata','DiffIDs'),'report.Metadata.DiffIDs'), (('Trivy','Version'),'report.Trivy.Version'),
                        (('Metadata','ImageConfig','rootfs','diff_ids'),'report.Metadata.ImageConfig.rootfs.diff_ids')]:
        r=deepcopy(report); obj=r
        for part in path[:-1]: obj=obj[part]
        del obj[path[-1]]; rejected(r,receipt,{label+':missing':1})
    r=deepcopy(report); r['Results'][0]['Packages']=[{'Name':'PRIVATE-CONTENT'}, {'Name':'PRIVATE-CONTENT'}, {'Version':'1'}, package]
    e=rejected(r,receipt,{'report.Results[].Packages[].Name:missing':1,'report.Results[].Packages[].Version:missing':2})
    check(e['unverified_package_records']==4 and e['unverified_advisory_records']==1 and e['unverified_reported_counts']['HIGH']==1)
    check('PRIVATE-CONTENT' not in json.dumps(e))
    r=deepcopy(report); r['Results'][0]['Packages']=[]; rejected(r,receipt,{'report.Results[].Packages:invalid':1})
    r=deepcopy(report); r['Results'][0]['Packages']=[None]; rejected(r,receipt,{'report.Results[].Packages[]:invalid':1})
    r=deepcopy(report); r['Results'][0]['Vulnerabilities']=[None]; rejected(r,receipt,{'report.Results[].Vulnerabilities[]:invalid':1})
    r=deepcopy(report); r['Results'][0]['Vulnerabilities'][0]['Severity']=['HIGH']; rejected(r,receipt,{'report.Results[].Vulnerabilities[].Severity:invalid':1})
    r=deepcopy(report); del r['Results'][0]['Vulnerabilities'][0]['InstalledVersion']; rejected(r,receipt,{'report.Results[].Vulnerabilities[].InstalledVersion:missing':1})
    r=deepcopy(report); r['SchemaVersion']=True; rejected(r,receipt,{'report.SchemaVersion:invalid':1})
    e=deepcopy(receipt); e['exit_status']=False; rejected(report,e,{'receipt.exit_status:invalid':1})
    r=deepcopy(report); r['Metadata']['OS']['EOSL']='false'; rejected(r,receipt,{'report.Metadata.OS.EOSL:invalid':1})
    r=deepcopy(report); r['Results'][0]['Packages'][0]['Epoch']=-1; rejected(r,receipt,{'report.Results[].Packages[].Epoch:invalid':1})
    r=deepcopy(report); r['Results'][0]['Packages'][0]['Version']=''; rejected(r,receipt,{'report.Results[].Packages[].Version:invalid':1})
    r=deepcopy(report); r['Results'][0]['Vulnerabilities']=None; rejected(r,receipt,{'report.Results[].Vulnerabilities:invalid':1})
    rejected(None,receipt,{'report:invalid':1}); rejected(report,None,{'receipt:invalid':1})
    check(schema_failure(KeyError('PRIVATE-CONTENT'))=={})
    print(f'PASS C07-06 I03 report schema diagnostics: {count} controls; synthetic reports only')


if __name__ == '__main__':
    if sys.argv[1:] != ['--self-test']:
        sys.exit(2)
    self_test()

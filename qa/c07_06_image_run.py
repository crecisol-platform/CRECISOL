#!/usr/bin/env python3
"""I03 evidence collection on disposable Actions runners, never deploy images."""
import hashlib
import gzip
import json
import os
from datetime import datetime, timezone
from pathlib import Path
import re
import subprocess
import sys
import tarfile
import tempfile
import io

from c07_06_image_inventory import inventory
from c07_06_image_review import reconcile_inventory
from c07_06_image_layer import hash_layer, failure_record, MAX_EXPANDED
from c07_06_image_schema import schema_failure
from c07_06_image_mysql_credentials import prove as prove_mysql_credentials
from c07_06_image_report import SCANNER, VERSION, digest, need, load, reconcile, stamp

MYSQL = 'docker.io/library/mysql@sha256:a81d043930e51745522bd5c430961cf8286f0a23f0a9a2a6e0108f7ea71b0902'
SEMGREP = 'docker.io/semgrep/semgrep@sha256:fd7955367751400a1c38cda93a251b855bdf76fd11f6e14c3463b3b76f5ba2cc'
MYSQL_CANDIDATE = 'docker.io/library/mysql@sha256:d749cff259216c79bc22f77d1f1cbbe8a4673cfa22d9ad810fa4119b03e183e1'
MYSQL_CANDIDATE_ID = 'sha256:1e675fcd2f5817c01d4f8ec4546d34b4508fe7462e333a93ee9a79ef252e9280'
SEMGREP_CANDIDATE = 'docker.io/semgrep/semgrep@sha256:5884bd496a9a72a5f30c6660970c19ee1925b2ef9df24b677ca579e8e2de6b8f'
APPROVED = {MYSQL, MYSQL_CANDIDATE, SEMGREP, SEMGREP_CANDIDATE, SCANNER}
PLATFORM = 'linux/amd64'
ARTIFACT = '/scan/image.tar'
DB_REPO = 'ghcr.io/aquasecurity/trivy-db:2'


def canonical_ref(value):
    need(isinstance(value, str) and len(value) <= 300 and value.count('@') == 1, 'unpinned reference')
    name, sha = value.split('@')
    need(digest(sha), 'invalid reference digest')
    name = re.sub(r':[A-Za-z0-9_.-]+$', '', name)
    if name.startswith('index.docker.io/'):
        name = 'docker.io/' + name[len('index.docker.io/'):]
    if '/' not in name:
        name = 'docker.io/library/' + name
    elif '.' not in name.split('/')[0] and ':' not in name.split('/')[0]:
        name = 'docker.io/' + name
    if name.startswith('docker.io/') and name.count('/') == 1:
        name = 'docker.io/library/' + name.split('/')[1]
    ref = name + '@' + sha
    need(ref in APPROVED, 'reference not in reviewed official registry set')
    return ref


def plan(inv):
    refs, unknown, launches, configs = set(), [], [], []
    for row in inv['files']:
        p = row['path']
        # A digest in our own audit code is not evidence of a product/fixture launch.
        for ref in row['references']:
            if p.startswith('qa/c07_06_image_'):
                continue
            try:
                need(ref['state'] == 'pinned', 'not pinned')
                refs.add(canonical_ref(ref['reference']))
            except ValueError:
                unknown.append({'path': p, 'location': ref['location'], 'state': 'unresolved'})
        launches.extend({'path': p, **item} for item in row['launch_sites'])
        configs.extend({'path': p, **item} for item in row['config_candidates'])
    need(MYSQL in refs, 'no committed MySQL fixture reference found')
    # Also audit the scanner used in this run, explicitly rather than inferring it.
    return sorted(refs | {SCANNER, MYSQL_CANDIDATE, SEMGREP_CANDIDATE}), unknown, launches, configs


def image_identity(info, reference):
    need(info['Os'] == 'linux' and info['Architecture'] == 'amd64' and digest(info['Id']), 'image platform or ID mismatch')
    if reference == MYSQL_CANDIDATE:
        need(info['Id'] == MYSQL_CANDIDATE_ID, 'candidate official image ID mismatch')
    raw_refs = info['RepoDigests']
    need(isinstance(raw_refs, list) and raw_refs, 'missing registry digest')
    matched = []
    for raw in raw_refs:
        try:
            matched.append(canonical_ref(raw))
        except ValueError:
            continue
    need(reference in matched, 'pulled registry digest mismatch')
    layers = info['RootFS']['Layers']
    need(info['RootFS']['Type'] == 'layers' and isinstance(layers, list) and layers and all(digest(x) for x in layers), 'image layer mismatch')
    return {'Os': 'linux', 'Architecture': 'amd64', 'Id': info['Id'], 'RepoDigests': sorted(set(matched)), 'RootFS': {'Type': 'layers', 'Layers': layers}}


def file_sha(path):
    need(path.is_file() and not path.is_symlink(), 'missing evidence file')
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def verify_archive(path, identity):
    need(path.is_file() and not path.is_symlink() and 0 < path.stat().st_size <= 8 * 1024**3, 'archive size or type')
    # Never extract or execute the image. Verify the exported config blob and
    # ordered diff IDs independently of the later Trivy report.
    with tarfile.open(path, 'r:') as archive:
        names = archive.getmembers()
        need(len(names) <= 10000 and len({x.name for x in names}) == len(names), 'ambiguous archive members')
        def read_member(name):
            need(isinstance(name, str) and re.fullmatch(r'[A-Za-z0-9_./-]+', name) and not name.startswith('/') and '..' not in name.split('/'), 'unsafe archive member')
            member = archive.getmember(name)
            need(member.isfile() and 0 < member.size <= 4 * 1024**2, 'invalid archive metadata member')
            with archive.extractfile(member) as stream:
                return stream.read()
        manifest = load(read_member('manifest.json'))
        need(isinstance(manifest, list) and len(manifest) == 1, 'archive must have one image')
        config_raw = read_member(manifest[0]['Config'])
        need('sha256:' + hashlib.sha256(config_raw).hexdigest() == identity['Id'], 'archive config digest mismatch')
        config = load(config_raw)
        need(config['os'] == 'linux' and config['architecture'] == 'amd64' and config['rootfs']['type'] == 'layers' and config['rootfs']['diff_ids'] == identity['RootFS']['Layers'], 'archive config identity mismatch')
        layers = manifest[0]['Layers']
        need(isinstance(layers, list) and len(layers) == len(identity['RootFS']['Layers']) and len(set(layers)) == len(layers), 'archive layer inventory mismatch')
        expanded = 0
        for layer, expected in zip(layers, identity['RootFS']['Layers']):
            need(isinstance(layer, str) and re.fullmatch(r'[A-Za-z0-9_./-]+', layer) and not layer.startswith('/') and '..' not in layer.split('/'), 'invalid archive layer')
            member = archive.getmember(layer)
            need(member.isfile() and member.size > 0, 'invalid archive layer member')
            with archive.extractfile(member) as raw:
                diff_id, size = hash_layer(raw, member.size, MAX_EXPANDED-expanded)
                expanded += size
                need(diff_id == expected, 'archive layer bytes mismatch')
    return file_sha(path)


def db_identity(cache):
    meta_path = cache / 'db/metadata.json'
    need(meta_path.is_file() and not meta_path.is_symlink() and 0 < meta_path.stat().st_size <= 65536, 'missing DB metadata')
    meta = load(meta_path.read_bytes())
    need(type(meta['Version']) is int and meta['Version'] == 2 and stamp(meta['UpdatedAt']) <= stamp(meta['NextUpdate']), 'invalid DB metadata')
    return {'digest': 'sha256:' + file_sha(cache / 'db/trivy.db'), 'metadata_sha256': file_sha(meta_path), 'UpdatedAt': meta['UpdatedAt'], 'NextUpdate': meta['NextUpdate']}


def scanner_args(cache, archive=None):
    need(cache.is_absolute() and ',' not in str(cache), 'unsafe cache mount')
    args = ['run', '--rm', '--pull=never', '--platform', PLATFORM, '--network', 'none' if archive else 'bridge', '--read-only', '--cap-drop', 'ALL', '--security-opt', 'no-new-privileges', '--user', f'{os.getuid()}:{os.getgid()}', '--pids-limit', '256', '--memory', '4g', '--cpus', '2', '--tmpfs', '/tmp:rw,nosuid,nodev,size=1024m', '-e', 'HOME=/tmp', '--workdir', '/tmp', '--mount', f'type=bind,source={cache},target=/cache']
    if archive:
        need(archive.is_absolute() and ',' not in str(archive), 'unsafe archive mount')
        args += ['--mount', f'type=bind,source={archive},target={ARTIFACT},readonly']
    args += ['--entrypoint', 'trivy', SCANNER, '--cache-dir', '/cache', 'image', '--disable-telemetry', '--skip-version-check', '--no-progress', '--ignorefile', '']
    if archive:
        args += ['--input', ARTIFACT, '--format', 'json', '--list-all-pkgs', '--scanners', 'vuln', '--pkg-types', 'os,library', '--severity', 'UNKNOWN,LOW,MEDIUM,HIGH,CRITICAL', '--detection-priority', 'comprehensive', '--offline-scan', '--skip-db-update', '--skip-java-db-update', '--skip-check-update', '--skip-vex-repo-update', '--exit-code', '0']
    else:
        args += ['--download-db-only', '--db-repository', DB_REPO]
    return args


def now():
    return datetime.now(timezone.utc).isoformat()


def compare_mysql(results):
    """Same DB comparison, not a clearance or change to committed fixtures."""
    matches = {ref: [x for x in results if x['reference'] == ref]
               for ref in (MYSQL, MYSQL_CANDIDATE)}
    need(all(len(items) == 1 for items in matches.values()), 'missing or duplicate MySQL comparison receipt')
    old, candidate = (matches[ref][0] for ref in (MYSQL, MYSQL_CANDIDATE))
    need(old['platform'] == candidate['platform'] == PLATFORM and
         digest(old['database_digest']) and old['database_digest'] == candidate['database_digest'], 'incomparable MySQL scan evidence')
    need(candidate['image_id'] == MYSQL_CANDIDATE_ID, 'comparison candidate identity mismatch')
    def identities(report):
        return {(f['class'], f['package'], f['id']) for f in report['findings']}
    before, after = identities(old), identities(candidate)
    return {'database_digest': old['database_digest'], 'old_reference': MYSQL,
            'candidate_reference': MYSQL_CANDIDATE, 'old_records': len(old['findings']),
            'candidate_records': len(candidate['findings']), 'old_counts': old['counts'],
            'candidate_counts': candidate['counts'], 'package_advisories_not_reproduced': len(before-after),
            'package_advisories_newly_reported': len(after-before),
            'candidate_zero_reported': not candidate['findings'], 'migration_authorized': False}


def collect(root, work):
    need(os.environ.get('GITHUB_ACTIONS') == 'true' and os.environ.get('RUNNER_ENVIRONMENT') == 'github-hosted' and os.environ.get('GITHUB_REPOSITORY') == 'crecisol-platform/CRECISOL', 'disposable CRECISOL runner required')
    need(not work.is_relative_to(root), 'work must be outside checkout')
    cache = work / 'cache'; cache.mkdir(mode=0o700)
    docker_config = work / 'docker-config'; docker_config.mkdir(mode=0o700)
    env = {k: v for k, v in os.environ.items() if not k.startswith('DOCKER_') and not k.startswith('TRIVY_')}
    def docker(args, timeout=300, output=None):
        cmd = ['docker', '--host', 'unix:///var/run/docker.sock', '--config', str(docker_config), *args]
        result = subprocess.run(cmd, cwd=work, env=env, stdin=subprocess.DEVNULL, stdout=output if output is not None else subprocess.PIPE, stderr=subprocess.PIPE, timeout=timeout)
        need(result.returncode == 0, 'Docker or scanner operation failed: ' + args[0])
        return result.stdout
    inv = inventory(root, 'HEAD')
    refs, unknown, launches, configs = plan(inv)
    (work / 'inventory.json').write_text(json.dumps(inv, ensure_ascii=True, sort_keys=True), encoding='utf-8')
    print(f"C07-06 I03 inventory commit={inv['commit']} files={len(inv['files'])} approved-images={len(refs)} unresolved-references={len(unknown)} launch-review={len(launches)} config-review={len(configs)} SHA256={file_sha(work / 'inventory.json')}", flush=True)
    for label, items in [('reference', unknown), ('launch', launches), ('config', configs)]:
        for item in items:
            print('C07-06 I03 ' + label + ' candidate ' + json.dumps(item, ensure_ascii=True), flush=True)
    review = reconcile_inventory(inv, load((root/'docs/c07/C07_06_I03_TRIAGE.json').read_bytes()))
    need(len(review['reviewed']) + len(review['remaining']) == len(launches) + len(configs), 'candidate reconciliation mismatch')
    print(f"C07-06 I03 inert lexical reconciliation reviewed={len(review['reviewed'])} remaining={len(review['remaining'])} not-reproduced={review['notReproduced']}", flush=True)
    for item in review['reviewed']:
        print('C07-06 I03 inert reviewed ' + json.dumps(item, sort_keys=True), flush=True)
    docker(['pull', '--platform', PLATFORM, SCANNER])
    scan_info = image_identity(json.loads(docker(['image', 'inspect', SCANNER]))[0], SCANNER)
    print('C07-06 I03 scanner image ID=' + scan_info['Id'], flush=True)
    docker(scanner_args(cache))
    database = db_identity(cache)
    print('C07-06 I03 DB ' + json.dumps(database, sort_keys=True), flush=True)
    all_results, failures = [], []
    for index, ref in enumerate(refs):
        folder = work / f'image-{index}'; folder.mkdir(mode=0o700)
        stage = 'pull'
        try:
            if ref != SCANNER:
                docker(['pull', '--platform', PLATFORM, ref])
            stage = 'inspect'
            inspected = json.loads(docker(['image', 'inspect', ref]))
            need(isinstance(inspected, list) and len(inspected) == 1, 'ambiguous image inspect')
            stage = 'identity'
            identity = image_identity(inspected[0], ref)
            archive = folder / 'image.tar'
            stage = 'save'
            docker(['image', 'save', '--output', str(archive), identity['Id']], timeout=600)
            stage = 'archive'
            archive_sha = verify_archive(archive, identity)
            report = folder / 'report.json'
            stage = 'scan'
            started = now()
            with report.open('xb') as output:
                docker(scanner_args(cache, archive), timeout=900, output=output)
            finished = now()
            stage = 'preservation'
            need(file_sha(archive) == archive_sha and db_identity(cache) == database, 'archive or database changed during scan')
            need(report.stat().st_size <= 64 * 1024**2, 'report exceeds bound')
            stage = 'receipt'
            raw = report.read_bytes()
            receipt = {'scanner': SCANNER, 'version': VERSION, 'exit_status': 0, 'reference': ref, 'platform': PLATFORM, 'artifact_name': ARTIFACT, 'started_at': started, 'finished_at': finished, 'inspect': identity, 'database': database, 'archive_sha256': archive_sha, 'report_sha256': hashlib.sha256(raw).hexdigest()}
            (folder / 'receipt.json').write_text(json.dumps(receipt, sort_keys=True), encoding='utf-8')
            stage = 'reconcile'
            result = reconcile(raw, receipt)
            all_results.append(result)
            print('C07-06 I03 image receipt ' + json.dumps({k: v for k, v in result.items() if k != 'findings'}, sort_keys=True), flush=True)
            for finding in result['findings']:
                print('C07-06 I03 vulnerability ' + json.dumps({'reference': ref, **finding}, ensure_ascii=True), flush=True)
        except (ValueError, OSError, KeyError, TypeError, subprocess.SubprocessError, tarfile.TarError) as error:
            failures.append(ref)
            evidence = schema_failure(error)
            for row in evidence.pop('partial_matched_findings', []):
                print('C07-06 I03 partial matched vulnerability ' + json.dumps({'reference':ref, **row}, ensure_ascii=True), flush=True)
            for row in evidence.pop('partial_unresolved_findings', []):
                print('C07-06 I03 partial unresolved vulnerability ' + json.dumps({'reference':ref, **row}, ensure_ascii=True), flush=True)
            print('C07-06 I03 image NO-GO ' + json.dumps({'reference':ref, **failure_record(stage,error), **evidence}, sort_keys=True), flush=True)
        finally:
            (folder / 'image.tar').unlink(missing_ok=True)
    findings = sum(len(x['findings']) for x in all_results)
    print(f'C07-06 I03 actual image evidence {len(all_results)}/{len(refs)} reconciled; vulnerabilities={findings}; failures={len(failures)}; review-sites={len(unknown)+len(launches)+len(configs)}', flush=True)
    if {MYSQL, MYSQL_CANDIDATE} <= {row['reference'] for row in all_results}:
        print('C07-06 I03 MySQL comparison ' + json.dumps(compare_mysql(all_results), sort_keys=True), flush=True)
    # The proof runs only on the two reconciled MySQL identities already pulled.
    # It is a separate compatibility check, never a vulnerability exemption.
    credential_proofs = []
    for row in all_results:
        if row['reference'] in (MYSQL, MYSQL_CANDIDATE):
            try:
                proof = prove_mysql_credentials(work, docker_config, row['reference'], row['image_id'])
                credential_proofs.append(proof)
                print('C07-06 I03 MySQL credential proof ' + json.dumps(proof, sort_keys=True), flush=True)
            except (ValueError, OSError, KeyError, TypeError, subprocess.SubprocessError):
                print('C07-06 I03 MySQL credential proof NO-GO ' + json.dumps({'reference':row['reference'], 'reason':'runtime-identity-authentication-or-cleanup-failed'}, sort_keys=True), flush=True)
    need(len(credential_proofs) == 2 and {p['reference'] for p in credential_proofs} == {MYSQL, MYSQL_CANDIDATE}, 'incomplete MySQL credential proof')
    need(not failures and len(all_results) == len(refs), 'incomplete actual image scan')
    need(not findings and not unknown and not review['remaining'], 'untriaged image vulnerabilities or configuration candidates')
    print('PASS C07-06 I03 image and configuration gate', flush=True)


def self_test():
    mysql = MYSQL.split('@')[1]
    assert canonical_ref('mysql:8.4@' + mysql) == MYSQL
    assert canonical_ref('mysql@' + mysql) == MYSQL
    assert canonical_ref('index.docker.io/library/mysql@' + mysql) == MYSQL
    for value in ['mysql:8.4', 'evil.test/mysql@' + mysql, 'mysql@sha256:' + '0'*64, 'mysql@' + mysql + '@' + mysql]:
        try: canonical_ref(value)
        except ValueError: continue
        raise AssertionError('unapproved reference accepted')
    sample = {'files': [{'path':'database/tests/fixture.sh','references':[{'state':'pinned','reference':'mysql:8.4@'+mysql,'location':'line:1'},{'state':'mutable','reference':'other:latest','location':'line:2'}],'launch_sites':[{'line':3,'state':'review-required'}],'config_candidates':[{'line':3,'rule':'privileged','state':'review-required'}]}]}
    refs, unknown, launches, configs = plan(sample)
    assert refs == sorted([MYSQL, MYSQL_CANDIDATE, SEMGREP_CANDIDATE, SCANNER]) and len(unknown) == len(launches) == len(configs) == 1
    layer = 'sha256:'+hashlib.sha256(b'fixture').hexdigest()
    config_raw = json.dumps({'os':'linux','architecture':'amd64','rootfs':{'type':'layers','diff_ids':[layer]}}).encode()
    ident = {'Os':'linux','Architecture':'amd64','Id':'sha256:'+hashlib.sha256(config_raw).hexdigest(),'RepoDigests':['mysql@'+mysql],'RootFS':{'Type':'layers','Layers':[layer]}}
    verified = image_identity(ident, MYSQL)
    assert verified['RepoDigests'] == [MYSQL]
    for patch in [{'Architecture':'arm64'},{'RepoDigests':[]},{'Id':'wrong'}]:
        try: image_identity({**ident,**patch}, MYSQL)
        except ValueError: continue
        raise AssertionError('bad image identity accepted')
    with tempfile.TemporaryDirectory() as temp:
        root = Path(temp); archive = root/'image.tar'
        with tarfile.open(archive,'w') as tar:
            for name,data in [('manifest.json',json.dumps([{'Config':'config.json','Layers':['layer.tar']}]).encode()),('config.json',config_raw),('layer.tar',b'fixture')]:
                entry=tarfile.TarInfo(name); entry.size=len(data);tar.addfile(entry,io.BytesIO(data))
        assert verify_archive(archive, verified) == file_sha(archive)
        try: verify_archive(archive,{**verified,'Id':'sha256:'+'c'*64})
        except ValueError: pass
        else: raise AssertionError('wrong archive config accepted')
        def archive_with(data):
            with tarfile.open(archive,'w') as tar:
                for name,content in [('manifest.json',json.dumps([{'Config':'config.json','Layers':['layer.tar']}]).encode()),('config.json',config_raw),('layer.tar',data)]:
                    entry=tarfile.TarInfo(name);entry.size=len(content);tar.addfile(entry,io.BytesIO(content))
        archive_with(gzip.compress(b'fixture'))
        assert verify_archive(archive,verified)==file_sha(archive)
        for data in [b'tampered',gzip.compress(b'tampered'),b'\x28\xb5\x2f\xfdunsupported']:
            archive_with(data)
            try: verify_archive(archive,verified)
            except ValueError: continue
            raise AssertionError('unverified layer accepted')
        scan=scanner_args(root,archive); update=scanner_args(root)
        assert scan[scan.index('--network')+1]=='none' and update[update.index('--network')+1]=='bridge'
        assert '--offline-scan' in scan and '--skip-db-update' in scan and '--download-db-only' not in scan
        assert all('/var/run/docker.sock' not in x for x in scan) and '--read-only' in scan and '--cap-drop' in scan
        assert '--input' not in update and '--download-db-only' in update and str(archive) not in ' '.join(update)
        (root/'db').mkdir();(root/'db/trivy.db').write_bytes(b'fixture');(root/'db/metadata.json').write_text('{"Version":2,"UpdatedAt":"2026-12-12T00:00:00Z","NextUpdate":"2026-12-12T12:00:00Z"}')
        assert db_identity(root)['digest']=='sha256:'+hashlib.sha256(b'fixture').hexdigest()
    print('PASS C07-06 I03 runner preflight: 23 controls; synthetic archives and command plans, no Docker')
    candidate_ident = {**ident, 'Id': MYSQL_CANDIDATE_ID, 'RepoDigests': [MYSQL_CANDIDATE]}
    assert image_identity(candidate_ident, MYSQL_CANDIDATE)['Id'] == MYSQL_CANDIDATE_ID
    try: image_identity({**candidate_ident, 'Id': 'sha256:'+'f'*64}, MYSQL_CANDIDATE)
    except ValueError: pass
    else: raise AssertionError('candidate ID drift accepted')
    def receipt(ref, findings, identity):
        return {'reference': ref, 'image_id': identity, 'platform': PLATFORM,
                'database_digest': 'sha256:'+'a'*64, 'findings': findings,
                'counts': {'HIGH': len(findings)}}
    issue = {'class': 'os-pkgs', 'package': 'fixture', 'id': 'CVE-FIXTURE'}
    old = receipt(MYSQL, [issue], verified['Id'])
    new = receipt(MYSQL_CANDIDATE, [], MYSQL_CANDIDATE_ID)
    summary = compare_mysql([old, new])
    assert summary['package_advisories_not_reproduced'] == 1 and summary['candidate_zero_reported'] and not summary['migration_authorized']
    summary = compare_mysql([old, {**new, 'findings': [{**issue, 'id': 'OTHER'}]}])
    assert summary['package_advisories_newly_reported'] == 1 and not summary['candidate_zero_reported']
    for invalid in [[old], [old, new, new], [old, {**new, 'database_digest': 'sha256:'+'b'*64}], [old, {**new, 'platform': 'linux/arm64'}], [old, {**new, 'image_id': verified['Id']}]]:
        try: compare_mysql(invalid)
        except ValueError: continue
        raise AssertionError('incomparable receipts accepted')
    print('PASS C07-06 I03 replacement comparison: 9 controls; synthetic receipts, not actual scans')


if __name__ == '__main__':
    try:
        if sys.argv[1:] == ['--self-test']:
            self_test()
        else:
            need(sys.argv[1:] == ['--run'], 'invalid mode')
            root = Path(__file__).resolve().parents[1]
            temp = Path(os.environ['RUNNER_TEMP']).resolve()
            need(temp.is_dir() and not temp.is_relative_to(root), 'invalid runner temp')
            os.umask(0o077)
            with tempfile.TemporaryDirectory(prefix='c07-06-images-', dir=temp) as work:
                collect(root, Path(work))
    except Exception as error:
        print('C07-06 I03 NO-GO: ' + (str(error) if type(error) is ValueError and not isinstance(error, UnicodeError) else 'runtime or evidence failure'), file=sys.stderr)
        sys.exit(1)

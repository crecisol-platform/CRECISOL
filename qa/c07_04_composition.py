#!/usr/bin/env python3
"""C07-04 SEC-01: snapshot real API composition before app.Run, never listen."""
import hashlib
import io
import itertools
import json
import os
from pathlib import Path
import secrets
import subprocess
import sys
import tarfile
import tempfile

ROOT = Path(__file__).resolve().parents[1]
PROGRAM = 'backend/src/Crecisol.Api/Program.cs'
MANIFEST = 'docs/c07/C07_03_I08_INVENTARIO_IDENTIDAD.json'
PIN = 'c4805ef4c641ec20b19800fb688d35518948dba4'
INVENTORY_PIN = 'dcae838833afead71f81bbb69a71fd2ffcde2a07'
HISTORICAL = '0a7629ea42e2da455538e4e69bfb283215f18a9d'
MARKER = 'C07-04-COMPOSITION '
MODES = ('CRECISOL_C05_REGISTRATION_ENABLED', 'CRECISOL_C05_LOCAL_ACCOUNT_COMPLETION_ENABLED', 'CRECISOL_C05_LOCAL_IDENTITY_ENABLED')
INVALID = ('Invalid C05 registration mode.', 'Invalid local account completion mode.', 'Invalid operational identity mode.')
PUBLIC = 'GET /api/v1/public/branding/platform'
INTENT = 'POST /api/v1/identity/registration-intents'
PROOF = 'POST /api/v1/identity/registration-proofs/confirm'
COMPLETE = 'POST /api/v1/identity/registration-completions'
PRIVATE = 'GET /api/v1/private/cases/{resourceId}'
ANCHOR = b'\napp.Run();\n'
REPLACEMENT = b'''\n// QA-only snapshot in a disposable source copy. Never start the host.
var qaRoutes = new List<string>();
foreach (var endpoint in ((Microsoft.AspNetCore.Routing.IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints))
{
    if (endpoint is not Microsoft.AspNetCore.Routing.RouteEndpoint route || route.RoutePattern.RawText is not string qaPath)
        throw new InvalidOperationException("Unexpected non-route endpoint.");
    var methods = route.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.HttpMethodMetadata>()?.HttpMethods;
    if (methods is null || methods.Count != 1)
        throw new InvalidOperationException("Unexpected method metadata.");
    qaRoutes.Add(methods[0] + " " + qaPath);
}
await app.DisposeAsync();
Console.WriteLine("C07-04-COMPOSITION " + System.Text.Json.JsonSerializer.Serialize(qaRoutes.Order(StringComparer.Ordinal).ToArray()));
'''


def need(ok, reason):
    if not ok:
        raise AssertionError('C07-04 composition NO-GO: ' + reason)


def git(*args):
    return subprocess.check_output(['git', *args], cwd=ROOT)


def blob(raw):
    return hashlib.sha1(b'blob ' + str(len(raw)).encode() + b'\0' + raw).hexdigest()


def transform(raw, pin=PIN):
    need(blob(raw) == pin, 'composition root pin')
    need(raw.count(ANCHOR) == 1 and REPLACEMENT not in raw, 'unique app.Run boundary')
    changed = raw.replace(ANCHOR, REPLACEMENT)
    need(changed.replace(REPLACEMENT, ANCHOR) == raw, 'reversible instrumentation')
    return changed


def routes(manifest):
    rows = manifest['rows']
    all_routes = [r['method'] + ' ' + r['path'] for r in rows]
    core = [r['method'] + ' ' + r['path'] for r in rows if not r['flags']]
    flags = sorted({f for r in rows for f in r['flags']})
    need(len(all_routes) == len(set(all_routes)) == 127 and len(core) == 75 and len(flags) == 25, 'historical reviewed identity set')
    need(all(r.startswith(('POST /api/v1/identity/', 'POST /api/v1/platform-identity/')) for r in all_routes), 'identity realm')
    extra = [r['method'] + ' ' + r['path'] for r in manifest['other_program_routes']]
    need(len(extra) == 5 and set(extra) == {PUBLIC, INTENT, PROOF, COMPLETE, PRIVATE}, 'four product routes and one harness-only route')
    need(not set(all_routes).intersection(extra), 'route collision')
    return core, all_routes, flags


def oracle(profile, core, all_routes, overlay=False):
    for i, mode in enumerate(profile):
        if mode not in (None, 'false', 'true'):
            return INVALID[i], None
        if i == 1 and mode == 'true' and profile[0] != 'true':
            return 'Local account completion requires C05 registration storage.', None
        if i == 2 and mode == 'true' and profile[1] != 'true':
            return 'Operational identity requires isolated account completion.', None
    expected = [PUBLIC]
    if profile[0] == 'true':
        expected.extend([INTENT, COMPLETE if profile[1] == 'true' else PROOF])
    if profile[2] == 'true':
        expected.extend(all_routes if overlay else core)
    return None, sorted(expected)


def scenarios():
    yield from ((p, False) for p in itertools.product((None, 'false', 'true'), repeat=3))
    for i in range(3):
        for bad in ('TRUE', '1', ' true '):
            p = ['true'] * 3
            p[i] = bad
            yield tuple(p), False
    yield ('true', 'true', 'true'), True


def verify_result(code, stdout, stderr, expected_error, expected_routes):
    payloads = [line[len(MARKER):] for line in stdout.splitlines() if line.startswith(MARKER)]
    if expected_error is not None:
        # Never accept a timeout, arbitrary infrastructure error or successful route snapshot.
        need(code != 0 and not payloads and stderr.count('System.InvalidOperationException: ' + expected_error) == 1, 'expected precise startup denial')
        return
    need(code == 0 and len(payloads) == 1, 'successful single route snapshot')
    actual = json.loads(payloads[0])
    need(isinstance(actual, list) and all(isinstance(x, str) for x in actual), 'route payload shape')
    need(len(actual) == len(set(actual)) and sorted(actual) == expected_routes and PRIVATE not in actual, 'exact route set; harness route absent')


def self_test():
    core = [f'POST /api/v1/identity/test-{i}' for i in range(75)]
    all_routes = core + [f'POST /api/v1/identity/optional-{i}' for i in range(52)]
    cases = list(scenarios())
    good = [oracle(p, core, all_routes, o) for p, o in cases]
    need(len(cases) == 37 and len({(p, o) for p, o in cases}) == 37, 'distinct profiles')
    positives = [r for e, r in good if e is None]
    negatives = [e for e, r in good if e is not None]
    need(len(positives) == 16 and len(negatives) == 21, 'positive/negative profile counts')
    need(sorted(set(map(len, positives))) == [1, 3, 78, 130], 'expected registration sizes')
    need(all(PRIVATE not in r for r in positives), 'private harness excluded')
    for error, expected in good:
        if error:
            verify_result(1, '', 'System.InvalidOperationException: ' + error, error, None)
        else:
            verify_result(0, MARKER + json.dumps(expected), '', None, expected)
    def reject(fn):
        try:
            fn()
        except (AssertionError, ValueError):
            return
        raise AssertionError('hostile fixture accepted')
    valid = [PUBLIC, INTENT, PROOF]
    for altered in ([PUBLIC, INTENT], valid + [PRIVATE], valid + [PUBLIC], [PUBLIC, INTENT, COMPLETE], [PUBLIC, INTENT, 'GET ' + PROOF[5:]]):
        reject(lambda: verify_result(0, MARKER + json.dumps(altered), '', None, sorted(valid)))
    reject(lambda: verify_result(0, MARKER + json.dumps(valid), '', INVALID[0], None))
    reject(lambda: verify_result(1, '', 'connection refused', INVALID[0], None))
    reject(lambda: verify_result(0, MARKER + '[]\n' + MARKER + '[]', '', None, []))
    source = b'// fixture' + ANCHOR + b'// end\n'
    need(transform(source, blob(source)).replace(REPLACEMENT, ANCHOR) == source, 'reversible fixture')
    reject(lambda: transform(source + b'changed', blob(source)))
    reject(lambda: transform(source + ANCHOR, blob(source + ANCHOR)))
    reject(lambda: transform(b'no run', blob(b'no run')))
    print('PASS C07-04 composition self-test: 37 oracle profiles; 8 hostile results and 3 unsafe transforms rejected; no .NET executed')


def run():
    raw = git('show', 'HEAD:' + PROGRAM)
    manifest_raw = git('show', 'HEAD:' + MANIFEST)
    need(blob(manifest_raw) == INVENTORY_PIN, 'reviewed inventory pin')
    manifest = json.loads(manifest_raw)
    core, all_routes, flags = routes(manifest)
    # Current registration code matches the historical real ASP.NET profile run.
    # Compare all reviewed source paths (not the stale initial inventory blob values).
    for path in [PROGRAM, MANIFEST, *manifest['source_blobs']]:
        need(git('rev-parse', 'HEAD:' + path) == git('rev-parse', HISTORICAL + ':' + path), 'historical registration source drift: ' + path)
    with tempfile.TemporaryDirectory(prefix='crecisol-c07-composition-') as temp:
        work = Path(temp)
        with tarfile.open(fileobj=io.BytesIO(git('archive', '--format=tar', 'HEAD', 'backend/src')), mode='r:') as archive:
            archive.extractall(work, filter='data')
        # Preserve root/backend build configuration that applies to source projects.
        for path in git('ls-tree', '-r', '--name-only', 'HEAD').decode().splitlines():
            p = Path(path)
            if p.parent.as_posix() in ('.', 'backend') and p.name.lower() in ('directory.build.props', 'directory.build.targets', 'directory.packages.props', 'nuget.config', 'global.json'):
                target = work / p
                target.parent.mkdir(parents=True, exist_ok=True)
                target.write_bytes(git('show', 'HEAD:' + path))
        target = work / PROGRAM
        need(target.read_bytes() == raw, 'disposable source archive pin')
        target.write_bytes(transform(raw))
        project = target.with_suffix('.csproj').with_name('Crecisol.Api.csproj')
        subprocess.run(['dotnet', 'build', str(project), '-c', 'Release', '-warnaserror'], cwd=work, check=True, timeout=600)
        dll = project.parent / 'bin/Release/net10.0/Crecisol.Api.dll'
        need(dll.is_file(), 'built snapshot assembly')
        env = {k: v for k, v in os.environ.items() if not k.upper().startswith(('CRECISOL_', 'ASPNETCORE_', 'DOTNET_ENVIRONMENT', 'DOTNET_URLS'))}
        env.update({'DOTNET_ENVIRONMENT': 'Production', 'ASPNETCORE_ENVIRONMENT': 'Production', 'CRECISOL_C01_ALLOWED_HOSTS': 'tenant-a.example.test;platform-admin.example.test', 'CRECISOL_C05_IDENTITY_DSN': 'Server=127.0.0.1;Port=1;Database=crecisol_c05;User ID=fixture;Password=fixture;Pooling=false', 'CRECISOL_C05_KEY_VERSION': '1', 'CRECISOL_C05_LOCAL_SMTP_PORT': '1025'})
        for key in ('MAILBOX_HMAC_KEY', 'PEER_HMAC_KEY', 'LOGIN_LOOKUP_HMAC_KEY', 'MAILBOX_ENCRYPTION_KEY', 'PROOF_OUTBOX_ENCRYPTION_KEY', 'TOKEN_HMAC_KEY', 'FACTOR_ENCRYPTION_KEY'):
            env['CRECISOL_C05_' + key] = secrets.token_hex(32)
        positive = negative = 0
        for profile, overlay in scenarios():
            isolated = env.copy()
            for name, value in zip(MODES, profile):
                if value is not None:
                    isolated[name] = value
            for flag in flags:
                isolated[flag] = 'true' if overlay else 'false'
            error, expected = oracle(profile, core, all_routes, overlay)
            result = subprocess.run(['dotnet', str(dll)], cwd=project.parent, env=isolated, capture_output=True, text=True, timeout=45)
            verify_result(result.returncode, result.stdout, result.stderr, error, expected)
            if error:
                negative += 1
            else:
                positive += 1
        need((positive, negative) == (16, 21), 'all profiles executed')
    need(git('show', 'HEAD:' + PROGRAM) == raw and (ROOT / PROGRAM).read_bytes() == raw, 'original composition unchanged')
    print('PASS C07-04 SEC-01 actual composition: 16 registered profiles, 21 exact startup denials; 131 possible product routes; private harness absent; no listener or database operation')


if __name__ == '__main__':
    need(sys.argv[1:] in (['--self-test'], ['--run']), 'explicit mode')
    self_test()
    if sys.argv[1:] == ['--run']:
        run()

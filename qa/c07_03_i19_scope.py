#!/usr/bin/env python3
"""Exact I19 product transformation, lockfile remediation and historical provenance."""
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
from functools import lru_cache
ROOT=Path(__file__).resolve().parents[1]
BASE="0a7629ea42e2da455538e4e69bfb283215f18a9d"
TREE="ff3d34853b4c67b544219283ae27a0de561a2448"
I16="9fc4799b9fb37c8eb7585dc293909b9f0c0c3f3c"
I16_MERGE="d112fa8c65d98fdf706874f8e4c03fa4bd77f2c2"
I16_TREE="5dd640c8ef87625822b673153367ecd077ec2103"
MODIFIED=set(["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.cs","backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.Platform.cs","frontend/package-lock.json","qa/c06_11_delegated_role_scope.py","docs/c06/C06_11_DELEGACION_EFECTIVA_DISENO_Y_POLITICA.md"])
ADDED=set(["qa/c07_03_i19_scope.py","docs/c07/C07_03_I19_CUOTAS_Y_DEPENDENCIA.md",".github/workflows/c07-03-i19-product-hardening.yml","qa/c07_03_i19_runtime/Crecisol.C07OperationalQuota.Tests.csproj","qa/c07_03_i19_runtime/Program.cs","database/tests/c07_03_i19_operational_quota_mysql.sh"])
EDITS={"backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.cs":[["        if (!await Reserve(tenant, \"peer:\" + request.Peer, 80, ct) ||\n            !await Reserve(tenant, \"tenant\", 400, ct) ||\n            !await Reserve(tenant, \"route:\" + request.Operation + \":\" + request.Peer, 40, ct)) return new(false);","        if (!await ReserveTenantIngress(tenant, request, ct)) return new(false);"],["    private async Task<bool> Reserve(byte[] tenant, string bucket, int maximum, CancellationToken ct)\n    {\n        await using var db = new MySqlConnection(quotaDsn);\n        await db.OpenAsync(ct);\n        await using var tx = await db.BeginTransactionAsync(ct);\n        var u = new Unit(db, tx, ct);\n        var digest = Digest(\"quota\", bucket);\n        var window = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60;\n        await u.Run(\"\"\"\n            INSERT INTO c05_identity_attempt_quota VALUES(@t,@b,@w,1)\n            ON DUPLICATE KEY UPDATE attempts=LEAST(attempts+1,1000)\n            \"\"\", (\"t\", tenant), (\"b\", digest), (\"w\", window));\n        var row = await u.One(\"SELECT attempts FROM c05_identity_attempt_quota WHERE tenant_id=@t AND bucket_hmac=@b AND window_utc=@w\",\n            (\"t\", tenant), (\"b\", digest), (\"w\", window));\n        if (Number(row!, \"attempts\") == maximum + 1)\n        {\n            var kind = bucket == \"tenant\" ? \"TENANT\" : bucket.StartsWith(\"peer:\", StringComparison.Ordinal) ? \"PEER\" :\n                bucket.StartsWith(\"route:\", StringComparison.Ordinal) ? \"ROUTE\" : \"ACCOUNT\";\n            await u.Run(\"INSERT IGNORE INTO c05_identity_abuse_signal VALUES(@t,@b,@w,@kind,UTC_TIMESTAMP(6))\",\n                (\"t\", tenant), (\"b\", digest), (\"w\", window), (\"kind\", kind));\n        }\n        await tx.CommitAsync(ct);\n        return Number(row!, \"attempts\") <= maximum;\n    }\n\n","    private const int TenantIngressMaximum = 400;\n    private const int PeerIngressMaximum = 80;\n    private const int RoutePeerIngressMaximum = 40;\n\n    // DB UTC epoch minute, independent of the API process clock and SQL time_zone.\n    private static async Task<long> QuotaWindow(Unit u)\n    {\n        var row = await u.One(\"SELECT TIMESTAMPDIFF(SECOND,'1970-01-01 00:00:00',UTC_TIMESTAMP(6)) DIV 60 AS quota_window\");\n        if (row is null || Number(row, \"quota_window\") <= 0)\n            throw new InvalidOperationException(\"Quota window unavailable.\");\n        return Number(row, \"quota_window\");\n    }\n\n    // Scope-serialized ingress. Preserve the peer -> tenant -> route charging\n    // semantics until the tenant cap is reached. Once exhausted, no new peer\n    // or route row may be allocated. No schema or privilege expansion.\n    private async Task<bool> ReserveTenantIngress(byte[] tenant, OperationalIdentityRequest request, CancellationToken ct)\n    {\n        await using var db = new MySqlConnection(quotaDsn);\n        await db.OpenAsync(ct);\n        await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);\n        var u = new Unit(db, tx, ct);\n        var window = await QuotaWindow(u);\n        var aggregate = Digest(\"quota\", \"tenant\");\n        await u.Run(\"\"\"\n            INSERT INTO c05_identity_attempt_quota(tenant_id,bucket_hmac,window_utc,attempts)\n            VALUES(@t,@b,@w,0)\n            ON DUPLICATE KEY UPDATE attempts=attempts\n            \"\"\", (\"t\", tenant), (\"b\", aggregate), (\"w\", window));\n        var locked = await u.One(\"\"\"\n            SELECT attempts FROM c05_identity_attempt_quota\n            WHERE tenant_id=@t AND bucket_hmac=@b AND window_utc=@w FOR UPDATE\n            \"\"\", (\"t\", tenant), (\"b\", aggregate), (\"w\", window));\n        if (locked is null || Number(locked, \"attempts\") is < 0 or > 1000)\n            throw new InvalidOperationException(\"Invalid aggregate quota.\");\n        // A waiter crossing the DB minute must not reserve a stale window.\n        if (await QuotaWindow(u) != window) return false;\n        bool allowed;\n        if (Number(locked, \"attempts\") >= TenantIngressMaximum)\n        {\n            // Preserve a saturating aggregate and one threshold signal only.\n            // No attacker-controlled peer/route cardinality after exhaustion.\n            await ReserveTenantBucket(u, tenant, \"tenant\", TenantIngressMaximum, window);\n            allowed = false;\n        }\n        else\n        {\n            allowed = await ReserveTenantBucket(u, tenant, \"peer:\" + request.Peer, PeerIngressMaximum, window) &&\n                await ReserveTenantBucket(u, tenant, \"tenant\", TenantIngressMaximum, window) &&\n                await ReserveTenantBucket(u, tenant, \"route:\" + request.Operation + \":\" + request.Peer, RoutePeerIngressMaximum, window);\n        }\n        if (await QuotaWindow(u) != window) return false;\n        await tx.CommitAsync(ct);\n        return allowed;\n    }\n\n    // Existing account/action quotas remain separately committed; their\n    // callers and limits are unchanged. They use the same trusted DB clock.\n    private async Task<bool> Reserve(byte[] tenant, string bucket, int maximum, CancellationToken ct)\n    {\n        await using var db = new MySqlConnection(quotaDsn);\n        await db.OpenAsync(ct);\n        await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);\n        var u = new Unit(db, tx, ct);\n        var window = await QuotaWindow(u);\n        var allowed = await ReserveTenantBucket(u, tenant, bucket, maximum, window);\n        if (await QuotaWindow(u) != window) return false;\n        await tx.CommitAsync(ct);\n        return allowed;\n    }\n\n    private async Task<bool> ReserveTenantBucket(Unit u, byte[] tenant, string bucket, int maximum, long window)\n    {\n        var digest = Digest(\"quota\", bucket);\n        await u.Run(\"\"\"\n            INSERT INTO c05_identity_attempt_quota(tenant_id,bucket_hmac,window_utc,attempts)\n            VALUES(@t,@b,@w,1)\n            ON DUPLICATE KEY UPDATE attempts=LEAST(attempts+1,1000)\n            \"\"\", (\"t\", tenant), (\"b\", digest), (\"w\", window));\n        var row = await u.One(\"\"\"\n            SELECT attempts FROM c05_identity_attempt_quota\n            WHERE tenant_id=@t AND bucket_hmac=@b AND window_utc=@w FOR UPDATE\n            \"\"\", (\"t\", tenant), (\"b\", digest), (\"w\", window));\n        if (row is null || Number(row, \"attempts\") is < 1 or > 1000)\n            throw new InvalidOperationException(\"Invalid quota counter.\");\n        var attempts = Number(row, \"attempts\");\n        if (attempts == maximum + 1)\n        {\n            var kind = bucket == \"tenant\" ? \"TENANT\" : bucket.StartsWith(\"peer:\", StringComparison.Ordinal) ? \"PEER\" :\n                bucket.StartsWith(\"route:\", StringComparison.Ordinal) ? \"ROUTE\" : \"ACCOUNT\";\n            // The locked counter serializes threshold detection. Suppress only\n            // an existing exact signal, never arbitrary SQL/storage failures.\n            await u.Run(\"\"\"\n                INSERT INTO c05_identity_abuse_signal(tenant_id,bucket_hmac,window_utc,signal_kind,created_at_utc)\n                SELECT @t,@b,@w,@kind,UTC_TIMESTAMP(6)\n                WHERE NOT EXISTS (\n                    SELECT 1 FROM c05_identity_abuse_signal\n                    WHERE tenant_id=@t AND bucket_hmac=@b AND window_utc=@w\n                )\n                \"\"\", (\"t\", tenant), (\"b\", digest), (\"w\", window), (\"kind\", kind));\n        }\n        return attempts <= maximum;\n    }\n\n"]],"backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.Platform.cs":[["    private async Task<bool> PlatformQuota(string bucket, int limit, CancellationToken ct)\n    {\n        await using var db = new MySqlConnection(quotaDsn); await db.OpenAsync(ct);\n        await using var tx = await db.BeginTransactionAsync(ct); var u = new Unit(db, tx, ct);\n        var hash = Digest(\"platform-quota\", bucket); var window = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60;\n        await u.Run(\"INSERT INTO c05_platform_attempt_quota VALUES(@h,@w,1) ON DUPLICATE KEY UPDATE attempts=LEAST(attempts+1,1000)\", (\"h\", hash), (\"w\", window));\n        var row = await u.One(\"SELECT attempts FROM c05_platform_attempt_quota WHERE bucket_hmac=@h AND window_utc=@w\", (\"h\", hash), (\"w\", window));\n        await tx.CommitAsync(ct); return Number(row!, \"attempts\") <= limit;\n    }\n\n","    private async Task<bool> PlatformQuota(string bucket, int limit, CancellationToken ct)\n    {\n        await using var db = new MySqlConnection(quotaDsn); await db.OpenAsync(ct);\n        await using var tx = await db.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, ct);\n        var u = new Unit(db, tx, ct);\n        var hash = Digest(\"platform-quota\", bucket);\n        var window = await QuotaWindow(u);\n        await u.Run(\"INSERT INTO c05_platform_attempt_quota VALUES(@h,@w,1) ON DUPLICATE KEY UPDATE attempts=LEAST(attempts+1,1000)\", (\"h\", hash), (\"w\", window));\n        var row = await u.One(\"SELECT attempts FROM c05_platform_attempt_quota WHERE bucket_hmac=@h AND window_utc=@w FOR UPDATE\", (\"h\", hash), (\"w\", window));\n        if (row is null || Number(row, \"attempts\") is < 1 or > 1000)\n            throw new InvalidOperationException(\"Invalid platform quota counter.\");\n        if (await QuotaWindow(u) != window) return false;\n        await tx.CommitAsync(ct);\n        return Number(row, \"attempts\") <= limit;\n    }\n\n"]],"frontend/package-lock.json":[["\"version\": \"8.0.0\",\n      \"resolved\": \"https://registry.npmjs.org/css-what/-/css-what-8.0.0.tgz\",\n      \"integrity\": \"sha512-DH0Bqq3DNp5tdOReuNyAA+Ev4Y2GS5FMbZpeTLP6C4CDi0h5nL0BmUPChXw3o/qbHLDWHl49sbNqQVY7bMSDdw==\"","\"version\": \"8.1.0\",\n      \"resolved\": \"https://registry.npmjs.org/css-what/-/css-what-8.1.0.tgz\",\n      \"integrity\": \"sha512-P7VMq265N8+Qgb8o6dPpyGgq4oPa8kLaLKOadQva5Tk+JwPALXRh9TIqN3U4moxXJIUFrMFbgqg9D54FuWpGgQ==\""]],"qa/c06_11_delegated_role_scope.py":[["def require_exact(paths):\n","def require_exact(paths):\n    if \"docs/c07/C07_03_I19_CUOTAS_Y_DEPENDENCIA.md\" in paths:\n        from c07_03_i19_scope import require_current_paths\n        require_current_paths(paths)\n        return paths\n"],["def reviewed_c07_successor_history():\n","def reviewed_c07_successor_history():\n    if (ROOT/\"docs/c07/C07_03_I19_CUOTAS_Y_DEPENDENCIA.md\").is_file():\n        from c07_03_i19_scope import verify_current, verify_historical_i16\n        verify_current(\"C\")\n        verify_historical_i16()\n        return \"e54ef0d837958555445198f1e802382ddbc73652\"\n"]]}
LEGACY_DOC="docs/c06/C06_11_DELEGACION_EFECTIVA_DISENO_Y_POLITICA.md"
LEGACY_NOTE="\n## Continuidad C07-03 I19 — correctivo de producto (10-12-2026)\n\nSe conserva la autoridad de C06, las siete obligaciones no activadas, las pruebas originales y sus artefactos. I19 corrige únicamente el limitador C05 existente y actualiza css-what en el lockfile; no amplía grants, catálogos, rutas ni esquema. El enrutador reconoce su delta exacto y reproduce el auditor I16 en su candidato histórico inmutable, que a su vez reproduce I03/I10. Las invariantes C06 vigentes y sus pruebas de producto siguen ejecutándose. Esta nota no certifica C07-03 ni autoriza el capítulo siguiente.\n"
LOCK="frontend/package-lock.json"
INTEGRITY="sha512-P7VMq265N8+Qgb8o6dPpyGgq4oPa8kLaLKOadQva5Tk+JwPALXRh9TIqN3U4moxXJIUFrMFbgqg9D54FuWpGgQ=="
def need(ok,why):
    if not ok:raise AssertionError("I19 NO-GO: "+why)
def git(*args):
    return subprocess.check_output(["git",*args],cwd=ROOT,text=True).strip()
def original(p):
    return subprocess.check_output(["git","show",BASE+":"+p],cwd=ROOT,text=True)
def apply(s,pairs):
    for old,new in pairs:
        need(s.count(old)==1,"exact historical marker")
        s=s.replace(old,new)
    return s
def check_paths(paths):
    need(len(paths)==len(MODIFIED|ADDED) and set(paths)==MODIFIED|ADDED,"exact I19 scope")
def scope(lines):
    expected={"M\t"+p for p in MODIFIED}|{"A\t"+p for p in ADDED}
    need(len(lines)==len(expected) and set(lines)==expected,"exact changed path status")
def verify_lock(before,after):
    before=json.loads(before);after=json.loads(after)
    entry=after["packages"]["node_modules/css-what"]
    old=before["packages"]["node_modules/css-what"]
    need(old["version"]=="8.0.0" and entry["version"]=="8.1.0" and entry["dev"] is True and entry["integrity"]==INTEGRITY,"exact patched package")
    need(entry["resolved"]=="https://registry.npmjs.org/css-what/-/css-what-8.1.0.tgz","official npm tarball")
    expected=dict(old,version="8.1.0",resolved=entry["resolved"],integrity=INTEGRITY)
    need(entry==expected,"other package metadata changed")
    after["packages"]["node_modules/css-what"]=old
    need(before==after,"unrelated lockfile drift")
@lru_cache(maxsize=3)
def verify_current(mode):
    need(mode in ("A","B","C"),"audit mode")
    need(git("rev-parse",BASE+"^{tree}")==TREE and git("merge-base",BASE,"HEAD")==BASE,"I18 approved ancestor")
    event=os.environ.get("GITHUB_EVENT_NAME")
    if event=="pull_request":
        need(os.environ.get("GITHUB_BASE_REF")=="dev" and git("rev-parse","origin/dev")==BASE,"exact dev candidate")
    elif event=="push":
        parents=git("rev-list","--parents","-n","1","HEAD").split()
        need(os.environ.get("GITHUB_REF")=="refs/heads/dev" and os.environ.get("GITHUB_SHA")==git("rev-parse","HEAD"),"exact dev push")
        need(len(parents)==3 and parents[1]==BASE and git("rev-parse","HEAD^{tree}")==git("rev-parse",parents[2]+"^{tree}"),"two-parent tree")
    else:need(event is None,"event")
    scope(git("diff","--name-status","--no-renames",BASE,"HEAD").splitlines())
    for p,pairs in EDITS.items():
        need((ROOT/p).read_text(encoding="utf-8")==apply(original(p),pairs),"unreviewed transformation "+p)
    need((ROOT/LEGACY_DOC).read_text(encoding="utf-8")==original(LEGACY_DOC)+LEGACY_NOTE,"legacy note drift")
    verify_lock(original(LOCK),(ROOT/LOCK).read_text())
    for p in ("docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.docx","docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.pdf",
       "docs/MASTER_REFERENCE.md","docs/ESTADO_VIGENTE_CAPITULOS.md","docs/c06/C06_11_DEPENDENCIAS_NORMATIVAS_V1.json",
       "docs/c07/C07_02_DISENO_CONTROLES.json","frontend/package.json","database/operations/c05_local_runtime_role.sql",
       "qa/c07_03_i16_scope.py","qa/c07_03_i18_scope.py","qa/c07_03_i18_history.py","qa/c07_03_i08_audit.py",
       "backend/src/Crecisol.Api/Modules/Identity/OperationalIdentityModule.cs"):
        need(git("rev-parse",BASE+":"+p)==git("rev-parse","HEAD:"+p),"protected "+p)
    debt=json.loads((ROOT/"docs/c06/C06_11_DEPENDENCIAS_NORMATIVAS_V1.json").read_text())
    pending=[r for r in debt["actions"] if r.get("c06_obligation")]
    need(len(pending)==7 and all(r["status"]=="closed_not_activated" for r in pending),"normative debt")
    if mode=="B":
        good=sorted(MODIFIED|ADDED)
        for bad in (good[:-1],good+[good[0]],good+["database/migrations/unreviewed.sql"],good+["backend/src/Crecisol.Api/Program.cs"]):
            try:check_paths(bad)
            except AssertionError:continue
            raise AssertionError("scope mutation passed")
        baseline=original(LOCK);patched=(ROOT/LOCK).read_text()
        for bad in (baseline,patched.replace(INTEGRITY,"sha512-invalid"),patched.replace('"lockfileVersion": 3','"lockfileVersion": 2')):
            try:verify_lock(baseline,bad)
            except AssertionError:continue
            raise AssertionError("lock mutation passed")
        print("PASS I19 B: seven scope/dependency mutations rejected")
    print("PASS I19 "+mode+": exact product correction, lock and original invariants")
def require_current_paths(paths):
    check_paths(paths);verify_current("C");return len(paths)
@lru_cache(maxsize=1)
def verify_historical_i16():
    need(git("merge-base",I16_MERGE,BASE)==I16_MERGE,"I16 approved ancestor")
    need(git("rev-parse",I16_MERGE+"^2")==I16 and git("rev-parse",I16+"^{tree}")==I16_TREE
         and git("rev-parse",I16_MERGE+"^{tree}")==I16_TREE,"I16 candidate and integration tree")
    env=os.environ.copy()
    for name in ("GITHUB_EVENT_NAME","GITHUB_BASE_REF","GITHUB_REF","GITHUB_SHA"):env.pop(name,None)
    with tempfile.TemporaryDirectory(prefix="crecisol-i16-history-") as tmp:
        checkout=Path(tmp)/"tree"
        git("worktree","add","--detach",str(checkout),I16)
        try:subprocess.run([sys.executable,str(checkout/"qa/c07_03_i16_scope.py"),"C"],cwd=checkout,env=env,check=True)
        finally:git("worktree","remove","--force",str(checkout))
    print("PASS I19: I16 original C plus I03/I10 historical replay")
if __name__=="__main__":
    need(len(sys.argv)==2,"audit mode")
    verify_current(sys.argv[1])
    verify_historical_i16()

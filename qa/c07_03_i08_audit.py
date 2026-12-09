#!/usr/bin/env python3
"""I08 SEC-01/02/13 scoped inventory and dependency gate, not full security certification."""
import hashlib
import json
import os
import re
import subprocess
import sys
from pathlib import Path

ROOT=Path(__file__).resolve().parents[1]
BASE="520a8a2807c849628395596ffdd1a0f064c4a3aa"
C07_START="71486d550ef4765840f1eec850e87ae24093f587"
DIR="backend/tests/Crecisol.C07Inventory.ContractsTests/"
MANIFEST="docs/c07/C07_03_I08_INVENTARIO_IDENTIDAD.json"
DOC="docs/c07/C07_03_I08_INVENTARIO_ENTREGA.md"
AUDIT="qa/c07_03_i08_audit.py"
FLOW=".github/workflows/c07-03-i08-inventory.yml"
PATHS={DIR+"Crecisol.C07Inventory.ContractsTests.csproj",DIR+"Program.cs",MANIFEST,DOC,AUDIT,FLOW}
READINESS="database/tests/c03_07_outbox_mysql_smoke.sh"
READINESS_BEFORE="ready=0\nfor i in $(seq 1 90); do\n  if sql 'SELECT 1' >/dev/null 2>&1; then ready=1; break; fi\n  sleep 1\ndone\n[ \"$ready\" -eq 1 ] || { echo \"FAIL C03-07: MySQL startup\" >&2; exit 1; }"
READINESS_AFTER="# A successful SQL probe during the temporary initialization server is\n# not final readiness. Use the pinned image's initialization marker and\n# two successful probes after shutdown of the temporary server.\nready=0\ninit_done=0\nfor i in $(seq 1 90); do\n  if [ \"$init_done\" -eq 0 ] &&\n     docker logs \"$CONTAINER\" 2>&1 |\n       grep -F 'MySQL init process done. Ready for start up.' >/dev/null; then\n    init_done=1\n  fi\n  if [ \"$init_done\" -eq 1 ] && sql 'SELECT 1' >/dev/null 2>&1; then\n    sleep 1\n    if sql 'SELECT 1' >/dev/null 2>&1; then ready=1; break; fi\n  fi\n  sleep 1\ndone\n[ \"$ready\" -eq 1 ] || { echo \"FAIL C03-07: MySQL final server initialization/socket readiness\" >&2; exit 1; }"

def need(ok,reason):
    if not ok: raise AssertionError("C07 I08 NO-GO: "+reason)
def git(*args): return subprocess.check_output(["git",*args],cwd=ROOT,text=True).strip()
def read(path): return (ROOT/path).read_text(encoding="utf-8")
def load(path): return json.loads(read(path))
def scope(lines):
    expected={"A\t"+p for p in PATHS}|{"M\t"+READINESS}
    need(len(lines)==len(expected) and set(lines)==expected,"six new I08 files and exact C03 readiness corrective")
def expected_readiness():
    historical=subprocess.check_output(["git","show",BASE+":"+READINESS],cwd=ROOT,text=True)
    need(historical.count(READINESS_BEFORE)==1,"historical startup marker drift")
    return historical.replace(READINESS_BEFORE,READINESS_AFTER)
def verify_readiness(content):
    need(content==expected_readiness(),"C03 readiness change beyond exact approved block")
def manifest(m):
    rows=m["rows"]
    need(m["base"]==BASE and len(rows)==127 and sum(not r["flags"] for r in rows)==75,"reviewed route inventory")
    paths=[r["path"] for r in rows]
    need(len(set(paths))==127,"unique paths")
    flags={f for r in rows for f in r["flags"]}
    need(len(flags)==25 and all(re.fullmatch(r"CRECISOL_C06_[A-Z0-9_]+_ENABLED",f) for f in flags),"25 explicit gates")
    for r in rows:
        op=r["operation"]
        path="/api/v1/platform-identity/"+op[9:] if op.startswith("platform/") else "/api/v1/identity/"+op
        need(r["method"]=="POST" and r["path"]==path and r["realm"]==("platform" if op.startswith("platform/") else "tenant"),"exact route "+op)
        need(r["status"]=="REGISTERED_ROUTE_NOT_AUTHORITY" and r["owner"] and r["authority"] and r["risk_ids"],"no implied grant")
    return rows

# These targeted patterns identify common embedded credentials in new text.
# Never echo the value. Not a complete repository/history secret scanner.
PATTERNS=(
    re.compile(r"-----BEGIN (?:RSA |EC |OPENSSH |ENCRYPTED )?PRIVATE KEY-----"),
    re.compile(r"\bgh[pousr]_[A-Za-z0-9]{30,}\b"),
    re.compile(r"\bgithub_pat_[A-Za-z0-9_]{40,}\b"),
    re.compile(r"\bAKIA[A-Z0-9]{16}\b"),
    re.compile(r"\b(?:sk_live|rk_live)_[A-Za-z0-9]{20,}\b"),
)
def secret_free(s):
    return not any(p.search(s) for p in PATTERNS)
def ci_safe(s):
    uses=re.findall(r"(?m)^\s*(?:-\s*)?uses:\s*([^\s#]+)",s)
    return (bool(uses) and all(re.fullmatch(r"actions/[a-z-]+@[0-9a-f]{40}",u) for u in uses)
            and "permissions:\n  contents: read" in s and
            "persist-credentials: false" in s and "pull_request_target:" not in s
            and not re.search(r"\b(?:contents|id-token|actions|packages):\s*write\b",s))

def verify_boundary():
    subprocess.run(["git","merge-base","--is-ancestor",BASE,"HEAD"],cwd=ROOT,check=True)
    event=os.environ.get("GITHUB_EVENT_NAME")
    if event=="pull_request":
        need(os.environ.get("GITHUB_BASE_REF")=="dev" and git("merge-base","origin/dev","HEAD")==BASE,"exact dev base")
    elif event=="push":
        need(os.environ.get("GITHUB_REF")=="refs/heads/dev" and git("rev-parse","HEAD^1")==BASE,"exact dev integration")
        need(git("rev-parse","HEAD^{tree}")==git("rev-parse","HEAD^2^{tree}"),"candidate tree")
    else: need(event is None,"unexpected event")
    scope(git("diff","--name-status","--no-renames",BASE,"HEAD").splitlines())
    verify_readiness(read(READINESS))
    subprocess.run(["bash","-n",READINESS],cwd=ROOT,check=True)
    m=load(MANIFEST)
    rows=manifest(m)
    for path,blob in m["source_blobs"].items():
        need(git("rev-parse",BASE+":"+path)==blob==git("rev-parse","HEAD:"+path),"source provenance "+path)
    cat=load("docs/c06/C06_01_CATALOGO_ACCIONES.json")
    expected={(x["operation_code"],x["http_route"],x["realm"]) for x in cat["api_actions"] if x["enabled_when"]=="C05_LOCAL_IDENTITY_ENABLED=true_and_local_isolation"}
    need({(r["operation"],r["path"],r["realm"]) for r in rows if not r["flags"]}==expected,"C05 catalog consistency")
    for path in ("docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.docx","docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.pdf",
      "docs/MASTER_REFERENCE.md","docs/ESTADO_VIGENTE_CAPITULOS.md","docs/c07/C07_02_DISENO_CONTROLES.json",
      "docs/c06/C06_11_DEPENDENCIAS_NORMATIVAS_V1.json","backend/src/Crecisol.Api/Program.cs",
      "frontend/package.json","frontend/package-lock.json"):
        need(git("rev-parse",BASE+":"+path)==git("rev-parse","HEAD:"+path),"protected "+path)
    debt=load("docs/c06/C06_11_DEPENDENCIAS_NORMATIVAS_V1.json")["actions"]
    debt=[x for x in debt if x.get("c06_obligation")]
    need(len(debt)==7 and all(x["status"]=="closed_not_activated" for x in debt),"C06 obligations preserved")
    return m

def source_checks():
    # New C07 files only, not a replacement for a complete SAST or history scan.
    changed=git("diff","--name-only","--diff-filter=A",C07_START,"HEAD").splitlines()
    text_paths=[p for p in changed if p.endswith((".cs",".ts",".py",".sh",".yml",".sql",".json",".md",".csproj"))]
    need(bool(text_paths),"C07 scope unavailable")
    for path in text_paths:
        need(secret_free(read(path)),"credential-shaped material in "+path)
    workflows=[p for p in text_paths if p.startswith(".github/workflows/c07-")]
    need(len(workflows)>=7,"C07 workflows missing")
    for path in workflows:
        need(ci_safe(read(path)),"unsafe new workflow "+path)
    # Existing reviewed runtime routes are not reclassified. This only
    # checks newly added C07 product classes for activation/network bypasses.
    product=[p for p in text_paths if p.startswith(("backend/src/","frontend/src/")) and p.endswith((".cs",".ts"))]
    forbidden=r"\b(?:MapPost|MapGet|MapMethods|MapGroup|HttpClient|Process\.Start|Assembly\.Load|DllImport|ExecuteSqlRaw)\s*\("
    for path in product:
        need(not re.search(forbidden,read(path)),"new C07 activation or unsafe API "+path)
    print(f"PASS C07 I08 source: {len(text_paths)} added C07 text files, {len(workflows)} pinned read-only CI definitions, {len(product)} new product classes checked by targeted rules.")

def mutation_tests(m):
    import copy
    tests=0
    for edit in (
        lambda x:x["rows"].pop(),
        lambda x:x["rows"].append(copy.deepcopy(x["rows"][0])),
        lambda x:x["rows"][0].update(status="CERTIFIED"),
        lambda x:x["rows"][0].update(method="GET"),
        lambda x:x["rows"][0].update(path="/api/v1/private/other"),
        lambda x:x["rows"][0].update(flags=["FAKE_ENABLED"]),
    ):
        changed=copy.deepcopy(m); edit(changed)
        try: manifest(changed)
        except AssertionError: tests+=1
        else: raise AssertionError("inventory mutation accepted")
    fake="gh"+"p_"+"a"*36
    need(not secret_free(fake),"credential mutation")
    need(not secret_free("-----BEGIN "+"PRIVATE KEY-----"),"key mutation")
    y=read(FLOW)
    need(not ci_safe(y.replace("persist-credentials: false","persist-credentials: true")),"credential persistence mutation")
    need(not ci_safe(y.replace("contents: read","contents: write")),"write permission mutation")
    need(not ci_safe(re.sub(r"actions/checkout@[0-9a-f]{40}","actions/checkout@main",y,count=1)),"floating action mutation")
    for unsafe in (
        expected_readiness().replace(READINESS_AFTER,READINESS_BEFORE),
        expected_readiness().replace("--network none","--network host",1),
        expected_readiness().replace("DROP TABLE c03_07_inbox_receipts","SELECT 1",1),
        expected_readiness().replace("if [ \"$init_done\" -eq 1 ] && sql","if sql",1),
    ):
        try: verify_readiness(unsafe)
        except AssertionError: tests+=1
        else: raise AssertionError("unsafe readiness mutation accepted")
    print(f"PASS C07 I08 B: {tests+5} hostile inventory/source-policy mutations rejected.")

def report(path):
    raw=Path(path).read_bytes()
    need(bool(raw),"missing dependency report")
    obj=json.loads(raw)
    print("C07 I08 report",Path(path).name,"sha256="+hashlib.sha256(raw).hexdigest())
    return obj
def dependencies(args):
    need(len(args)==4,"four dependency reports required")
    sbom=report(args[0]); npm=report(args[1]); net=report(args[2]); vuln=report(args[3])
    need(sbom.get("bomFormat")=="CycloneDX" and isinstance(sbom.get("components"),list) and sbom["components"],"npm SBOM absent")
    need(not npm.get("error") and isinstance(npm.get("metadata",{}).get("vulnerabilities"),dict),"npm audit unavailable")
    counts=npm["metadata"]["vulnerabilities"]
    need(all(type(counts.get(k)) is int and counts[k]>=0 for k in ("info","low","moderate","high","critical","total")),"npm audit counters")
    need(counts["total"]==sum(counts[k] for k in ("info","low","moderate","high","critical")),"npm audit consistency")
    def projects(obj):
        need(obj.get("version")==1 and isinstance(obj.get("projects"),list) and obj["projects"],"NuGet v1 report absent")
        paths=[p.get("path") for p in obj["projects"]]
        need(all(isinstance(p,str) and p.endswith("/Crecisol.Api.csproj") for p in paths) and
             len(paths)==len(set(paths))==1,"unexpected NuGet project set")
        return set(paths)
    need(projects(net)==projects(vuln),"NuGet report project mismatch")
    need(isinstance(vuln.get("sources"),list) and bool(vuln["sources"]),"NuGet vulnerability sources absent")
    # NuGet v1 omits frameworks (or returns an empty array) for projects
    # without vulnerable packages. Accept that shape ONLY for the successful
    # vulnerability command, alongside a populated exact-project inventory
    # and successful NuGetAudit=all restore in CI. Never accept an absent report.
    def packages(obj,filtered=False):
        result=[]
        for p in obj["projects"]:
            frames=p.get("frameworks",[]) if filtered else p.get("frameworks")
            need(isinstance(frames,list) and (filtered or bool(frames)),"NuGet frameworks absent")
            for frame in frames:
                need(isinstance(frame,dict) and frame.get("framework")=="net10.0","unexpected target framework")
                for key in ("topLevelPackages","transitivePackages"):
                    rows=frame.get(key,[])
                    need(isinstance(rows,list) and all(isinstance(row,dict) and row.get("id") and row.get("resolvedVersion") for row in rows),"malformed NuGet packages")
                    if filtered:
                        need(all(isinstance(row.get("vulnerabilities"),list) and row["vulnerabilities"] for row in rows),"filtered vulnerability details absent")
                    result.extend(rows)
        return result
    all_net=packages(net)
    need(bool(all_net),"NuGet inventory absent")
    flagged=packages(vuln,True)
    inventory={(p["id"],p["resolvedVersion"]) for p in all_net}
    need(all((p["id"],p["resolvedVersion"]) in inventory for p in flagged),"NuGet findings not in inventory")
    findings=[v for p in flagged for v in p["vulnerabilities"]]
    print("C07 I08 NuGet report shape: version=1, projects="+str(len(vuln["projects"]))+
          ", source_count="+str(len(vuln["sources"]))+", vulnerable_package_entries="+str(len(flagged)))
    need(all(str(v.get("severity","")).lower() in ("low","moderate","high","critical") for v in findings),"unknown NuGet severity")
    high=sum(str(v["severity"]).lower() in ("high","critical") for v in findings)
    print(f"C07 I08 dependency inventory: {len(sbom['components'])} npm components; {len(all_net)} NuGet package entries. npm audit={counts}; NuGet findings={len(findings)}, high/critical={high}")
    need(counts["high"]==0 and counts["critical"]==0 and high==0,"high/critical dependency findings")
    print("PASS C07 I08 dependency gate: reports present; no high/critical findings in scanned package inventories. Not full SAST.")

if __name__=="__main__":
    need(len(sys.argv)>=2,"audit mode")
    if sys.argv[1]=="dependencies":
        dependencies(sys.argv[2:])
    else:
        need(sys.argv[1] in ("A","B","C"),"invalid audit")
        m=verify_boundary()
        if sys.argv[1]=="B":
            source_checks()
            mutation_tests(m)
        print("PASS C07 I08 "+sys.argv[1]+": exact scope, source provenance, 127 reviewed paths, 25 gates. Registration and dependency tests separate.")

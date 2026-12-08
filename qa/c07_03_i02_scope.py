#!/usr/bin/env python3
"""C07-03 I02 stacked content gate. No runtime security certification."""
import json
import os
import subprocess
import sys
from pathlib import Path

ROOT=Path(__file__).resolve().parents[1]
BASE="02fb9f1ffaabbe698bd3a231751f89bce920c97c"
WRITER="backend/src/Crecisol.Infrastructure/Security/MySqlC07IncidentFixtureLedger.cs"
PROJECT="backend/tests/Crecisol.C07Incident.MySqlTests/Crecisol.C07Incident.MySqlTests.csproj"
TEST="backend/tests/Crecisol.C07Incident.MySqlTests/Program.cs"
SCHEMA="database/tests/c07_03_incident_ledger_fixture.sql"
RUNNER="database/tests/c07_03_incident_ledger_mysql.sh"
DOC="docs/c07/C07_03_I02_LEDGER_AISLADO.md"
AUDIT="qa/c07_03_i02_scope.py"
FLOW=".github/workflows/c07-03-i02-incident-ledger.yml"
PATHS={WRITER,PROJECT,TEST,SCHEMA,RUNNER,DOC,AUDIT,FLOW}
DEBT="docs/c06/C06_11_DEPENDENCIAS_NORMATIVAS_V1.json"

def need(ok,reason):
    if not ok: raise AssertionError("C07-03 I02 NO-GO: "+reason)

def git(*args):
    return subprocess.check_output(["git",*args],cwd=ROOT,text=True).strip()

def read(path):
    return (ROOT/path).read_text(encoding="utf-8")

def scope(lines):
    need(len(lines)==len(PATHS) and set(lines)=={"A\t"+p for p in PATHS},"exact eight new I02 paths")

def main():
    need(len(sys.argv)==2 and sys.argv[1] in ("A","B","C"),"choose audit")
    subprocess.run(["git","merge-base","--is-ancestor",BASE,"HEAD"],cwd=ROOT,check=True)
    event=os.environ.get("GITHUB_EVENT_NAME")
    tree=git("rev-parse",BASE+"^{tree}")
    if event=="pull_request":
        need(os.environ.get("GITHUB_BASE_REF")=="dev","dev PR required")
        need(git("rev-parse","origin/dev^{tree}")==tree,"I01 tree must be integrated unchanged")
    elif event=="push":
        need(os.environ.get("GITHUB_REF")=="refs/heads/dev","dev POST required")
        need(git("rev-parse","HEAD^1^{tree}")==tree,"exact I01 base tree")
        need(git("rev-parse","HEAD^{tree}")==git("rev-parse","HEAD^2^{tree}"),"exact candidate tree")
    else: need(event is None,"unsupported event")
    scope(git("diff","--name-status","--no-renames",BASE,"HEAD").splitlines())
    for path in ("docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.docx","docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.pdf",
        "docs/MASTER_REFERENCE.md","docs/ESTADO_VIGENTE_CAPITULOS.md",DEBT,
        "docs/c07/C07_02_DISENO_TECNICO.md","docs/c07/C07_03_I01_NUCLEO_INCIDENTES.md",
        "backend/src/Crecisol.Domain/Security/C07IncidentTransitionPolicy.cs",
        "backend/src/Crecisol.Api/Program.cs","frontend/src/app/identity/identity-api.service.ts"):
        need(git("rev-parse",BASE+":"+path)==git("rev-parse","HEAD:"+path),"protected path "+path)
    rows=[r for r in json.loads(read(DEBT))["actions"] if r.get("c06_obligation")]
    need(len(rows)==7 and all(r["status"]=="closed_not_activated" for r in rows),"C06 pending preserved")
    writer=read(WRITER); schema=read(SCHEMA); runner=read(RUNNER); tests=read(TEST)
    for token in ("internal sealed class","crecisol_c07_fixture","127.0.0.1","c07_incident_writer_test",
                  "FOR UPDATE","UTC_TIMESTAMP(6)","C07IncidentTransitionPolicy.Evaluate",
                  "CryptographicOperations.FixedTimeEquals","ExpectedVersion","ConsumeAsync","revision=@expected"):
        need(token in writer,"writer contract "+token)
    need("CommitAsync(" not in writer and "RollbackAsync(" not in writer,"caller owns transaction")
    for token in ("ck_c07_fixture_scope","fk_c07_fixture_event_head","uq_c07_fixture_receipt",
                  "uq_c07_fixture_approval","PRIMARY KEY(proof_id)","fk_c07_fixture_proof_event",
                  "C07_FIXTURE_EVENT_IMMUTABLE","C07_FIXTURE_PROOF_IMMUTABLE","C07_FIXTURE_INVALID_STEP"):
        need(token in schema,"fixture constraint "+token)
    for token in ("two competing transactions","same key different intent","rollback preserves head",
        "cross-tenant reused author proof","cross-duty reused reviewer proof","second proof failure",
        "platform separate exact realm","open P0/P1 blocks closure","event UPDATE denied"):
        need(token in tests,"missing executable fixture case "+token)
    for token in ("127.0.0.1::3306","mysql:8.4@sha256:a81d043930e51745522bd5c430961cf8286f0a23f0a9a2a6e0108f7ea71b0902",
                  "openssl rand","trap cleanup EXIT","GRANT SELECT, UPDATE(state,revision)"):
        need(token in runner,"fixture isolation "+token)
    need("9.5/10" in read(DOC) and "no certificación integral" in read(DOC).lower(),"scope limitations")
    if sys.argv[1]=="B":
        good=sorted("A\t"+p for p in PATHS); count=0
        for bad in (good[:-1],good+[good[0]],good+["M\tbackend/unreviewed.cs"],
                    good+["A\tdatabase/migrations/unreviewed.sql"],["M"+good[0][1:]]+good[1:]):
            try: scope(bad)
            except AssertionError: count+=1
            else: raise AssertionError("scope bypass")
        print(f"PASS C07-03 I02 B {count}/{count} path mutations rejected; C06 unchanged; no real authority.")
    elif sys.argv[1]=="A":
        print("PASS C07-03 I02 A: SEC-03/06/07 fixture trace, CAS, evidence, replay and proof uniqueness; partial.")
    else:
        print("PASS C07-03 I02 C: exact 8 new fixture paths, protected I01 tree, no runtime wiring or migration.")

if __name__=="__main__": main()

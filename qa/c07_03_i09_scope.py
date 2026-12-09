#!/usr/bin/env python3
"""I09: canonical synthetic drills, exact new files, no live authority."""
import json
import os
import subprocess
import sys
from pathlib import Path
ROOT=Path(__file__).resolve().parents[1]
BASE="8a50df3cedb02049a6c2ae984207447d5fad1538"
DIR="backend/tests/Crecisol.C07Runbook.MySqlTests/"
PROJECT=DIR+"Crecisol.C07Runbook.MySqlTests.csproj"
PROGRAM=DIR+"Program.cs"
POLICY="backend/src/Crecisol.Infrastructure/Security/C07EvidenceCustodyPolicy.cs"
SQL="database/tests/c07_03_runbook_fixture.sql"
SH="database/tests/c07_03_runbook_mysql.sh"
DOC="docs/c07/C07_03_I09_SIMULACROS_CUSTODIA.md"
AUDIT="qa/c07_03_i09_scope.py"
FLOW=".github/workflows/c07-03-i09-runbooks.yml"
PATHS={PROJECT,PROGRAM,POLICY,SQL,SH,DOC,AUDIT,FLOW}
MODEL="docs/c07/C07_02_MODELO_AMENAZAS_INCIDENTES.json"
DEBT="docs/c06/C06_11_DEPENDENCIAS_NORMATIVAS_V1.json"

def need(ok,why):
    if not ok: raise AssertionError("C07 I09 NO-GO: "+why)
def git(*args): return subprocess.check_output(["git",*args],cwd=ROOT,text=True).strip()
def read(path): return (ROOT/path).read_text(encoding="utf-8")
def scope(lines):
    need(len(lines)==8 and set(lines)=={"A\t"+p for p in PATHS},"exact eight new files")
def main():
    need(len(sys.argv)==2 and sys.argv[1] in ("A","B","C"),"audit mode")
    subprocess.run(["git","merge-base","--is-ancestor",BASE,"HEAD"],cwd=ROOT,check=True)
    event=os.environ.get("GITHUB_EVENT_NAME")
    if event=="pull_request":
        need(os.environ.get("GITHUB_BASE_REF")=="dev" and git("merge-base","origin/dev","HEAD")==BASE,"exact dev base")
    elif event=="push":
        need(os.environ.get("GITHUB_REF")=="refs/heads/dev" and git("rev-parse","HEAD^1")==BASE,"exact dev parent")
        need(git("rev-parse","HEAD^{tree}")==git("rev-parse","HEAD^2^{tree}"),"exact candidate tree")
    else: need(event is None,"unexpected event")
    scope(git("diff","--name-status","--no-renames",BASE,"HEAD").splitlines())
    for path in ("docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.docx","docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.pdf",
      "docs/MASTER_REFERENCE.md","docs/ESTADO_VIGENTE_CAPITULOS.md",MODEL,DEBT,
      "docs/c07/C07_02_DISENO_CONTROLES.json","backend/src/Crecisol.Api/Program.cs",
      "backend/src/Crecisol.Domain/Security/C07IncidentTransitionPolicy.cs",
      "backend/src/Crecisol.Infrastructure/Security/MySqlC07IncidentFixtureLedger.cs",
      "database/tests/c07_03_incident_ledger_fixture.sql",
      "backend/tests/Crecisol.C07Recovery.MySqlTests/RecoveryCodec.cs","frontend/package-lock.json"):
        need(git("rev-parse",BASE+":"+path)==git("rev-parse","HEAD:"+path),"protected "+path)
    need([r["id"] for r in json.loads(read(MODEL))["runbooks"]]==["RB-01","RB-02","RB-03","RB-04","RB-05"],"canonical five runbooks")
    need(all("RB-0"+str(n) in read(DOC) for n in range(1,6)),"five runbooks trace")
    debt=[x for x in json.loads(read(DEBT))["actions"] if x.get("c06_obligation")]
    need(len(debt)==7 and all(x["status"]=="closed_not_activated" for x in debt),"C06 obligations")
    for token in ("MaxEntries=6","CRECISOL:C07:CUSTODY:1","expectedTailSha256",
       "FixedTimeEquals","SHA256.HashData","entry.Scope!=expectedScope","entry.Ordinal!=i+1",
       "entry.RecordedUtc<time","!ids.Add(entry.EvidenceId)"):
        need(token in read(POLICY),"custody "+token)
    for token in ("no other tenant revocation","cross-scope reads fail both ways",
       "altered ciphertext denied","real composite FK rejects foreign restore",
       "dedicated outage no shared fallback","rolled-back recovery rows absent",
       "unverified manifest blocks transition","open P0/P1 blocks closure",
       "independently read committed anchor","truncation denied","foreign custody denied",
       "30 committed events","2000 exact restored rows","actual SQL privilege denial"):
        need(token in read(PROGRAM),"executable drill "+token)
    for token in ("PRIMARY KEY(tenant_id,session_id)","FOREIGN KEY(tenant_id,resource_id)",
        "CHECK(placement IN (1,2)","c07_fixture_incident_head"):
        need(token in read(SQL),"fixture scope "+token)
    for token in ("127.0.0.1::3306","mysql:8.4@sha256:a81d043930e51745522bd5c430961cf8286f0a23f0a9a2a6e0108f7ea71b0902",
        "c07_03_incident_ledger_fixture.sql","c07_03_runbook_fixture.sql","UPDATE(active,revision)","trap cleanup EXIT"):
        need(token in read(SH),"fixture boundary "+token)
    need("MySqlC07IncidentFixtureLedger.cs" in read(PROJECT) and "RecoveryCodec.cs" in read(PROJECT),"reuse actual reviewed sources")
    need("9.5/10" in read(DOC) and "ni permite declarar C07-03 completa" in read(DOC),"quality and residual scope")
    if sys.argv[1]=="B":
        good=sorted("A\t"+p for p in PATHS);n=0
        for bad in (good[:-1],good+[good[0]],good+["M\tbackend/src/Crecisol.Api/Program.cs"],
            good+["A\tdatabase/migrations/unreviewed.sql"],["M"+good[0][1:]]+good[1:]):
            try: scope(bad)
            except AssertionError: n+=1
            else: raise AssertionError("scope mutation accepted")
        print(f"PASS C07 I09 B: {n}/{n} hostile path mutations rejected; actual drills separate.")
    else: print("PASS C07 I09 "+sys.argv[1]+": five canonical runbooks, eight new files, existing sources preserved.")
if __name__=="__main__": main()

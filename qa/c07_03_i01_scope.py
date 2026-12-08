#!/usr/bin/env python3
"""C07-03 I01 scope/trace gate; not a substitute for executed .NET tests."""
import json
import os
import subprocess
import sys
from pathlib import Path

ROOT=Path(__file__).resolve().parents[1]
BASE="71486d550ef4765840f1eec850e87ae24093f587"
DOMAIN="backend/src/Crecisol.Domain/Security/C07IncidentTransitionPolicy.cs"
PROJECT="backend/tests/Crecisol.C07Incident.ContractsTests/Crecisol.C07Incident.ContractsTests.csproj"
TEST="backend/tests/Crecisol.C07Incident.ContractsTests/Program.cs"
DOC="docs/c07/C07_03_I01_NUCLEO_INCIDENTES.md"
AUDIT="qa/c07_03_i01_scope.py"
FLOW=".github/workflows/c07-03-i01-incident-core.yml"
ALLOWED={DOMAIN,PROJECT,TEST,DOC,AUDIT,FLOW}
DEBT="docs/c06/C06_11_DEPENDENCIAS_NORMATIVAS_V1.json"
DESIGN="docs/c07/C07_02_MODELO_AMENAZAS_INCIDENTES.json"
OBLIGATIONS={"authorization.role.assign","authorization.role.delegate","authorization.role.revoke",
             "privacy.subject.access","privacy.subject.rectify","privacy.subject.erase","privacy.subject.object"}

def need(value,reason):
    if not value: raise AssertionError("C07-03 I01 NO-GO: "+reason)

def git(*args):
    return subprocess.check_output(["git",*args],cwd=ROOT,text=True).strip()

def text(path):
    return (ROOT/path).read_text(encoding="utf-8")

def scope(lines):
    need(len(lines)==len(ALLOWED) and set(lines)=={"A\t"+p for p in ALLOWED},
         "only six reviewed new paths; no modification of existing runtime or authority")

def main():
    need(len(sys.argv)==2 and sys.argv[1] in {"A","B","C"},"choose A/B/C")
    mode=sys.argv[1]
    subprocess.run(["git","merge-base","--is-ancestor",BASE,"HEAD"],cwd=ROOT,check=True)
    event=os.environ.get("GITHUB_EVENT_NAME")
    if event=="pull_request":
        need(os.environ.get("GITHUB_BASE_REF")=="dev","dev PR required")
        need(git("merge-base","origin/dev","HEAD")==BASE,"exact I01 baseline")
    elif event=="push":
        need(os.environ.get("GITHUB_REF")=="refs/heads/dev","dev POST required")
        need(git("rev-parse","HEAD^")==BASE,"exact merged baseline")
        need(git("rev-parse","HEAD^{tree}")==git("rev-parse","HEAD^2^{tree}"),"candidate tree differs")
    else:
        need(event is None,"unsupported event")
    scope(git("diff","--name-status","--no-renames",BASE,"HEAD").splitlines())
    for path in (DEBT,DESIGN,"docs/c07/C07_02_DISENO_CONTROLES.json","docs/c07/C07_01_FUENTE_CANONICA.json",
                 "docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.docx","docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.pdf",
                 "docs/MASTER_REFERENCE.md","AGENTS.md",".agents/skills/crecisol-project-governance/SKILL.md",
                 "backend/src/Crecisol.Api/Program.cs","frontend/src/app/identity/identity-api.service.ts",
                 "docs/ESTADO_VIGENTE_CAPITULOS.md"):
        need(git("rev-parse",BASE+":"+path)==git("rev-parse","HEAD:"+path),"protected path "+path)
    model=json.loads(text(DESIGN))["state_machine"]
    need(model["states"]==["RECEIVED","TRIAGED","CONTAINED","INVESTIGATED","RECOVERED","REVIEWED","CLOSED"],
         "canonical incident states")
    need(model["independent_approval"]==["CONTAINED","RECOVERED","CLOSED"],"canonical approvals")
    d=text(DOMAIN); t=text(TEST); doc=text(DOC)
    for token in ("namespace Crecisol.Domain.Security","C07IncidentTransitionPolicy","C07IncidentLockedSnapshot",
                  "RequiredFacts","RequiresIndependentApproval","C07IncidentState.Closed",
                  "C07IncidentRealm.Platform","C07IncidentRealm.Tenant","C07IncidentFacts.NoOpenP0P1",
                  "s.AuthorProof!.ConsumedAtUtc","a.Reviewer.Principal.AccountId",
                  "a.ReviewerProof.ProofId","h.Version+1"):
        need(token in d,"missing decision contract "+token)
    for token in ("legal transition","illegal transition","missing required fact","reviewer aliases author",
                  "no tenant fallback","no branch fallback","stale version","revoked authority",
                  "MFA before reviewer authority","manifest not verified","snapshot redacted"):
        need(token in t,"missing executable case "+token)
    rows=[a for a in json.loads(text(DEBT))["actions"] if a.get("c06_obligation")]
    need(len(rows)==7 and {a["action_id"] for a in rows}==OBLIGATIONS and
         all(a["status"]=="closed_not_activated" for a in rows),"unresolved C06 authority preserved")
    need(all(x not in d for x in ("Microsoft.AspNetCore","MySqlConnector","System.Net.Http",
                                  "DateTimeOffset.UtcNow","DateTime.UtcNow","MapPost(","MapGet(")),
         "pure policy without IO or global clock")
    need("<TargetFramework>net10.0</TargetFramework>" in text(PROJECT) and
         "<TreatWarningsAsErrors>true</TreatWarningsAsErrors>" in text(PROJECT),"real .NET 10 contracts")
    for i in range(1,14): need(f"SEC-{i:02}" in doc,"missing implementation coverage status")
    for token in ("9.5/10","P0/P1","no certificación integral","pendiente","Rollback"):
        need(token in doc,"missing limitation "+token)
    if mode=="B":
        good=sorted("A\t"+p for p in ALLOWED)
        count=0
        for bad in (good[:-1],good+[good[0]],good+["M\tbackend/unreviewed.cs"],
                    ["M"+good[0][1:]]+good[1:],good+["A\tdatabase/migrations/unreviewed.sql"]):
            try: scope(bad)
            except AssertionError: count+=1
            else: raise AssertionError("unexpected scope bypass")
        print(f"PASS C07-03 I01 B scope: {count}/{count} hostile path mutations rejected; C06 pending authority preserved.")
    elif mode=="A":
        print("PASS C07-03 I01 A trace: six transitions, two explicit realms, incident evidence and 13 control statuses; partial increment only.")
    else:
        print("PASS C07-03 I01 C scope: six exact new paths, pure Domain, no HTTP/SQL/UI/runtime activation; original sources unchanged.")

if __name__=="__main__": main()

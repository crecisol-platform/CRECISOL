#!/usr/bin/env python3
"""Exact I17 isolated fixed-capacity quota successor; no runtime grant."""
import os
from pathlib import Path
import subprocess
import sys
import json
ROOT=Path(__file__).resolve().parents[1]
BASE="d112fa8c65d98fdf706874f8e4c03fa4bd77f2c2"
TREE="5dd640c8ef87625822b673153367ecd077ec2103"
PATHS=set(["qa/c07_03_i17_admission/Crecisol.C07Admission.MySqlTests.csproj","qa/c07_03_i17_admission/Program.cs","database/tests/c07_03_i17_admission_fixture.sql","database/tests/c07_03_i17_admission_mysql.sh","qa/c07_03_i17_scope.py","docs/c07/C07_03_I17_ADMISION_ACOTADA.md",".github/workflows/c07-03-i17-admission.yml"])
def need(ok,why):
    if not ok: raise AssertionError("I17 NO-GO: "+why)
def git(*args):
    return subprocess.check_output(["git",*args],cwd=ROOT,text=True).strip()
def scope(lines):
    expected={"A\t"+p for p in PATHS}
    need(len(lines)==len(expected) and set(lines)==expected,"exact seven new fixture files")
def main():
    need(len(sys.argv)==2 and sys.argv[1] in ("A","B","C"),"audit")
    need(git("rev-parse",BASE+"^{tree}")==TREE and git("merge-base",BASE,"HEAD")==BASE,"I16 approved ancestor")
    event=os.environ.get("GITHUB_EVENT_NAME")
    if event=="pull_request":
        need(os.environ.get("GITHUB_BASE_REF")=="dev" and git("rev-parse","origin/dev")==BASE,"exact dev base")
    elif event=="push":
        need(os.environ.get("GITHUB_REF")=="refs/heads/dev" and os.environ.get("GITHUB_SHA")==git("rev-parse","HEAD"),"dev push")
        parents=git("rev-list","--parents","-n","1","HEAD").split()
        need(len(parents)==3 and parents[1]==BASE and git("rev-parse","HEAD^{tree}")==git("rev-parse",parents[2]+"^{tree}"),"two-parent candidate tree")
    else: need(event is None,"event")
    scope(git("diff","--name-status","--no-renames",BASE,"HEAD").splitlines())
    protected={
      "backend/src/Crecisol.Infrastructure/Security/MySqlC07QuotaFixture.cs":"a694e8cbc9034f7cd703ed469289081654551ac3",
      "backend/tests/Crecisol.C07Quota.MySqlTests/Program.cs":"93fb6e8a0fa8fed76f9899fb35d9af9f2af075c6",
      "database/tests/c07_03_quota_fixture.sql":"980758cb1598c5a4aac3d6631a4b0173cf18c30e",
      "database/tests/c07_03_quota_mysql.sh":"dcf6736a9dc3fe158f7c1f9bc3abdf9eb376f920",
      "backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.cs":"4d37aa768e8cfcab8a24ef14014f4754f8a65936",
      "docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.docx":"fe7aaab60b603f1844e18666e2f99c0ea97e86e9",
      "docs/c06/C06_11_DEPENDENCIAS_NORMATIVAS_V1.json":"0477a74ad88280fc0e9b6b8d20ecd26347239f1f",
      "docs/c07/C07_02_DISENO_CONTROLES.json":"cab760d38b3147fcc86e8cbd20f02176096ff151"
    }
    for p,h in protected.items(): need(git("rev-parse","HEAD:"+p)==h,"protected blob "+p)
    for p in ("docs/MASTER_REFERENCE.md","docs/ESTADO_VIGENTE_CAPITULOS.md","docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.pdf",
              "frontend/src/app/identity/platform-identity-api.service.ts","qa/c07_03_i16_scope.py","qa/c06_11_delegated_role_scope.py"):
        need(git("rev-parse",BASE+":"+p)==git("rev-parse","HEAD:"+p),"protected "+p)
    debt=json.loads((ROOT/"docs/c06/C06_11_DEPENDENCIAS_NORMATIVAS_V1.json").read_text())
    obligations=[r for r in debt["actions"] if r.get("c06_obligation")]
    need(len(obligations)==7 and all(r["status"]=="closed_not_activated" for r in obligations),"C06 pending")
    if sys.argv[1]=="B":
        good=sorted("A\t"+p for p in PATHS)
        bad=[good[:-1],good+[good[0]],good+["M\tbackend/src/Crecisol.Api/Program.cs"],good+["A\tdatabase/migrations/unreviewed.sql"],["M"+good[0][1:]]+good[1:]]
        for v in bad:
            try: scope(v)
            except AssertionError: continue
            raise AssertionError("I17 scope accepted mutation")
        print(f"PASS I17 B: {len(bad)} hostile scope mutations rejected")
    print("PASS I17 "+sys.argv[1]+": exact bounded admission fixture, approved I04, I16, master and C06 unchanged")
if __name__=="__main__": main()

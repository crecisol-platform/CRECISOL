#!/usr/bin/env python3
"""I14 exact isolated successor; no authority grants in product."""
import os
from pathlib import Path
import subprocess
import sys
import json
ROOT=Path(__file__).resolve().parents[1]
BASE="f481aa65ef132bc7b59218270e9241aa7b51fce0"
TREE="8da79577a0e6f2f834f4a3392d88a53251c1f953"
PATHS=set(["qa/c07_03_i14_authority/Crecisol.C07LockedAuthority.MySqlTests.csproj","qa/c07_03_i14_authority/LockedFixtureAuthority.cs","qa/c07_03_i14_authority/Program.cs","database/tests/c07_03_i14_authority_fixture.sql","database/tests/c07_03_i14_authority_mysql.sh","qa/c07_03_i14_scope.py","docs/c07/C07_03_I14_AUTORIDAD_BAJO_BLOQUEO.md",".github/workflows/c07-03-i14-authority.yml"])
def need(ok,why):
    if not ok: raise AssertionError("I14 NO-GO: "+why)
def git(*args):
    return subprocess.check_output(["git",*args],cwd=ROOT,text=True).strip()
def scope(lines):
    expected={"A\t"+p for p in PATHS}
    need(len(lines)==len(expected) and set(lines)==expected,"exact eight new fixture files")
def main():
    need(len(sys.argv)==2 and sys.argv[1] in ("A","B","C"),"audit")
    need(git("rev-parse",BASE+"^{tree}")==TREE and git("merge-base",BASE,"HEAD")==BASE,"I13 base")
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
      "backend/src/Crecisol.Infrastructure/Security/MySqlC07IncidentFixtureLedger.cs":"6438e6b220d1cb3be28d0ba2bdcaf8dfb8e13c5e",
      "backend/src/Crecisol.Domain/Security/C07IncidentTransitionPolicy.cs":"995295c0ec0c49fdf8d26f9b2e59d39f00cfebf9",
      "database/tests/c07_03_incident_ledger_fixture.sql":"d0f37222be4a065263798f9a151a31751d5cf8a4",
      "database/tests/c07_03_incident_ledger_mysql.sh":"73af2d5e2caa45e3fd980ce2b4b88bd359a4ceff",
      "docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.docx":"fe7aaab60b603f1844e18666e2f99c0ea97e86e9",
      "docs/c06/C06_11_DEPENDENCIAS_NORMATIVAS_V1.json":"0477a74ad88280fc0e9b6b8d20ecd26347239f1f",
      "docs/c07/C07_02_DISENO_CONTROLES.json":"cab760d38b3147fcc86e8cbd20f02176096ff151",
      "qa/c07_03_i13_scope.py":"8382925c2b3f4955205c1cca0b9c96d40f941d75"
    }
    for p,h in protected.items(): need(git("rev-parse","HEAD:"+p)==h,"protected blob "+p)
    debt=json.loads((ROOT/"docs/c06/C06_11_DEPENDENCIAS_NORMATIVAS_V1.json").read_text())
    obligations=[r for r in debt["actions"] if r.get("c06_obligation")]
    need(len(obligations)==7 and all(r["status"]=="closed_not_activated" for r in obligations),"C06 pending")
    if sys.argv[1]=="B":
        good=sorted("A\t"+p for p in PATHS)
        bad=[good[:-1],good+[good[0]],good+["M\tbackend/src/Crecisol.Api/Program.cs"],good+["A\tdatabase/migrations/unreviewed.sql"],["M"+good[0][1:]]+good[1:]]
        for v in bad:
            try: scope(v)
            except AssertionError: continue
            raise AssertionError("I14 scope accepted mutation")
        print(f"PASS I14 B: {len(bad)} hostile scope mutations rejected")
    print("PASS I14 "+sys.argv[1]+": exact fixture scope and unchanged approved ledger, master and C06")
if __name__=="__main__": main()

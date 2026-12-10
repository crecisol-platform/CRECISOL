#!/usr/bin/env python3
"""Exact I18 source, reproducibility and non-activation gate."""
import os
from pathlib import Path
import subprocess
import sys
import json
ROOT=Path(__file__).resolve().parents[1]
BASE="81aa163295f4da95aaff1cf5ffd89afdd6d07b02"
TREE="0ee7046ade02d3657b5795b221de6fcca0ad65eb"
PATHS=set(["qa/c07_03_i18_history.py","qa/c07_03_i18_scope.py","docs/c07/C07_03_I18_HISTORIAL_ENTREGA.md",".github/workflows/c07-03-i18-history.yml","qa/c07_03_i18_dependency_detail.py"])
def need(ok,why):
    if not ok: raise AssertionError("I18 NO-GO: "+why)
def git(*args):
    return subprocess.check_output(["git",*args],cwd=ROOT,text=True).strip()
def scope(lines):
    expected={"A\t"+p for p in PATHS}
    need(len(lines)==len(expected) and set(lines)==expected,"exact five new I18 files")
def main():
    need(len(sys.argv)==2 and sys.argv[1] in ("A","B","C"),"audit")
    need(git("rev-parse",BASE+"^{tree}")==TREE and git("merge-base",BASE,"HEAD")==BASE,"I17 approved ancestor")
    event=os.environ.get("GITHUB_EVENT_NAME")
    if event=="pull_request":
        need(os.environ.get("GITHUB_BASE_REF")=="dev" and git("rev-parse","origin/dev")==BASE,"exact dev base")
    elif event=="push":
        need(os.environ.get("GITHUB_REF")=="refs/heads/dev" and os.environ.get("GITHUB_SHA")==git("rev-parse","HEAD"),"exact dev push")
        parents=git("rev-list","--parents","-n","1","HEAD").split()
        need(len(parents)==3 and parents[1]==BASE and git("rev-parse","HEAD^{tree}")==git("rev-parse",parents[2]+"^{tree}"),"two-parent candidate tree")
    else: need(event is None,"event")
    scope(git("diff","--name-status","--no-renames",BASE,"HEAD").splitlines())
    protected={
      "qa/c07_03_i08_audit.py":"41d685c74400db32a74f1d786b7031f449d6c3ae",
      ".github/workflows/c07-03-i08-inventory.yml":"7ab4b9e257d0eeed14966e2f7865ee46d9b21a7a",
      "qa/c07_03_i13_scope.py":"8382925c2b3f4955205c1cca0b9c96d40f941d75",
      "qa/validate_foundation.py":"de777832075d817c266e4f0d673757679265ddc8",
      "frontend/package-lock.json":"7dd73b0e1d499ab8f157ebde93170e03c7940855",
      "docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.docx":"fe7aaab60b603f1844e18666e2f99c0ea97e86e9",
      "docs/c06/C06_11_DEPENDENCIAS_NORMATIVAS_V1.json":"0477a74ad88280fc0e9b6b8d20ecd26347239f1f",
      "docs/c07/C07_02_DISENO_CONTROLES.json":"cab760d38b3147fcc86e8cbd20f02176096ff151"
    }
    for p,h in protected.items(): need(git("rev-parse","HEAD:"+p)==h,"protected blob "+p)
    for p in ("docs/MASTER_REFERENCE.md","docs/ESTADO_VIGENTE_CAPITULOS.md","docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.pdf",
              "frontend/package.json","backend/src/Crecisol.Api/Crecisol.Api.csproj"):
        need(git("rev-parse",BASE+":"+p)==git("rev-parse","HEAD:"+p),"protected "+p)
    debt=json.loads((ROOT/"docs/c06/C06_11_DEPENDENCIAS_NORMATIVAS_V1.json").read_text())
    obligations=[r for r in debt["actions"] if r.get("c06_obligation")]
    need(len(obligations)==7 and all(r["status"]=="closed_not_activated" for r in obligations),"C06 pending")
    from c07_03_i08_audit import ci_safe
    ci=(ROOT/".github/workflows/c07-03-i18-history.yml").read_text(encoding="utf-8")
    need(ci_safe(ci),"pinned read-only I18 workflow")
    if sys.argv[1]=="B":
        good=sorted("A\t"+p for p in PATHS)
        bad=[good[:-1],good+[good[0]],good+["M\tbackend/src/Crecisol.Api/Program.cs"],good+["M\tfrontend/package-lock.json"],["M"+good[0][1:]]+good[1:]]
        for v in bad:
            try: scope(v)
            except AssertionError: continue
            raise AssertionError("I18 scope accepted mutation")
        for v in (ci.replace("persist-credentials: false","persist-credentials: true"),ci.replace("contents: read","contents: write")):
            need(not ci_safe(v),"unsafe CI mutation")
        print(f"PASS I18 B: {len(bad)+2} scope and CI mutations rejected")
    print("PASS I18 "+sys.argv[1]+": exact scope, approved dependency validator and I17, master and C06 unchanged")
if __name__=="__main__": main()

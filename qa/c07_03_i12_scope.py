#!/usr/bin/env python3
"""I12: exact production-only CSP, strict script allowlist and immutable prior product."""
import os
from pathlib import Path
import subprocess
import sys

ROOT=Path(__file__).resolve().parents[1]
BASE="199bd60531c30f9a526cdc110dc29c94d02f6e05"
TREE="633c20db515a99022e12913b61824c00c89275f1"
CONFIG="frontend/angular.json"
INDEX="frontend/src/index.production.html"
RUNNER="frontend/security-tests/c07-i12-csp.mjs"
DOC="docs/c07/C07_03_I12_CSP_ANGULAR.md"
AUDIT="qa/c07_03_i12_scope.py"
FLOW=".github/workflows/c07-03-i12-csp.yml"
ADDED={INDEX,RUNNER,DOC,AUDIT,FLOW}
POLICY="default-src 'none'; script-src 'self'; script-src-attr 'none'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self'; connect-src 'self'; object-src 'none'; frame-src 'none'; worker-src 'none'; base-uri 'self'; form-action 'self'; media-src 'self'; manifest-src 'self'"
META="    <meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; script-src 'self'; script-src-attr 'none'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self'; connect-src 'self'; object-src 'none'; frame-src 'none'; worker-src 'none'; base-uri 'self'; form-action 'self'; media-src 'self'; manifest-src 'self'\">\n"
MARKER="    <meta charset=\"utf-8\">\n"
PROD="            \"production\": {\n"
INSERT="              \"index\": { \"input\": \"src/index.production.html\", \"output\": \"index.html\" },\n              \"optimization\": {\n                \"scripts\": true,\n                \"styles\": { \"minify\": true, \"inlineCritical\": false },\n                \"fonts\": false\n              },\n"

def need(ok,why):
    if not ok: raise AssertionError("C07 I12 NO-GO: "+why)

def git(*args):
    return subprocess.check_output(["git",*args],cwd=ROOT,text=True).strip()

def original(path):
    return subprocess.check_output(["git","show",BASE+":"+path],cwd=ROOT,text=True)

def read(path):
    return (ROOT/path).read_text(encoding="utf-8")

def scope(lines):
    expected={"A\t"+p for p in ADDED}|{"M\t"+CONFIG}
    need(len(lines)==len(expected) and set(lines)==expected,"exact six-file scope")

def config_check(value):
    old=original(CONFIG)
    need(old.count(PROD)==1 and value==old.replace(PROD,PROD+INSERT),"production config exact, development untouched")

def index_check(value):
    old=original("frontend/src/index.html")
    need(old.count(MARKER)==1 and value==old.replace(MARKER,MARKER+META),"production document exact CSP-only derivative")

def main():
    need(len(sys.argv)==2 and sys.argv[1] in ("A","B","C"),"mode")
    need(git("rev-parse",BASE+"^{tree}")==TREE and git("merge-base",BASE,"HEAD")==BASE,"approved I11 ancestor")
    event=os.environ.get("GITHUB_EVENT_NAME")
    if event=="pull_request":
        need(os.environ.get("GITHUB_BASE_REF")=="dev" and git("rev-parse","origin/dev")==BASE
             and git("merge-base","origin/dev","HEAD")==BASE,"exact dev base")
    elif event=="push":
        need(os.environ.get("GITHUB_REF")=="refs/heads/dev" and os.environ.get("GITHUB_SHA")==git("rev-parse","HEAD"),"dev push")
        parents=git("rev-list","--parents","-n","1","HEAD").split()
        need(len(parents)==3 and parents[1]==BASE,"two-parent integration")
        need(git("rev-parse","HEAD^{tree}")==git("rev-parse",parents[2]+"^{tree}"),"approved candidate tree")
    else: need(event is None,"unexpected event")
    scope(git("diff","--name-status","--no-renames",BASE,"HEAD").splitlines())
    config_check(read(CONFIG))
    index_check(read(INDEX))
    for p in ("frontend/src/index.html","frontend/package.json","frontend/package-lock.json","frontend/src/main.ts",
              "backend/src/Crecisol.Api/Program.cs","docs/MASTER_REFERENCE.md","docs/ESTADO_VIGENTE_CAPITULOS.md",
              "docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.docx","docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.pdf",
              "docs/c06/C06_11_DEPENDENCIAS_NORMATIVAS_V1.json","docs/c07/C07_02_DISENO_CONTROLES.json",
              "qa/c07_03_i11_scope.py","qa/c07_03_i10_scope.py"):
        need(git("rev-parse",BASE+":"+p)==git("rev-parse","HEAD:"+p),"protected "+p)
    need(git("rev-parse","HEAD:docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.docx")=="fe7aaab60b603f1844e18666e2f99c0ea97e86e9","approved Word")
    need("SEC-04" in read(DOC) and "9.5/10" in read(DOC),"traceability")
    if sys.argv[1]=="B":
        valid=sorted({"A\t"+p for p in ADDED}|{"M\t"+CONFIG})
        checks=0
        for bad in (valid[:-1],valid+[valid[0]],valid+["M\tbackend/src/Crecisol.Api/Program.cs"],
                    valid+["M\tfrontend/package-lock.json"]):
            try: scope(bad)
            except AssertionError: checks+=1
            else: raise AssertionError("scope mutation accepted")
        for bad in (read(INDEX).replace("script-src 'self'","script-src 'self' 'unsafe-inline'"),
                    read(INDEX).replace("script-src 'self'","script-src 'self' 'unsafe-eval'"),
                    read(INDEX).replace("connect-src 'self'","connect-src *"),
                    read(INDEX).replace(META,""),read(INDEX).replace(META,"").replace("</head>",META+"</head>")):
            try: index_check(bad)
            except AssertionError: checks+=1
            else: raise AssertionError("CSP mutation accepted")
        for bad in (read(CONFIG).replace('"inlineCritical": false','"inlineCritical": true'),
                    read(CONFIG).replace('"fonts": false','"fonts": true'),
                    read(CONFIG).replace('"input": "src/index.production.html"','"input": "src/index.html"')):
            try: config_check(bad)
            except AssertionError: checks+=1
            else: raise AssertionError("config mutation accepted")
        print(f"PASS I12 B: {checks}/{checks} scope, policy and build mutations rejected")
    print("PASS I12 "+sys.argv[1]+": exact production CSP; development and protected boundaries unchanged")

if __name__=="__main__": main()

#!/usr/bin/env python3
"""Exact I10 transport correction; no grant or route change."""
import os
import subprocess
import sys
from pathlib import Path

ROOT=Path(__file__).resolve().parents[1]
BASE="e1c5e2c084a23ea07c1e9c8d05db6a6891ac54ce"
API="backend/src/Crecisol.Api/Modules/Identity/OperationalIdentityModule.cs"
OLD="de894eb32393eedb03c1fee85cedcce3b9c92c8d"
NEW="31a31ec08a0a0dc2daee6548bfe2697f10511115"
DIR="backend/tests/Crecisol.C07HttpBoundary.ContractsTests/"
PROJECT=DIR+"Crecisol.C07HttpBoundary.ContractsTests.csproj"
TEST=DIR+"Program.cs"
DOC="docs/c07/C07_03_I10_FRONTERA_HTTP.md"
AUDIT="qa/c07_03_i10_scope.py"
FLOW=".github/workflows/c07-03-i10-http.yml"
ADDED={PROJECT,TEST,DOC,AUDIT,FLOW}
def need(ok,why):
    if not ok: raise AssertionError("C07 I10 NO-GO: "+why)
def git(*args):
    return subprocess.check_output(["git",*args],cwd=ROOT,text=True).strip()
def read(path):
    return (ROOT/path).read_text(encoding="utf-8")
def scope(lines):
    expected={"A\t"+p for p in ADDED}|{"M\t"+API}
    need(len(lines)==len(expected) and set(lines)==expected,"exact six paths")
def verify():
    subprocess.run(["git","merge-base","--is-ancestor",BASE,"HEAD"],cwd=ROOT,check=True)
    event=os.environ.get("GITHUB_EVENT_NAME")
    if event=="pull_request":
        need(os.environ.get("GITHUB_BASE_REF")=="dev" and git("merge-base","origin/dev","HEAD")==BASE,"exact dev base")
    elif event=="push":
        need(os.environ.get("GITHUB_REF")=="refs/heads/dev" and git("rev-parse","HEAD^1")==BASE,"exact dev parent")
        need(git("rev-parse","HEAD^{tree}")==git("rev-parse","HEAD^2^{tree}"),"exact candidate tree")
    else: need(event is None,"unexpected event")
    scope(git("diff","--name-status","--no-renames",BASE,"HEAD").splitlines())
    need(git("rev-parse",BASE+":"+API)==OLD and git("rev-parse","HEAD:"+API)==NEW,"exact reviewed operational parser blobs")
    for p in ("docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.docx","docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.pdf",
              "docs/ESTADO_VIGENTE_CAPITULOS.md","docs/MASTER_REFERENCE.md",
              "docs/c06/C06_11_DEPENDENCIAS_NORMATIVAS_V1.json","docs/c06/C06_01_CATALOGO_ACCIONES.json",
              "backend/src/Crecisol.Api/Program.cs","frontend/package-lock.json"):
        need(git("rev-parse",BASE+":"+p)==git("rev-parse","HEAD:"+p),"protected "+p)
    source=read(API)
    for token in ('StrictRequestUtf8 = new(false, true)','request.Headers.ContainsKey("Content-Encoding")',
        'StrictRequestUtf8.GetCharCount(bytes)','catch (System.Text.DecoderFallbackException)',
        'catch (InvalidOperationException) { return Results.BadRequest(); }',
        'request.ContentLength is null or < 2 or > 32768',
        'name is "response" or "pixels" ? 24000 : 512','CryptographicOperations.ZeroMemory(bytes)'):
        need(token in source,"parser "+token)
    for token in ("MapLocalOperationalIdentity","options.Listen(IPAddress.Loopback,0)","new DenyingFlow()",
        "invalid UTF8 no backend call","invalid property surrogate","unsupported gzip encoding label",
        "maximum historical body","browser wrong csrf","platform cannot reuse tenant csrf",
        "no C07 incident command","flow.Calls-before==calls"):
        need(token in read(TEST),"runtime oracle "+token)
    need("9.5/10" in read(DOC),"quality threshold")
    if sys.argv[1]=="B":
        good=sorted({"A\t"+p for p in ADDED}|{"M\t"+API});n=0
        for bad in (good[:-1],good+[good[0]],good+["M\tbackend/src/Crecisol.Api/Program.cs"],
                    good+["A\tdatabase/migrations/unreviewed.sql"],["M"+good[0][1:]]+good[1:]):
            try: scope(bad)
            except AssertionError: n+=1
            else: raise AssertionError("scope mutation accepted")
        print(f"PASS C07 I10 B: {n}/{n} hostile scope mutations rejected; live HTTP suite separate.")
    else: print("PASS C07 I10 "+sys.argv[1]+": exact parser corrective and protected scope")
if __name__=="__main__":
    need(len(sys.argv)==2 and sys.argv[1] in ("A","B","C"),"audit mode")
    verify()

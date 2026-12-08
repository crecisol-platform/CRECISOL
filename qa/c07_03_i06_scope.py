#!/usr/bin/env python3
"""C07 I06: exact transport-contract increment; no live authorization claim."""
import json
import os
import subprocess
import sys
from pathlib import Path

ROOT=Path(__file__).resolve().parents[1]
BASE="fe578b2bda74f4371ee5e22a1cd78f0295864f5a"
CODE="backend/src/Crecisol.Api/Security/C07SecurityTransport.cs"
DIR="backend/tests/Crecisol.C07Transport.ContractsTests/"
PROJECT=DIR+"Crecisol.C07Transport.ContractsTests.csproj"
TEST=DIR+"Program.cs"
DOC="docs/c07/C07_03_I06_TRANSPORTE_ACOTADO.md"
AUDIT="qa/c07_03_i06_scope.py"
FLOW=".github/workflows/c07-03-i06-transport.yml"
PATHS={CODE,PROJECT,TEST,DOC,AUDIT,FLOW}
DEBT="docs/c06/C06_11_DEPENDENCIAS_NORMATIVAS_V1.json"

def need(ok,why):
    if not ok: raise AssertionError("C07 I06 NO-GO: "+why)

def git(*args):
    return subprocess.check_output(["git",*args],cwd=ROOT,text=True).strip()

def read(path): return (ROOT/path).read_text(encoding="utf-8")

def scope(lines):
    need(len(lines)==6 and set(lines)=={"A\t"+p for p in PATHS},"exact six new paths")

def main():
    need(len(sys.argv)==2 and sys.argv[1] in ("A","B","C"),"select audit")
    subprocess.run(["git","merge-base","--is-ancestor",BASE,"HEAD"],cwd=ROOT,check=True)
    event=os.environ.get("GITHUB_EVENT_NAME")
    if event=="pull_request":
        need(os.environ.get("GITHUB_BASE_REF")=="dev","dev PR")
        need(git("merge-base","origin/dev","HEAD")==BASE,"exact integrated I05 base")
    elif event=="push":
        need(os.environ.get("GITHUB_REF")=="refs/heads/dev","dev POST")
        need(git("rev-parse","HEAD^1")==BASE,"exact merge base")
        need(git("rev-parse","HEAD^{tree}")==git("rev-parse","HEAD^2^{tree}"),"candidate tree")
    else: need(event is None,"unsupported event")
    scope(git("diff","--name-status","--no-renames",BASE,"HEAD").splitlines())
    for path in ("docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.docx","docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.pdf",
       "docs/MASTER_REFERENCE.md","docs/ESTADO_VIGENTE_CAPITULOS.md",DEBT,
       "docs/c07/C07_02_DISENO_CONTROLES.json","backend/src/Crecisol.Api/Program.cs",
       "backend/src/Crecisol.Api/Modules/Identity/OperationalIdentityModule.cs",
       "backend/src/Crecisol.Api/Crecisol.Api.csproj","frontend/package-lock.json"):
        need(git("rev-parse",BASE+":"+path)==git("rev-parse","HEAD:"+path),"protected "+path)
    debt=[x for x in json.loads(read(DEBT))["actions"] if x.get("c06_obligation")]
    need(len(debt)==7 and all(x["status"]=="closed_not_activated" for x in debt),"C06 obligations")
    code=read(CODE);test=read(TEST)
    for term in ("MaxBodyBytes=16*1024","StrictUtf8.GetCharCount","scanner.ValueIsEscaped",
       "fields.Add(field.Name)","CanonicalGuid","CanonicalPositive","CanonicalDigest",
       "ReadExactlyAsync","CryptographicOperations.ZeroMemory","origins.Count>1",
       "csrfVerified","!hasCookie||hasAuthorization","!browser&&hasCookie","IsCanonicalOrigin"):
        need(term in code,"contract "+term)
    need(all(x not in code for x in ("MapPost(","MapGet(","HttpClient","MySqlConnector","DateTime.UtcNow")),
         "no route/network/persistence activation")
    for term in ("duplicate key","escaped property alias","invalid UTF8","one above maximum",
       "non-browser ambient cookie denied","browser bearer and cookie combination denied",
       "cross tenant origin","invalid length consumes zero bytes","extra byte denied","cancelled before read"):
        need(term in test,"executable scenario "+term)
    need("<TargetFramework>net10.0</TargetFramework>" in read(PROJECT),"real .NET 10")
    need("9.5/10" in read(DOC) and "no certificación integral" in read(DOC),"explicit limits")
    if sys.argv[1]=="B":
        good=sorted("A\t"+p for p in PATHS);n=0
        for bad in (good[:-1],good+[good[0]],good+["M\tbackend/unreviewed.cs"],
              good+["A\tdatabase/migrations/unreviewed.sql"],["M"+good[0][1:]]+good[1:]):
            try: scope(bad)
            except AssertionError:n+=1
            else:raise AssertionError("scope mutation accepted")
        print(f"PASS C07 I06 B {n}/{n} scope mutations rejected; actual .NET tests separate.")
    else:
        print("PASS C07 I06 "+sys.argv[1]+": SEC-04 trace, exact six new paths, active runtime unchanged.")

if __name__=="__main__":main()

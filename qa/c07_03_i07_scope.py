#!/usr/bin/env python3
"""C07 I07 combined dependent-module fixtures; no runtime grant or activation."""
import json
import os
import subprocess
import sys
from pathlib import Path

ROOT=Path(__file__).resolve().parents[1]
BASE="808583797bb25d67cfdab6677b43519d687d3d34"
DIR="backend/tests/Crecisol.C07DependentSecurity.MySqlTests/"
PROJECT=DIR+"Crecisol.C07DependentSecurity.MySqlTests.csproj"
CODE=DIR+"SecurityContracts.cs"
LEDGER=DIR+"Ledger.cs"
TEST=DIR+"Program.cs"
SQL="database/tests/c07_03_dependent_security_fixture.sql"
SH="database/tests/c07_03_dependent_security_mysql.sh"
DOC="docs/c07/C07_03_I07_CONTRATOS_DEPENDIENTES.md"
AUDIT="qa/c07_03_i07_scope.py"
FLOW=".github/workflows/c07-03-i07-dependent-security.yml"
PATHS={PROJECT,CODE,LEDGER,TEST,SQL,SH,DOC,AUDIT,FLOW}
DEBT="docs/c06/C06_11_DEPENDENCIAS_NORMATIVAS_V1.json"

def need(ok,why):
    if not ok: raise AssertionError("C07 I07 NO-GO: "+why)
def git(*args):
    return subprocess.check_output(["git",*args],cwd=ROOT,text=True).strip()
def read(path):
    return (ROOT/path).read_text(encoding="utf-8")
def scope(lines):
    need(len(lines)==9 and set(lines)=={"A\t"+p for p in PATHS},"exact nine new fixture paths")
def main():
    need(len(sys.argv)==2 and sys.argv[1] in ("A","B","C"),"audit mode")
    subprocess.run(["git","merge-base","--is-ancestor",BASE,"HEAD"],cwd=ROOT,check=True)
    event=os.environ.get("GITHUB_EVENT_NAME")
    if event=="pull_request":
        need(os.environ.get("GITHUB_BASE_REF")=="dev","dev PR")
        need(git("merge-base","origin/dev","HEAD")==BASE,"exact I06 integrated base")
    elif event=="push":
        need(os.environ.get("GITHUB_REF")=="refs/heads/dev","dev POST")
        need(git("rev-parse","HEAD^1")==BASE,"exact parent")
        need(git("rev-parse","HEAD^{tree}")==git("rev-parse","HEAD^2^{tree}"),"exact candidate tree")
    else: need(event is None,"unsupported event")
    scope(git("diff","--name-status","--no-renames",BASE,"HEAD").splitlines())
    for path in ("docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.docx","docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.pdf",
        "docs/MASTER_REFERENCE.md","docs/ESTADO_VIGENTE_CAPITULOS.md",DEBT,
        "docs/c07/C07_02_DISENO_CONTROLES.json","backend/src/Crecisol.Api/Program.cs","frontend/package-lock.json"):
        need(git("rev-parse",BASE+":"+path)==git("rev-parse","HEAD:"+path),"protected "+path)
    debt=[r for r in json.loads(read(DEBT))["actions"] if r.get("c06_obligation")]
    need(len(debt)==7 and all(r["status"]=="closed_not_activated" for r in debt),"C06 obligations")
    for token in ("HMACSHA256.HashData","FixedTimeEquals","TaxBasisPoints","AlreadyRefunded",
        "MfaVerified","Scan.Clean","HtmlEncoder.Default.Encode","grant.AclRevision",
        "Common.Equal(attachment.Digest,i.AttachmentHash)","approval.Intent==i","MayTransition"):
        need(token in read(CODE),"contract "+token)
    for token in ("FOR UPDATE","UTC_TIMESTAMP(6)","BeginTransactionAsync","RollbackAsync","CommitAsync",
        "used=0","revision=@expected","WriteResult.Duplicate","crecisol_c07_dependent_fixture"):
        need(token in read(LEDGER),"fixture ledger "+token)
    for token in ("uq_effect_request","uq_effect_webhook","fk_effect_offer","uq_case_approval",
        "C07_EFFECT_IMMUTABLE","C07_CASE_EVENT_IMMUTABLE","C07_CASE_INVALID_CLOSE"):
        need(token in read(SQL),"SQL invariant "+token)
    for token in ("50 concurrent requests exactly one effect","20 concurrent closures one event",
        "webhook conflict rolled back","copied link other tenant","price manipulation even signed",
        "encoded text no executable markup","refund amount rejected","clean attachment substitution denied",
        "case rollback exact","other case tenant untouched"):
        need(token in read(TEST),"test "+token)
    for token in ("127.0.0.1::3306","openssl rand","trap cleanup EXIT",
        "mysql:8.4@sha256:a81d043930e51745522bd5c430961cf8286f0a23f0a9a2a6e0108f7ea71b0902"):
        need(token in read(SH),"fixture isolation "+token)
    need("9.5/10" in read(DOC) and "SEC-10/11/12" in read(DOC) and "C07-03 sigue parcial" in read(DOC),"limits and trace")
    if sys.argv[1]=="B":
        good=sorted("A\t"+p for p in PATHS); count=0
        for bad in (good[:-1],good+[good[0]],good+["M\tbackend/unreviewed.cs"],
                    good+["A\tdatabase/migrations/unreviewed.sql"],["M"+good[0][1:]]+good[1:]):
            try: scope(bad)
            except AssertionError: count+=1
            else: raise AssertionError("scope bypass")
        print(f"PASS C07 I07 B: {count}/{count} path mutations rejected; real .NET/MySQL separate.")
    else:
        print("PASS C07 I07 "+sys.argv[1]+": SEC-10/11/12 trace, exact nine new fixture paths, existing runtime unchanged.")
if __name__=="__main__":main()

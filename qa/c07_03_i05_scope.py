#!/usr/bin/env python3
"""C07 I05: exact fixture scope, not production backup certification."""
import os
import subprocess
import sys
from pathlib import Path
ROOT=Path(__file__).resolve().parents[1]
BASE="b367365da552ea57ad97256628a0bca82950569a"
DIR="backend/tests/Crecisol.C07Recovery.MySqlTests/"
CODEC=DIR+"RecoveryCodec.cs"
PROGRAM=DIR+"Program.cs"
PROJECT=DIR+"Crecisol.C07Recovery.MySqlTests.csproj"
SQL="database/tests/c07_03_recovery_fixture.sql"
SH="database/tests/c07_03_recovery_mysql.sh"
DOC="docs/c07/C07_03_I05_RECUPERACION_AISLADA.md"
AUDIT="qa/c07_03_i05_scope.py"
FLOW=".github/workflows/c07-03-i05-recovery.yml"
PATHS={CODEC,PROGRAM,PROJECT,SQL,SH,DOC,AUDIT,FLOW}
def need(ok,label):
    if not ok: raise AssertionError("C07 I05 NO-GO: "+label)
def git(*args):
    return subprocess.check_output(["git",*args],cwd=ROOT,text=True).strip()
def read(p): return (ROOT/p).read_text(encoding="utf-8")
def scope(lines):
    need(len(lines)==8 and set(lines)=={"A\t"+p for p in PATHS},"exact eight recovery fixture paths")
def main():
    need(len(sys.argv)==2 and sys.argv[1] in ("A","B","C"),"audit mode")
    subprocess.run(["git","merge-base","--is-ancestor",BASE,"HEAD"],cwd=ROOT,check=True)
    event=os.environ.get("GITHUB_EVENT_NAME")
    tree=git("rev-parse",BASE+"^{tree}")
    if event=="pull_request":
        need(os.environ.get("GITHUB_BASE_REF")=="dev","dev PR required")
        need(git("rev-parse","origin/dev^{tree}")==tree,"approved I04 base tree")
    elif event=="push":
        need(os.environ.get("GITHUB_REF")=="refs/heads/dev","dev POST required")
        need(git("rev-parse","HEAD^1^{tree}")==tree,"approved I04 parent tree")
        need(git("rev-parse","HEAD^{tree}")==git("rev-parse","HEAD^2^{tree}"),"candidate tree")
    else: need(event is None,"unsupported event")
    scope(git("diff","--name-status","--no-renames",BASE,"HEAD").splitlines())
    for path in ("docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.docx","docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.pdf",
      "docs/MASTER_REFERENCE.md","docs/ESTADO_VIGENTE_CAPITULOS.md","docs/c07/C07_02_DISENO_CONTROLES.json",
      "docs/c06/C06_11_DEPENDENCIAS_NORMATIVAS_V1.json",
      "backend/src/Crecisol.Api/Program.cs","backend/src/Crecisol.Infrastructure/Security/MySqlC07QuotaFixture.cs"):
        need(git("rev-parse",BASE+":"+path)==git("rev-parse","HEAD:"+path),"protected "+path)
    for term in ("MaxEvents=1000","new AesGcm","RandomNumberGenerator.GetBytes(12)","new byte[16]",
      "SHA256.HashData","FixedTimeEquals","ZeroMemory","m.Source!=source","m.Target!=target","m.Tenant!=tenant"):
        need(term in read(CODEC),"codec "+term)
    for term in ("BeginTransactionAsync","RollbackAsync","injectFailure&&row.Sequence==500","nonempty target",
      "wrong key denied","tampered ciphertext","tampered tag","tampered cutoff","other tenant remains unchanged",
      "1000 events match","synthetic RPO","NOT production SLA","TimeSpan.FromSeconds(120)"):
        need(term in read(PROGRAM),"recovery case "+term)
    for term in ("crecisol_c07_recovery_source","crecisol_c07_recovery_target","fk_rec_source_tenant",
      "fk_rec_target_tenant","fk_rec_receipt_tenant","n<1001"):
        need(term in read(SQL),"schema "+term)
    for term in ("127.0.0.1::3306","mysql:8.4@sha256:a81d043930e51745522bd5c430961cf8286f0a23f0a9a2a6e0108f7ea71b0902",
      "c07_recovery_reader_test","c07_recovery_writer_test","trap cleanup EXIT","openssl rand"):
        need(term in read(SH),"disposable boundary "+term)
    need("9.5/10" in read(DOC) and "No es SLA" in read(DOC),"quality and limitations")
    if sys.argv[1]=="B":
        good=sorted("A\t"+p for p in PATHS)
        n=0
        for bad in (good[:-1],good+[good[0]],good+["M\tbackend/unreviewed.cs"],
            good+["A\tdatabase/migrations/unreviewed.sql"],["M"+good[0][1:]]+good[1:]):
            try: scope(bad)
            except AssertionError: n+=1
            else: raise AssertionError("scope mutation accepted")
        print(f"PASS C07 I05 B {n}/{n} scope mutations rejected; actual recovery tests separate.")
    else:
        print("PASS C07 I05 "+sys.argv[1]+": SEC-09 trace and eight exact isolated fixture paths.")
if __name__=="__main__":main()

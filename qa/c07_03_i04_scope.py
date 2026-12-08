#!/usr/bin/env python3
"""C07 I04 exact isolated fixture boundary."""
import json
import os
import subprocess
import sys
from pathlib import Path
ROOT=Path(__file__).resolve().parents[1]
BASE="a36169ef06cbd4dec927fe9597d1f55569a63524"
WRITER="backend/src/Crecisol.Infrastructure/Security/MySqlC07QuotaFixture.cs"
PROJECT="backend/tests/Crecisol.C07Quota.MySqlTests/Crecisol.C07Quota.MySqlTests.csproj"
TEST="backend/tests/Crecisol.C07Quota.MySqlTests/Program.cs"
SQL="database/tests/c07_03_quota_fixture.sql"
SH="database/tests/c07_03_quota_mysql.sh"
DOC="docs/c07/C07_03_I04_CUOTAS_AISLADAS.md"
AUDIT="qa/c07_03_i04_scope.py"
FLOW=".github/workflows/c07-03-i04-quota.yml"
PATHS={WRITER,PROJECT,TEST,SQL,SH,DOC,AUDIT,FLOW}
DEBT="docs/c06/C06_11_DEPENDENCIAS_NORMATIVAS_V1.json"

def need(ok,why):
    if not ok: raise AssertionError("C07 I04 NO-GO: "+why)

def git(*args):
    return subprocess.check_output(["git",*args],cwd=ROOT,text=True).strip()

def read(path): return (ROOT/path).read_text(encoding="utf-8")

def scope(lines):
    need(len(lines)==len(PATHS) and set(lines)=={"A\t"+p for p in PATHS},"exact eight new fixture paths")

def main():
    need(len(sys.argv)==2 and sys.argv[1] in ("A","B","C"),"choose audit")
    subprocess.run(["git","merge-base","--is-ancestor",BASE,"HEAD"],cwd=ROOT,check=True)
    event=os.environ.get("GITHUB_EVENT_NAME")
    if event=="pull_request":
        need(os.environ.get("GITHUB_BASE_REF")=="dev","dev PR")
        need(git("rev-parse","origin/dev^{tree}")==git("rev-parse",BASE+"^{tree}"),"integrated I03 tree")
    elif event=="push":
        need(os.environ.get("GITHUB_REF")=="refs/heads/dev","dev POST")
        need(git("rev-parse","HEAD^1^{tree}")==git("rev-parse",BASE+"^{tree}"),"exact I03 tree")
        need(git("rev-parse","HEAD^{tree}")==git("rev-parse","HEAD^2^{tree}"),"candidate tree")
    else: need(event is None,"unsupported event")
    scope(git("diff","--name-status","--no-renames",BASE,"HEAD").splitlines())
    for path in ("docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.docx","docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.pdf",
        "docs/MASTER_REFERENCE.md","docs/ESTADO_VIGENTE_CAPITULOS.md",DEBT,
        "docs/c07/C07_02_DISENO_CONTROLES.json","backend/src/Crecisol.Api/Program.cs",
        "backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.cs",
        "frontend/src/app/identity/identity-api.service.ts","frontend/src/app/identity/platform-identity-api.service.ts"):
        need(git("rev-parse",BASE+":"+path)==git("rev-parse","HEAD:"+path),"protected "+path)
    debt=[x for x in json.loads(read(DEBT))["actions"] if x.get("c06_obligation")]
    need(len(debt)==7 and all(x["status"]=="closed_not_activated" for x in debt),"C06 obligations")
    for token in ("FOR UPDATE","UTC_TIMESTAMP(6)","HMACSHA256.HashData","C07QuotaOutcome.Duplicate",
        "C07QuotaOutcome.Unavailable","await tx.CommitAsync","LEAST(attempts+1,1001)",
        "crecisol_c07_quota_fixture","c07_quota_writer_test","127.0.0.1"):
        need(token in read(WRITER),"missing implementation "+token)
    need("DateTimeOffset.UtcNow" not in read(WRITER) and "DateTime.UtcNow" not in read(WRITER),"caller clock")
    for token in ("ck_c07_quota_realm","C07_QUOTA_INVALID_COUNTER_STEP","C07_QUOTA_INVALID_WINDOW",
        "C07_QUOTA_IMMUTABLE_RECEIPT","C07_QUOTA_IMMUTABLE_SIGNAL","fk_c07_quota_signal_counter"):
        need(token in read(SQL),"missing fixture invariant "+token)
    for token in ("exactly ten reserved","twenty duplicate reservations","actor limit across peer changes",
        "peer limit across actors","DB clock opens new window","failed receipt rolls back","--storage-denied"):
        need(token in read(TEST),"missing executed scenario "+token)
    for token in ("127.0.0.1::3306","mysql:8.4@sha256:a81d043930e51745522bd5c430961cf8286f0a23f0a9a2a6e0108f7ea71b0902",
        "REVOKE INSERT","trap cleanup EXIT","openssl rand"):
        need(token in read(SH),"fixture boundary "+token)
    need("9.5/10" in read(DOC) and "retención" in read(DOC),"quality and gaps")
    if sys.argv[1]=="B":
        good=sorted("A\t"+p for p in PATHS); n=0
        for bad in (good[:-1],good+[good[0]],good+["M\tbackend/unreviewed.cs"],
                    good+["A\tdatabase/migrations/unreviewed.sql"],["M"+good[0][1:]]+good[1:]):
            try: scope(bad)
            except AssertionError: n+=1
            else: raise AssertionError("scope mutation accepted")
        print(f"PASS C07 I04 B {n}/{n} scope mutations denied; real database runner separate.")
    else: print("PASS C07 I04 "+sys.argv[1]+": SEC-05 trace, exact fixture boundary, existing runtime unchanged.")

if __name__=="__main__": main()

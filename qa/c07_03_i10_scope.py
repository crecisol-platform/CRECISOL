#!/usr/bin/env python3
"""Exact I10 transport correction; no grant or route change."""
import os
from functools import lru_cache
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
# The only permitted legacy changes are these exact dispatch insertions.
ROUTER_EDITS={
  "qa/c06_11_delegated_role_scope.py": [
    [
      "\ndef require_exact(paths):\n",
      "\ndef require_exact(paths):\n    if \"docs/c07/C07_03_I10_FRONTERA_HTTP.md\" in paths:\n        from c07_03_i10_scope import require_current\n        return require_current(paths)\n"
    ],
    [
      "\ndef reviewed_c07_successor_history():\n",
      "\ndef reviewed_c07_successor_history():\n    if (ROOT/\"docs/c07/C07_03_I10_FRONTERA_HTTP.md\").is_file():\n        from c07_03_i10_scope import verify_historical_successor\n        verify_historical_successor()\n        return \"e54ef0d837958555445198f1e802382ddbc73652\"\n"
    ]
  ]
}
LEGACY_DOC="docs/c06/C06_11_DELEGACION_EFECTIVA_DISENO_Y_POLITICA.md"
LEGACY_NOTE="\n\n## Continuidad C07-03 I10 (08-12-2026)\n\nEl sucesor I10 endurece solo la sintaxis de la frontera HTTP real, sin rutas ni grants nuevos. Los gates C06-06 a C06-11 conservan sus comprobaciones históricas y operativas: se utiliza el enrutador C06-11 existente, con verificación del delta exacto y del árbol I03 integrado en `qa/c07_03_i10_scope.py`. No se modifica ninguna condición funcional, de privacidad, autorización o persistencia. Las siete obligaciones normativas continúan sin activación. Este registro no certifica C07-03.\n"
MODIFIED={API,LEGACY_DOC}|set(ROUTER_EDITS)
# Immutable, independently reviewed squash and its original candidate.
SQUASH="937dc36d8aa155811314c029b5fb7643b9badbcd"
CANDIDATE="f0d73955881206382fb3800cd3bcb040acf0745c"
APPROVED_TREE="566d1ac4f9e5b52c93119b3ca820cba1f06550cd"
REPAIR_FLOWS=[".github/workflows/c05-totp-sha1-cutover.yml",".github/workflows/c06-06-exceptional-access.yml",".github/workflows/c06-07-privacy-minimization.yml",".github/workflows/c06-08-scoped-queries.yml"]
REPAIR_PATHS={AUDIT,DOC,LEGACY_DOC}|set(REPAIR_FLOWS)
REPAIR_LEGACY_NOTE="\n\n## Correctivo de integración I10 (08-12-2026)\n\nEl squash #239 preservó el árbol aprobado pero no el segundo padre requerido por los auditores. La corrección se limita al verificador central, las dos notas y los disparadores de las cuatro regresiones afectadas. Se conserva el historial, el código de producto y los controles anteriores; no constituye certificación ni activa obligaciones normativas.\n"
REPAIR_NOTE="\n\n## Correctivo de ascendencia POST #239 (08-12-2026)\n\nEl squash `937dc36d8aa155811314c029b5fb7643b9badbcd` tiene el mismo árbol `566d1ac4f9e5b52c93119b3ca820cba1f06550cd` que el candidato aprobado `f0d73955881206382fb3800cd3bcb040acf0745c`, pero un solo padre. Los cinco fallos POST se conservan como evidencia. Este sucesor verifica el árbol completo, el padre original, el alcance histórico de ocho archivos y el delta exacto de siete archivos de auditoría/documentación/disparadores; no cambia producto, permisos, SQL ni pruebas. Se ejecutan nuevamente I10 y C05/C06-06/07/08, sin omitir trabajos. Integración del correctivo únicamente mediante merge de dos padres a dev; no se reescribe historial. Reversión: revertir el PR correctivo completo, sin declarar aprobación del gate original. Certificación pendiente de resultados reales.\n"
TRIGGER="      - 'qa/c07_03_i10_scope.py'\n"
I03_BASE="52de06f0a74c5f8b42b7b02ee99adbd2dd7b9ff4"
I03_CANDIDATE="a36169ef06cbd4dec927fe9597d1f55569a63524"
I03_INTEGRATED="51bcdc6119e37b78f80ad60ea73a031e8e8924de"
C06_APPROVED="e54ef0d837958555445198f1e802382ddbc73652"
I03_MODIFIED={
    "frontend/src/app/identity/identity-api.service.ts",
    "frontend/src/app/identity/platform-identity-api.service.ts",
    "qa/c06_11_delegated_role_scope.py",
    "docs/c06/C06_11_DELEGACION_EFECTIVA_DISENO_Y_POLITICA.md",
}
I03_ADDED={
    ".github/workflows/c07-03-i03-incident-session.yml",
    "docs/c07/C07_03_I03_SESION_INCIDENTES.md",
    "frontend/tests/c07-incident-session-isolation.spec.ts",
    "qa/c07_03_i03_scope.py",
}
def need(ok,why):
    if not ok: raise AssertionError("C07 I10 NO-GO: "+why)
def git(*args):
    return subprocess.check_output(["git",*args],cwd=ROOT,text=True).strip()
def read(path):
    return (ROOT/path).read_text(encoding="utf-8")
def scope(lines):
    expected={"A\t"+p for p in ADDED}|{"M\t"+p for p in MODIFIED}
    need(len(lines)==len(expected) and set(lines)==expected,"exact eight I10 paths")
def expected_router(path):
    old=subprocess.check_output(["git","show",BASE+":"+path],cwd=ROOT,text=True)
    for before,after in ROUTER_EDITS[path]:
        need(old.count(before)==1,"historical routing marker drift "+path)
        old=old.replace(before,after)
    return old
def verify_router(path,source):
    need(source==expected_router(path),"historical auditor changed beyond exact dispatch "+path)

def repair_scope(lines):
    expected={"M\t"+p for p in REPAIR_PATHS}
    need(len(lines)==len(expected) and set(lines)==expected,"exact seven corrective paths")

def verify_trigger(path,source):
    old=subprocess.check_output(["git","show",SQUASH+":"+path],cwd=ROOT,text=True)
    marker="    paths:\n"
    need(old.count(marker)==2 and TRIGGER not in old,"historical trigger marker drift "+path)
    need(source==old.replace(marker,marker+TRIGGER),"workflow changed beyond exact trigger "+path)

@lru_cache(maxsize=1)
def verify_boundary():
    subprocess.run(["git","merge-base","--is-ancestor",BASE,"HEAD"],cwd=ROOT,check=True)
    need(git("rev-list","--parents","-n","1",SQUASH).split()==[SQUASH,BASE],"exact original squash parent")
    need(git("rev-parse",SQUASH+"^{tree}")==APPROVED_TREE and
         git("rev-parse",CANDIDATE+"^{tree}")==APPROVED_TREE,"original candidate/squash complete tree mismatch")
    need(git("merge-base",BASE,CANDIDATE)==BASE,"original candidate base")
    scope(git("diff","--name-status","--no-renames",BASE,SQUASH).splitlines())
    scope(git("diff","--name-status","--no-renames",BASE,CANDIDATE).splitlines())
    need(git("merge-base",SQUASH,"HEAD")==SQUASH,"missing immutable squash ancestor")
    event=os.environ.get("GITHUB_EVENT_NAME")
    if event=="pull_request":
        need(os.environ.get("GITHUB_BASE_REF")=="dev" and git("rev-parse","origin/dev")==SQUASH and
             git("merge-base","origin/dev","HEAD")==SQUASH,"exact corrective dev base")
    elif event=="push":
        need(os.environ.get("GITHUB_REF")=="refs/heads/dev" and os.environ.get("GITHUB_SHA")==git("rev-parse","HEAD"),"exact dev push")
        parents=git("rev-list","--parents","-n","1","HEAD").split()
        need(len(parents)==3 and parents[1]==SQUASH,"corrective requires a two-parent merge on the immutable squash")
        need(git("rev-parse","HEAD^{tree}")==git("rev-parse",parents[2]+"^{tree}"),"exact tested corrective candidate tree")
    else: need(event is None,"unexpected event")
    repair_scope(git("diff","--name-status","--no-renames",SQUASH,"HEAD").splitlines())
    for path in REPAIR_FLOWS: verify_trigger(path,read(path))
    previous_doc=subprocess.check_output(["git","show",SQUASH+":"+DOC],cwd=ROOT,text=True)
    need(read(DOC)==previous_doc+REPAIR_NOTE,"I10 document changed beyond exact corrective append")
    need(git("rev-parse",BASE+":"+API)==OLD and git("rev-parse","HEAD:"+API)==NEW,"exact reviewed operational parser blobs")
    for path in ROUTER_EDITS: verify_router(path,read(path))
    historical_note=subprocess.check_output(["git","show",BASE+":"+LEGACY_DOC],cwd=ROOT,text=True)
    need(read(LEGACY_DOC)==historical_note+LEGACY_NOTE+REPAIR_LEGACY_NOTE,"legacy continuity note changed beyond exact append")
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

@lru_cache(maxsize=1)
def verify_historical_successor():
    # Historical exactness is checked on the immutable tested I03 candidate
    # and its identical integrated tree, not an unrelated current PR. Every
    # I10 current scope and exact edit still has to pass verify_boundary.
    verify_boundary()
    for commit in (C06_APPROVED,I03_BASE,I03_CANDIDATE,I03_INTEGRATED):
        need(git("merge-base",commit,BASE)==commit,"missing approved ancestor "+commit)
    need(git("rev-parse",I03_INTEGRATED+"^2")==I03_CANDIDATE,"I03 merge candidate")
    need(git("rev-parse",I03_INTEGRATED+"^{tree}")==git("rev-parse",I03_CANDIDATE+"^{tree}"),"I03 approved tree mismatch")
    need(git("rev-parse",I03_BASE+"^{tree}")==git("rev-parse",I03_INTEGRATED+"^1^{tree}"),"I03 approved parent tree mismatch")
    lines=git("diff","--name-status","--no-renames",I03_BASE,I03_CANDIDATE).splitlines()
    expected={"A\t"+p for p in I03_ADDED}|{"M\t"+p for p in I03_MODIFIED}
    need(len(lines)==len(expected) and set(lines)==expected,"I03 historical exact eight-file scope")
    for path in I03_ADDED|I03_MODIFIED:
        need(git("rev-parse",I03_CANDIDATE+":"+path)==git("rev-parse",BASE+":"+path),"I03 scope drift before I10 "+path)
    print("PASS C07 I10 historical I03 exact tree and C06 ancestor; current I10 boundary independently checked.")

def require_current(changed):
    expected=REPAIR_PATHS
    need(len(changed)==len(expected) and set(changed)==expected,"current I10 corrective exact path list")
    verify_historical_successor()
    return changed

def verify():
    verify_historical_successor()
    if sys.argv[1]=="B":
        good=sorted({"A\t"+p for p in ADDED}|{"M\t"+p for p in MODIFIED});n=0
        for bad in (good[:-1],good+[good[0]],good+["M\tbackend/src/Crecisol.Api/Program.cs"],
                    good+["A\tdatabase/migrations/unreviewed.sql"],["M"+good[0][1:]]+good[1:]):
            try: scope(bad)
            except AssertionError: n+=1
            else: raise AssertionError("scope mutation accepted")
        for path in ROUTER_EDITS:
            unsafe=expected_router(path).replace("return require_current(","return list(",1)
            try: verify_router(path,unsafe)
            except AssertionError: n+=1
            else: raise AssertionError("router bypass accepted")
        repair=sorted("M\t"+p for p in REPAIR_PATHS)
        for bad in (repair[:-1],repair+[repair[0]],repair+["M\tbackend/src/unreviewed.cs"],["A"+repair[0][1:]]+repair[1:]):
            try: repair_scope(bad)
            except AssertionError: n+=1
            else: raise AssertionError("repair scope mutation accepted")
        for path in REPAIR_FLOWS:
            try: verify_trigger(path,read(path).replace(TRIGGER,"",1))
            except AssertionError: n+=1
            else: raise AssertionError("missing regression trigger accepted")
        for bad in (sorted(REPAIR_PATHS)[:-1],sorted(REPAIR_PATHS)+["backend/src/unreviewed.cs"],sorted(REPAIR_PATHS)+[sorted(REPAIR_PATHS)[0]]):
            try: require_current(bad)
            except AssertionError: n+=1
            else: raise AssertionError("legacy scope bypass accepted")
        print(f"PASS C07 I10 B: {n}/{n} hostile scope/router mutations rejected; live HTTP suite separate.")
    else: print("PASS C07 I10 "+sys.argv[1]+": exact parser corrective and protected scope")
if __name__=="__main__":
    need(len(sys.argv)==2 and sys.argv[1] in ("A","B","C"),"audit mode")
    verify()

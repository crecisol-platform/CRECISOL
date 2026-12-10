#!/usr/bin/env python3
"""Exact successor boundary for C07-03 I03, not an operational certification."""
import os
import subprocess
import sys
from pathlib import Path

ROOT=Path(__file__).resolve().parents[1]
BASE="52de06f0a74c5f8b42b7b02ee99adbd2dd7b9ff4"
TENANT="frontend/src/app/identity/identity-api.service.ts"
PLATFORM="frontend/src/app/identity/platform-identity-api.service.ts"
TEST="frontend/tests/c07-incident-session-isolation.spec.ts"
DOC="docs/c07/C07_03_I03_SESION_INCIDENTES.md"
AUDIT="qa/c07_03_i03_scope.py"
FLOW=".github/workflows/c07-03-i03-incident-session.yml"
LEGACY="qa/c06_11_delegated_role_scope.py"
LEGACY_DOC="docs/c06/C06_11_DELEGACION_EFECTIVA_DISENO_Y_POLITICA.md"
PATHS={TENANT,PLATFORM,TEST,DOC,AUDIT,FLOW,LEGACY,LEGACY_DOC}
LEGACY_EDITS=[["def require_exact(paths):\n    actual=frozenset(paths)","def require_exact(paths):\n    if \"docs/c07/C07_03_I03_SESION_INCIDENTES.md\" in paths:\n        from c07_03_i03_scope import require_successor\n        return require_successor(paths)\n    actual=frozenset(paths)"],["def historical_product_end():\n    need(subprocess.run([\"git\",\"merge-base\",\"--is-ancestor\",BASE,\"HEAD\"],cwd=ROOT).returncode==0,","def historical_product_end():\n    end=reviewed_c07_successor_history()\n    need(subprocess.run([\"git\",\"merge-base\",\"--is-ancestor\",BASE,end],cwd=ROOT).returncode==0,"],["    paths=git(\"diff\",\"--name-only\",BASE,\"HEAD\").splitlines()\n    require_exact(paths)\n    status=git(\"diff\",\"--name-status\",\"--no-renames\",BASE,\"HEAD\").splitlines()","    paths=git(\"diff\",\"--name-only\",BASE,end).splitlines()\n    require_exact(paths)\n    status=git(\"diff\",\"--name-status\",\"--no-renames\",BASE,end).splitlines()"],["        need((ROOT/path).read_text(encoding=\"utf-8\").strip()==expected_text,\n             \"historical audit modified beyond exact successor change: \"+path)","        need((git(\"show\",end+\":\"+path) if end!=\"HEAD\" else (ROOT/path).read_text(encoding=\"utf-8\").strip())==expected_text,\n             \"historical audit modified beyond exact successor change: \"+path)"],["def main():\n    historical_product_end()\n    need(subprocess.run([\"git\",\"merge-base\",\"--is-ancestor\",BASE,\"HEAD\"],cwd=ROOT).returncode==0,\"missing verified base\")\n    need(os.environ.get(\"GITHUB_EVENT_NAME\")==\"pull_request\" and os.environ.get(\"GITHUB_BASE_REF\")==\"dev\",\"only draft candidate PR to dev\")\n    paths=git(\"diff\",\"--name-only\",BASE,\"HEAD\").splitlines()\n    require_exact(paths)\n    pr_paths=require_exact(git(\"diff\",\"--name-only\",\"origin/dev...HEAD\").splitlines())","def reviewed_c07_successor_history():\n    # No wildcard successor: exact I03 commit boundary, service changes and\n    # audit routing are checked against the already integrated I02 tree.\n    marker=\"docs/c07/C07_03_I03_SESION_INCIDENTES.md\"\n    i03_base=\"52de06f0a74c5f8b42b7b02ee99adbd2dd7b9ff4\"\n    if (ROOT/marker).is_file() and marker in git(\"diff\",\"--name-only\",i03_base,\"HEAD\").splitlines():\n        from c07_03_i03_scope import require_successor\n        require_successor()\n        end=\"e54ef0d837958555445198f1e802382ddbc73652\"\n        need(git(\"merge-base\",end,\"HEAD\")==end,\"missing approved C06-11 history\")\n        return end\n    return \"HEAD\"\n\ndef main():\n    historical_product_end()\n    end=reviewed_c07_successor_history()\n    need(subprocess.run([\"git\",\"merge-base\",\"--is-ancestor\",BASE,end],cwd=ROOT).returncode==0,\"missing verified base\")\n    need(os.environ.get(\"GITHUB_EVENT_NAME\")==\"pull_request\" and os.environ.get(\"GITHUB_BASE_REF\")==\"dev\",\"only draft candidate PR to dev\")\n    paths=git(\"diff\",\"--name-only\",BASE,end).splitlines()\n    require_exact(paths)\n    pr_paths=require_exact(git(\"diff\",\"--name-only\",\"origin/dev...HEAD\").splitlines())"],["    need(set(git(\"log\",\"--format=\",\"--name-only\",\"--no-renames\",BASE+\"..HEAD\").splitlines())-{\"\"} <= PATHS,\"historic scope drift\")","    need(set(git(\"log\",\"--format=\",\"--name-only\",\"--no-renames\",BASE+\"..\"+end).splitlines())-{\"\"} <= PATHS,\"historic scope drift\")"]]
LEGACY_NOTE="\n\n## Continuidad C07-03 I03 (08-12-2026)\n\nSe conserva la verificación exacta histórica de C06-11 sobre el candidato aprobado `e54ef0d837958555445198f1e802382ddbc73652`. El sucesor I03 solo admite el delta explícito de su auditor `qa/c07_03_i03_scope.py`, sobre el árbol I02 ya integrado, sin modificación de autoridades C06. Los restantes controles C06-11 se ejecutan sobre las fuentes actuales y las pruebas operativas continúan aplicando. El registro no concede permisos ni cierra las siete obligaciones pendientes."
OLD_TENANT="""  async reportIncident(token: string): Promise<void> {
    await this.post('incidents/report', { token }, false);
    this.clear();
  }"""
NEW_TENANT="""  async reportIncident(token: string): Promise<void> {
    const revision = this.sessionRevision, context = this.delegationContext();
    const csrf = this.csrfValue, state = this.state(), challenge = this.challengeValue;
    await this.post('incidents/report', { token }, false);
    // The neutral report receipt does not prove that a later session was revoked.
    // Clear only the browser context that submitted the report; the server
    // independently enforces actual account/session revocation on every request.
    if (revision === this.sessionRevision && context === this.delegationContext() &&
        csrf === this.csrfValue && state === this.state() && challenge === this.challengeValue) this.clear();
  }"""
OLD_PLATFORM="  async reportIncident(token: string): Promise<void> { await this.post('incidents/report', { token }); this.clear(); }"
NEW_PLATFORM="""  async reportIncident(token: string): Promise<void> {
    const revision = this.sessionRevision, csrf = this.csrf;
    const state = this.state(), challenge = this.challenge;
    await this.post('incidents/report', { token });
    // A neutral report receipt is not authority over a later operator session.
    if (revision === this.sessionRevision && csrf === this.csrf &&
        state === this.state() && challenge === this.challenge) this.clear();
  }"""
OLD_EXPIRY="if (requestRevision === this.sessionRevision && this.state() === 'authenticated') {"
NEW_EXPIRY="if (route !== 'incidents/report' && requestRevision === this.sessionRevision && this.state() === 'authenticated') {"

def need(ok,reason):
    if not ok: raise AssertionError("C07-03 I03 NO-GO: "+reason)

def git(*args):
    return subprocess.check_output(["git",*args],cwd=ROOT,text=True).strip()

def read(path): return (ROOT/path).read_text(encoding="utf-8").strip()

def exact_replace(source,old,new):
    need(source.count(old)==1,"baseline marker drift")
    return source.replace(old,new)

def expected_services():
    tenant=exact_replace(git("show",BASE+":"+TENANT),OLD_TENANT,NEW_TENANT)
    platform=exact_replace(git("show",BASE+":"+PLATFORM),OLD_PLATFORM,NEW_PLATFORM)
    platform=exact_replace(platform,OLD_EXPIRY,NEW_EXPIRY)
    return tenant,platform

def scope(lines):
    expected={("M\t" if p in (TENANT,PLATFORM,LEGACY,LEGACY_DOC) else "A\t")+p for p in PATHS}
    need(len(lines)==len(expected) and set(lines)==expected,"exact eight I03 paths")

def verify_services(tenant,platform,expected):
    need((tenant,platform)==expected,"change beyond exact approved report context boundary")

def require_successor(paths=None):
    if paths is not None:
        need(len(paths)==len(PATHS) and set(paths)==PATHS,"legacy successor exact delta")
    subprocess.run(["git","merge-base","--is-ancestor",BASE,"HEAD"],cwd=ROOT,check=True)
    event=os.environ.get("GITHUB_EVENT_NAME")
    tree=git("rev-parse",BASE+"^{tree}")
    if event=="pull_request":
        need(os.environ.get("GITHUB_BASE_REF")=="dev","dev PR required")
        need(git("rev-parse","origin/dev^{tree}")==tree,"I02 exact integrated tree required")
    elif event=="push":
        need(os.environ.get("GITHUB_REF")=="refs/heads/dev","dev POST required")
        need(git("rev-parse","HEAD^1^{tree}")==tree,"exact I02 base")
        need(git("rev-parse","HEAD^{tree}")==git("rev-parse","HEAD^2^{tree}"),"candidate tree differs")
    else: need(event is None,"unsupported event")
    scope(git("diff","--name-status","--no-renames",BASE,"HEAD").splitlines())
    expected=expected_services()
    verify_services(read(TENANT),read(PLATFORM),expected)
    legacy=git("show",BASE+":"+LEGACY)
    for old,new in LEGACY_EDITS: legacy=exact_replace(legacy,old,new)
    need(read(LEGACY)==legacy,"unapproved legacy auditor modification")
    need(read(LEGACY_DOC)==git("show",BASE+":"+LEGACY_DOC)+LEGACY_NOTE,"legacy record changed beyond append")
    for path in ("docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.docx","docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.pdf",
                 "docs/MASTER_REFERENCE.md","docs/ESTADO_VIGENTE_CAPITULOS.md",
                 "docs/c06/C06_11_DEPENDENCIAS_NORMATIVAS_V1.json",
                 "backend/src/Crecisol.Api/Modules/Identity/OperationalIdentityModule.cs",
                 "frontend/package.json","frontend/package-lock.json"):
        need(git("rev-parse",BASE+":"+path)==git("rev-parse","HEAD:"+path),"protected path "+path)
    for token in ("'tenant', 'platform'","'same', 'rotation', 'new-login', 'failure', 'anonymous-login'",
                  "getComponent","await held","incidents/report","X-Crecisol-Idle-Minutes"):
        need(token in read(TEST),"missing browser regression "+token)
    need("9.5/10" in read(DOC),"quality threshold")
    return list(paths) if paths is not None else sorted(PATHS)

def main():
    need(len(sys.argv)==2 and sys.argv[1] in ("A","B","C"),"choose audit")
    if (ROOT/"docs/c07/C07_03_I19_CUOTAS_Y_DEPENDENCIA.md").is_file():
        from c07_03_i19_scope import verify_current, verify_historical_i16
        verify_current(sys.argv[1])
        verify_historical_i16(sys.argv[1])
        return
    if (ROOT/"docs/c07/C07_03_I16_CONTEXTO_OPERADOR.md").is_file():
        from c07_03_i16_scope import verify_current, verify_historical_i03
        verify_current(sys.argv[1])
        verify_historical_i03(sys.argv[1])
        return
    require_successor()
    expected=expected_services()
    if sys.argv[1]=="B":
        bad=[(expected[0].replace("csrf === this.csrfValue && ",""),expected[1]),
             (expected[0].replace("context === this.delegationContext() &&",""),expected[1]),
             (expected[0],expected[1].replace("route !== 'incidents/report' && ","")),
             (expected[0],expected[1].replace("revision === this.sessionRevision && csrf === this.csrf","true")),
             (expected[0].replace(NEW_TENANT,OLD_TENANT),expected[1])]
        count=0
        for tenant,platform in bad:
            try: verify_services(tenant,platform,expected)
            except AssertionError: count+=1
            else: raise AssertionError("unsafe service mutation accepted")
        print(f"PASS C07-03 I03 B {count}/{count} exact source mutations rejected; browser cases separate.")
    else:
        print("PASS C07-03 I03 "+sys.argv[1]+": exact incident receipt changes only, eight paths and protected source unchanged.")

if __name__=="__main__": main()

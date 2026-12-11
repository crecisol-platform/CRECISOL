#!/usr/bin/env python3
"""I16 exact product correction and independent replay of original I03 audit."""
import os
from pathlib import Path
import subprocess
import sys
import tempfile
from functools import lru_cache
ROOT=Path(__file__).resolve().parents[1]
BASE="e4985732d4195ed546587ebe1111f701f4e8a72f"
TREE="b9297963c2018123f96be7a75eaa5662bf7d0a1a"
SERVICE="frontend/src/app/identity/platform-identity-api.service.ts"
OLD_AUDIT="qa/c07_03_i03_scope.py"
DOC="docs/c07/C07_03_I16_CONTEXTO_OPERADOR.md"
C05_AUDIT="qa/c05_sha1_exclusive_audits.py"
C06_ROUTER="qa/c06_11_delegated_role_scope.py"
C06_DOC="docs/c06/C06_11_DELEGACION_EFECTIVA_DISENO_Y_POLITICA.md"
MODIFIED={SERVICE,OLD_AUDIT,C05_AUDIT,C06_ROUTER,C06_DOC}
ADDED=set(["qa/c07_03_i16_scope.py","frontend/tests/c07-operator-context-races.spec.ts","docs/c07/C07_03_I16_CONTEXTO_OPERADOR.md",".github/workflows/c07-03-i16-operator-context.yml"])
EDITS=[["  async saveProfile(displayName: string, language: string, timeZone: string): Promise<void> {\n    await this.post('profile/save', { displayName, language, timeZone }); await this.loadProfile();\n  }\n  async uploadPhoto(file: File): Promise<void> {\n    await this.post('profile/photo-upload', { pixels: await canonicalPhotoPixels(file) }); await this.loadProfile();\n  }","  // Bind a multi-step action to the context that started it, not to whatever\n  // credentials happen to be current when a local decode or HTTP receipt ends.\n  private captureContext(): () => boolean {\n    const revision = this.sessionRevision, csrf = this.csrf, state = this.state(), challenge = this.challenge;\n    return () => revision === this.sessionRevision && csrf === this.csrf &&\n      state === this.state() && challenge === this.challenge;\n  }\n  async saveProfile(displayName: string, language: string, timeZone: string): Promise<void> {\n    const current = this.captureContext();\n    await this.post('profile/save', { displayName, language, timeZone });\n    if (current()) await this.loadProfile();\n  }\n  async uploadPhoto(file: File): Promise<void> {\n    const current = this.captureContext();\n    if (this.state() !== 'authenticated' || !this.csrf) throw new Error('identity_unavailable');\n    const pixels = await canonicalPhotoPixels(file);\n    if (!current()) throw new Error('identity_unavailable');\n    await this.post('profile/photo-upload', { pixels });\n    if (current()) await this.loadProfile();\n  }"],["  async rotateSession(): Promise<void> {\n    const revision = this.sessionRevision;\n    const result = await this.post<{ csrfToken: string; expiresAtUtc: string; idleMinutes: number }>('sessions/rotate', {});\n    if (revision !== this.sessionRevision || this.state() !== 'authenticated') return;","  async rotateSession(): Promise<void> {\n    const current = this.captureContext();\n    const result = await this.post<{ csrfToken: string; expiresAtUtc: string; idleMinutes: number }>('sessions/rotate', {});\n    if (!current() || this.state() !== 'authenticated') return;"],["  async revokeSession(sessionId: string): Promise<void> { await this.post('sessions/revoke', { sessionId }); await this.loadSessions(); }\n  async revokeAll(code: string): Promise<void> { await this.post('sessions/revoke-all', { code }); this.clear(); }\n  async changePassword(currentPassword: string, newPassword: string, code: string): Promise<void> {\n    await this.post('password/change', { currentPassword, newPassword, code }); this.clear();\n  }","  async revokeSession(sessionId: string): Promise<void> {\n    const current = this.captureContext();\n    await this.post('sessions/revoke', { sessionId });\n    if (current()) await this.loadSessions();\n  }\n  async revokeAll(code: string): Promise<void> {\n    const current = this.captureContext();\n    await this.post('sessions/revoke-all', { code });\n    if (current()) this.clear();\n  }\n  async changePassword(currentPassword: string, newPassword: string, code: string): Promise<void> {\n    const current = this.captureContext();\n    await this.post('password/change', { currentPassword, newPassword, code });\n    if (current()) this.clear();\n  }"],["  async completeMailbox(token: string, code: string): Promise<void> { await this.post('mailbox/complete', { token, code }); this.clear(); }","  async completeMailbox(token: string, code: string): Promise<void> {\n    const current = this.captureContext();\n    await this.post('mailbox/complete', { token, code });\n    if (current()) this.clear();\n  }"],["    const requestRevision = this.sessionRevision;\n    try {\n      const response = await firstValueFrom(this.http.post<T>(`/api/v1/platform-identity/${route}`, body, {","    const current = this.captureContext();\n    try {\n      const response = await firstValueFrom(this.http.post<T>(`/api/v1/platform-identity/${route}`, body, {"],["if (route !== 'incidents/report' && requestRevision === this.sessionRevision && this.state() === 'authenticated') {","if (route !== 'incidents/report' && current() && this.state() === 'authenticated') {"],["if (requestRevision === this.sessionRevision && error instanceof HttpErrorResponse &&","if (current() && error instanceof HttpErrorResponse &&"]]
ROUTER_EDITS=[["def main():\n    need(len(sys.argv)==2 and sys.argv[1] in (\"A\",\"B\",\"C\"),\"choose audit\")\n    require_successor()","def main():\n    need(len(sys.argv)==2 and sys.argv[1] in (\"A\",\"B\",\"C\"),\"choose audit\")\n    if (ROOT/\"docs/c07/C07_03_I16_CONTEXTO_OPERADOR.md\").is_file():\n        from c07_03_i16_scope import verify_current, verify_historical_i03\n        verify_current(sys.argv[1])\n        verify_historical_i03(sys.argv[1])\n        return\n    require_successor()"]]
C05_EDITS=[["def check_current_scope(paths):\n ensure(bool(paths), \"empty current change scope\")","def check_current_scope(paths):\n ensure(bool(paths), \"empty current change scope\")\n if \"docs/c07/C07_03_I16_CONTEXTO_OPERADOR.md\" in paths:\n  from c07_03_i16_scope import require_current_paths\n  return require_current_paths(paths)"]]
C06_EDITS=[["def require_exact(paths):\n","def require_exact(paths):\n    if \"docs/c07/C07_03_I16_CONTEXTO_OPERADOR.md\" in paths:\n        from c07_03_i16_scope import require_current_paths\n        require_current_paths(paths)\n        return paths\n"],["def reviewed_c07_successor_history():\n","def reviewed_c07_successor_history():\n    if (ROOT/\"docs/c07/C07_03_I16_CONTEXTO_OPERADOR.md\").is_file():\n        from c07_03_i16_scope import verify_current, verify_historical_i10\n        verify_current(\"C\")\n        verify_historical_i10()\n        return \"e54ef0d837958555445198f1e802382ddbc73652\"\n"]]
C06_NOTE="\n## Continuidad C07-03 I16 (09-12-2026)\n\nEl correctivo del contexto de operador conserva la autoridad C06 y las siete obligaciones sin activación. Las regresiones C06-08/09/10/11 del segundo candidato I16 detectaron que el auditor histórico I10 exigía su antiguo padre de integración y que el alcance nuevo aún no estaba enrutado. I16 declara exactamente nueve rutas y sus modificaciones de auditoría; el enrutador común exige ese delta y reproduce el verificador original I10 B en el árbol inmutable aprobado, además de la verificación histórica C06 existente y los controles de fuentes actuales. Ningún caso, dependencia, grant, migración o workflow de C06 se elimina. No es certificación integral ni activación normativa.\n"
I10="4ca319731fff1ae2c61baa88d3e6738771adf59c"
I10_MERGE="2e6e182b7ac4e43f689b9385629f5a10cf5d9be3"
I10_TREE="bf99149f16895b43583cca3376210fae74d085f9"
I03="a36169ef06cbd4dec927fe9597d1f55569a63524"
I03_MERGE="51bcdc6119e37b78f80ad60ea73a031e8e8924de"
def need(ok,why):
    if not ok: raise AssertionError("I16 NO-GO: "+why)
def git(*args):
    return subprocess.check_output(["git",*args],cwd=ROOT,text=True).strip()
def original(path):
    return subprocess.check_output(["git","show",BASE+":"+path],cwd=ROOT,text=True)
def apply(text,edits):
    for old,new in edits:
        need(text.count(old)==1,"historical marker drift")
        text=text.replace(old,new)
    return text
def scope(lines):
    expected={"M\t"+p for p in MODIFIED}|{"A\t"+p for p in ADDED}
    need(len(lines)==len(expected) and set(lines)==expected,"exact nine I16 paths")
@lru_cache(maxsize=3)
def verify_current(mode):
    need(mode in ("A","B","C"),"audit mode")
    need(git("rev-parse",BASE+"^{tree}")==TREE and git("merge-base",BASE,"HEAD")==BASE,"I15 approved base")
    event=os.environ.get("GITHUB_EVENT_NAME")
    if event=="pull_request":
        need(os.environ.get("GITHUB_BASE_REF")=="dev" and git("rev-parse","origin/dev")==BASE,"exact dev PR")
    elif event=="push":
        need(os.environ.get("GITHUB_REF")=="refs/heads/dev" and os.environ.get("GITHUB_SHA")==git("rev-parse","HEAD"),"exact dev push")
        parents=git("rev-list","--parents","-n","1","HEAD").split()
        need(len(parents)==3 and parents[1]==BASE and git("rev-parse","HEAD^{tree}")==git("rev-parse",parents[2]+"^{tree}"),"two-parent candidate tree")
    else: need(event is None,"unsupported event")
    scope(git("diff","--name-status","--no-renames",BASE,"HEAD").splitlines())
    expected=apply(original(SERVICE),EDITS)
    def service_exact(source): need(source==expected,"service differs from reviewed transformation")
    service_exact((ROOT/SERVICE).read_text(encoding="utf-8"))
    need((ROOT/OLD_AUDIT).read_text(encoding="utf-8")==apply(original(OLD_AUDIT),ROUTER_EDITS),"I03 audit changed beyond exact dispatch")
    need((ROOT/C05_AUDIT).read_text(encoding="utf-8")==apply(original(C05_AUDIT),C05_EDITS),"C05 audit changed beyond exact dispatch")
    need((ROOT/C06_ROUTER).read_text(encoding="utf-8")==apply(original(C06_ROUTER),C06_EDITS),"C06 router changed beyond exact dispatch")
    need((ROOT/C06_DOC).read_text(encoding="utf-8")==original(C06_DOC)+C06_NOTE,"C06 continuity note drift")
    for p in ("docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.docx","docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.pdf",
      "docs/MASTER_REFERENCE.md","docs/ESTADO_VIGENTE_CAPITULOS.md","docs/c06/C06_11_DEPENDENCIAS_NORMATIVAS_V1.json",
      "frontend/package-lock.json","frontend/src/app/identity/identity-api.service.ts",
      "frontend/src/app/identity/canonical-photo-pixels.ts","backend/src/Crecisol.Api/Modules/Identity/OperationalIdentityModule.cs"):
        need(git("rev-parse",BASE+":"+p)==git("rev-parse","HEAD:"+p),"protected "+p)
    if mode=="B":
        good=sorted({"M\t"+p for p in MODIFIED}|{"A\t"+p for p in ADDED})
        failures=[good[:-1],good+[good[0]],good+["M\tbackend/src/Crecisol.Api/Program.cs"],good+["A\tdatabase/migrations/unreviewed.sql"]]
        for bad in failures:
            try: scope(bad)
            except AssertionError: continue
            raise AssertionError("scope mutation accepted")
        for old,new in EDITS:
            try: service_exact(expected.replace(new,old,1))
            except AssertionError: continue
            raise AssertionError("context mutation accepted")
        # Check the same list gate used by the historical C05 dispatcher.
        exact=sorted(MODIFIED|ADDED)
        for bad in (exact[:-1],exact+[exact[0]],exact+["backend/src/unreviewed.cs"]):
            try: check_paths(bad)
            except AssertionError: continue
            raise AssertionError("C05 successor scope accepted mutation")
        print(f"PASS I16 B: {len(failures)+len(EDITS)+3} scope, service and C05 dispatch mutations rejected")
    print("PASS I16 "+mode+": exact product and legacy dispatch; protected sources unchanged")
def check_paths(paths):
    expected=MODIFIED|ADDED
    need(len(paths)==len(expected) and set(paths)==expected,"C05 exact I16 successor paths")
def require_current_paths(paths):
    check_paths(paths)
    verify_current("C")
    return len(paths)
@lru_cache(maxsize=1)
def verify_historical_i10():
    # Re-evaluate the original I10 gate in its exact approved candidate tree.
    need(git("merge-base",I10_MERGE,BASE)==I10_MERGE,"I10 approved ancestor")
    need(git("rev-parse",I10_MERGE+"^2")==I10 and
         git("rev-parse",I10+"^{tree}")==I10_TREE and
         git("rev-parse",I10_MERGE+"^{tree}")==I10_TREE,"I10 candidate/merge tree")
    audit="qa/c07_03_i10_scope.py"
    need(git("rev-parse",I10+":"+audit)==git("rev-parse","HEAD:"+audit),"I10 audit blob unchanged")
    env=os.environ.copy()
    for name in ("GITHUB_EVENT_NAME","GITHUB_BASE_REF","GITHUB_REF","GITHUB_SHA"): env.pop(name,None)
    with tempfile.TemporaryDirectory(prefix="c07-i10-history-") as tmp:
        checkout=Path(tmp)/"tree"
        git("worktree","add","--detach",str(checkout),I10)
        try:
            subprocess.run([sys.executable,str(checkout/audit),"B"],cwd=checkout,env=env,check=True)
        finally:
            git("worktree","remove","--force",str(checkout))
    print("PASS I16 historical I10 B unchanged; current I16 scope independently checked")

def verify_historical_i03(mode):
    # Re-execute the original historical auditor on the exact approved tree.
    # Never evaluate its original one-increment gate on an unrelated successor.
    need(git("merge-base",I03_MERGE,BASE)==I03_MERGE,"I03 ancestor")
    need(git("rev-parse",I03_MERGE+"^2")==I03 and git("rev-parse",I03+"^{tree}")==git("rev-parse",I03_MERGE+"^{tree}"),"I03 approved tree")
    need(git("rev-parse",I03+":"+OLD_AUDIT)==git("rev-parse",BASE+":"+OLD_AUDIT),"original auditor provenance")
    env=os.environ.copy()
    for name in ("GITHUB_EVENT_NAME","GITHUB_BASE_REF","GITHUB_REF","GITHUB_SHA"): env.pop(name,None)
    with tempfile.TemporaryDirectory(prefix="c07-i03-history-") as tmp:
        checkout=Path(tmp)/"tree"
        git("worktree","add","--detach",str(checkout),I03)
        try:
            subprocess.run([sys.executable,str(checkout/OLD_AUDIT),mode],cwd=checkout,env=env,check=True)
        finally:
            git("worktree","remove","--force",str(checkout))
    print("PASS I16 preserved original I03 audit "+mode)
if __name__=="__main__":
    need(len(sys.argv)==2,"audit mode")
    if (ROOT/"docs/c07/C07_03_I19_CUOTAS_Y_DEPENDENCIA.md").is_file():
        from c07_03_i19_scope import verify_current as verify_i19, verify_historical_i16
        verify_i19(sys.argv[1])
        verify_historical_i16(sys.argv[1])
    else:
        verify_current(sys.argv[1])
        verify_historical_i03(sys.argv[1])
        verify_historical_i10()

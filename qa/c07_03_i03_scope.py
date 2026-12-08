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
PATHS={TENANT,PLATFORM,TEST,DOC,AUDIT,FLOW}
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
    expected={("M\t" if p in (TENANT,PLATFORM) else "A\t")+p for p in PATHS}
    need(len(lines)==len(expected) and set(lines)==expected,"exact six I03 paths")

def verify_services(tenant,platform,expected):
    need((tenant,platform)==expected,"change beyond exact approved report context boundary")

def main():
    need(len(sys.argv)==2 and sys.argv[1] in ("A","B","C"),"choose audit")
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
        print("PASS C07-03 I03 "+sys.argv[1]+": exact incident receipt changes only, six paths and protected source unchanged.")

if __name__=="__main__": main()

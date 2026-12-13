#!/usr/bin/env python3
"""C07-02 design gate. This validates design, NOT operational security."""
import copy
import json
import os
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
BASE = "e0cd9a0aa6c18d292e2a0dd2a434e11723b9e49f"
AUTHORITY = "DOCUMENTACION_NO_AUTORIZACION_RUNTIME"
CONTROLS = "docs/c07/C07_02_DISENO_CONTROLES.json"
MODEL = "docs/c07/C07_02_MODELO_AMENAZAS_INCIDENTES.json"
SPEC = "docs/c07/C07_02_DISENO_TECNICO.md"
AUDIT = "qa/c07_02_design_audit.py"
WORKFLOW = ".github/workflows/c07-02-design.yml"
PATHS = {CONTROLS, MODEL, SPEC, AUDIT, WORKFLOW}
MATRIX = "docs/c07/C07_01_MATRIZ_REQUISITOS.json"
DEBT = "docs/c06/C06_11_DEPENDENCIAS_NORMATIVAS_V1.json"
REFERENCE_PATHS = {
    "source": "docs/c07/C07_01_FUENTE_CANONICA.json",
    "matrix": MATRIX,
    "debt": DEBT,
    "api": "backend/src/Crecisol.Api/Program.cs",
    "identity": "backend/src/Crecisol.Api/Modules/Identity/OperationalIdentityModule.cs",
    "flow": "backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.cs",
    "ui": "frontend/src/app/identity/identity-api.service.ts",
    "ledger": "database/migrations/024_c06_delegated_role_ledger.sql",
    "catalog": "docs/c06/C06_01_CATALOGO_ACCIONES.json",
    "ci": ".github/workflows/foundation-check.yml",
    "master": "qa/master_source_guard.py",
}
DEBT_IDS = {"authorization.role.assign", "authorization.role.delegate",
            "authorization.role.revoke", "privacy.subject.access", "privacy.subject.rectify",
            "privacy.subject.erase", "privacy.subject.object"}
RULES = {"no_runtime_authority", "deny_by_default", "p0_p1_blocking", "tenant_isolation",
         "no_real_pii", "no_new_routes", "no_new_grants", "no_deployment", "one_active_chapter",
         "no_future_module_activation", "no_fallback_dedicated",
         "unknown_dependency_blocks_affected_task"}
STATE_RULES = {"server_context_only", "default_deny", "cas", "atomic_event", "immutable_evidence",
               "distinct_approver", "approval_bound_to_scope_and_version",
               "authorization_rechecked_at_commit", "no_terminal_reopen",
               "no_grant_from_report", "no_runtime_activation"}
STATES = ["RECEIVED", "TRIAGED", "CONTAINED", "INVESTIGATED", "RECOVERED", "REVIEWED", "CLOSED"]
APPROVED_TARGETS = {"CONTAINED", "RECOVERED", "CLOSED"}
SCOPES = {"C07_LOCAL", "LOCAL_FIXTURE_THEN_DEPENDENT"}
STRIDE = {"Spoofing", "Tampering", "Repudiation", "Information disclosure",
          "Denial of service", "Elevation of privilege"}
LAYERS = {"frontend", "backend", "database", "qa", "governance", "infrastructure_future"}
BUYER_DIMS = ["seguridad y privacidad", "funcionalidad y UX", "rendimiento y accesibilidad",
              "continuidad y recuperación", "mantenibilidad y trazabilidad",
              "integridad comercial y soporte"]
# Source-derived minimum controls, independent of the inverse mapping in the design.
P0_CONTROLS = [
    {"SEC-03"}, {"SEC-03"}, {"SEC-10"}, {"SEC-10"}, {"SEC-04","SEC-11"},
    {"SEC-09"}, {"SEC-11"}, {"SEC-09"}
]
REQUIREMENT_MIN = {
    "C07-REQ-001":{"SEC-01"}, "C07-REQ-002":{"SEC-02"},
    "C07-REQ-003":{"SEC-03","SEC-04"}, "C07-REQ-004":{"SEC-04"},
    "C07-REQ-005":{"SEC-09"}, "C07-REQ-006":{"SEC-05","SEC-09"},
    "C07-REQ-007":{"SEC-10"}, "C07-REQ-008":{"SEC-11"},
    "C07-REQ-009":{"SEC-06","SEC-07"}, "C07-REQ-010":{"SEC-08"},
    "C07-X-001":{"SEC-01","SEC-13"}, "C07-X-002":{"SEC-08"},
    "C07-X-003":{"SEC-04","SEC-05","SEC-11"}, "C07-X-004":{"SEC-06","SEC-08"},
    "C07-X-005":{"SEC-04","SEC-13"}, "C07-X-006":{"SEC-03","SEC-06","SEC-13"},
    "C07-X-007":{"SEC-12"},
}
REQUIREMENT_MIN.update({f"C07-P0-{i+1:03}": c for i,c in enumerate(P0_CONTROLS)})
CROSS_MIN = {
    "TEN-001":{"SEC-03"}, "TEN-002":{"SEC-03"}, "TEN-008":{"SEC-06"},
    "TEN-009":{"SEC-06"}, "TEN-010":{"SEC-03","SEC-06"},
    "TEN-021":{"SEC-03"}, "TEN-032":{"SEC-03","SEC-09"},
    "D-00":{"SEC-03"}, "D-01":{"SEC-03","SEC-09"}, "D-02":{"SEC-03"},
    "COM-T04":{"SEC-10"}, "COM-T07":{"SEC-03"}, "COM-T09":{"SEC-03"},
    "COM-T10":{"SEC-03"}, "COM-T14":{"SEC-04","SEC-11"}, "COM-T15":{"SEC-02","SEC-03"},
    "COM-T17":{"SEC-03","SEC-08"}, "COM-T18":{"SEC-13"},
}
RUNBOOK_NAMES = ["Credenciales comprometidas", "Fuga entre tenants", "Ransomware",
                 "Corrupción de base de datos", "Caída de VPS o servicio"]


def need(ok, reason):
    if not ok:
        raise AssertionError("C07-02 NO-GO: " + reason)


def git(*args):
    return subprocess.check_output(["git", *args], cwd=ROOT, text=True).strip()


def unique_pairs(pairs):
    result = {}
    for k,v in pairs:
        need(k not in result, "duplicate JSON key " + k)
        result[k] = v
    return result


def read_json(path):
    return json.loads((ROOT/path).read_text(encoding="utf-8"), object_pairs_hook=unique_pairs)


def ids(rows, expected, label):
    result = {r["id"]:r for r in rows}
    need(len(rows)==len(result) and set(result)==set(expected), "exact unique " + label)
    return result


def nonempty(value, label, minimum=10):
    need(isinstance(value,str) and len(value.strip()) >= minimum, "missing " + label)


def references(values, allowed, label, empty=False):
    need(isinstance(values,list) and (empty or bool(values)) and len(values)==len(set(values))
         and set(values)<=set(allowed), "invalid references " + label)


def identity(obj):
    need(obj["schema_version"] == 1 and obj["chapter"]=="C07" and obj["microtask"]=="C07-02"
         and obj["baseline_dev_sha"]==BASE and obj["authority"]==AUTHORITY
         and obj["status"]=="DESIGNED_NOT_IMPLEMENTED", "design identity / authority")


def validate_design(d, matrix):
    identity(d)
    need(d["quality_minimum_per_dimension"]==9.5, "quality threshold")
    need(d["rules"]==dict.fromkeys(RULES,True), "mandatory policy")
    need(set(d["scope_values"])==SCOPES and len(d["scope_values"])==2, "scope labels")
    references(d["c06_open_obligations"],DEBT_IDS,"C06 obligations")
    need(set(d["c06_open_obligations"])==DEBT_IDS,"C06 obligations missing")
    refs = d["references"]
    need(set(refs)==set(REFERENCE_PATHS),"reference inventory")
    for key,p in REFERENCE_PATHS.items():
        need(refs[key]["path"]==p and len(refs[key]["blob"])==40 and
             all(x in "0123456789abcdef" for x in refs[key]["blob"]), "reference pin " + key)
    req = ids(matrix["requirements"],REQUIREMENT_MIN,"source requirements")
    ct = ids(d["controls"], [f"SEC-{i:02}" for i in range(1,14)], "security controls")
    for cid,c in ct.items():
        need(c["status"]=="DESIGNED_NOT_RUNTIME_VERIFIED" and c["scope"] in SCOPES,
             "control not runtime verified " + cid)
        references(c["requirements"],req,cid+" source")
        references(c["layers"],LAYERS,cid+" layers")
        need("qa" in c["layers"],"QA required " + cid)
        references(c["existing_references"],refs,cid+" references",empty=True)
        references(c["dependencies"],[f"C{i:02}" for i in range(1,38)],cid+" chapters",empty=True)
        nonempty(c["name"],cid+" name",3)
        nonempty(c["owner"],cid+" owner",3)
        nonempty(c["design"],cid+" design",40)
        for typ in ("positive","negative"):
            need(isinstance(c[typ],list) and len(c[typ])>=1, cid+" test "+typ)
            for item in c[typ]: nonempty(item,cid+" "+typ,20)
        for target in c["measurement_targets"]: nonempty(target,cid+" target",20)
    for cid in ("SEC-09","SEC-10","SEC-11","SEC-12"):
        need(ct[cid]["scope"]=="LOCAL_FIXTURE_THEN_DEPENDENT", "no early module activation "+cid)
    need(all(ct[c]["scope"]=="C07_LOCAL" for c in set(ct)-{"SEC-09","SEC-10","SEC-11","SEC-12"}),
         "local control scope")
    coverage = ids(d["requirement_coverage"],req,"requirement design coverage")
    for rid,row in coverage.items():
        actual={cid for cid,c in ct.items() if rid in c["requirements"]}
        references(row["controls"],ct,rid)
        need(set(row["controls"])==actual and REQUIREMENT_MIN[rid]<=actual,
             "bidirectional control coverage "+rid)
        need(row["source_indices"]==req[rid]["source_indices"] and row["status"]=="DESIGN_ONLY",
             "source drift/runtime claim "+rid)
    original = {r["id"]:r for r in matrix["transversal_acceptance"]}
    need(len(original)==28,"canonical cross count")
    cross = ids(d["transversal_acceptance"],original,"cross criteria")
    for rid,row in cross.items():
        for key in ("criterion","source_indices","phase"):
            need(row[key]==original[rid][key],"cross source drift "+rid)
        references(row["controls"],ct,rid)
        need(CROSS_MIN.get(rid,set())<=set(row["controls"]),"cross control "+rid)
        need(row["status"]=="NOT_EXECUTED_C07","cross not tested "+rid)
    b=d["buyer_assessment"]
    need(b["status"]=="NOT_RECOMMENDED_FOR_PURCHASE_YET" and b["minimum_per_dimension"]==9.5
         and b["dimensions"]==BUYER_DIMS, "purchase decision not yet evidenced")
    need(set(b["hard_gates"])=={"no P0/P1","no cross-tenant leaks","no untested required controls",
         "no fictitious grades","no real charges or deployment during current scope"},"buyer hard gates")
    nonempty(b["reason"],"buyer reason",30); nonempty(b["evaluation"],"buyer evaluation",30)
    return ct,req


def validate_model(m,d,matrix):
    identity(m)
    ct,req=validate_design(d,matrix)
    actors=ids(m["actors"],[f"ACT-{i:02}" for i in range(1,8)],"actors")
    for a in actors.values(): nonempty(a["description"],"actor description",20)
    bd=ids(m["boundaries"],[f"TB-{i:02}" for i in range(1,11)],"trust boundaries")
    for b in bd.values():
        for key in ("from","to","rule"): nonempty(b[key],"boundary "+key,3 if key!="rule" else 25)
        references(b["controls"],ct,b["id"])
    assets=ids(m["assets"],[f"AS-{i:02}" for i in range(1,12)],"assets")
    for a in assets.values():
        need(a["classification"] in {"RESTRINGIDO","PERSONAL","INTERNO"},"asset classification")
        nonempty(a["name"],"asset name",3)
        references(a["boundary"],bd,a["id"])
    expected=[f"R-P0-{i:02}" for i in range(1,9)]+[f"R-{i:02}" for i in range(9,19)]
    risks=ids(m["risks"],expected,"risk inventory")
    all_stride=set()
    for rid,r in risks.items():
        need(r["source"] in req and r["actor"] in actors and r["scope"] in SCOPES,"risk scope "+rid)
        references(r["assets"],assets,rid+" assets")
        references(r["boundaries"],bd,rid+" boundaries")
        references(r["controls"],ct,rid+" controls")
        references(r["stride"],STRIDE,rid+" STRIDE")
        all_stride.update(r["stride"])
        need(r["status"]=="DESIGN_RISK_NOT_RUNTIME_FINDING" and r["residual"]=="UNASSESSED_UNTIL_TEST"
             and r["gate"]=="BLOCK_IF_APPLICABLE_UNMITIGATED","risk falsely mitigated "+rid)
        nonempty(r["threat"],rid+" threat")
        nonempty(r["owner"],rid+" owner",3); nonempty(r["negative"],rid+" test",25)
        if rid.startswith("R-P0-"):
            i=int(rid[-2:]); need(r["source"]==f"C07-P0-{i:03}" and r["severity"]=="P0"
                                  and P0_CONTROLS[i-1]<=set(r["controls"]),"P0 drift "+rid)
            need(r["scope"]==("C07_LOCAL" if i<=2 else "LOCAL_FIXTURE_THEN_DEPENDENT"),"P0 surface "+rid)
        else: need(r["severity"]=="P1_CANDIDATE","unverified severity "+rid)
    need(all_stride==STRIDE,"all six STRIDE categories")
    sm=m["state_machine"]
    need(sm["states"]==STATES and sm["initial"]==STATES[0] and sm["terminal"]==STATES[-1]
         and sm["scope"]=="LOCAL_SYNTHETIC_MODEL_ONLY","incident states")
    need(sm["rules"]==dict.fromkeys(STATE_RULES,True),"incident authority / lifecycle rules")
    need(set(sm["independent_approval"])==APPROVED_TARGETS and len(sm["independent_approval"])==3,
         "independent approval targets")
    need(sm["required_context"]==["realm","verified_tenant_if_tenant_realm","actor_id","session_revision",
        "action","resource_scope","policy_revision","database_utc","expected_version","idempotency_key"],
         "trusted context fields")
    transitions=sm["transitions"]
    need([(x["from"],x["to"]) for x in transitions]==list(zip(STATES,STATES[1:])),
         "no skip, rollback or terminal reopen")
    required_sets=[
        {"classification","impact_scope","owner","evidence_manifest"},
        {"mitigation_plan","reason","fresh_mfa","independent_approval","evidence_manifest"},
        {"evidence_manifest","root_cause_or_known_unknown","impact_scope","communication_record"},
        {"recovery_test","integrity_check","fresh_mfa","independent_approval","evidence_manifest"},
        {"postmortem","remediation_owner","followup_deadline","communication_record","residual_risk"},
        {"recovery_test","integrity_check","postmortem","no_open_p0_p1","fresh_mfa",
         "independent_approval","evidence_manifest","communication_record"},
    ]
    for i,t in enumerate(transitions):
        need(t["actor"]=="ACT-04" and t["approver"]==("ACT-05" if t["to"] in APPROVED_TARGETS else None),
             "transition actor/approver")
        need(required_sets[i]<=set(t["requires"]) and len(t["requires"])==len(set(t["requires"])),
             "transition evidence missing "+t["to"])
        nonempty(t["effect"],t["to"]+" effect",20)
    books=ids(m["runbooks"],[f"RB-{i:02}" for i in range(1,6)],"five runbooks")
    for i,b in enumerate(books.values()):
        need(b["name"]==RUNBOOK_NAMES[int(b["id"][-2:])-1] and b["scope"]=="LOCAL_SYNTHETIC_SIMULATION"
             and b["status"]=="DESIGNED_NOT_DRILLED","runbook identity/activation")
        for key in ("trigger","triage","containment","preservation","investigation","communication",
                    "recovery","closure","negative_test"): nonempty(b[key],b["id"]+" "+key,20)
        references(b["controls"],ct,b["id"]+" controls")
        need("SEC-07" in b["controls"],"incident lifecycle runbook")
    uc=m["uc_scope"]
    need(uc["ids"]==[f"UC-{i:03}" for i in range(19,36)] and uc["status"]=="FIXTURE_CONTRACT_ONLY",
         "UC-019..035 scope")
    references(uc["controls"],ct,"UC controls")
    need("SEC-12" in uc["controls"],"UC transversal coverage")


def scope_guard(lines):
    need(len(lines)==5 and set(lines)=={"A\t"+p for p in PATHS}, "exact five added design/audit paths")


def verify_scope(d):
    if (ROOT / "docs/c07/C07_06_I02_SAST.md").is_file():
        from c07_06_i02_regression_scope import verify_historical_c07_02
        verify_historical_c07_02()
        return
    subprocess.run(["git","merge-base","--is-ancestor",BASE,"HEAD"],cwd=ROOT,check=True)
    event=os.environ.get("GITHUB_EVENT_NAME")
    if event=="pull_request":
        need(os.environ.get("GITHUB_BASE_REF")=="dev","target dev only")
        need(git("merge-base","origin/dev","HEAD")==BASE,"PR baseline")
    elif event=="push":
        need(os.environ.get("GITHUB_REF")=="refs/heads/dev","POST dev only")
        need(git("rev-parse","HEAD^")==BASE,"exact merge first parent")
        need(git("rev-parse","HEAD^{tree}")==git("rev-parse","HEAD^2^{tree}"),"merged tree")
    else:
        need(event is None,"unsupported event")
    scope_guard(git("diff","--name-status","--no-renames",BASE,"HEAD").splitlines())
    for key,r in d["references"].items():
        path=r["path"]
        need(path==REFERENCE_PATHS[key] and (ROOT/path).is_file(),"existing reference "+key)
        need(git("rev-parse",BASE+":"+path)==r["blob"]==git("rev-parse","HEAD:"+path),
             "reference blob drift "+key)
    for path in ("docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.docx",
                 "docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.pdf","docs/MASTER_REFERENCE.md",
                 "AGENTS.md",".agents/skills/crecisol-project-governance/SKILL.md",
                 "docs/ESTADO_VIGENTE_CAPITULOS.md"):
        need(git("rev-parse",BASE+":"+path)==git("rev-parse","HEAD:"+path),"protected path "+path)
    spec=(ROOT/SPEC).read_text(encoding="utf-8")
    for term in ("9.5/10","P0/P1","SHARED","DEDICATED","C07-03","C07-08","CAS","RPO","RTO",
                 "CSP","CSRF","Rollback","NO RECOMENDADO TODAVÍA","N/A","reportIncident"):
        need(term in spec,"missing design decision "+term)


def verify_debt():
    rows=[a for a in read_json(DEBT)["actions"] if a.get("c06_obligation")]
    need(len(rows)==7 and {r["action_id"] for r in rows}==DEBT_IDS and
         all(r["status"]=="closed_not_activated" for r in rows),"C06 unresolved authority retained")
    need(git("rev-parse",BASE+":"+DEBT)==git("rev-parse","HEAD:"+DEBT),"debt unchanged")


def negative_tests(d,m,matrix):
    cases=[]
    def da(name,change):
        altered=copy.deepcopy(d); change(altered)
        cases.append((name,lambda x=altered:validate_model(m,x,matrix)))
    def ma(name,change):
        altered=copy.deepcopy(m); change(altered)
        cases.append((name,lambda x=altered:validate_model(x,d,matrix)))
    da("drop requirement",lambda x:x["requirement_coverage"].pop())
    da("drop control",lambda x:x["controls"].pop())
    da("fake runtime evidence",lambda x:x["controls"][0].update(status="PASS"))
    da("remove negative test",lambda x:x["controls"][0].update(negative=[]))
    da("lower score",lambda x:x.update(quality_minimum_per_dimension=9))
    da("allow default grant",lambda x:x["rules"].update(deny_by_default=False))
    da("waive P0/P1",lambda x:x["rules"].update(p0_p1_blocking=False))
    da("cross-tenant allowed",lambda x:x["rules"].update(tenant_isolation=False))
    da("allow DEDICATED fallback",lambda x:x["rules"].update(no_fallback_dedicated=False))
    da("C06 obligation lost",lambda x:x["c06_open_obligations"].pop())
    da("activate future payment",lambda x:x["controls"][9].update(scope="C07_LOCAL"))
    da("missing cross",lambda x:x["transversal_acceptance"].pop())
    da("change TEN acceptance",lambda x:x["transversal_acceptance"][0].update(criterion="allowed"))
    da("fake cross PASS",lambda x:x["transversal_acceptance"][0].update(status="PASS"))
    da("buyer without product evidence",lambda x:x["buyer_assessment"].update(status="RECOMMENDED"))
    da("buyer risk gate waived",lambda x:x["buyer_assessment"]["hard_gates"].pop())
    da("unrecognized source path",lambda x:x["references"]["api"].update(path="backend/unreviewed.cs"))
    da("runtime authority",lambda x:x.update(authority="RUNTIME"))
    ma("drop P0",lambda x:x["risks"].pop(0))
    ma("downgrade P0",lambda x:x["risks"][0].update(severity="P1"))
    ma("fake residual mitigation",lambda x:x["risks"][0].update(residual="SAFE"))
    ma("missing risk owner",lambda x:x["risks"][0].update(owner=""))
    ma("missing trust boundary",lambda x:x["boundaries"].pop())
    ma("unregistered asset",lambda x:x["risks"][0]["assets"].append("AS-99"))
    ma("drop runbook",lambda x:x["runbooks"].pop())
    ma("skip recovery",lambda x:x["state_machine"]["transitions"][3].update(to="CLOSED"))
    ma("same actor approves",lambda x:x["state_machine"]["transitions"][1].update(approver="ACT-04"))
    ma("close without recovery",lambda x:x["state_machine"]["transitions"][-1]["requires"].remove("recovery_test"))
    ma("close with open P0",lambda x:x["state_machine"]["transitions"][-1]["requires"].remove("no_open_p0_p1"))
    ma("no transaction audit",lambda x:x["state_machine"]["rules"].update(atomic_event=False))
    ma("terminal reopen",lambda x:x["state_machine"]["rules"].update(no_terminal_reopen=False))
    ma("report grants",lambda x:x["state_machine"]["rules"].update(no_grant_from_report=False))
    ma("missing UC",lambda x:x["uc_scope"]["ids"].pop())
    ma("claim incident drill",lambda x:x["runbooks"][0].update(status="PASS"))
    good=sorted("A\t"+p for p in PATHS); scope_guard(good)
    for bad in (good[:-1],good+[good[0]],good+["M\tbackend/unreviewed.cs"],
                ["M"+good[0][1:]]+good[1:]):
        cases.append(("scope mutation",lambda b=bad:scope_guard(b)))
    for name,run in cases:
        try: run()
        except AssertionError: continue
        raise AssertionError("hostile design mutation accepted: "+name)
    return len(cases)


def main():
    need(len(sys.argv)==2 and sys.argv[1] in ("A","B","C"),"select A/B/C")
    mode=sys.argv[1]
    d,m,matrix=read_json(CONTROLS),read_json(MODEL),read_json(MATRIX)
    validate_model(m,d,matrix)
    if mode=="A":
        print("PASS C07-02 A: 25/25 requirements, 28/28 cross criteria, 13 controls, 8 P0, 5 runbooks, 17 UC; DESIGN ONLY.")
    elif mode=="B":
        verify_debt()
        count=negative_tests(d,m,matrix)
        print(f"PASS C07-02 B: {count}/{count} hostile design mutations rejected, 18 risks, 10 trust boundaries, 7 actors, 11 assets, 6 STRIDE classes, 7 states, 6 transitions. Not runtime penetration testing.")
    else:
        verify_scope(d); verify_debt()
        print("PASS C07-02 C: exact five new files, 11 pinned reference blobs, phase/architecture boundaries, rollback and purchase rubric; no product changes. Runtime/UX/DB N/A for design only.")


if __name__=="__main__":
    main()

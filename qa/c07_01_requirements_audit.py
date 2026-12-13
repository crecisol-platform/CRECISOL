#!/usr/bin/env python3
"""C07-01 documentary audit. No runtime permission or deployment authority."""
import copy
import hashlib
import json
import os
import re
import subprocess
import sys
import zipfile
import c07_06_safe_xml as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
BASE = "bbad092532015415e0c1c89191fc48a93646aa51"
WORD = "docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.docx"
WORD_SHA = "ea5afc89e74915a9b18b9753ddb832f4be8e5d00f5e66b0f008e02e03476444c"
WORD_BLOB = "fe7aaab60b603f1844e18666e2f99c0ea97e86e9"
SOURCE = "docs/c07/C07_01_FUENTE_CANONICA.json"
MATRIX = "docs/c07/C07_01_MATRIZ_REQUISITOS.json"
SPEC = "docs/c07/C07_01_ESPECIFICACION.md"
AUDIT = "qa/c07_01_requirements_audit.py"
WORKFLOW = ".github/workflows/c07-01-requirements.yml"
ALLOWED = {SOURCE, MATRIX, SPEC, AUDIT, WORKFLOW}
DEBT = "docs/c06/C06_11_DEPENDENCIAS_NORMATIVAS_V1.json"
TEN = ("TEN-001", "TEN-002", "TEN-008", "TEN-009", "TEN-010", "TEN-021", "TEN-032")
COMMERCIAL = tuple(f"COM-T{i:02}" for i in range(1, 19))
OBLIGATIONS = {"authorization.role.assign", "authorization.role.delegate",
               "authorization.role.revoke", "privacy.subject.access",
               "privacy.subject.rectify", "privacy.subject.erase", "privacy.subject.object"}
RULES = {"no_runtime_authority", "no_new_routes", "no_deployment", "no_real_pii",
         "deny_by_default", "p0_p1_blocking", "tenant_isolation", "one_active_chapter",
         "unknown_dependency_blocks_affected_task"}
AUTHORITY = "DOCUMENTACION_NO_AUTORIZACION_RUNTIME"
W = "{http://schemas.openxmlformats.org/wordprocessingml/2006/main}"


def need(condition, message):
    if not condition:
        raise AssertionError("C07-01 NO-GO: " + message)


def git(*args):
    return subprocess.check_output(["git", *args], cwd=ROOT, text=True).strip()


def load(path):
    def unique_keys(pairs):
        result = {}
        for key, value in pairs:
            need(key not in result, "duplicate JSON key: " + key)
            result[key] = value
        return result
    return json.loads((ROOT / path).read_text(encoding="utf-8"), object_pairs_hook=unique_keys)


def extract_word():
    raw = (ROOT / WORD).read_bytes()
    need(hashlib.sha256(raw).hexdigest() == WORD_SHA, "approved Word SHA-256")
    need(hashlib.sha1(b"blob " + str(len(raw)).encode() + b"\0" + raw).hexdigest() == WORD_BLOB,
         "approved Word blob")
    with zipfile.ZipFile(ROOT / WORD) as z:
        need(z.testzip() is None, "Word ZIP integrity")
        tree = ET.from_zip(z, "word/document.xml")
    return ["".join(n.text or "" for n in p.iter(W + "t")) for p in tree.iter(W + "p")]


def excerpt(paragraphs, start, stop):
    return [{"index": i, "text": paragraphs[i]} for i in range(start, stop)]


def indexed(paragraphs, identifiers):
    rows = []
    for ident in identifiers:
        hits = [i for i, value in enumerate(paragraphs) if value == ident]
        need(len(hits) == 1, "missing/duplicate source identifier " + ident)
        i = hits[0]
        rows.append({"id": ident, "paragraphs": excerpt(paragraphs, i, i + 3)})
    return rows


def validate_source(source, paragraphs):
    need(source["authority"] == AUTHORITY and source["chapter"] == "C07" and
         source["microtask"] == "C07-01" and source["baseline_dev_sha"] == BASE and
         source["schema_version"] == 1, "source metadata")
    expected = {"path": WORD, "blob_sha": WORD_BLOB, "sha256": WORD_SHA,
                "indexing": "zero-based all w:p in document.xml including cells",
                "start_index": 1972, "end_exclusive": 2071}
    need(source["master"] == expected, "master metadata")
    need(paragraphs[1972] == "CAPÍTULO 07 DE 37 | FUENTE + IMPLEMENTACIÓN + AUDITORÍA"
         and paragraphs[2071] == "CAPÍTULO 08 DE 37 | FUENTE + IMPLEMENTACIÓN + AUDITORÍA",
         "chapter boundaries")
    need(source["chapter_paragraphs"] == excerpt(paragraphs, 1972, 2071),
         "all 99 original chapter paragraphs must match exactly")
    need(source["tenant_tests"] == indexed(paragraphs, TEN), "all seven TEN rows")
    need(source["transversal_context"] == excerpt(paragraphs, 1204, 1217),
         "D-00/D-01/D-02 authoritative context")
    need(source["commercial_context"] == indexed(paragraphs, COMMERCIAL), "all 18 COM-T rows")
    need(paragraphs[2059] == "C07-01 Extraer / C07-02 Diseñar / C07-03 Codificar / C07-04 Probar / C07-05 Auditar A / C07-06 Auditar B / C07-07 Auditar C / C07-08 Acta.",
         "canonical phase order")


def expected_groups():
    groups = {}
    for i in range(10):
        groups[f"C07-REQ-{i+1:03}"] = list(range(1979 + i*3, 1982 + i*3))
    for i in range(8):
        groups[f"C07-P0-{i+1:03}"] = list(range(2013 + i*3, 2016 + i*3))
    groups.update({
        "C07-X-001": list(range(1972,1979)) + list(range(2009,2013)) +
                     list(range(2037,2041)) + list(range(2050,2061)) + [2067,2070],
        "C07-X-002": [2041,2042],
        "C07-X-003": [2043,2044],
        "C07-X-004": [2045,2046],
        "C07-X-005": [2047,2048,2049],
        "C07-X-006": list(range(2061,2067)),
        "C07-X-007": [2068,2069],
    })
    return groups


def validate_matrix(matrix, source):
    need(matrix["schema_version"] == 1 and matrix["authority"] == AUTHORITY
         and matrix["chapter"] == "C07" and matrix["microtask"] == "C07-01"
         and matrix["baseline_dev_sha"] == BASE and matrix["source_path"] == SOURCE,
         "matrix identity")
    need(matrix["status"] == "REQUIREMENTS_EXTRACTED_NOT_IMPLEMENTED" and
         matrix["quality_minimum_per_dimension"] == 9.5, "no runtime or fictitious certification")
    need(matrix["phase_boundaries"] == [
        "C07-01 extracción", "C07-02 diseño", "C07-03 codificación", "C07-04 pruebas",
        "C07-05 auditoría A", "C07-06 auditoría B", "C07-07 auditoría C", "C07-08 acta"],
        "phase boundaries")
    need(matrix["rules"] == dict.fromkeys(RULES, True), "all safety rules retained")
    need(len(matrix["c06_open_obligations"]) == 7 and
         set(matrix["c06_open_obligations"]) == OBLIGATIONS, "C06 debt cannot disappear")
    expected = expected_groups()
    chapter = {p["index"]: p["text"] for p in source["chapter_paragraphs"]}
    references = set(matrix["reference_paths"].values())
    entries = matrix["requirements"]
    need(len(entries) == 25 and {e["id"] for e in entries} == set(expected), "25 unique groups")
    coverage = []
    for row in entries:
        indices = row["source_indices"]
        need(indices == expected[row["id"]], "exact trace group " + row["id"])
        coverage.extend(indices)
        need(row["title"] == chapter[indices[0]], "traceable title " + row["id"])
        need(row["status"] == "SPECIFIED_NOT_C07_RUNTIME_VERIFIED", "runtime claim " + row["id"])
        need("qa" in row["layers"] and set(row["layers"]) <=
             {"frontend","backend","database","qa","governance","infrastructure_future"},
             "layer separation " + row["id"])
        need(isinstance(row["accountable_role"], str) and len(row["accountable_role"].strip()) >= 3,
             "missing accountable role " + row["id"])
        for k in ("scope", "acceptance_positive", "acceptance_negative"):
            need(isinstance(row[k],str) and len(row[k].strip()) >= 12, "missing " + k + " " + row["id"])
        need(set(row["existing_reference_paths"]) <= references, "unregistered path")
        need(all(re.fullmatch(r"C(?:0[1-9]|[12][0-9]|3[0-7])", dep) for dep in row["dependencies"]),
             "invalid chapter dependency")
    need(len(coverage) == 99 and len(set(coverage)) == 99 and set(coverage) == set(chapter),
         "99/99 unique coverage")
    cross = {}
    for row in source["tenant_tests"] + source["commercial_context"]:
        cross[row["id"]] = ([p["index"] for p in row["paragraphs"]], row["paragraphs"][2]["text"])
    lookup = {p["index"]: p["text"] for p in source["transversal_context"]}
    for i, ident in enumerate(("D-00","D-01","D-02")):
        first = 1208 + 3*i
        cross[ident] = (list(range(first,first+3)), lookup[first+1])
    criteria = matrix["transversal_acceptance"]
    need(len(criteria) == 28 and {r["id"] for r in criteria} == set(cross), "28 unique cross criteria")
    for row in criteria:
        need((row["source_indices"], row["criterion"]) == cross[row["id"]], "cross trace " + row["id"])
        need(row["status"] == "NOT_EXECUTED_C07", "cross criterion not executed")
        expected_phase = ("C07-04_OR_DEPENDENT_SURFACE" if row["id"] in TEN else
                          "DEPENDENT_MODULE_ACCEPTANCE" if row["id"] in COMMERCIAL else
                          "C07_DESIGN_AND_ACCEPTANCE")
        need(row["phase"] == expected_phase and len(row["rule"].strip()) >= 20, "cross boundary")


def debt_guard():
    actions = [a for a in load(DEBT)["actions"] if a.get("c06_obligation")]
    need(len(actions) == 7 and {a["action_id"] for a in actions} == OBLIGATIONS,
         "C06 debt identity")
    need(all(a["status"] == "closed_not_activated" for a in actions), "C06 unauthorized activation")
    need(git("rev-parse", BASE + ":" + DEBT) == git("rev-parse", "HEAD:" + DEBT),
         "C06 debt file altered")


def scope_guard(lines):
    need(len(lines) == 5 and set(lines) == {"A\t" + p for p in ALLOWED},
         "exact five added documentary/audit paths, no product change")


def check_scope(matrix):
    if (ROOT / "docs/c07/C07_06_I02_SAST.md").is_file():
        from c07_06_i02_regression_scope import verify_historical_c07_01
        verify_historical_c07_01()
        return
    subprocess.run(["git","merge-base","--is-ancestor",BASE,"HEAD"],cwd=ROOT,check=True)
    event = os.environ.get("GITHUB_EVENT_NAME")
    if event == "pull_request":
        need(os.environ.get("GITHUB_BASE_REF") == "dev", "PR targets dev")
    elif event == "push":
        need(os.environ.get("GITHUB_REF") == "refs/heads/dev", "POST targets dev")
        need(git("rev-parse","HEAD^") == BASE, "exact merge baseline")
        need(git("rev-parse","HEAD^{tree}") == git("rev-parse","HEAD^2^{tree}"),
             "merged tree matches candidate")
    else:
        need(event is None, "unsupported event")
    scope_guard(git("diff","--name-status","--no-renames",BASE,"HEAD").splitlines())
    for path in matrix["reference_paths"].values():
        need(path not in ALLOWED and not path.startswith("/") and ".." not in Path(path).parts,
             "unsafe source reference")
        need((ROOT / path).is_file(), "missing existing reference " + path)
        need(git("rev-parse",BASE+":"+path)==git("rev-parse","HEAD:"+path),
             "reference changed " + path)
    for path in (WORD,"docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.pdf",
                 "docs/MASTER_REFERENCE.md","AGENTS.md",
                 ".agents/skills/crecisol-project-governance/SKILL.md"):
        need(git("rev-parse",BASE+":"+path)==git("rev-parse","HEAD:"+path),
             "protected source changed " + path)
    spec = (ROOT / SPEC).read_text(encoding="utf-8")
    for token in ("9.5/10","99/99","C07-02","C07-08","P0/P1","N/A","Rollback"):
        need(token in spec, "missing documentary boundary " + token)


def negative_tests(source, matrix, paragraphs):
    cases = []
    def source_attack(name, mutate):
        altered = copy.deepcopy(source)
        mutate(altered)
        cases.append((name, lambda a=altered: validate_source(a, paragraphs)))
    def matrix_attack(name, mutate):
        altered = copy.deepcopy(matrix)
        mutate(altered)
        cases.append((name, lambda a=altered: validate_matrix(a, source)))
    source_attack("omit paragraph", lambda s: s["chapter_paragraphs"].pop())
    source_attack("replace requirement text", lambda s: s["chapter_paragraphs"][3].update(text=""))
    source_attack("change Word hash", lambda s: s["master"].update(sha256="0"*64))
    source_attack("omit TEN", lambda s: s["tenant_tests"].pop())
    source_attack("omit D precedence", lambda s: s["transversal_context"].pop())
    source_attack("omit COM", lambda s: s["commercial_context"].pop())
    source_attack("runtime authority", lambda s: s.update(authority="RUNTIME"))
    matrix_attack("omit P0", lambda m: m["requirements"].pop(10))
    matrix_attack("duplicate group", lambda m: m["requirements"].append(m["requirements"][0]))
    matrix_attack("wrong source index", lambda m: m["requirements"][0]["source_indices"].__setitem__(0,1978))
    matrix_attack("empty accountable role", lambda m: m["requirements"][0].update(accountable_role=""))
    matrix_attack("empty negative", lambda m: m["requirements"][0].update(acceptance_negative=""))
    matrix_attack("fake runtime pass", lambda m: m["requirements"][0].update(status="PASS"))
    matrix_attack("fake certification", lambda m: m.update(status="CERTIFIED"))
    matrix_attack("lower quality", lambda m: m.update(quality_minimum_per_dimension=9))
    matrix_attack("remove C06 debt", lambda m: m["c06_open_obligations"].pop())
    matrix_attack("disable default denial", lambda m: m["rules"].update(deny_by_default=False))
    matrix_attack("waive P0/P1", lambda m: m["rules"].update(p0_p1_blocking=False))
    matrix_attack("allow deployment", lambda m: m["rules"].update(no_deployment=False))
    matrix_attack("omit cross criterion", lambda m: m["transversal_acceptance"].pop())
    matrix_attack("fake cross pass", lambda m: m["transversal_acceptance"][0].update(status="PASS"))
    matrix_attack("alter cross criterion", lambda m: m["transversal_acceptance"][0].update(criterion="ALLOW"))
    matrix_attack("advance phase", lambda m: m["phase_boundaries"].pop(0))
    matrix_attack("unregistered reference", lambda m: m["requirements"][0]["existing_reference_paths"].append("backend/unreviewed.cs"))
    good = sorted("A\t"+p for p in ALLOWED)
    scope_guard(good)
    for bad in (good[:-1],good+[good[0]],good+["M\tbackend/unreviewed.cs"],
                ["M"+good[0][1:]]+good[1:]):
        cases.append(("scope mutation",lambda b=bad:scope_guard(b)))
    for name, run in cases:
        try:
            run()
        except AssertionError:
            continue
        raise AssertionError("hostile mutation accepted: "+name)
    return len(cases)


def main():
    need(len(sys.argv)==2 and sys.argv[1] in ("A","B","C"), "select audit A/B/C")
    mode = sys.argv[1]
    paragraphs = extract_word()
    source, matrix = load(SOURCE), load(MATRIX)
    validate_source(source, paragraphs)
    validate_matrix(matrix, source)
    if mode == "A":
        print("PASS C07-01 A: exact approved Word, 99/99 paragraphs, 10 capabilities, 8 P0, 7 supplementary groups, 28 cross criteria, 8 phases.")
    elif mode == "B":
        debt_guard()
        count = negative_tests(source, matrix, paragraphs)
        print(f"PASS C07-01 B: {count}/{count} hostile documentary mutations rejected; seven C06 debts closed/not activated, all safety rules intact.")
    else:
        check_scope(matrix)
        debt_guard()
        print("PASS C07-01 C: exact five new files, protected reference blobs unchanged, phase and layer boundaries, rollback documented. Product build/UI/DB N/A: no product changes.")


if __name__ == "__main__":
    main()

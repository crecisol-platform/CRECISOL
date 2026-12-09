#!/usr/bin/env python3
"""Exact new I11 QA surface; no product changes or legacy auditor exemptions."""
import os
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[1]
BASE = "2e6e182b7ac4e43f689b9385629f5a10cf5d9be3"
BASE_TREE = "bf99149f16895b43583cca3376210fae74d085f9"
BASE_PARENTS = ["937dc36d8aa155811314c029b5fb7643b9badbcd", "4ca319731fff1ae2c61baa88d3e6738771adf59c"]
RUNNER = "qa/c07_03_i11_live_composition.py"
AUDIT = "qa/c07_03_i11_scope.py"
DOC = "docs/c07/C07_03_I11_COMPOSICION_HTTP.md"
FLOW = ".github/workflows/c07-03-i11-composition-http.yml"
PATHS = {RUNNER, AUDIT, DOC, FLOW}
PROTECTED = (
    "docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.docx", "docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.pdf",
    "docs/MASTER_REFERENCE.md", "docs/ESTADO_VIGENTE_CAPITULOS.md",
    "docs/c07/C07_01_FUENTE_CANONICA.json", "docs/c07/C07_02_DISENO_CONTROLES.json",
    "docs/c06/C06_11_DEPENDENCIAS_NORMATIVAS_V1.json",
    "backend/src/Crecisol.Api/Program.cs",
    "backend/src/Crecisol.Api/Contracts/PublicBrandRequestValidator.cs",
    "backend/src/Crecisol.Api/Configuration/C06SafeRuntimeLoggerProvider.cs",
    "backend/src/Crecisol.Api/Modules/Identity/OperationalIdentityModule.cs",
    "backend/tests/Crecisol.C07HttpBoundary.ContractsTests/Program.cs",
    "qa/c07_03_i10_scope.py", "frontend/package-lock.json",
)


def need(ok, why):
    if not ok:
        raise AssertionError("C07 I11 NO-GO: " + why)


def git(*args):
    return subprocess.check_output(["git", *args], cwd=ROOT, text=True).strip()


def scope(lines):
    expected = {"A\t" + path for path in PATHS}
    need(len(lines) == len(expected) and set(lines) == expected, "exact four new QA files")


def main():
    need(len(sys.argv) == 2 and sys.argv[1] in ("A", "B", "C"), "audit mode")
    mode = sys.argv[1]
    need(git("rev-parse", BASE + "^{tree}") == BASE_TREE, "approved I10 tree")
    need(git("rev-list", "--parents", "-n", "1", BASE).split() == [BASE] + BASE_PARENTS,
         "verified I10 two-parent integration")
    need(git("rev-parse", BASE_PARENTS[1] + "^{tree}") == BASE_TREE, "I10 candidate identity")
    need(git("merge-base", BASE, "HEAD") == BASE, "exact I10 ancestor")
    event = os.environ.get("GITHUB_EVENT_NAME")
    if event == "pull_request":
        need(os.environ.get("GITHUB_BASE_REF") == "dev" and git("rev-parse", "origin/dev") == BASE
             and git("merge-base", "origin/dev", "HEAD") == BASE, "exact PR base")
    elif event == "push":
        need(os.environ.get("GITHUB_REF") == "refs/heads/dev" and
             os.environ.get("GITHUB_SHA") == git("rev-parse", "HEAD"), "exact dev push")
        parents = git("rev-list", "--parents", "-n", "1", "HEAD").split()
        need(len(parents) == 3 and parents[1] == BASE, "merge, not squash")
        need(git("rev-parse", "HEAD^{tree}") == git("rev-parse", parents[2] + "^{tree}"),
             "integrated candidate tree")
    else:
        need(event is None, "unexpected event")
    scope(git("diff", "--name-status", "--no-renames", BASE, "HEAD").splitlines())
    for path in PROTECTED:
        need(git("rev-parse", BASE + ":" + path) == git("rev-parse", "HEAD:" + path), "protected " + path)
    need(git("rev-parse", "HEAD:docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.docx") ==
         "fe7aaab60b603f1844e18666e2f99c0ea97e86e9", "canonical Word")
    text = (ROOT / DOC).read_text(encoding="utf-8")
    need("9.5/10" in text and "SEC-04" in text and "no certifica" in text, "traceability and residual scope")
    if mode == "B":
        valid = sorted("A\t" + path for path in PATHS)
        mutations = (valid[:-1], valid + [valid[0]], valid + ["M\tbackend/src/Crecisol.Api/Program.cs"],
                     valid + ["A\tdatabase/migrations/unreviewed.sql"],
                     ["M" + valid[0][1:]] + valid[1:])
        for bad in mutations:
            try:
                scope(bad)
            except AssertionError:
                continue
            raise AssertionError("I11 scope accepted mutation")
        print(f"PASS I11 B: {len(mutations)}/{len(mutations)} hostile scope mutations rejected")
    print(f"PASS I11 {mode}: exact QA-only successor; prior code and auditors preserved")


if __name__ == "__main__":
    main()

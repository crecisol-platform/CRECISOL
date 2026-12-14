#!/usr/bin/env python3
"""Initial exact I13 scope and continuing egress audit provenance. No successor authorization."""
import os
from pathlib import Path
import re
import subprocess
import sys
import c07_06_safe_xml as ET

ROOT = Path(__file__).resolve().parents[1]
BASE = "ce6eb3ce1d562a1850b559d1b46682fc76beed83"
TREE = "39cd329e85459266778eb215ea300a2bea2a2b65"
PATHS = ["qa/c07_03_i13_egress/Crecisol.EgressAudit.csproj","qa/c07_03_i13_egress/Program.cs","qa/c07_03_i13_live_egress.py","qa/c07_03_i13_scope.py","docs/c07/C07_03_I13_EGRESS.md",".github/workflows/c07-03-i13-egress.yml"]
SMTP = "backend/src/Crecisol.Infrastructure/Identity/LoopbackOnlySmtpProofSink.cs"
SMTP_BLOB = "54a07bfdfeea3009be5d0b163b28c7a27b273508"
ASSEMBLIES = {"Crecisol.Api", "Crecisol.Application", "Crecisol.CredentialSecurity",
              "Crecisol.Domain", "Crecisol.Infrastructure"}
PACKAGES = {"Crecisol.Api": set(), "Crecisol.Application": set(), "Crecisol.Domain": set(),
            "Crecisol.Infrastructure": {"MySqlConnector"},
            "Crecisol.CredentialSecurity": {"Fido2", "Konscious.Security.Cryptography.Argon2"}}
SOURCE_CHECKS = {
    SMTP: ["new SmtpClient(IPAddress.Loopback.ToString(), port)", "receiverPort is < 1024 or > 65535",
           'EndsWith(\n                "@example.test", StringComparison.Ordinal)', "UseDefaultCredentials = false"],
    "backend/src/Crecisol.Api/Program.cs": [
        'var serverDsn = Environment.GetEnvironmentVariable("CRECISOL_C01_READONLY_DSN")',
        "builder.Services.AddPublicBrandingModule(serverDsn)", "PublicBrandRequestValidator.IsValid(context.Request)"],
    "backend/src/Crecisol.Api/Modules/Branding/PublicBrandingModule.cs": [
        "new MySqlPublishedPlatformBrandReader(trustedServerDsn)"],
    "backend/src/Crecisol.Infrastructure/Branding/MySqlPublishedPlatformBrandReader.cs": [
        "new MySqlConnectionStringBuilder(connectionString)", "new MySqlConnection(cs.ConnectionString)",
        "ReadPublishedPlatformSql"],
}


def need(ok, why):
    if not ok:
        raise AssertionError("I13 NO-GO: " + why)


def git(*args):
    return subprocess.check_output(["git", *args], cwd=ROOT, text=True).strip()


def read(path):
    return (ROOT / path).read_text(encoding="utf-8")


def scope(lines):
    expected = {"A\t" + p for p in PATHS}
    need(len(lines) == len(expected) and set(lines) == expected, "exact six new QA files")


def history():
    need(git("rev-parse", BASE + "^{tree}") == TREE and git("merge-base", BASE, "HEAD") == BASE,
         "approved I12 ancestor")
    event = os.environ.get("GITHUB_EVENT_NAME")
    if event == "pull_request":
        need(os.environ.get("GITHUB_BASE_REF") == "dev", "PR must target dev")
        need(git("merge-base", "origin/dev", "HEAD") == git("rev-parse", "origin/dev"), "exact current dev")
    elif event == "push":
        need(os.environ.get("GITHUB_REF") == "refs/heads/dev" and
             os.environ.get("GITHUB_SHA") == git("rev-parse", "HEAD"), "exact dev push")
    else:
        need(event is None, "unexpected event")
    # First-parent I13 integration remains independently checked on successors.
    # An initial PR may be the candidate itself or GitHub's synthetic merge.
    commits = git("rev-list", "--first-parent", "--reverse", BASE + "..HEAD").splitlines()
    need(bool(commits), "missing I13 candidate")
    first = commits[0]
    parents = git("rev-list", "--parents", "-n", "1", first).split()
    need(parents[1] == BASE, "exact I13 first parent")
    if len(parents) == 3:
        need(git("rev-parse", first + "^{tree}") == git("rev-parse", parents[2] + "^{tree}"),
             "exact I13 candidate tree")
    else:
        need(len(parents) == 2 and len(commits) == 1 and event != "push",
             "I13 must be integrated with two parents")
    scope(git("diff", "--name-status", "--no-renames", BASE, first).splitlines())
    for path in PATHS:
        original = git("rev-parse", first + ":" + path)
        current = git("rev-parse", "HEAD:" + path)
        if (path == "qa/c07_03_i13_scope.py" and original != current and
                (ROOT / "docs/c07/C07_06_I02_SAST.md").is_file()):
            from c07_06_i02_regression_scope import BASE as successor_base, historical_i02_paths
            need(git("rev-parse", successor_base + ":" + path) == original,
                 "I13 original auditor differs from approved successor baseline")
            need(path in historical_i02_paths(), "I13 bounded XML successor not verified")
        else:
            need(original == current, "I13 audit drift requires explicit review " + path)
    if len(commits) > 1:
        need(len(parents) == 3, "reviewed I13 merge missing")
    print("PASS I13 history: original six-file QA delta and current audit preserved; no other delta authorized")


def source_checks():
    projects = sorted((ROOT / "backend/src").rglob("*.csproj"))
    need({p.stem for p in projects} == ASSEMBLIES and len(projects) == len(ASSEMBLIES),
         "new first-party project requires egress review")
    for project in projects:
        xml = ET.parse(project)
        names = {x.attrib.get("Include") for x in xml.iter("PackageReference")}
        need(names == PACKAGES[project.stem], "package inventory changed " + project.stem)
    need(git("rev-parse", "HEAD:" + SMTP) == SMTP_BLOB, "SMTP destination source requires review")
    smtp_sources = []
    for file in sorted((ROOT / "backend/src").rglob("*.cs")):
        if re.search(r"\bSmtpClient\b", file.read_text(encoding="utf-8")):
            smtp_sources.append(file.relative_to(ROOT).as_posix())
    need(smtp_sources == [SMTP], "unreviewed SMTP callsite")
    for path, tokens in SOURCE_CHECKS.items():
        need(all(token in read(path) for token in tokens), "source authority invariant " + path)
    need(git("rev-parse", "HEAD:docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.docx") ==
         "fe7aaab60b603f1844e18666e2f99c0ea97e86e9", "canonical Word changed")
    print("PASS I13 source: five first-party projects, reviewed package names, fixed SMTP, trusted DSN provenance")


def main():
    need(len(sys.argv) == 2 and sys.argv[1] in ("A", "B", "C"), "audit mode")
    history()
    source_checks()
    if sys.argv[1] == "B":
        good = sorted("A\t" + p for p in PATHS)
        bad_cases = (good[:-1], good + [good[0]], good + ["M\tbackend/src/Crecisol.Api/Program.cs"],
                     good + ["M\tfrontend/package-lock.json"], ["M" + good[0][1:]] + good[1:])
        for bad in bad_cases:
            try:
                scope(bad)
            except AssertionError:
                continue
            raise AssertionError("I13 scope mutation accepted")
        print(f"PASS I13 B: {len(bad_cases)}/{len(bad_cases)} scope mutations rejected")
    print("PASS I13 " + sys.argv[1] + ": egress audit scope and source evidence")


if __name__ == "__main__":
    main()

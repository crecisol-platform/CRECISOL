#!/usr/bin/env python3
"""Independent native syntax proof; not a replacement for SAST findings."""
import hashlib
import json
from pathlib import Path
import re
import subprocess
import sys
import tempfile

import yaml

PROJECT = '''<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable>
    <NuGetAudit>false</NuGetAudit></PropertyGroup>
  <ItemGroup>
    <Reference Include="Microsoft.CodeAnalysis"><HintPath>$(MSBuildSDKsPath)/../Roslyn/bincore/Microsoft.CodeAnalysis.dll</HintPath></Reference>
    <Reference Include="Microsoft.CodeAnalysis.CSharp"><HintPath>$(MSBuildSDKsPath)/../Roslyn/bincore/Microsoft.CodeAnalysis.CSharp.dll</HintPath></Reference>
  </ItemGroup>
</Project>'''
CS = r'''using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
static Diagnostic[] Errors(string source) => CSharpSyntaxTree.ParseText(source,
    new CSharpParseOptions(LanguageVersion.Latest)).GetDiagnostics()
    .Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
var valid = "class Fixture(int n) { string S = \"\"\"text\"\"\"; int N => n; }";
if (Errors(valid).Length != 0 || Errors("class Fixture { void M( }").Length == 0)
    return 2;
Console.WriteLine("PASS C07-06 Roslyn syntax canaries: 2/2");
if (args.Length != 2) return 2;
var paths = JsonSerializer.Deserialize<string[]>(File.ReadAllText(args[1])) ?? [];
if (paths.Length == 0 || paths.Distinct(StringComparer.Ordinal).Count() != paths.Length) return 2;
int failures = 0;
foreach (var path in paths) {
    var diagnostics = Errors(File.ReadAllText(Path.Combine(args[0], path)));
    if (diagnostics.Length == 0) continue;
    failures++;
    foreach (var d in diagnostics)
        Console.WriteLine($"C07-06 Roslyn syntax error {d.Id} {path}:{d.Location.GetLineSpan().StartLinePosition.Line + 1}");
}
Console.WriteLine($"C07-06 Roslyn syntax: {paths.Length - failures}/{paths.Length} clean; failures={failures}");
return failures == 0 ? 0 : 1;
'''


def require(ok, message):
    if not ok:
        raise ValueError(message)


def yaml_ok(text):
    try:
        return len(list(yaml.compose_all(text, Loader=yaml.SafeLoader))) > 0
    except yaml.YAMLError:
        return False


def select(root, rows):
    selected = {"cs": [], "yaml": []}
    seen = set()
    for row in rows:
        path, sha = row["path"], row["sha"]
        require(isinstance(path, str) and re.fullmatch(r"[A-Za-z0-9_. /-]+", path) and not path.startswith("/") and not any(p in ("", ".", "..") for p in path.split("/")), "unsafe source path")
        require(path not in seen and re.fullmatch(r"[0-9a-f]{40}", sha), "invalid source manifest")
        seen.add(path)
        ext = Path(path).suffix.lower()
        group = "cs" if ext == ".cs" else "yaml" if ext in (".yaml", ".yml") else None
        if group is None:
            continue
        source = root / path
        require(source.is_file() and not source.is_symlink() and source.resolve().is_relative_to(root), "missing or unsafe source")
        data = source.read_bytes()
        require(hashlib.sha1(f"blob {len(data)}\0".encode() + data).hexdigest() == sha, "source blob mismatch")
        selected[group].append(path)
    require(all(selected.values()), "native parser target family missing")
    return selected


def self_test():
    assert yaml_ok('on:\n  push:\njobs:\n  a:\n    run: |\n      echo "${{ github.ref }}"\n')
    assert yaml_ok('a: [1, 2]\n---\nb: {x: 3}\n')
    assert not yaml_ok('a: [1, 2\n')
    assert not yaml_ok('a:\n  b: 1\n c: 2\n')
    with tempfile.TemporaryDirectory() as work:
        root = Path(work).resolve()
        rows = []
        for path, data in [("a.cs", b"class A {}"), ("b.yml", b"a: 1")]:
            (root / path).write_bytes(data)
            rows.append({"path": path, "sha": hashlib.sha1(f"blob {len(data)}\0".encode() + data).hexdigest()})
        assert select(root, rows) == {"cs": ["a.cs"], "yaml": ["b.yml"]}
        for mutation in [rows + [rows[0]], [{**rows[0], "path": "../a.cs"}, rows[1]], [{**rows[0], "sha": "0" * 40}, rows[1]], [rows[0]]]:
            try:
                select(root, mutation)
            except ValueError:
                continue
            raise AssertionError("hostile manifest accepted")
    print("PASS C07-06 native YAML and blob manifest: 9 controls", flush=True)


def run(root, manifest, work):
    paths = select(root, json.loads(manifest.read_text(encoding="utf-8")))
    print(f"C07-06 native syntax inventory: csharp={len(paths['cs'])} yaml={len(paths['yaml'])} PyYAML={yaml.__version__}", flush=True)
    failures = [path for path in paths["yaml"] if not yaml_ok((root / path).read_text(encoding="utf-8-sig"))]
    for path in failures:
        print(f"C07-06 native YAML syntax error {path}", flush=True)
    print(f"C07-06 native YAML syntax: {len(paths['yaml']) - len(failures)}/{len(paths['yaml'])} clean", flush=True)
    with tempfile.TemporaryDirectory(prefix="native-", dir=work) as tmp:
        p = Path(tmp)
        (p / "Native.csproj").write_text(PROJECT, encoding="utf-8")
        (p / "Program.cs").write_text(CS, encoding="utf-8")
        (p / "NuGet.Config").write_text('<configuration><packageSources><clear /></packageSources></configuration>', encoding="utf-8")
        (p / "paths.json").write_text(json.dumps(paths["cs"]), encoding="utf-8")
        restore = subprocess.run(["dotnet", "restore", "Native.csproj", "--configfile", "NuGet.Config"],
                                 cwd=p, capture_output=True, timeout=180)
        require(restore.returncode == 0, "native Roslyn harness restore failed")
        build = subprocess.run(["dotnet", "build", "Native.csproj", "-c", "Release", "--no-restore"],
                               cwd=p, capture_output=True, timeout=180)
        require(build.returncode == 0, "native Roslyn harness build failed")
        result = subprocess.run(["dotnet", str(p / "bin/Release/net10.0/Native.dll"), str(root), str(p / "paths.json")], cwd=p, timeout=180)
        require(result.returncode == 0 and not failures, "native syntax check failed")
    print("PASS C07-06 native C#/YAML syntax; independent supplemental proof only", flush=True)


if __name__ == "__main__":
    try:
        self_test()
        if sys.argv[1:] != ["--self-test"]:
            require(len(sys.argv) == 5 and sys.argv[1] == "--run", "invalid mode")
            run(*(Path(arg).resolve() for arg in sys.argv[2:]))
    except Exception as exc:
        print("C07-06 native syntax NO-GO: " + (str(exc) if isinstance(exc, ValueError) and not isinstance(exc, UnicodeError) else "runtime or invalid input"), file=sys.stderr)
        sys.exit(1)

#!/usr/bin/env python3
"""Prove exact index and tracked byte invariance without rewriting history."""
import hashlib
import json
from pathlib import Path
import subprocess
import sys
import tempfile

LEGACY = "docs/c05/C05_SUPERVISION_LOCAL_PERSISTENTE.md"
LEGACY_BLOB = "e2b6284f891986c092aeacaeb9db9b2630be28c3"

class Blocked(Exception):
    pass

def require(ok, message):
    if not ok:
        raise Blocked(message)

def git(root, *args, data=None):
    run = subprocess.run(["git", *args], cwd=root, input=data, capture_output=True, timeout=90)
    require(run.returncode == 0, "Git command failed: " + args[0])
    return run.stdout

def digest(data):
    return hashlib.sha256(data).hexdigest()

def snapshot(root, legacy=LEGACY, legacy_blob=LEGACY_BLOB):
    git(root, "diff", "--cached", "--quiet", "HEAD", "--")
    index = git(root, "ls-files", "--stage", "-z")
    rows = []
    for row in index.split(b"\0"):
        if not row:
            continue
        metadata, raw_path = row.split(b"\t", 1)
        mode, blob, stage = metadata.decode("ascii").split(" ")
        path = raw_path.decode("utf-8", errors="strict")
        relative = Path(path)
        require(stage == "0" and mode in ("100644", "100755"), "nonregular tracked entry")
        require(not relative.is_absolute() and ".." not in relative.parts, "unsafe tracked path")
        file = root / relative
        require(file.is_file() and not file.is_symlink() and file.resolve().is_relative_to(root), "unsafe tracked file")
        rows.append([path, mode, blob, digest(file.read_bytes())])
    require(rows and len({r[0] for r in rows}) == len(rows), "empty or duplicate index")
    dirty = git(root, "diff", "--no-ext-diff", "--no-renames", "--name-only", "-z").split(b"\0")
    dirty = [x.decode("utf-8", errors="strict") for x in dirty if x]
    require(not dirty or dirty == [legacy], "unexpected tracked working tree difference")
    if dirty:
        committed = git(root, "rev-parse", "HEAD:" + legacy).decode().strip()
        raw = (root / legacy).read_bytes()
        require(committed == legacy_blob and raw == git(root, "cat-file", "blob", committed), "legacy file differs from exact blob")
        require(raw.count(b"\r\n") == 1 and raw.count(b"\r") == 1, "unexpected legacy line endings")
        require(git(root, "hash-object", "--", legacy).strip() == git(root, "hash-object", "--stdin", data=raw.replace(b"\r\n", b"\n")).strip(), "unexpected legacy clean filter")
        require(git(root, "diff", "--summary", "--", legacy) == b"", "legacy mode or type drift")
    return {"schema": 1, "head": git(root, "rev-parse", "HEAD").decode().strip(), "index": digest(index), "dirty": dirty, "files": rows}

def verify(root, expected, legacy=LEGACY, legacy_blob=LEGACY_BLOB):
    current = snapshot(root, legacy, legacy_blob)
    require(current == expected, "tracked bytes, index, head or initial difference changed")
    return len(current["files"])

def self_test():
    with tempfile.TemporaryDirectory(prefix="crecisol-c07-06-source-") as tmp:
        root = Path(tmp).resolve()
        git(root, "init", "-q")
        git(root, "config", "user.name", "Synthetic fixture")
        git(root, "config", "user.email", "synthetic@example.test")
        (root / ".gitattributes").write_bytes(b"*.md text eol=lf\n")
        (root / "legacy.md").write_bytes(b"one\n\r\ntwo\n")
        (root / "normal.txt").write_bytes(b"fixture\n")
        git(root, "add", ".gitattributes", "normal.txt")
        legacy_blob = git(root, "hash-object", "-w", "--no-filters", "legacy.md").decode().strip()
        git(root, "update-index", "--add", "--cacheinfo", "100644," + legacy_blob + ",legacy.md")
        git(root, "commit", "-qm", "synthetic legacy line ending")
        expected = snapshot(root, "legacy.md", legacy_blob)
        require(expected["dirty"] == ["legacy.md"] and verify(root, expected, "legacy.md", legacy_blob) == 3, "legacy fixture not accepted")
        count = 1
        def rejects(fn):
            nonlocal count
            try:
                fn()
            except Blocked:
                count += 1
                return
            raise Blocked("mutated fixture was accepted")
        rejects(lambda: snapshot(root, "legacy.md", "0" * 40))
        (root / "normal.txt").write_bytes(b"changed\n")
        rejects(lambda: verify(root, expected, "legacy.md", legacy_blob))
        git(root, "add", "normal.txt")
        rejects(lambda: verify(root, expected, "legacy.md", legacy_blob))
        git(root, "reset", "-q", "HEAD", "--", "normal.txt")
        (root / "normal.txt").write_bytes(b"fixture\n")
        (root / "legacy.md").write_bytes(b"one\n\ntwo\n")
        rejects(lambda: verify(root, expected, "legacy.md", legacy_blob))
        (root / "legacy.md").write_bytes(b"one\n\r\ntwo\nchanged\n")
        rejects(lambda: verify(root, expected, "legacy.md", legacy_blob))
        (root / "legacy.md").write_bytes(b"one\n\r\ntwo\n")
        require(verify(root, expected, "legacy.md", legacy_blob) == 3, "restored fixture")
        count += 1
        print(f"PASS C07-06 source guard: {count} synthetic Git controls")

def main():
    if sys.argv[1:] == ["self-test"]:
        self_test()
        return
    require(len(sys.argv) == 3 and sys.argv[1] in ("snapshot", "verify"), "invalid mode")
    root = Path(git(Path.cwd(), "rev-parse", "--show-toplevel").decode().strip()).resolve()
    target = Path(sys.argv[2]).resolve()
    require(not target.is_relative_to(root), "snapshot must be outside checkout")
    if sys.argv[1] == "snapshot":
        result = snapshot(root)
        target.write_text(json.dumps(result, separators=(",", ":")) + "\n", encoding="utf-8")
        print(f"PASS C07-06 source snapshot: {len(result['files'])} files; exact legacy normalization={bool(result['dirty'])}")
    else:
        count = verify(root, json.loads(target.read_text(encoding="utf-8")))
        print(f"PASS C07-06 tracked sources invariant: {count} exact files and unchanged index")

if __name__ == "__main__":
    try:
        main()
    except Blocked as exc:
        print("C07-06 source guard NO-GO: " + str(exc), file=sys.stderr)
        sys.exit(1)
    except Exception:
        print("C07-06 source guard NO-GO: unexpected input or runtime failure", file=sys.stderr)
        sys.exit(1)

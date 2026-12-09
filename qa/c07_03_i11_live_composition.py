#!/usr/bin/env python3
"""SEC-04/13: exercise the real Program process, without any DB or identity activation."""
import http.client
import os
from pathlib import Path
import re
import resource
import shutil
import subprocess
import tempfile
import time

ROOT = Path(__file__).resolve().parents[1]
DLL = ROOT / "backend/src/Crecisol.Api/bin/Release/net10.0/Crecisol.Api.dll"
DOTNET = shutil.which("dotnet")
BRAND = "/api/v1/public/branding/platform"
FAMILIES = ("identity", "platform-identity", "private", "media", "downloads", "exports", "logs")
MARK = "C07I11-SYNTHETIC-CANARY-8b281"
LOG = re.compile(r"CRECISOL_RUNTIME source=(host|framework|database|application|http) level=[0-6] event=-?[0-9]+")
HTTP_LOG = re.compile(r"CRECISOL_RUNTIME source=http level=2 event=([0-9]+)")


def need(ok, label):
    if not ok:
        raise AssertionError("I11 NO-GO: " + label)


def isolated_env(work):
    # Do not pass the caller's environment, DSN, proxy, ASP.NET or C05/C06 flags.
    return {
        "PATH": os.environ.get("PATH", "/usr/bin:/bin"),
        "HOME": str(work),
        "TMPDIR": str(work),
        "DOTNET_CLI_HOME": str(work),
        "DOTNET_NOLOGO": "1",
        "DOTNET_CLI_TELEMETRY_OPTOUT": "1",
        "DOTNET_EnableDiagnostics": "0",
        "ASPNETCORE_ENVIRONMENT": "Production",
        "DOTNET_ENVIRONMENT": "Production",
        "CRECISOL_C01_ALLOWED_HOSTS": "127.0.0.1;localhost",
        "CRECISOL_C03_08_PROFILE": "ci",
        "CRECISOL_C03_08_ALLOW_EXTERNAL_NETWORK": "false",
        "CRECISOL_C03_08_MAX_WORKER_BATCH": "8",
        "CRECISOL_C03_08_TEST_SOCKET": str(work / "mysqld.sock"),
    }


def command():
    # OS chooses the port; the runner verifies ownership via the child process.
    return [DOTNET, str(DLL), "--urls", "http://127.0.0.1:0"]


def owned_listener(proc):
    deadline = time.monotonic() + 20
    while time.monotonic() < deadline:
        need(proc.poll() is None, "real API exited before readiness")
        inodes = set()
        try:
            for fd in Path(f"/proc/{proc.pid}/fd").iterdir():
                try:
                    target = os.readlink(fd)
                except FileNotFoundError:
                    continue
                match = re.fullmatch(r"socket:\[([0-9]+)\]", target)
                if match:
                    inodes.add(match[1])
            listeners = []
            for table in ("tcp", "tcp6"):
                for line in Path(f"/proc/{proc.pid}/net/{table}").read_text().splitlines()[1:]:
                    fields = line.split()
                    if fields[3] == "0A" and fields[9] in inodes:
                        ip, port = fields[1].split(":")
                        listeners.append((table, ip, int(port, 16)))
        except FileNotFoundError:
            continue
        if listeners:
            need(len(listeners) == 1, "unexpected additional TCP listener")
            table, ip, port = listeners[0]
            need(table == "tcp" and ip == "0100007F" and 0 < port < 65536,
                 "listener is not the owned IPv4 loopback endpoint")
            return port
        time.sleep(0.05)
    raise AssertionError("I11 NO-GO: no owned loopback listener")


def response_contract(label, status, expected, headers, body, private):
    need(status == expected, f"{label}: expected {expected}, received {status}")
    need(body == b"", label + ": denial leaked a body")
    cache = {part.strip().lower() for part in headers.get("cache-control", "").split(",")}
    need(cache == ({"no-store", "private"} if private else {"no-store"}), label + ": exact cache policy")
    need(headers.get("pragma") == "no-cache", label + ": pragma")
    need(headers.get("x-content-type-options") == "nosniff", label + ": MIME protection")
    need(headers.get("referrer-policy") == "no-referrer", label + ": referrer policy")
    need(headers.get("cross-origin-resource-policy") == ("same-origin" if private else None),
         label + ": CORP")
    need(not any(name.startswith("access-control-") for name in headers), label + ": unexpected CORS")
    need("set-cookie" not in headers and "location" not in headers, label + ": cookie or redirect")
    need(MARK.lower() not in repr(headers).lower(), label + ": request canary in headers")


def oracle_self_test():
    headers = {"cache-control": "no-store, private", "pragma": "no-cache",
               "x-content-type-options": "nosniff", "referrer-policy": "no-referrer",
               "cross-origin-resource-policy": "same-origin"}
    response_contract("positive oracle", 404, 404, headers, b"", True)
    bad = [(200, headers, b""), (404, headers, b"synthetic body")]
    for name in headers:
        bad.append((404, {key: val for key, val in headers.items() if key != name}, b""))
    for name, value in (("access-control-allow-origin", "*"), ("set-cookie", "synthetic=1"),
                        ("location", "/unexpected"), ("x-unexpected", MARK),
                        ("cache-control", "public, no-store, private")):
        bad.append((404, headers | {name: value}, b""))
    for status, changed, body in bad:
        try:
            response_contract("hostile oracle mutation", status, 404, changed, body, True)
        except AssertionError:
            continue
        raise AssertionError("I11 NO-GO: response oracle accepted a hostile mutation")
    return len(bad)


def http_matrix(port):
    requests = 0

    def expect(label, expected, path, method="GET", headers=None, private=False, body=None):
        nonlocal requests
        with_connection = http.client.HTTPConnection("127.0.0.1", port, timeout=5)
        try:
            with_connection.request(method, path, body=body, headers=headers or {})
            response = with_connection.getresponse()
            raw = response.read(8193)
            received = {}
            for name, val in response.getheaders():
                key = name.lower()
                received[key] = received[key] + ", " + val if key in received else val
            response_contract(label, response.status, expected, received, raw, private)
            requests += 1
        finally:
            with_connection.close()

    hostile = {"Origin": "https://origin.invalid", "Referer": "https://origin.invalid/" + MARK}
    expect("public missing DSN fails closed", 503, BRAND)
    expect("allowlisted second host", 503, BRAND, headers={"Host": "LOCALHOST"})
    expect("foreign origin cannot acquire CORS", 503, BRAND, headers=hostile)
    expect("query cannot become connection selector", 400, BRAND + "?url=http%3A%2F%2F127.0.0.1%3A1%2F" + MARK)
    for header, value in (("Host", "other.invalid"), ("X-Forwarded-Host", "localhost"),
                          ("Forwarded", "host=localhost"), ("X-Tenant-Id", MARK),
                          ("Authorization", "Bearer " + MARK), ("X-Original-URL", "/" + MARK),
                          ("X-Rewrite-URL", "/" + MARK), ("X-HTTP-Method-Override", "POST"),
                          ("Content-Length", "0")):
        expect("public denied " + header, 400, BRAND, headers={header: value})
    expect("public GET body denied", 400, BRAND, body=b"synthetic")
    for method in ("POST", "PUT", "DELETE", "PATCH", "HEAD", "OPTIONS"):
        expect("public wrong method " + method, 405, BRAND, method, hostile)

    for family in FAMILIES:
        prefix = "/api/v1/" + family
        for path in (prefix, prefix.upper() + "/missing-" + MARK):
            expect("unregistered private family " + family, 404, path, private=True)
        expect("private preflight " + family, 404, prefix + "/missing", "OPTIONS",
               hostile | {"Access-Control-Request-Method": "POST"}, private=True)
        expect("private foreign host " + family, 400, prefix + "/missing",
               headers={"Host": "other.invalid"}, private=True)
        expect("private forwarded host " + family, 400, prefix + "/missing",
               headers={"X-Forwarded-Host": "localhost"}, private=True)
        expect("private standard forwarded " + family, 400, prefix + "/missing",
               headers={"Forwarded": "host=localhost"}, private=True)
        expect("segment boundary " + family, 404, prefix + "-outside")

    for path in ("/api/v1/identity/login", "/api/v1/platform-identity/login",
                 "/api/v1/identity/incidents/report", "/api/v1/platform-identity/incidents/report"):
        expect("default-off operation " + path, 404, path, "POST",
               {"Content-Type": "application/json", "Authorization": "Bearer " + MARK},
               private=True, body=b'{}')
    expect("request canary in path query and headers", 404,
           "/api/v1/private/%3Cscript%3E" + MARK + "%3C%2Fscript%3E?probe=" + MARK,
           headers={"Cookie": "synthetic=" + MARK, "Authorization": "Bearer " + MARK} | hostile,
           private=True)
    return requests


def startup_denials(work):
    cases = [
        ("missing allowlist", {"CRECISOL_C01_ALLOWED_HOSTS": None}, "Explicit safe host allowlist is required."),
        ("wildcard allowlist", {"CRECISOL_C01_ALLOWED_HOSTS": "*"}, "Explicit safe host allowlist is required."),
        ("duplicate host", {"CRECISOL_C01_ALLOWED_HOSTS": "localhost;LOCALHOST"}, "Invalid or repeated host allowlist entry."),
        ("nonlocal host", {"CRECISOL_C01_ALLOWED_HOSTS": "tenant.example.test"}, "Local runtime cannot trust non-loopback hosts."),
        ("partial profile", {"CRECISOL_C03_08_PROFILE": None}, "Local options require an explicit profile."),
        ("external network", {"CRECISOL_C03_08_ALLOW_EXTERNAL_NETWORK": "true"}, "Network access must remain explicitly disabled."),
        ("noncanonical batch", {"CRECISOL_C03_08_MAX_WORKER_BATCH": "08"}, "Local batch must be canonical and bounded 1..32."),
        ("unsafe socket", {"CRECISOL_C03_08_TEST_SOCKET": "/var/run/mysqld/mysqld.sock"}, "Only a bounded disposable Unix socket is permitted."),
        ("invalid registration flag", {"CRECISOL_C05_REGISTRATION_ENABLED": "TRUE"}, "Invalid C05 registration mode."),
        ("invalid completion flag", {"CRECISOL_C05_LOCAL_ACCOUNT_COMPLETION_ENABLED": "TRUE"}, "Invalid local account completion mode."),
        ("completion without registration", {"CRECISOL_C05_LOCAL_ACCOUNT_COMPLETION_ENABLED": "true"}, "Local account completion requires C05 registration storage."),
        ("invalid operational flag", {"CRECISOL_C05_LOCAL_IDENTITY_ENABLED": "TRUE"}, "Invalid operational identity mode."),
        ("identity without completion", {"CRECISOL_C05_LOCAL_IDENTITY_ENABLED": "true"}, "Operational identity requires isolated account completion."),
    ]
    for label, changes, message in cases:
        env = isolated_env(work)
        for key, val in changes.items():
            if val is None:
                env.pop(key, None)
            else:
                env[key] = val
        completed = subprocess.run(command(), cwd=work, env=env, stdout=subprocess.PIPE,
                                   stderr=subprocess.STDOUT, timeout=15, check=False)
        need(completed.returncode != 0 and message.encode() in completed.stdout,
             label + ": did not fail for the expected startup invariant")
    return len(cases)


def main():
    need(DOTNET is not None and DLL.is_file(), "compiled API and .NET required")
    need(Path("/proc/self/fd").is_dir(), "Linux process ownership evidence required")
    resource.setrlimit(resource.RLIMIT_CORE, (0, 0))
    mutations = oracle_self_test()
    with tempfile.TemporaryDirectory(prefix="c07-i11-", dir="/tmp") as temp:
        work = Path(temp)
        failures = startup_denials(work)
        logfile = work / "runtime.log"
        with logfile.open("wb") as sink:
            proc = subprocess.Popen(command(), cwd=work, env=isolated_env(work), stdout=sink,
                                    stderr=subprocess.STDOUT)
            try:
                port = owned_listener(proc)
                requests = http_matrix(port)
                need(proc.poll() is None, "API stopped during tests")
            finally:
                if proc.poll() is None:
                    proc.terminate()
                    try:
                        proc.wait(timeout=10)
                    except subprocess.TimeoutExpired:
                        proc.kill()
                        proc.wait(timeout=5)
                        raise AssertionError("I11 NO-GO: API did not stop cleanly")
        lines = logfile.read_text(encoding="utf-8").splitlines()
        need(bool(lines) and all(LOG.fullmatch(line) for line in lines), "runtime log is not closed metadata")
        need(MARK.lower() not in "\n".join(lines).lower(), "synthetic request marker leaked into logs")
        outcomes = [int(match[1]) for line in lines if (match := HTTP_LOG.fullmatch(line))]
        need(len(outcomes) == requests and set(outcomes) == {400, 404, 405, 503},
             "one numeric HTTP outcome per executed request")
    print(f"PASS C07 I11: {requests} actual Program/Kestrel requests; "
          f"{failures} real fail-closed startups; {mutations} oracle mutations rejected; "
          "closed runtime log. No active identity, DB, external network or full SEC-04 certification.")


if __name__ == "__main__":
    main()

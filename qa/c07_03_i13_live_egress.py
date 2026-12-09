#!/usr/bin/env python3
"""Observe actual Program/Kestrel outbound TCP selection with two owned loopback sentinels."""
import http.client
import resource
import socketserver
import subprocess
import tempfile
import threading
import time
from pathlib import Path
from urllib.parse import quote

import c07_03_i11_live_composition as previous

CANARY = "C07I13-SYNTHETIC-EGRESS-8b281"


class Counter(socketserver.ThreadingTCPServer):
    allow_reuse_address = False
    daemon_threads = True

    def __init__(self):
        self.lock = threading.Lock()
        self.hits = 0
        super().__init__(("127.0.0.1", 0), Handler)

    def count(self):
        with self.lock:
            return self.hits


class Handler(socketserver.BaseRequestHandler):
    def handle(self):
        with self.server.lock:
            self.server.hits += 1
        # Not a database, SMTP service or HTTP relay. Close without a handshake.
        # Record only connection count, never received bytes or credentials.


def need(condition, label):
    if not condition:
        raise AssertionError("I13 NO-GO: " + label)


def test(port, trusted, foreign):
    base = previous.BRAND
    dest = "http://127.0.0.1:" + str(foreign.server_address[1]) + "/" + CANARY
    total = 0
    refused = 0
    allowed = 0

    def request(label, expected, path, headers=None, method="GET", body=None,
                private=False, touches_trusted=False):
        nonlocal total, refused, allowed
        before = trusted.count()
        other_before = foreign.count()
        conn = http.client.HTTPConnection("127.0.0.1", port, timeout=10)
        try:
            conn.request(method, path, headers=headers or {}, body=body)
            response = conn.getresponse()
            raw = response.read(8193)
            received = {}
            for key, value in response.getheaders():
                key = key.lower()
                received[key] = received[key] + ", " + value if key in received else value
            previous.response_contract(label, response.status, expected, received, raw, private)
            need(CANARY.lower() not in repr(received).lower(), label + " leaked header canary")
        finally:
            conn.close()
        if touches_trusted:
            deadline = time.monotonic() + 2
            while trusted.count() == before and time.monotonic() < deadline:
                time.sleep(0.01)
            need(trusted.count() > before, label + " never reached approved TCP sentinel")
            allowed += 1
        else:
            need(trusted.count() == before, label + " reached the approved destination before validation")
            refused += 1
        need(foreign.count() == other_before == 0, label + " reached unapproved TCP sentinel")
        total += 1

    request("positive destination oracle", 503, base, touches_trusted=True)
    for param in ("url", "callback", "redirect", "server", "host", "connectionString",
                  "tenantId", "logoUrl", "websiteUrl"):
        request("untrusted query " + param, 400, base + "?" + param + "=" + quote(dest, safe=""))
    for header in ("X-Tenant-Id", "Authorization", "X-Forwarded-Host", "Forwarded",
                   "X-Original-URL", "X-Rewrite-URL", "X-HTTP-Method-Override"):
        request("untrusted header " + header, 400, base, {header: dest})
    request("unapproved host", 400, base, {"Host": "127.0.0.2"})
    request("body URL cannot select connection", 400, base, body=dest.encode("ascii"))
    request("write verb cannot select connection", 405, base, method="POST",
            headers={"Content-Type": "application/json"}, body=b'{}')
    for family in previous.FAMILIES:
        request("inactive private family " + family, 404, "/api/v1/" + family + "/missing?url=" +
                quote(dest, safe=""), private=True)
    # Origin, Referer and cookie are not authority. An otherwise legitimate read
    # can reach only the configured DSN; these fields do not select a target.
    for header in ("Origin", "Referer", "Cookie", "X-Forwarded-For"):
        value = "probe=" + dest if header == "Cookie" else dest
        request("ignored authority " + header, 503, base, {header: value}, touches_trusted=True)
    request("positive oracle after denials", 503, base, touches_trusted=True)
    need(total == refused + allowed and foreign.count() == 0, "complete TCP oracle")
    return total, refused, allowed


def main():
    need(previous.DOTNET is not None and previous.DLL.is_file(), "compiled API required")
    resource.setrlimit(resource.RLIMIT_CORE, (0, 0))
    with tempfile.TemporaryDirectory(prefix="c07-i13-", dir="/tmp") as tmp, Counter() as trusted, Counter() as foreign:
        work = Path(tmp)
        threads = [threading.Thread(target=server.serve_forever, daemon=True)
                   for server in (trusted, foreign)]
        for thread in threads:
            thread.start()
        try:
            need(trusted.server_address[1] != foreign.server_address[1], "distinct loopback destinations")
            env = previous.isolated_env(work)
            env["CRECISOL_C01_READONLY_DSN"] = (
                f"Server=127.0.0.1;Port={trusted.server_address[1]};Database=crecisol_probe;"
                f"User ID=synthetic;Password={CANARY};SslMode=None;ConnectionTimeout=1;Pooling=false"
            )
            # Deliberately conflicting proxy configuration, exclusively loopback.
            # If a new HTTP client uses the environment proxy, the second sentinel detects it.
            proxy = f"http://127.0.0.1:{foreign.server_address[1]}"
            env.update({"HTTP_PROXY": proxy, "HTTPS_PROXY": proxy, "ALL_PROXY": proxy,
                        "http_proxy": proxy, "https_proxy": proxy, "all_proxy": proxy,
                        "NO_PROXY": "", "no_proxy": ""})
            logfile = work / "runtime.log"
            with logfile.open("wb") as sink:
                proc = subprocess.Popen(previous.command(), cwd=work, env=env,
                                        stdout=sink, stderr=subprocess.STDOUT)
                try:
                    port = previous.owned_listener(proc)
                    total, refused, allowed = test(port, trusted, foreign)
                    need(proc.poll() is None, "API terminated during test")
                finally:
                    if proc.poll() is None:
                        proc.terminate()
                        try:
                            proc.wait(timeout=10)
                        except subprocess.TimeoutExpired:
                            proc.kill()
                            proc.wait(timeout=5)
                            raise AssertionError("I13 NO-GO: API did not stop cleanly")
            lines = logfile.read_text(encoding="utf-8").splitlines()
            need(bool(lines) and all(previous.LOG.fullmatch(line) for line in lines), "runtime log escaped closed format")
            need(CANARY.lower() not in "\n".join(lines).lower(), "synthetic input/DSN canary leaked")
            outcomes = [int(m[1]) for line in lines if (m := previous.HTTP_LOG.fullmatch(line))]
            need(len(outcomes) == total, "one outcome per HTTP request")
            need(foreign.count() == 0 and trusted.count() >= allowed, "final destination evidence")
            print(f"PASS C07 I13 runtime: {total} real HTTP requests, {refused} before any TCP attempt, "
                  f"{allowed} positive trusted-destination checks, {trusted.count()} trusted TCP accepts, "
                  "zero unapproved TCP accepts; closed logs. No real database or external host.")
        finally:
            for server in (trusted, foreign):
                server.shutdown()
            for thread in threads:
                thread.join(timeout=5)
                need(not thread.is_alive(), "sentinel shutdown")


if __name__ == "__main__":
    main()

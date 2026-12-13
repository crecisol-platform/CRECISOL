#!/usr/bin/env python3
"""Positive/negative stdlib tests for C03-09 runner; do not test real toolchains."""
import contextlib
import io
import json
import os
from pathlib import Path
import sys
from tempfile import TemporaryDirectory
from unittest import TestCase, main, mock

sys.path.insert(0, str(Path(__file__).parent))
import c03_09_local_baseline as baseline


class RunnerTests(TestCase):
    approved_label = "mysql84_disposable_outbox_smoke"
    approved_args = ["bash", "database/tests/c03_07_outbox_mysql_smoke.sh"]

    def test_exact_version_commands(self):
        commands = [(["node", "--version"], ["node", "--version"]),
                    (["npm", "--version"], ["npm", "--version"]),
                    (["dotnet", "--list-sdks"], ["dotnet", "--list-sdks"]),
                    (["docker", "--version"], ["docker", "--version"]),
                    (["git", "rev-parse", "HEAD"], ["git", "rev-parse", "HEAD"]),
                    (["docker", "image", "inspect", baseline.MYSQL_IMAGE, "--format", "{{.Id}}"],
                     ["docker", "--host", "unix:///var/run/docker.sock", "image", "inspect", baseline.MYSQL_IMAGE, "--format", "{{.Id}}"]),
                    (["docker", "info", "--format", "{{.ServerVersion}}"],
                     ["docker", "--host", "unix:///var/run/docker.sock", "info", "--format", "{{.ServerVersion}}"])]
        with mock.patch.object(baseline.sys, "platform", "linux"), mock.patch.object(baseline.subprocess, "run", return_value=mock.Mock(returncode=0, stdout="fixture\n")) as run:
            for requested, expected in commands:
                with self.subTest(command=requested):
                    self.assertEqual(baseline.version(requested), "fixture")
                    self.assertEqual(run.call_args.args[0], expected)
                    self.assertFalse(run.call_args.kwargs.get("shell", False))
        self.assertEqual(run.call_count, 7)

    def test_unapproved_versions_never_spawn(self):
        with mock.patch.object(baseline.subprocess, "run") as run:
            for command in ([], None, "node --version", ["node", "-e", "bad"], ["npm", "exec", "other"],
                            ["git", "config", "--global"], ["docker", "-H", "tcp://example.test", "info"],
                            ["docker", "image", "inspect", "unapproved", "--format", "{{.Id}}"],
                            ["dotnet", "run"], ["node", "--version", "extra"]):
                self.assertEqual(baseline.version(command), "")
            self.assertEqual(baseline.version(["node", "--version"], timeout=13), "")
            with mock.patch.object(baseline.sys, "platform", "win32"):
                self.assertEqual(baseline.version(["docker", "info", "--format", "{{.ServerVersion}}"]), "")
        run.assert_not_called()

    def test_four_exact_build_commands(self):
        commands = [("dotnet_api_release_incremental_build", ["dotnet", "build", "backend/src/Crecisol.Api/Crecisol.Api.csproj", "-c", "Release", "--no-restore", "-warnaserror"]),
                    ("angular22_production_incremental_build", ["npm", "run", "build", "--prefix", "frontend"]),
                    ("dotnet_outbox_contract_build", ["dotnet", "build", "backend/tests/Crecisol.Outbox.ContractsTests/Crecisol.Outbox.ContractsTests.csproj", "-c", "Release", "--no-restore", "-warnaserror"]),
                    (self.approved_label, self.approved_args)]
        with mock.patch.object(baseline.subprocess, "Popen", return_value=mock.Mock(wait=mock.Mock(return_value=0))) as popen:
            for label, command in commands:
                self.assertGreaterEqual(baseline.run_fixed(label, command, 5), 0)
                self.assertEqual(popen.call_args.args[0], command)
                self.assertTrue(popen.call_args.kwargs["start_new_session"])
                self.assertFalse(popen.call_args.kwargs.get("shell", False))
        self.assertEqual(popen.call_count, 4)

    def test_strict_node_range(self):
        for v in ("v22.16.0", "v23.9.9", "v24.14.9", "v25.0.0", "v24.15", "24.15.0", ""):
            with self.subTest(v=v):
                self.assertFalse(baseline.is_node24(v))
        self.assertTrue(baseline.is_node24("v24.15.0"))
        self.assertTrue(baseline.is_node24("v24.99.1"))

    def test_requires_real_dotnet10_sdk(self):
        self.assertFalse(baseline.is_dotnet10("9.0.100 [/sdk]"))
        self.assertFalse(baseline.is_dotnet10("10.0-preview [/sdk]"))
        self.assertTrue(baseline.is_dotnet10("9.0.100 [/sdk]\n10.0.101 [/sdk]"))

    def test_rank_and_median(self):
        self.assertEqual(baseline.nearest_rank([3, 1, 2], 95), 3)
        self.assertEqual(baseline.summarize([3, 1, 2])["median_seconds"], 2)
        for values, p in (([], 95), ([1], 0), ([1], 101)):
            with self.subTest(values=values, p=p), self.assertRaises(ValueError):
                baseline.nearest_rank(values, p)

    def test_does_not_inherit_secrets_or_remote_docker_host(self):
        with mock.patch.dict(os.environ, {"CRECISOL_C01_READONLY_DSN": "secret",
                                               "DOCKER_HOST": "tcp://untrusted:2376",
                                               "NPM_TOKEN": "secret"}, clear=False):
            env = baseline.safe_env()
        self.assertNotIn("CRECISOL_C01_READONLY_DSN", env)
        self.assertNotIn("NPM_TOKEN", env)
        self.assertEqual(env["NPM_CONFIG_OFFLINE"], "true")
        if sys.platform.startswith("linux"):
            self.assertEqual(env["DOCKER_HOST"], "unix:///var/run/docker.sock")

    def test_explicit_local_ack_is_mandatory(self):
        with contextlib.redirect_stderr(io.StringIO()), self.assertRaises(SystemExit) as cm:
            baseline.main(["--run"])
        self.assertEqual(cm.exception.code, 2)

    def test_project_versions_fail_closed_and_detect_changes(self):
        with TemporaryDirectory() as td:
            root = Path(td)
            self.assertFalse(baseline.project_versions(root))
            web = root / "frontend"
            api = root / "backend/src/Crecisol.Api"
            tests = root / "backend/tests/Crecisol.Outbox.ContractsTests"
            for folder in (web, api, tests):
                folder.mkdir(parents=True)
            pkg = {"dependencies": {"@angular/core": "22.2.4"}, "scripts": {
                "build": "ng build --configuration production",
                "prebuild": "python3 ../qa/c01_06_official_assets.py --write"}}
            (web / "package.json").write_text(json.dumps(pkg))
            for folder, fn in ((api, "Crecisol.Api.csproj"),
                               (tests, "Crecisol.Outbox.ContractsTests.csproj")):
                (folder / fn).write_text("<Project><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>")
            self.assertTrue(baseline.project_versions(root))
            pkg["dependencies"]["@angular/core"] = "23.0.0"
            (web / "package.json").write_text(json.dumps(pkg))
            self.assertFalse(baseline.project_versions(root))

    def test_blocked_probe_cannot_spawn_build_or_invent_metrics(self):
        with mock.patch.object(baseline, "probe", return_value={"ready": False, "checks": {}, "versions": {}}), \
             mock.patch.object(baseline, "run_fixed", side_effect=AssertionError("build MUST NOT run")):
            res = baseline.run_baseline(3)
        self.assertEqual(res["status"], "BLOCKED_MISSING_LOCAL_TOOLCHAIN")
        self.assertEqual(res["metrics"], {})
        self.assertFalse(res["real_compatibility_verified"])

    def test_failure_does_not_become_pass_and_logs_are_redacted(self):
        real_popen = baseline.subprocess.Popen
        with mock.patch.object(baseline.subprocess, "Popen", side_effect=lambda args, **kw: real_popen(["bash", "-c", "printf PRIVATE-STDERR >&2; exit 9"], **kw)) as popen:
            with self.assertRaisesRegex(RuntimeError, r"exit=9") as cm:
                baseline.run_fixed(self.approved_label, self.approved_args, 5)
        self.assertEqual(popen.call_args.args[0], self.approved_args)
        self.assertNotIn("PRIVATE", str(cm.exception))
        self.assertIn("stderr_sha256=", str(cm.exception))
        with mock.patch.object(baseline, "probe", return_value={"ready": True}), \
             mock.patch.object(baseline, "run_fixed", side_effect=RuntimeError("synthetic failure")):
            res = baseline.run_baseline(3)
        self.assertEqual(res["status"], "FAILED_RUNTIME")
        self.assertFalse(res["real_compatibility_verified"])

    def test_unapproved_command_denied_before_spawning(self):
        with mock.patch.object(baseline.subprocess, "Popen") as popen:
            for label, args, timeout in (("unapproved", ["curl", "https://example.test"], 2),
                                         (self.approved_label, ["bash", "-c", "echo blocked"], 2),
                                         (self.approved_label, [*self.approved_args, "extra"], 2),
                                         ("wrong-label", self.approved_args, 2),
                                         (self.approved_label, self.approved_args, 481),
                                         (self.approved_label, self.approved_args, float("nan")),
                                         ("angular22_production_incremental_build", ["npm", "exec", "other"], 2),
                                         ("dotnet_api_release_incremental_build", ["dotnet", "build", "other.csproj"], 2)):
                with self.assertRaisesRegex(RuntimeError, "unapproved command"):
                    baseline.run_fixed(label, args, timeout)
        popen.assert_not_called()

    def test_real_success_command_records_monotonic_time(self):
        real_popen = baseline.subprocess.Popen
        with mock.patch.object(baseline.subprocess, "Popen", side_effect=lambda args, **kw: real_popen(["bash", "-c", "printf ok"], **kw)) as popen:
            elapsed = baseline.run_fixed(self.approved_label, self.approved_args, 3)
        self.assertEqual(popen.call_args.args[0], self.approved_args)
        self.assertGreaterEqual(elapsed, 0)
        self.assertLess(elapsed, 3)

    def test_timeout_terminates_process_group(self):
        real_popen = baseline.subprocess.Popen
        with mock.patch.object(baseline.subprocess, "Popen", side_effect=lambda args, **kw: real_popen(["bash", "-c", "sleep 6 & wait"], **kw)) as popen:
            with self.assertRaisesRegex(RuntimeError, "timeout after"):
                baseline.run_fixed(self.approved_label, self.approved_args, 0.15)
        self.assertEqual(popen.call_args.args[0], self.approved_args)

    def test_keyboard_interrupt_cleans_child_process_group(self):
        fake = mock.Mock(pid=1975)
        fake.wait.side_effect = [KeyboardInterrupt(), 0]
        fake.poll.return_value = None
        with mock.patch.object(baseline.subprocess, "Popen", return_value=fake), \
             mock.patch.object(baseline.os, "killpg") as kill_group:
            with self.assertRaises(KeyboardInterrupt):
                baseline.run_fixed(self.approved_label, self.approved_args, 1)
        kill_group.assert_called_once_with(1975, baseline.signal.SIGKILL)
        fake.kill.assert_called_once()
        self.assertEqual(fake.wait.call_count, 2)

    def test_simulated_ready_path_is_explicitly_not_certified(self):
        with mock.patch.object(baseline, "probe", return_value={"ready": True}), \
             mock.patch.object(baseline, "run_fixed", side_effect=[1.0] * 10) as ran:
            res = baseline.run_baseline(3)
        self.assertEqual(ran.call_count, 10)
        self.assertEqual(res["status"], "MEASURED_LOCAL_ONLY_NOT_CERTIFIED")
        self.assertEqual(res["metrics"]["dotnet_api_release_incremental_build"]["p95_nearest_rank_seconds"], 1.0)
        self.assertEqual(res["metrics"]["mysql84_disposable_outbox_smoke"]["kind"],
                         "integration_duration_not_query_latency")

    def test_cli_probe_cannot_claim_real_compatibility(self):
        with mock.patch.object(baseline, "probe", return_value={"ready": False, "checks": {}, "versions": {}}), \
             mock.patch.object(baseline, "version", return_value=""), \
             contextlib.redirect_stdout(io.StringIO()) as output:
            exit_code = baseline.main(["--probe"])
        result = json.loads(output.getvalue())
        self.assertEqual(exit_code, 2)
        self.assertEqual(result["status"], "BLOCKED_MISSING_LOCAL_TOOLCHAIN")
        self.assertFalse(result["real_compatibility_verified"])
        self.assertEqual(result["metrics"], {})

    def test_selftest_does_not_create_ci_proof(self):
        with TemporaryDirectory() as td:
            with contextlib.redirect_stdout(io.StringIO()) as capture:
                ret = baseline.main(["--self-test"])
            self.assertEqual(ret, 0)
            self.assertIn("no benchmark fabricated", capture.getvalue())
            self.assertEqual(list(Path(td).iterdir()), [])


if __name__ == "__main__":
    main()

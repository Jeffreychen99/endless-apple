"""Offline updater regressions. No physical-device commands are executed."""
from contextlib import redirect_stderr, redirect_stdout
import importlib.util
import io
import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch


ROOT = Path(__file__).resolve().parents[2]
SPEC = importlib.util.spec_from_file_location("iphone_device", ROOT / "scripts/iphone-device.py")
device = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(device)


def details(state="available"):
    return {"properties": {
        "hardware": {"reality": "physical"},
        "connection": {"state": state, "pairingState": "paired"},
        "state": {"developerModeStatus": {"enabled": {"mode": 1}}},
    }}


class DeviceTests(unittest.TestCase):
    def setUp(self):
        self.output = io.StringIO()
        self.out = redirect_stdout(self.output)
        self.err = redirect_stderr(self.output)
        self.out.__enter__()
        self.err.__enter__()
        self.addCleanup(self.out.__exit__, None, None, None)
        self.addCleanup(self.err.__exit__, None, None, None)

    def test_fresh_and_legacy_device_reports(self):
        self.assertIsNone(device.connection_issue(details()))
        self.assertIsNone(device.connection_issue({
            "hardwareProperties": {"reality": "physical"},
            "connectionProperties": {"tunnelState": "connected", "pairingState": "paired"},
            "deviceProperties": {"developerModeStatus": "enabled", "ddiServicesAvailable": False},
        }))

    def test_cached_unavailable_device_is_not_ready_even_with_exit_zero(self):
        with patch.object(device, "command", return_value=details("unavailable")) as command, \
                patch.object(device.time, "sleep"):
            with self.assertRaisesRegex(device.DeviceError, "Mac cannot reach"):
                device.ready("synthetic-device")
        self.assertEqual(command.call_count, 3)

    def test_waits_for_connection_recovery(self):
        with patch.object(device, "command", side_effect=[details("unavailable"), details()]) as command, \
                patch.object(device.time, "sleep"):
            device.ready("synthetic-device")
        self.assertEqual(command.call_count, 2)

    def test_no_simulator_or_missing_hardware(self):
        for report in ({}, {"properties": None}, {"hardwareProperties": {"reality": "simulated"}}):
            with self.subTest(report=report), self.assertRaisesRegex(device.DeviceError, "physical iPhone"):
                device.connection_issue(report)

    def test_pairing_and_developer_refusals_do_not_retry(self):
        unpaired = details()
        unpaired["properties"]["connection"]["pairingState"] = "unpaired"
        disabled = details()
        disabled["properties"]["state"]["developerModeStatus"] = {"disabled": {}}
        for report, message in ((unpaired, "Trust"), (disabled, "Developer Mode")):
            with self.subTest(message=message), patch.object(device, "command", return_value=report) as command:
                with self.assertRaisesRegex(device.DeviceError, message):
                    device.ready("synthetic-device")
                self.assertEqual(command.call_count, 1)

    def test_json_error_classification_and_invalid_results(self):
        cases = [
            ({"error": {"code": 4016, "domain": "com.apple.dt.CoreDeviceError"}}, 1, 4016),
            ({"error": {"code": 4016, "domain": "other"}}, 1, None),
            ({"error": "invalid"}, 1, None),
            ([], 0, None),
            ({"result": None}, 0, None),
        ]
        for report, status, code in cases:
            def run(args, **kwargs):
                Path(args[args.index("--json-output") + 1]).write_text(json.dumps(report))
                return subprocess.CompletedProcess(args, status, "", "failure")
            with self.subTest(report=report), patch.object(device.subprocess, "run", side_effect=run):
                with self.assertRaises(device.DeviceError) as error:
                    device.command("synthetic-device", ["device", "info", "details"], 10)
                self.assertEqual(error.exception.code, code)

    def test_valid_result_and_text_only_4016(self):
        def run(args, **kwargs):
            Path(args[args.index("--json-output") + 1]).write_text(json.dumps({"result": details()}))
            return subprocess.CompletedProcess(args, 0, "", "")
        with patch.object(device.subprocess, "run", side_effect=run):
            self.assertEqual(device.command("synthetic-device", ["device", "info", "details"], 10), details())
        with patch.object(device.subprocess, "run", return_value=subprocess.CompletedProcess([], 1, "", "com.apple.dt.CoreDeviceError error 4016")):
            with self.assertRaises(device.DeviceError) as error:
                device.command("synthetic-device", [], 10)
            self.assertEqual(error.exception.code, 4016)

    def test_timeout_is_uncertain_and_not_a_retryable_assertion(self):
        with patch.object(device.subprocess, "run", side_effect=subprocess.TimeoutExpired("xcrun", 15)):
            with self.assertRaisesRegex(device.DeviceError, "timed out") as error:
                device.command("synthetic-device", [], 10)
            self.assertIsNone(error.exception.code)

    def test_install_timeout_has_recovery_guidance_and_does_not_retry(self):
        for message in ("The iPhone operation timed out.",
                        "ERROR: Command timeout of 300.0 seconds exceeded."):
            with tempfile.TemporaryDirectory() as app, \
                    patch.object(device, "ready"), \
                    patch.object(device, "command", side_effect=device.DeviceError(message)) as command:
                with self.assertRaisesRegex(device.DeviceError, "outcome is uncertain"):
                    device.install("synthetic-device", app)
                command.assert_called_once_with("synthetic-device",
                    ["device", "install", "app", app], 300)

    def test_launch_options_precede_bundle_id(self):
        def run(args, **kwargs):
            bundle_index = args.index("dev.endlessapple.client")
            self.assertEqual(args[:5], ["xcrun", "devicectl", "device", "process", "launch"])
            for option in ("--device", "--timeout", "--json-output", "--quiet", "--terminate-existing"):
                self.assertLess(args.index(option), bundle_index)
            self.assertEqual(args[-1], "dev.endlessapple.client")
            Path(args[args.index("--json-output") + 1]).write_text('{"result": {}}')
            return subprocess.CompletedProcess(args, 0, "", "")
        with patch.object(device.subprocess, "run", side_effect=run):
            device.command("synthetic-device", ["device", "process", "launch", "--terminate-existing", "dev.endlessapple.client"], 30)

    def test_install_retries_only_explicit_4016_after_rechecking(self):
        calls = []
        responses = iter([device.DeviceError("assertion", 4016), {}])
        def run(*args):
            calls.append("install")
            response = next(responses)
            if isinstance(response, Exception):
                raise response
            return response
        with tempfile.TemporaryDirectory() as app, \
                patch.object(device, "ready", side_effect=lambda _: calls.append("check")), \
                patch.object(device, "command", side_effect=run):
            device.install("synthetic-device", app)
        self.assertEqual(calls, ["check", "install", "check", "install"])

    def test_repeated_assertion_is_bounded(self):
        with tempfile.TemporaryDirectory() as app, patch.object(device, "ready"), \
                patch.object(device, "command", side_effect=device.DeviceError("assertion", 4016)) as command:
            with self.assertRaisesRegex(device.DeviceError, "Mac cannot reach"):
                device.install("synthetic-device", app)
            self.assertEqual(command.call_count, 2)

    def test_other_install_errors_are_not_retried(self):
        with tempfile.TemporaryDirectory() as app, patch.object(device, "ready"), \
                patch.object(device, "command", side_effect=device.DeviceError("Signing rejected")) as command:
            with self.assertRaisesRegex(device.DeviceError, "Signing rejected"):
                device.install("synthetic-device", app)
            self.assertEqual(command.call_count, 1)

    def test_recent_preflight_is_reused_but_stale_preflight_is_not(self):
        with tempfile.TemporaryDirectory() as app, patch.object(device.time,"monotonic",return_value=100), patch.object(device,"command",return_value={}):
            with patch.object(device,"ready") as ready:
                device.install("synthetic-device",app,checked_at=90)
                ready.assert_not_called()
            with patch.object(device,"ready") as ready:
                device.install("synthetic-device",app,checked_at=84)
                ready.assert_called_once_with("synthetic-device")

    def test_signing_accepts_only_configured_fingerprint_or_exact_name(self):
        fingerprint="A"*40
        result=subprocess.CompletedProcess([],0,stdout=f'  1) {fingerprint} "Apple Development: Fixture"\n',stderr="")
        with patch.object(device.subprocess,"run",return_value=result):
            device.check_signing_identity(fingerprint.lower())
            device.check_signing_identity("Apple Development: Fixture")
            with self.assertRaisesRegex(device.DeviceError,"configured signing identity"):
                device.check_signing_identity("B"*40)
            with self.assertRaises(device.DeviceError):device.check_signing_identity("Apple Development")

    def test_signing_missing_identity_has_actionable_error(self):
        with patch.object(device.subprocess,"run",return_value=subprocess.CompletedProcess([],0,stdout="0 valid identities found",stderr="")):
            with self.assertRaisesRegex(device.DeviceError,"private key"):
                device.check_signing_identity("A"*40)

    def test_signing_failure_prevents_build_and_install(self):
        with tempfile.TemporaryDirectory() as folder, patch.object(device,"__file__",str(Path(folder)/"client/scripts/iphone-device.py")), patch.dict(device.os.environ,{"ENDLESS_SIGNING_IDENTITY":"fixture","ENDLESS_PROVISIONING_PROFILE":"fixture"}), patch.object(device,"ready"), patch.object(device,"check_signing_identity",side_effect=device.DeviceError("Missing certificate")), patch.object(device.subprocess,"run") as build, patch.object(device,"install") as install:
            with self.assertRaisesRegex(device.DeviceError,"Missing certificate"):device.update("fixture",Path(folder)/"app")
            build.assert_not_called();install.assert_not_called()

    def test_update_reports_each_stage_without_saving_signing_settings(self):
        with tempfile.TemporaryDirectory() as folder:
            root=Path(folder);script=root/"client/scripts/iphone-device.py"
            with patch.object(device,"__file__",str(script)), patch.dict(device.os.environ,{"ENDLESS_SIGNING_IDENTITY":"private-identity","ENDLESS_PROVISIONING_PROFILE":"private-profile"}), patch.object(device,"ready"), patch.object(device,"check_signing_identity"), patch.object(device,"install") as install, patch.object(device,"command",return_value={}), patch.object(device.subprocess,"run",return_value=subprocess.CompletedProcess([],0)) as build:
                device.update("synthetic-device",Path(folder)/"game.app")
            self.assertEqual(build.call_count,1);install.assert_called_once()
            report=next((root/".local/artifacts").glob("iphone-update-*.json"));text=report.read_text();data=json.loads(text)
            self.assertEqual([r["step"] for r in data["steps"]],["Checking signing certificate","Checking iPhone connection","Building Endless","Installing Endless","Opening Endless"])
            self.assertTrue(all(r["passed"] for r in data["steps"]))
            self.assertNotIn("private-",text);self.assertNotIn("synthetic-device",text)

    def test_update_preflight_failure_never_builds_or_installs(self):
        with tempfile.TemporaryDirectory() as folder, patch.object(device,"__file__",str(Path(folder)/"client/scripts/iphone-device.py")), patch.dict(device.os.environ,{"ENDLESS_SIGNING_IDENTITY":"fixture","ENDLESS_PROVISIONING_PROFILE":"fixture"}), patch.object(device,"ready",side_effect=device.DeviceError("unavailable")), patch.object(device,"check_signing_identity"), patch.object(device.subprocess,"run") as build, patch.object(device,"install") as install:
            with self.assertRaisesRegex(device.DeviceError,"unavailable"):device.update("fixture",Path(folder)/"game.app")
            build.assert_not_called();install.assert_not_called()
            data=json.loads(next((Path(folder)/".local/artifacts").glob("*.json")).read_text())
            self.assertEqual([r["passed"] for r in data["steps"]],[True,False])

    def test_missing_app_does_not_touch_device(self):
        with patch.object(device, "ready") as ready, tempfile.TemporaryDirectory() as folder:
            with self.assertRaisesRegex(device.DeviceError, "app is missing"):
                device.install("synthetic-device", Path(folder) / "missing.app")
            ready.assert_not_called()

    def test_launch_failure_reports_installed_without_reinstalling(self):
        with patch.object(device, "install") as install, \
                patch.object(device, "command", side_effect=device.DeviceError("locked")):
            result = device.main(["deploy", "--device", "synthetic-device", "--app", "synthetic.app"])
        self.assertEqual(result, 1)
        install.assert_called_once()
        self.assertIn("was installed, but could not be opened", self.output.getvalue())
        self.assertNotIn("has been updated and opened", self.output.getvalue())

    def test_success_requires_install_then_launch(self):
        calls = []
        with patch.object(device, "install", side_effect=lambda *_: calls.append("install")), \
                patch.object(device, "command", side_effect=lambda *args: calls.append(args[1])):
            result = device.main(["deploy", "--device", "synthetic-device", "--app", "synthetic.app"])
        self.assertEqual(result, 0)
        self.assertEqual(calls[0], "install")
        self.assertEqual(calls[1][:3], ["device", "process", "launch"])

    def test_unavailable_preflight_stops_shell_before_build(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            scripts = root / "client/scripts"
            scripts.mkdir(parents=True)
            shutil.copyfile(ROOT / "scripts/update-iphone.sh", scripts / "update-iphone.sh")
            tools = root / "tools"
            tools.mkdir()
            shutil.copy2(ROOT.parent / "tools/run-python.sh", tools / "run-python.sh")
            (scripts / "iphone-device.py").write_text("import sys\nraise SystemExit(9 if sys.argv[1] == 'preflight' else 8)\n")
            (scripts / "dotnet-apple.sh").write_text("#!/bin/sh\ntouch '" + str(root / "built") + "'\n")
            (scripts / "dotnet-apple.sh").chmod(0o755)
            result = subprocess.run(["sh", str(scripts / "update-iphone.sh"), "--check"], env={
                "PATH": "/usr/bin:/bin", "ENDLESS_PYTHON": sys.executable, "ENDLESS_IPHONE_UDID": "synthetic-device",
                "ENDLESS_SIGNING_IDENTITY": "synthetic-identity", "ENDLESS_PROVISIONING_PROFILE": "synthetic-profile",
            }, capture_output=True, text=True)
            self.assertEqual(result.returncode, 9, result.stderr)
            self.assertFalse((root / "built").exists())


if __name__ == "__main__":
    unittest.main()

#!/usr/bin/env python3
"""Bounded physical-iPhone connection checks and deployment; no signing changes."""
from contextlib import contextmanager
import argparse
import json
import os
import re
from pathlib import Path
import subprocess
import sys
import tempfile
import time
import threading


CONNECTION_HELP = (
    "The Mac cannot reach your iPhone right now. Wireless installation is supported "
    "for an Xcode-paired phone: keep it unlocked and on the same reachable network. "
    "A direct data-capable USB cable can recover an unreliable wireless connection; "
    "accept Trust This Computer if prompted. If it remains unavailable, inspect "
    "Xcode's Devices window."
)


INSTALL_TIMEOUT = 300
INSTALL_TIMEOUT_HELP = (
    "Installation did not finish within five minutes. Its outcome is uncertain; "
    "check whether Endless updated before retrying. Keep the iPhone unlocked and "
    "connect it directly with a data-capable USB cable. If installation keeps "
    "stalling, restart the iPhone and retry. No automatic install retry was made."
)


class DeviceError(RuntimeError):
    def __init__(self, message, code=None):
        super().__init__(message)
        self.code = code


def command(device, args, timeout):
    with tempfile.TemporaryDirectory(prefix="endless-iphone-") as folder:
        report = Path(folder) / "result.json"
        try:
            result = subprocess.run(
                # Each action has three words (device process launch, etc.).
                # Launch treats everything after its bundle ID as app arguments.
                ["xcrun", "devicectl", *args[:3], "--device", device,
                 "--timeout", str(timeout), "--json-output", str(report), "--quiet",
                 *args[3:]],
                capture_output=True, text=True, timeout=timeout + 5,
            )
        except subprocess.TimeoutExpired as error:
            raise DeviceError("The iPhone operation timed out. Check its connection and whether the app was installed before trying again.") from error
        except OSError as error:
            raise DeviceError("Could not run Xcode's device tool: " + str(error)) from error
        try:
            data = json.loads(report.read_text())
        except (OSError, ValueError):
            data = {}
        if not isinstance(data, dict):
            raise DeviceError("Xcode returned an invalid iPhone operation report.")
        error = data.get("error") or {}
        if result.returncode or error:
            message = (result.stderr or result.stdout).strip() or "The iPhone operation failed."
            if not isinstance(error, dict):
                raise DeviceError(message)
            code = error.get("code") if error.get("domain") == "com.apple.dt.CoreDeviceError" else None
            # Some versions fail before writing a JSON report.
            if "com.apple.dt.CoreDeviceError error 4016" in message:
                code = 4016
            raise DeviceError(message, code)
        if not isinstance(data.get("result"), dict):
            raise DeviceError("Xcode returned no usable iPhone operation result.")
        return data["result"]


def connection_issue(data):
    def section(parent, key):
        value = parent.get(key)
        return value if isinstance(value, dict) else {}

    properties = section(data, "properties")
    hardware = section(properties, "hardware") or section(data, "hardwareProperties")
    if hardware.get("reality") != "physical":
        raise DeviceError("The configured update target is not a physical iPhone.")
    connection = section(properties, "connection")
    legacy = section(data, "connectionProperties")
    state = connection.get("state", legacy.get("tunnelState"))
    if state not in ("available", "connected"):
        return CONNECTION_HELP
    paired = connection.get("pairingState", legacy.get("pairingState"))
    if paired is not None and paired != "paired":
        raise DeviceError("The iPhone is not paired with this Mac. Complete its Trust prompt in Xcode first.")
    developer = section(properties, "state").get("developerModeStatus")
    if isinstance(developer, dict) and "disabled" in developer:
        raise DeviceError("Enable Developer Mode on the iPhone before installing a development build.")
    legacy_developer = section(data, "deviceProperties").get("developerModeStatus")
    if legacy_developer == "disabled":
        raise DeviceError("Enable Developer Mode on the iPhone before installing a development build.")
    return None


def ready(device, attempts=3):
    for attempt in range(attempts):
        try:
            issue = connection_issue(command(device, ["device", "info", "details"], 10))
            if issue is None:
                print("iPhone connection available. Keep it connected and unlocked.", flush=True)
                return
        except DeviceError as error:
            if error.code != 4016:
                raise
            issue = CONNECTION_HELP
        if attempt + 1 < attempts:
            if attempt == 0:
                print("Waiting for the iPhone connection. Keep the phone connected and unlocked…", flush=True)
            time.sleep(2)
    raise DeviceError(issue, 4016)


def install(device, app, checked_at=None):
    if not Path(app).is_dir():
        raise DeviceError("The built iPhone app is missing. Build it before installing.")
    for attempt in range(2):
        if attempt or checked_at is None or time.monotonic() - checked_at > 15:
            ready(device)
        print("Installing Endless on your iPhone…", flush=True)
        try:
            command(device, ["device", "install", "app", str(app)], INSTALL_TIMEOUT)
            return
        except DeviceError as error:
            if "timed out" in str(error).lower() or "timeout" in str(error).lower():
                raise DeviceError(INSTALL_TIMEOUT_HELP) from error
            if error.code != 4016 or attempt:
                if error.code == 4016:
                    raise DeviceError(CONNECTION_HELP, 4016) from error
                raise
            print("The iPhone connection was lost before installation. Checking once more…", flush=True)


@contextmanager
def timed_step(name, rows):
    started = time.monotonic()
    print(name + "…", flush=True)
    done = threading.Event()
    def progress():
        while not done.wait(10):
            print(f"{name}… {time.monotonic() - started:.0f}s elapsed", flush=True)
    worker = threading.Thread(target=progress, daemon=True)
    worker.start()
    passed = False
    try:
        yield
        passed = True
    finally:
        done.set()
        worker.join()
        elapsed = time.monotonic() - started
        rows.append({"step": name, "seconds": round(elapsed, 3), "passed": passed})
        print(f"{name}: {elapsed:.1f}s" + ("" if passed else " (stopped)"), flush=True)


def open_app(device):
    try:
        command(device, ["device", "process", "launch", "--terminate-existing", "dev.endlessapple.client"], 30)
    except DeviceError as error:
        raise DeviceError("Endless was installed, but could not be opened. Unlock the iPhone and open Endless manually.\n" + str(error), error.code) from error


def check_signing_identity(identity):
    """Validate the configured identity without choosing a different team or changing Keychain."""
    try:
        result = subprocess.run(["security", "find-identity", "-v", "-p", "codesigning"],
                                capture_output=True, text=True, timeout=15)
    except (OSError, subprocess.TimeoutExpired) as error:
        raise DeviceError("Could not check Apple signing certificates. Unlock the login Keychain and try again.") from error
    if result.returncode:
        raise DeviceError("Could not read signing identities from Keychain. Unlock the login Keychain and try again.")
    identities = re.findall(r'^\s*\d+\)\s+([0-9A-Fa-f]{40})\s+"([^"\n]+)"', result.stdout, re.MULTILINE)
    if any(identity.upper() == fingerprint.upper() or identity == name for fingerprint, name in identities):
        return
    if not identities:
        raise DeviceError("No valid Apple code-signing identity is available on this Mac. "
                          "Unlock the login Keychain first. If it is already unlocked, restore your Apple Development "
                          "certificate with its private key, or use Xcode Settings > Accounts > Manage Certificates "
                          "to set up development signing. Then update the matching signing identity and provisioning "
                          "profile in .local/iphone-signing.env. No certificates were created or revoked.")
    raise DeviceError("The configured signing identity is not available, although other identities exist. "
                      "Check development signing in Xcode and update ENDLESS_SIGNING_IDENTITY and the matching "
                      "ENDLESS_PROVISIONING_PROFILE in .local/iphone-signing.env. "
                      "The updater will not silently select another certificate or team.")


def update(device, app):
    root = Path(__file__).resolve().parents[2]
    identity = os.environ.get("ENDLESS_SIGNING_IDENTITY")
    profile = os.environ.get("ENDLESS_PROVISIONING_PROFILE")
    if not identity or not profile:
        raise DeviceError("Existing iPhone signing identity and profile are required.")
    report = root / ".local/artifacts" / f"iphone-update-{time.time_ns()}.json"
    rows = []
    try:
        with timed_step("Checking signing certificate", rows):
            check_signing_identity(identity)
        with timed_step("Checking iPhone connection", rows):
            ready(device)
        checked_at = time.monotonic()
        with timed_step("Building Endless", rows):
            result = subprocess.run([str(root / "client/scripts/dotnet-apple.sh"), "build", "Endless.iOS.csproj",
                                     "-r", "ios-arm64", f"-p:CodesignKey={identity}", f"-p:CodesignProvision={profile}"])
            if result.returncode:
                raise DeviceError("The iPhone build failed. See the build message above.")
        with timed_step("Installing Endless", rows):
            # A six-second unchanged build does not need the same device discovery
            # twice. Long builds and explicit connection-loss retries recheck it.
            install(device, app, checked_at=checked_at)
        with timed_step("Opening Endless", rows):
            open_app(device)
        print("Endless has been updated and opened on your iPhone.", flush=True)
    finally:
        report.parent.mkdir(parents=True, exist_ok=True)
        report.write_text(json.dumps({"steps": rows, "totalSeconds": round(sum(row["seconds"] for row in rows), 3)}, indent=2))
        print(f"Update timing saved to {report}", flush=True)


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("operation", choices=("check", "preflight", "deploy", "update"))
    parser.add_argument("--device", required=True)
    parser.add_argument("--app", type=Path)
    args = parser.parse_args(argv)
    if args.operation in ("deploy", "update") and args.app is None:
        parser.error("deploy/update requires --app")
    try:
        if args.operation == "preflight":
            check_signing_identity(os.environ.get("ENDLESS_SIGNING_IDENTITY", ""))
            ready(args.device)
            print("Signing identity and device connection are ready.", flush=True)
            return 0
        if args.operation == "check":
            ready(args.device)
            return 0
        if args.operation == "update":
            update(args.device, args.app)
            return 0
        install(args.device, args.app)
        print("Endless is installed. Opening it on your iPhone…", flush=True)
        open_app(args.device)
        print("Endless has been updated and opened on your iPhone.", flush=True)
        return 0
    except DeviceError as error:
        print("Update stopped: " + str(error), file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())

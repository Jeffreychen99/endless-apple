#!/usr/bin/env python3
"""Offline validation driver: one build, selected suites, complete local logs."""
from pathlib import Path
import json
import hashlib
import os
import subprocess
import sys
import time

ROOT = Path(__file__).resolve().parents[2]


def build_fingerprint(include_outputs=True):
    """Proof for opt-in reuse: source/configuration, SDK identity and runner outputs."""
    scopes = [ROOT / p for p in ("client/engine", "client/apps/session-core", "client/tests/protocol", "client/tests/support", "tools/playtest/controller")]
    files = set()
    for scope in scopes:
        if not scope.is_dir():
            return None
        files.update(p for p in scope.rglob("*") if p.is_file()
                     and not {"bin", "obj", "__pycache__"}.intersection(p.relative_to(scope).parts))
    for directory in (ROOT, ROOT / "client", ROOT / "client/tests", ROOT / "tools", ROOT / "tools/playtest"):
        for name in ("Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props", "NuGet.Config", "nuget.config", "global.json"):
            path = directory / name
            if path.is_file():
                files.add(path)
    files.update(ROOT / p for p in ("client/scripts/dotnet-local.sh", "client/scripts/run-build-locked.py", "client/scripts/validate.py", "tools/diagnostics/generate-packet-layouts.py"))
    # Restore metadata also changes when package resolution changes independently
    # of a project edit. Never trust only timestamps or one runner DLL.
    for scope in scopes:
        for pattern in ("project.assets.json", "*.nuget.g.props", "*.nuget.g.targets"):
            files.update(scope.rglob(pattern))
    output = ROOT / "client/tests/protocol/bin/Debug/net8.0"
    if include_outputs:
        if not (output / "Endless.Protocol.Tests.dll").is_file():
            return None
        files.update(p for p in output.rglob("*") if p.is_file())
    sdk_root = ROOT / (".local/dotnet-x64" if os.environ.get("ENDLESS_DOTNET_ARCH")=="x64" else ".local/dotnet")
    sdk = sdk_root / "sdk"
    launcher=sdk_root/"dotnet"
    if not sdk.is_dir() or not launcher.is_file() or not os.access(launcher,os.X_OK):
        return None  # Unmanaged/global SDKs retain the ordinary build path.
    digest = hashlib.sha256()
    # Environment-selected SDK/build/package settings must not reuse a proof
    # from a different invocation. Values are hashed, never logged or saved.
    environment = {k:v for k,v in os.environ.items()
                   if k.upper().startswith(("DOTNET", "MSBUILD", "NUGET", "ENDLESS_DOTNET")) or k in ("PATH", "Configuration", "Platform")}
    digest.update(json.dumps(environment,sort_keys=True).encode())
    for name in ("dotnet",):
        path=sdk_root/name
        if path.is_file():files.add(path)
    for version in sdk.iterdir():
        if version.is_dir():
            for name in (".version", "dotnet.dll", "MSBuild.dll"):
                path=version/name
                if path.is_file():files.add(path)
    digest.update("\0".join(sorted(p.name for p in sdk.iterdir() if p.is_dir())).encode())
    for path in sorted(files):
        if not path.is_file() or path.is_symlink():
            return None
        digest.update(str(path.relative_to(ROOT)).encode());digest.update(b"\0")
        digest.update(hashlib.sha256(path.read_bytes()).digest())
    return digest.hexdigest()



# Only independently bounded areas are narrowed. New/shared/unknown paths fail
# closed to full, so this table is safe to extend after dependency review.
AREA_SUITES = {
    "client/tests/protocol/SkillsTests.cs": ["skills"],
    "client/tests/protocol/PartyControlTests.cs": ["party-controls"],
    "client/tests/protocol/PartyInvitationTests.cs": ["party-invitations"],
    "client/tests/protocol/PreparedSelfSkillTests.cs": ["prepared-self-skills"],
}


def select_changes(paths):
    if not paths:
        return ["full"], "No changed paths; full coverage avoids an empty validation run."
    selected = ["runner"]
    for path in paths:
        path = path.replace("\\", "/")
        if path.startswith("./"):
            path = path[2:]
        suites = AREA_SUITES.get(path)
        if suites is None:
            return ["full"], f"Shared or unmapped path requires full coverage: {path}"
        selected.extend(suites)
    return list(dict.fromkeys(selected)), "Reviewed change-area dependencies."


def change_arguments(args):
    """Resolve optional changed paths before the normal build/run driver."""
    paths, remaining = [], []
    requested = False
    index = 0
    while index < len(args):
        arg = args[index]
        if arg not in ("--changed-path", "--changed-from"):
            remaining.append(arg)
            index += 1
            continue
        requested = True
        if index + 1 >= len(args) or args[index + 1].startswith("--"):
            raise SystemExit(f"{arg} requires a value.")
        value = args[index + 1]
        index += 2
        if arg == "--changed-path":
            paths.append(value)
        else:
            # Include both rename endpoints, deletions and untracked files. Never
            # omit new files just because they are absent from git diff.
            for command in (["git", "diff", "--name-only", "-z", "--no-renames", "--end-of-options", value, "--"],
                            ["git", "ls-files", "--others", "--exclude-standard", "-z"]):
                result = subprocess.run(command, cwd=ROOT, capture_output=True, check=True)
                paths.extend(p.decode("utf-8", errors="surrogateescape") for p in result.stdout.split(b"\0") if p)
    if not requested:
        return remaining
    explicit = any(a == "--all-suites" or a == "--suite" or a == "--profile" or a.endswith("-only") for a in remaining)
    if explicit:
        print("Change selection: explicit suite/profile selection takes precedence.", flush=True)
        return remaining
    selected, reason = select_changes(paths)
    print(f"Change selection: {','.join(selected)}. {reason}", flush=True)
    return remaining + ["--suite", ",".join(selected)]


def main(argv=None):
    args = list(sys.argv[1:] if argv is None else argv)
    if "--help" in args or "-h" in args:
        print("Usage: validate.py [--suite NAME[,NAME...]] [--assets PATH] [--no-build | --reuse-build-if-current] [--include-python]\n"
              "Build once and run selected offline suites. Use --list-suites to list the available suites.\n"
              "--no-build requires an existing test assembly; --reuse-build-if-current verifies build inputs and outputs.")
        return 0
    args = change_arguments(args)
    include_python = not args or "--include-python" in args
    no_build = "--no-build" in args
    reuse_build = "--reuse-build-if-current" in args
    args = [arg for arg in args if arg not in ("--include-python", "--no-build", "--reuse-build-if-current")]
    for option in ("--assets", "--previews", "--speech-preview-file", "--timing-output"):
        for index, arg in enumerate(args[:-1]):
            if arg == option and not args[index + 1].startswith("--"):
                args[index + 1] = str((ROOT / args[index + 1]).resolve())
    artifacts = ROOT / ".local" / "artifacts" / f"validation-{time.time_ns()}"
    artifacts.mkdir(parents=True)
    stages = []
    wrapper = ROOT / "client/scripts/dotnet-local.sh"
    assembly = ROOT / "client/tests/protocol/bin/Debug/net8.0/Endless.Protocol.Tests.dll"

    def stage(name, command):
        log = artifacts / f"{name}.log"
        started = time.perf_counter()
        with log.open("w") as output:
            result = subprocess.run([str(part) for part in command], cwd=ROOT, stdout=output, stderr=subprocess.STDOUT)
        elapsed = time.perf_counter() - started
        stages.append(dict(name=name, category="compilation" if name=="build" else "protocol" if name=="protocol" else "python", passed=result.returncode == 0, elapsedMilliseconds=elapsed * 1000, log=str(log)))
        if result.returncode:
            print(f"FAIL {name} ({elapsed:.2f}s). Log: {log}", flush=True)
            print("\n".join(log.read_text(errors="replace").splitlines()[-50:]), flush=True)
            raise SystemExit(result.returncode)
        print(f"PASS {name} ({elapsed:.2f}s)", flush=True)
        return log

    try:
        if not no_build:
            stamp = ROOT / ".local/validation-build.json"
            started = time.perf_counter()
            fingerprint = build_fingerprint() if reuse_build else None
            try:
                previous = json.loads(stamp.read_text()).get("fingerprint")
            except (OSError, ValueError, AttributeError):
                previous = None
            if fingerprint is not None and fingerprint == previous:
                print("REUSE build (source, configuration and outputs verified)", flush=True)
                stages.append(dict(name="build",category="compilation",passed=True,reused=True,
                                   elapsedMilliseconds=(time.perf_counter()-started)*1000,log=None))
            else:
                # A failed/interrupted build can never leave reusable proof.
                stamp.unlink(missing_ok=True)
                before = build_fingerprint(include_outputs=False) if reuse_build else None
                stage("build", [wrapper, "build", ROOT / "client/tests/protocol", "-p:UseSharedCompilation=false", "--disable-build-servers"])
                after = build_fingerprint() if reuse_build else None
                # The post-build proof includes newly emitted outputs. A later
                # source edit or replaced/deleted output invalidates it directly.
                if after is not None and before is not None and before == build_fingerprint(include_outputs=False):
                    stamp.write_text(json.dumps(dict(fingerprint=after)))
        elif not assembly.is_file():
            raise SystemExit("--no-build requires an existing test assembly. Run without it first.")
        timing = artifacts / "suites.json"
        if "--timing-output" in args:
            index = args.index("--timing-output")
            if index + 1 < len(args):
                timing = Path(args[index + 1])
        else:
            args += ["--timing-output", str(timing)]
        stage("packet-layouts", [sys.executable, ROOT / "tools/diagnostics/generate-packet-layouts.py", "--check"])
        log = stage("protocol", [wrapper, "exec", assembly, *args])
        if "--plan" in args or "--list-suites" in args:
            print(log.read_text(), end="")
            return 0
        if timing.is_file():
            summary = json.loads(timing.read_text())
            print(f"Protocol: {summary['completedSuites']} suites, {summary['checks']} checks. Comparisons are not scenario counts.", flush=True)
        if include_python:
            for name, directory in (("assets", "client/tests/assets"), ("scripts", "client/tests/scripts"), ("automation", "playthrough/automation/tests")):
                stage(name, [sys.executable, "-m", "unittest", "discover", "-s", directory, "-v"])
    finally:
        (artifacts / "stages.json").write_text(json.dumps(stages, indent=2))
        print(f"Validation logs: {artifacts}", flush=True)
    return 0


if __name__ == "__main__":
    sys.exit(main())

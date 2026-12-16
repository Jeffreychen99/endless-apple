"""Offline validation-driver regressions; no SDK, simulator or account is used."""
from contextlib import redirect_stdout
import importlib.util
import io
import json
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[3]
SPEC = importlib.util.spec_from_file_location("validation", ROOT / "client/scripts/validate.py")
validation = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(validation)


class ValidationTests(unittest.TestCase):
    def test_help_does_not_build_or_create_artifacts(self):
        with patch.object(validation.subprocess,"run",side_effect=AssertionError("help must not build")), \
             patch.object(Path,"mkdir",side_effect=AssertionError("help must not write artifacts")), \
             redirect_stdout(io.StringIO()) as output:
            self.assertEqual(validation.main(["--help"]),0)
        self.assertIn("Usage:",output.getvalue())

    def test_reuse_proof_tracks_content_outputs_and_missing_files(self):
        with tempfile.TemporaryDirectory() as directory, patch.object(validation,"ROOT",Path(directory)):
            root=Path(directory)
            for path in ("client/engine", "client/tests/protocol", "client/tests/support", "tools/playtest/controller", ".local/dotnet/sdk/8.0.test", "client/scripts"):
                (root/path).mkdir(parents=True,exist_ok=True)
            launcher=root/".local/dotnet/dotnet";launcher.write_bytes(b"fixture launcher");launcher.chmod(0o755)
            source=root/"client/engine/Rule.cs";source.write_text("first")
            output=root/"client/tests/protocol/bin/Debug/net8.0/Endless.Protocol.Tests.dll";output.parent.mkdir(parents=True);output.write_bytes(b"assembly")
            for path in ("client/scripts/dotnet-local.sh","client/scripts/run-build-locked.py","client/scripts/validate.py","client/apps/session-core/WorldRenderCoordinator.cs","tools/diagnostics/generate-packet-layouts.py"):
                (root/path).parent.mkdir(parents=True,exist_ok=True);(root/path).write_text("fixture")
            first=validation.build_fingerprint();inputs=validation.build_fingerprint(False)
            for name in ("WorldRenderCoordinator", "WorldSessionPresentation", "WorldNavigationController"):
                shared=root/f"client/apps/session-core/{name}.cs"
                original=shared.read_text() if shared.exists() else None
                shared.write_text("changed shared coordination")
                self.assertNotEqual(first,validation.build_fingerprint())
                if original is None:shared.unlink()
                else:shared.write_text(original)
            self.assertEqual(first,validation.build_fingerprint())
            self.assertIsNotNone(first)
            support=root/"client/tests/support/OfflineFixture.cs";support.write_text("shared fixture")
            self.assertNotEqual(first,validation.build_fingerprint())
            support.unlink();self.assertEqual(first,validation.build_fingerprint())
            source.write_text("other");self.assertNotEqual(first,validation.build_fingerprint())
            source.write_text("first");self.assertEqual(first,validation.build_fingerprint())
            output.write_bytes(b"replaced");self.assertNotEqual(first,validation.build_fingerprint());self.assertEqual(inputs,validation.build_fingerprint(False))
            config=root/"client/nuget.config";config.write_text("changed restore configuration")
            self.assertNotEqual(inputs,validation.build_fingerprint(False))
            with patch.dict(validation.os.environ,{"MSBuildSyntheticFlag":"changed"}):
                self.assertNotEqual(first,validation.build_fingerprint())
            launcher.unlink();self.assertIsNone(validation.build_fingerprint())
            launcher.write_bytes(b"fixture launcher");launcher.chmod(0o755)
            output.unlink();self.assertIsNone(validation.build_fingerprint())

    def test_verified_reuse_skips_only_compilation_and_edits_rebuild(self):
        with tempfile.TemporaryDirectory() as directory, patch.object(validation,"ROOT",Path(directory)):
            root=Path(directory);(root/".local").mkdir()
            calls=[]
            def execute(command,**kwargs):
                calls.append(command)
                return subprocess.CompletedProcess(command,0)
            args=["--reuse-build-if-current","--suite","runner"]
            with patch.object(validation,"build_fingerprint",return_value="one"), patch.object(validation.subprocess,"run",side_effect=execute), redirect_stdout(io.StringIO()):
                validation.main(args);validation.main(args)
            self.assertEqual(sum("build" in command for command in calls),1)
            self.assertEqual(sum("exec" in command for command in calls),2)
            with patch.object(validation,"build_fingerprint",return_value="changed"), patch.object(validation.subprocess,"run",side_effect=execute), redirect_stdout(io.StringIO()):
                validation.main(args)
            self.assertEqual(sum("build" in command for command in calls),2)

    def test_changed_inputs_during_build_never_create_reuse_proof(self):
        with tempfile.TemporaryDirectory() as directory, patch.object(validation,"ROOT",Path(directory)):
            root=Path(directory);(root/".local").mkdir()
            with patch.object(validation,"build_fingerprint",side_effect=["old-output","before","new-output","edited-during-build"]), patch.object(validation.subprocess,"run",return_value=subprocess.CompletedProcess([],0)), redirect_stdout(io.StringIO()):
                validation.main(["--reuse-build-if-current","--suite","runner"])
            self.assertFalse((root/".local/validation-build.json").exists())

    def test_failed_rebuild_removes_previous_reuse_proof(self):
        with tempfile.TemporaryDirectory() as directory, patch.object(validation,"ROOT",Path(directory)):
            root=Path(directory);(root/".local").mkdir();stamp=root/".local/validation-build.json"
            stamp.write_text(json.dumps({"fingerprint":"previous"}))
            with patch.object(validation,"build_fingerprint",return_value="changed"), patch.object(validation.subprocess,"run",return_value=subprocess.CompletedProcess([],7)), redirect_stdout(io.StringIO()):
                with self.assertRaises(SystemExit):validation.main(["--reuse-build-if-current","--suite","runner"])
            self.assertFalse(stamp.exists())

    def run_driver(self, args, failure=None):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            assembly = root / "client/tests/protocol/bin/Debug/net8.0/Endless.Protocol.Tests.dll"
            assembly.parent.mkdir(parents=True)
            assembly.touch()
            calls = []

            def execute(command, **kwargs):
                self.assertEqual(kwargs["cwd"], root)
                calls.append(command)
                kwargs["stdout"].write("complete captured output\n")
                if "exec" in command and "--timing-output" in command:
                    timing = Path(command[command.index("--timing-output") + 1])
                    timing.parent.mkdir(parents=True, exist_ok=True)
                    timing.write_text(json.dumps(dict(completedSuites=3, checks=17)))
                return subprocess.CompletedProcess(command, failure or 0)

            output = io.StringIO()
            with patch.object(validation, "ROOT", root), patch.object(validation.subprocess, "run", side_effect=execute), redirect_stdout(output):
                if failure:
                    with self.assertRaises(SystemExit) as error:
                        validation.main(args)
                    self.assertEqual(error.exception.code, failure)
                else:
                    self.assertEqual(validation.main(args), 0)
            reports = list(root.glob(".local/artifacts/validation-*/stages.json"))
            self.assertEqual(len(reports), 1)
            return calls, json.loads(reports[0].read_text()), output.getvalue()

    def test_default_builds_once_then_keeps_all_collections(self):
        calls, stages, output = self.run_driver([])
        self.assertEqual([stage["name"] for stage in stages], ["build", "packet-layouts", "protocol", "assets", "scripts", "automation"])
        self.assertEqual(sum("build" in command for command in calls), 1)
        self.assertIn("Protocol: 3 suites, 17 checks", output)
        self.assertNotIn("complete captured output", output)

    def test_focused_selection_and_paths_are_preserved_without_python(self):
        calls, stages, _ = self.run_driver(["--no-build", "--suite", "history,quest-dialogue", "--assets", ".local/fixture"])
        self.assertEqual([stage["name"] for stage in stages], ["packet-layouts", "protocol"])
        self.assertIn("history,quest-dialogue", calls[1])
        self.assertTrue(Path(calls[1][calls[1].index("--assets") + 1]).is_absolute())

    def test_python_can_be_explicitly_added_to_targeted_run(self):
        _, stages, _ = self.run_driver(["--no-build", "--suite", "runner", "--include-python"])
        self.assertEqual([stage["name"] for stage in stages], ["packet-layouts", "protocol", "assets", "scripts", "automation"])

    def test_plan_prints_details_and_runs_no_python(self):
        _, stages, output = self.run_driver(["--no-build", "--profile", "full", "--plan", "--include-python"])
        self.assertEqual(len(stages), 2)
        self.assertIn("complete captured output", output)

    def test_failure_stops_later_stages_and_retains_details(self):
        _, stages, output = self.run_driver([], failure=7)
        self.assertEqual(len(stages), 1)
        self.assertFalse(stages[0]["passed"])
        self.assertIn("complete captured output", output)

    def test_change_selection_combines_reviewed_dependencies(self):
        selected, _ = validation.select_changes(["client/tests/protocol/SkillsTests.cs", "client/tests/protocol/PartyControlTests.cs", "client/tests/protocol/SkillsTests.cs"])
        self.assertEqual(selected, ["runner", "skills", "party-controls"])

    def test_uncertain_shared_deleted_or_empty_paths_require_full(self):
        for paths in ([], ["client/engine/protocol/RechargedWorldState.cs"], ["client/engine/world/WorldRenderer.cs"], ["client/apps/iphone/NewView.cs"], ["../SkillsTests.cs"]):
            self.assertEqual(validation.select_changes(paths)[0], ["full"])

    def test_explicit_selection_overrides_inference(self):
        with redirect_stdout(io.StringIO()):
            args = validation.change_arguments(["--changed-path", "unknown", "--suite", "skills"])
        self.assertEqual(args, ["--suite", "skills"])
        with self.assertRaises(SystemExit):
            validation.change_arguments(["--changed-from"])

    def test_changed_from_includes_untracked_paths_and_rename_endpoints(self):
        results = [subprocess.CompletedProcess([], 0, b"client/tests/protocol/SkillsTests.cs\0deleted.cs\0"),
                   subprocess.CompletedProcess([], 0, b"new.cs\0")]
        with patch.object(validation.subprocess, "run", side_effect=results) as run, redirect_stdout(io.StringIO()):
            args = validation.change_arguments(["--changed-from", "HEAD", "--plan"])
        self.assertEqual(args, ["--plan", "--suite", "full"])
        self.assertIn("--no-renames", run.call_args_list[0].args[0])
        self.assertIn("--others", run.call_args_list[1].args[0])

    def test_unknown_ui_method_rejected_before_any_simulator_command(self):
        result = subprocess.run(["bash", ROOT / "client/scripts/test-iphone-ui.sh", "invalid-device", "testDoesNotExist"], capture_output=True, text=True)
        self.assertEqual(result.returncode, 2)
        self.assertIn("Unknown UI test method", result.stderr)
        self.assertNotIn("Build", result.stdout)


if __name__ == "__main__":
    unittest.main()

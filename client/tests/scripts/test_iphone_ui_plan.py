import importlib.util
from pathlib import Path
import tempfile
import json
import os
import unittest

ROOT=Path(__file__).resolve().parents[3]
def module(name):
    spec=importlib.util.spec_from_file_location(name,ROOT/'client/scripts'/f'{name}.py');m=importlib.util.module_from_spec(spec);spec.loader.exec_module(m);return m
plan=module('iphone-ui-plan');proof=module('iphone-ui-proof')
class UIPlanTests(unittest.TestCase):
    def test_groups_validate_and_deduplicate(self):
        self.assertEqual(plan.plan(['--group','small','testA','--reuse-build'],'func testA() {}\nfunc testB() {}',{'small':['testB','testA']}),['testB','testA'])
    def test_invalid_choices_fail_before_build(self):
        for args in [['--group'],['--group','unknown'],['testMissing'],['--unexpected']]:
            with self.assertRaises(ValueError):plan.plan(args,'func testA() {}',{})
    def test_all_reviewed_groups_exist(self):
        import json
        for name in json.loads((ROOT/'client/tests/iphone-ui/groups.json').read_text()):self.assertTrue(plan.plan(['--group',name]))
    def test_proof_tracks_content_and_ignores_outputs(self):
        with tempfile.TemporaryDirectory() as directory:
            root=Path(directory);source=root/'client/apps/view.cs';source.parent.mkdir(parents=True);source.write_text('old')
            first=proof.inputs(root);source.write_text('new');self.assertNotEqual(first,proof.inputs(root))
            launcher=root/'client/scripts/test-iphone-ui.sh';launcher.parent.mkdir(parents=True);launcher.write_text('first build flags');first=proof.inputs(root);launcher.write_text('new build flags');self.assertNotEqual(first,proof.inputs(root))
            first=proof.inputs(root);output=source.parent/'obj/cache.cs';output.parent.mkdir();output.write_text('output');self.assertEqual(first,proof.inputs(root))
    def test_proof_tracks_shared_offline_fixtures(self):
        with tempfile.TemporaryDirectory() as directory:
            root=Path(directory);source=root/'client/tests/support/OfflineFixture.cs';source.parent.mkdir(parents=True)
            source.write_text('before');first=proof.inputs(root)
            source.write_text('after');self.assertNotEqual(first,proof.inputs(root))

    def test_record_rejects_sources_changed_during_build(self):
        with tempfile.TemporaryDirectory() as directory:
            root=Path(directory);derived=root/'derived';derived.mkdir()
            source=root/'client/apps/view.cs';source.parent.mkdir(parents=True);source.write_text('old')
            (derived/'.endless-ui-inputs.json').write_text(json.dumps({'sources':proof.inputs(root),'simulator':'A'}))
            paths=[root/'client/apps/iphone/bin/Debug/net10.0-ios/iossimulator-arm64/Endless.iOS.app/Endless.iOS',derived/'Build/Products/Debug-iphonesimulator/EndlessUITests-Runner.app/PlugIns/EndlessUITests.xctest/EndlessUITests']
            for output in paths:output.parent.mkdir(parents=True,exist_ok=True);output.write_text('binary')
            proof.record(root,derived,'A')
            original=proof.state(root,derived,'A')
            self.assertEqual(original,proof.state(root,Path(os.path.relpath(derived)),'A'))
            self.assertNotEqual(original,proof.state(root,derived,'B'))
            paths[0].write_text('replacement binary');self.assertNotEqual(original,proof.state(root,derived,'A'))
            source.write_text('new')
            with self.assertRaises(ValueError):proof.record(root,derived,'A')
            paths[0].unlink()
            with self.assertRaises(OSError):proof.state(root,derived,'A')
if __name__=='__main__':unittest.main()

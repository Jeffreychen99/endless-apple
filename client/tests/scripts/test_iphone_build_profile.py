"""MSBuild target/task timing stays separate; nested timings cannot be summed."""
import importlib.util
from pathlib import Path
import unittest

SPEC = importlib.util.spec_from_file_location('iphone_build_profile', Path(__file__).resolve().parents[2] / 'scripts/profile-iphone-build.py')
profile = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(profile)


class BuildProfileTests(unittest.TestCase):
    def test_target_and_task_rows_remain_separate(self):
        rows = profile.summary_rows('''Target Performance Summary:
      1200 ms  _CompileToNative                 1 calls
        25 ms  _CodesignAppBundle               1 calls
Task Performance Summary:
      1190 ms  MTouch                           1 calls
        12 ms  Copy                            18 calls
Build succeeded.
''')
        self.assertEqual([r['kind'] for r in rows], ['target', 'target', 'task', 'task'])
        self.assertEqual(rows[0]['name'], '_CompileToNative')
        self.assertEqual(rows[-1]['calls'], 18)
        self.assertEqual(rows[-1]['milliseconds'], 12)

    def test_failure_before_summary_produces_no_invented_timings(self):
        self.assertEqual(profile.summary_rows('error: signing failed\nTime Elapsed 00:00:01'), [])

    def test_build_elapsed_excludes_external_lock_wait(self):
        output='Waiting for another build using this SDK to finish…\nTime Elapsed 00:01:02.34'
        self.assertEqual(profile.build_elapsed(output),62.34)
        self.assertIsNone(profile.build_elapsed('interrupted'))

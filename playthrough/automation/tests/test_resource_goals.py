"""CLI goal semantics across ground pickups and tool harvesting; no live login."""
import contextlib
import io
from pathlib import Path
import sys
import unittest
from unittest.mock import patch


from playthrough.automation.gathering import collect_resources as collect_ore
from playthrough.automation.gathering import launch_mining
from playthrough.automation.gathering import resource_profiles


class ResourceGoalTests(unittest.TestCase):
    def test_both_entry_points_preserve_continuous_and_explicit_goals_for_all_modes(self):
        profiles=resource_profiles.catalog(resource_profiles.DEFAULT_CATALOG)
        for original in profiles:
            # A legacy catalog must not silently replace the user's continuous goal.
            profile=dict(original,defaultGoal=10)
            for flags,expected in (([],0),(['--goal','0'],0),(['--goal','17'],17)):
                for entry in ('launcher','collector'):
                    with self.subTest(resource=profile['id'],flags=flags,entry=entry),patch.object(resource_profiles,'catalog',return_value=[profile]),patch.object(resource_profiles,'verify_map'),patch.object(resource_profiles,'ensure_runnable'):
                        if entry=='launcher':
                            output=io.StringIO()
                            with patch.object(sys,'argv',['launch_mining.py','--resource',profile['id'],*flags]),patch.object(launch_mining,'prepare_launch',return_value=True),patch.object(launch_mining,'run',return_value=7) as run,patch.object(Path,'is_file',return_value=True),contextlib.redirect_stdout(output):
                                self.assertEqual(launch_mining.main(),7)
                            self.assertIn('resource goal '+(str(expected) if expected else 'continuous'),output.getvalue())
                            self.assertIn('no time limit',output.getvalue())
                            run.assert_called_once() # Stubbed build; no owner replacement/login.
                        else:
                            with patch.object(sys,'argv',['collect_resources.py','--resource',profile['id'],'--login-file','unused',*flags]),patch.object(collect_ore,'supervised_run',return_value=0) as run:
                                with self.assertRaises(SystemExit) as result:collect_ore.main()
                            self.assertEqual(result.exception.code,0)
                            args=run.call_args.args[0]
                            self.assertEqual((args.goal,args.minutes),(expected,0))

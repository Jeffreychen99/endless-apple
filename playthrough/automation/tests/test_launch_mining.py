"""Launcher readiness checks use synthetic sockets/processes, never a login."""
from contextlib import contextmanager, nullcontext
import unittest
from pathlib import Path
from unittest.mock import Mock, patch


from playthrough.automation.gathering import launch_mining as launch

class MiningLaunchTests(unittest.TestCase):
    def setUp(self):
        preparation=patch.object(launch,"prepare_launch",return_value=True)
        preparation.start();self.addCleanup(preparation.stop)
        launch.runner.stopping = False
        maps=patch.object(launch.resource_profiles,'verify_map')
        maps.start()
        self.addCleanup(maps.stop)
        takeover=patch.object(launch,'replacement_session',side_effect=lambda _:nullcontext())
        takeover.start()
        self.addCleanup(takeover.stop)

    def test_missing_noninteractive_selection_never_replaces_owner(self):
        with patch.object(launch.sys,'argv',['launch_mining.py']),patch('sys.stdin.isatty',return_value=False),patch('sys.stderr'),patch.object(launch,'run') as run,patch.object(launch,'prepare_launch',return_value=True),patch.object(launch,'replacement_session') as takeover:
            with self.assertRaises(SystemExit):launch.main()
        run.assert_not_called();takeover.assert_not_called()

    def test_unknown_resource_is_a_friendly_error_before_takeover(self):
        with patch.object(launch.sys,'argv',['launch_mining.py','--resource','missing']),patch('sys.stderr'),patch.object(launch,'run') as run,patch.object(launch,'prepare_launch',return_value=True),patch.object(launch,'replacement_session') as takeover:
            with self.assertRaises(SystemExit) as stopped:launch.main()
        self.assertEqual(stopped.exception.code,2)
        run.assert_not_called();takeover.assert_not_called()

    def test_selected_profile_check_never_logs_in(self):
        with patch.object(launch.sys,'argv',['launch_mining.py','--resource','grimite','--check']),patch.object(launch,'run') as run,patch.object(launch,'prepare_launch',return_value=True),patch.object(launch,'replacement_session') as takeover:
            self.assertEqual(launch.main(),0)
        run.assert_not_called();takeover.assert_not_called()

    def test_selected_map_is_passed_to_the_collector(self):
        with patch.object(launch.sys,'argv',['launch_mining.py','--resource','basic-log','--map','Aeven Outlet']), \
             patch.object(launch.Path,'is_file',return_value=True),patch.object(launch,'run',return_value=0) as run:
            self.assertEqual(launch.main(),0)
        argv=run.call_args_list[1].args[0]
        self.assertEqual(argv[argv.index('--map')+1],'55')

    def test_unknown_map_never_takes_over_a_session(self):
        with patch.object(launch.sys,'argv',['launch_mining.py','--resource','basic-log','--map','missing']), \
             patch('sys.stderr'),patch.object(launch,'run') as run,patch.object(launch,'prepare_launch') as prepare:
            with self.assertRaises(SystemExit):launch.main()
        run.assert_not_called();prepare.assert_not_called()

    def test_waits_for_own_dashboard_before_opening_browser(self):
        process=Mock();process.poll.return_value=None;process.wait.return_value=0
        dashboard=Mock();dashboard.read_text.return_value='http://127.0.0.1:54321/token'
        with patch.object(launch,'spectator_ready',side_effect=[False,False,True]) as ready,patch.object(launch.time,'sleep'),patch.object(launch.subprocess,'Popen',side_effect=[process,Mock()]) as spawn:
            self.assertEqual(launch.run(['collector'],spectator=True,dashboard_file=dashboard),0)
        self.assertEqual(ready.call_count,3)
        self.assertEqual(spawn.call_args_list[-1].args[0],['open','http://127.0.0.1:54321/token'])

    def test_failed_collector_does_not_open_unreachable_page(self):
        process=Mock();process.poll.return_value=1;process.wait.return_value=1
        with patch.object(launch.subprocess,'Popen',return_value=process) as spawn,patch.object(launch,'spectator_ready') as ready:
            self.assertEqual(launch.run(['collector'],spectator=True),1)
        self.assertEqual(spawn.call_count,1);ready.assert_not_called()

    def test_timeout_and_user_stop_do_not_open_browser(self):
        process=Mock();process.poll.return_value=None
        with patch.object(launch,'spectator_ready') as ready:
            self.assertFalse(launch.wait_for_spectator(process,timeout=0))
            launch.runner.stopping=True
            self.assertFalse(launch.wait_for_spectator(process))
        ready.assert_not_called()

    def test_relative_command_launcher_passes_absolute_collector_path(self):
        # mine.command starts ../tools/... from playthrough; children run at ROOT.
        with patch.object(launch, '__file__', '../playthrough/automation/gathering/launch_mining.py'), \
             patch.object(launch.sys, 'argv', ['../playthrough/automation/gathering/launch_mining.py','--resource','grimite']), \
             patch.object(launch.Path, 'is_file', return_value=True), \
             patch.object(launch, 'run', return_value=0) as run:
            self.assertEqual(launch.main(), 0)
        collector = Path(run.call_args_list[1].args[0][1])
        self.assertTrue(collector.is_absolute())
        self.assertEqual(collector, launch.ROOT/'playthrough/automation/gathering/collect_resources.py')
        self.assertTrue(collector.is_file())

    def test_replacement_completes_before_collector_starts(self):
        events=[]
        @contextmanager
        def takeover(path):
            self.assertEqual(path,launch.ROOT/'playthrough/state/farming-runtime/runner.lock')
            events.append('old-session-released')
            yield
            events.append('ownership-released')
        def run(argv,**kwargs):
            events.append('collector' if kwargs.get('spectator') else 'build')
            return 0
        with patch.object(launch.sys,'argv',['launch_mining.py','--resource','grimite']), \
             patch.object(launch.Path,'is_file',return_value=True), \
             patch.object(launch,'prepare_launch',return_value=True),patch.object(launch,'replacement_session',side_effect=takeover), \
             patch.object(launch,'run',side_effect=run):
            self.assertEqual(launch.main(),0)
        self.assertEqual(events,['build','old-session-released','collector','ownership-released'])

    def test_failed_takeover_never_starts_collector(self):
        with patch.object(launch.sys,'argv',['launch_mining.py','--resource','grimite']), \
             patch.object(launch.Path,'is_file',return_value=True), \
             patch.object(launch,'prepare_launch',return_value=True),patch.object(launch,'replacement_session',side_effect=launch.Error('Previous owner remains')), \
             patch.object(launch,'run',return_value=0) as run:
            self.assertEqual(launch.main(),1)
        self.assertEqual(run.call_count,1)

    def test_build_failure_leaves_existing_playtest_alone(self):
        with patch.object(launch.sys,'argv',['launch_mining.py','--resource','grimite']), \
             patch.object(launch.Path,'is_file',return_value=True), \
             patch.object(launch,'prepare_launch',return_value=True),patch.object(launch,'replacement_session') as takeover, \
             patch.object(launch,'run',return_value=1):
            self.assertEqual(launch.main(),1)
        takeover.assert_not_called()

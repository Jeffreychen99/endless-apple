"""Shared infrastructure contracts use only fake children and loopback dashboards."""
from pathlib import Path
import os
import subprocess
import tempfile
import signal
import sys
import unittest
from unittest.mock import Mock, patch

AUTOMATION = Path(__file__).resolve().parents[1]

from playthrough.automation.common.processes import ChildProcessRunner, host_arguments
from playthrough.automation.common.dashboard import Display, STYLE, dashboard_page
from playthrough.automation.common.metrics import ActivityTime


class CommonRuntimeTests(unittest.TestCase):
    def test_stopping_prevents_new_children_and_signals_only_a_running_child(self):
        runner = ChildProcessRunner(AUTOMATION)
        child = Mock()
        child.poll.return_value = None
        child.wait.return_value = 0
        with patch('playthrough.automation.common.processes.subprocess.Popen', return_value=child) as spawn:
            self.assertEqual(runner.run(['fake']), 0)
            runner.stop()
            self.assertEqual(runner.run(['next']), 130)
        spawn.assert_called_once_with(['fake'], cwd=AUTOMATION, start_new_session=True)
        child.send_signal.assert_called_once_with(signal.SIGINT)
        child.poll.return_value = 0
        runner.close()
        child.send_signal.assert_called_once()

    def test_signal_handlers_are_restored_after_child_cleanup(self):
        runner = ChildProcessRunner(AUTOMATION)
        with patch('playthrough.automation.common.processes.signal.signal', return_value=signal.SIG_DFL) as install:
            runner.install_handlers()
            runner.close()
        self.assertEqual(install.call_count, 6)
        self.assertEqual([c.args[1] for c in install.call_args_list[3:]], [signal.SIG_DFL]*3)

    def test_direct_commands_import_from_an_unrelated_directory(self):
        env = dict(os.environ)
        env.pop('PYTHONPATH', None)
        commands = ('farming/farm.py', 'gathering/collect_resources.py', 'gathering/launch_mining.py', 'gathering/observe_mining.py')
        with tempfile.TemporaryDirectory() as directory:
            for command in commands:
                with self.subTest(command=command):
                    result = subprocess.run([sys.executable, str(AUTOMATION/command), '--help'],
                                            cwd=directory, env=env, capture_output=True, text=True, timeout=15)
                    self.assertEqual(result.returncode, 0, result.stderr)

    def test_gather_strategies_import_on_system_python_before_any_host_starts(self):
        interpreters={sys.executable}
        if Path('/usr/bin/python3').is_file():interpreters.add('/usr/bin/python3')
        code=("from playthrough.automation.gathering.session import create_job; "
              "from playthrough.automation.gathering.recovery import HealingProgress; "
              "h=HealingProgress(); h.observe(100,True,0); assert h.hp==100")
        for interpreter in interpreters:
            with self.subTest(interpreter=interpreter):
                result=subprocess.run([interpreter,'-c',code],cwd=AUTOMATION.parents[1],
                                      capture_output=True,text=True,timeout=15)
                self.assertEqual(result.returncode,0,result.stderr)

    def test_shared_imports_do_not_change_search_paths(self):
        code = ('import sys; before=sys.path.copy(); '
                'import playthrough.automation.common.dashboard; '
                'import playthrough.automation.common.metrics; '
                'import playthrough.automation.common.processes; '
                'import playthrough.automation.farming.telemetry; '
                'assert sys.path==before')
        result = subprocess.run([sys.executable, '-c', code], cwd=AUTOMATION.parents[1],
                                capture_output=True, text=True, timeout=15)
        self.assertEqual(result.returncode, 0, result.stderr)

    def test_package_imports_do_not_install_sibling_search_paths(self):
        import importlib
        before=list(sys.path)
        importlib.import_module('playthrough.automation.farming.farmer')
        importlib.import_module('playthrough.automation.gathering.runner')
        self.assertEqual(sys.path,before)

    def test_timing_uses_job_labels_and_excludes_nested_time(self):
        now = [0]
        timing = ActivityTime(lambda: now[0], ('working', 'waiting'))
        now[0] = 2
        with timing.measure('waiting'):
            now[0] = 5
        now[0] = 7
        self.assertEqual(timing.snapshot(), {'working': 4, 'waiting': 3})

    def test_host_arguments_keep_absolute_paths_and_job_options(self):
        root = AUTOMATION.parents[1]
        argv = host_arguments(root, root/'synthetic-login.txt', root/'synthetic-assets', 9876, 12)
        self.assertEqual(argv[-4:], ['--spectator', '9876', '--session-minutes', '12'])
        for flag in ('--login-file', '--assets'):
            self.assertTrue(Path(argv[argv.index(flag)+1]).is_absolute())
        self.assertTrue(Path(argv[0]).is_file())

    def test_dashboards_share_css_without_job_imports(self):



        from playthrough.automation.farming import watch_display
        from playthrough.automation.gathering import dashboard
        self.assertIs(dashboard.Display, Display)
        for page in (watch_display.PAGE, dashboard.PAGE):
            page=dashboard_page(page)
            self.assertIn('<style>'+STYLE+'</style>', page)
            self.assertIn('TOKEN', page)
            self.assertIn('createDashboard(',page)
            self.assertIn('spectatorPort',page)
        source = (AUTOMATION/'gathering/dashboard.py').read_text()
        self.assertNotIn('from watch_display', source)
        self.assertNotIn('FARM_PAGE', source)

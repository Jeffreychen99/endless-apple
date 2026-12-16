import runpy
from pathlib import Path
import unittest
from unittest.mock import patch,MagicMock

class Tests(unittest.TestCase):
    def test_launcher_uses_relocated_runner_without_starting_processes(self):
        root=Path(__file__).resolve().parents[3]
        script=root/'playthrough/automation/farming/launch.py'
        process=MagicMock();process.wait.return_value=0;process.poll.return_value=0
        with patch('playthrough.automation.common.session_control.prepare_launch',return_value=True),patch('sys.argv',['launch.py','--monster','Blobsie']),patch('subprocess.Popen',return_value=process) as launch,patch('signal.signal'),patch('pathlib.Path.is_file',return_value=True),patch('builtins.input',return_value=''),patch('builtins.print'):
            with self.assertRaises(SystemExit) as exit:runpy.run_path(str(script),run_name='__main__')
        self.assertEqual(exit.exception.code,0)
        commands=[c.args[0] for c in launch.call_args_list]
        farmer=str(root/'playthrough/automation/farming/farm.py')
        self.assertEqual(commands[0][1:5],[farmer,'check','--monster','Blobsie'])
        self.assertEqual(commands[-1][1:3],[farmer,'run'])
        for call in launch.call_args_list:
            if 'cwd' in call.kwargs:self.assertEqual(call.kwargs['cwd'],root)
    def test_personal_command_points_to_reusable_launcher(self):
        root=Path(__file__).resolve().parents[3]
        command=root/'playthrough/scripts/autofarm.command'
        if not command.exists():self.skipTest('Personal workspace absent in fresh clone')
        self.assertIn('script_dir="${0:A:h}"',command.read_text())
        self.assertIn('$script_dir/../automation/farming/launch.py',command.read_text())

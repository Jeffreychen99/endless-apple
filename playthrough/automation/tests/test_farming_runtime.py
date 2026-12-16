"""The macOS launcher must import successfully with its system Python."""

from pathlib import Path
import subprocess
import unittest


class Tests(unittest.TestCase):
    @unittest.skipUnless(Path('/usr/bin/python3').is_file(), 'System Python is unavailable')
    def test_cli_imports_under_system_python_without_opening_a_game_session(self):
        script = Path(__file__).resolve().parents[1] / 'farming' / 'farm.py'
        result = subprocess.run(
            ['/usr/bin/python3', str(script), '--help'],
            capture_output=True, text=True, timeout=15,
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn('run', result.stdout)

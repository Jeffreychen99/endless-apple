import contextlib
import io
import unittest
from unittest.mock import patch

from playthrough.automation.common import session_control as kill_playtests


class KillPlaytestsTests(unittest.TestCase):
    def run_main(self, **kwargs):
        output = io.StringIO()
        with patch.object(kill_playtests, 'prepare_launch', **kwargs) as stop, \
                contextlib.redirect_stdout(output), contextlib.redirect_stderr(output):
            result = kill_playtests.main(['stop'])
        return result, output.getvalue(), stop

    def test_uses_serialized_shared_shutdown(self):
        result, output, stop = self.run_main(return_value=True)
        self.assertEqual(result, 0)
        stop.assert_called_once_with()
        self.assertIn('Shutdown check complete', output)

    def test_failed_safety_shutdown_does_not_claim_success(self):
        result, output, _ = self.run_main(side_effect=kill_playtests.Error('Still retreating'))
        self.assertEqual(result, 1)
        self.assertIn('Still retreating', output)
        self.assertNotIn('Shutdown check complete', output)

    def test_canceled_shutdown_does_not_claim_success(self):
        result, output, _ = self.run_main(return_value=False)
        self.assertEqual(result, 130)
        self.assertNotIn('Shutdown check complete', output)

    def test_interrupted_shutdown_reports_pending(self):
        result, output, _ = self.run_main(side_effect=KeyboardInterrupt)
        self.assertEqual(result, 130)
        self.assertIn('may still be pending', output)

    def test_help_never_stops_a_session(self):
        with patch.object(kill_playtests, 'prepare_launch') as stop, \
                contextlib.redirect_stdout(io.StringIO()), self.assertRaises(SystemExit) as exit:
            kill_playtests.main(['--help'])
        self.assertEqual(exit.exception.code, 0)
        stop.assert_not_called()

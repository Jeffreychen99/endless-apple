"""Shared host release preserves ownership and native safety proof."""
import threading
import unittest
from types import SimpleNamespace
from unittest.mock import Mock, patch
from playthrough.automation.common import session_control as control


class HostReleaseTests(unittest.TestCase):
    def host(self, alive=True, confirmed=True):
        process = Mock()
        process.poll.return_value = None if alive else 0
        proof = threading.Event()
        if confirmed: proof.set()
        return SimpleNamespace(process=process, reader=Mock(), send=Mock(),
                               world_ready=True, safe_stop_confirmed=proof)

    def test_closed_host_is_not_signaled_or_waited_again(self):
        host = self.host(alive=False)
        control.release_host(host)
        host.send.assert_not_called()
        host.process.wait.assert_not_called()
        host.reader.join.assert_called_once_with(timeout=2)
        host.process.stdin.close.assert_called_once()

    def test_live_release_uses_native_stop_and_waits_for_owner(self):
        host = self.host()
        control.release_host(host)
        host.send.assert_called_once_with({'op': 'safe-stop'})
        host.process.wait.assert_called_once_with(timeout=60)
        host.process.terminate.assert_not_called()
        host.process.kill.assert_not_called()

    def test_world_release_requires_confirmation(self):
        host = self.host(confirmed=False)
        with self.assertRaisesRegex(control.Error, 'without confirmed safety'):
            control.release_host(host)
        host.process.kill.assert_not_called()

    def test_reader_can_deliver_confirmation_during_cleanup(self):
        host = self.host(confirmed=False)
        host.reader.join.side_effect = lambda **_: host.safe_stop_confirmed.set()
        control.release_host(host)

    def test_broken_pipe_is_not_confirmation(self):
        host = self.host(confirmed=False)
        host.send.side_effect = BrokenPipeError()
        with self.assertRaises(control.Error): control.release_host(host)
        self.assertFalse(host.safe_stop_confirmed.is_set())

    def test_prepare_and_replacement_use_same_gate(self):
        from tempfile import TemporaryDirectory
        from pathlib import Path
        with TemporaryDirectory() as directory:
            root = Path(directory)
            runtime = root / 'playthrough/state/farming-runtime'
            with patch.object(control, 'ROOT', root), \
                    patch.object(control, 'stop_previous_sessions'), \
                    patch.object(control, 'launch_gate', wraps=control.launch_gate) as gate:
                control.prepare_launch()
                with control.replacement_session(runtime / 'runner.lock'): pass
            self.assertEqual([call.args[0] for call in gate.call_args_list], [runtime, runtime])

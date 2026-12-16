"""Shutdown requests require host proof; a closed window is not proof of safety."""
import json
import tempfile
import threading
import unittest
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import Mock


from playthrough.automation.gathering.mining_shutdown import SafeShutdown

class ShutdownTests(unittest.TestCase):
    def setUp(self):
        self.directory=tempfile.TemporaryDirectory();self.addCleanup(self.directory.cleanup)
        self.root=Path(self.directory.name)
        self.args=SimpleNamespace(stop_event=threading.Event())

    def test_matching_request_sends_safe_stop_once_without_cancelling_game_control(self):
        with SafeShutdown(self.root,self.args,start_worker=False) as control:
            host=SimpleNamespace(process=SimpleNamespace(pid=444,poll=lambda:None),send=Mock())
            control.attach(host)
            control.request_file.write_text(json.dumps(dict(pid=control.record['pid'],token='stale')))
            control.poll();host.send.assert_not_called()
            control.request_file.write_text(json.dumps(dict(pid=control.record['pid'],token=control.record['token'])))
            control.poll();control.poll()
            host.send.assert_called_once_with(dict(op='safe-stop'))
            self.assertFalse(self.args.stop_event.is_set())
            self.assertFalse(self.args.safe_stop_confirmed.is_set())
        self.assertFalse(json.loads(control.control.read_text())['safe'])

    def test_safe_proof_is_persisted_only_when_the_host_confirms(self):
        with SafeShutdown(self.root,self.args,start_worker=False) as control:
            self.args.safe_stop_confirmed.set()
        saved=json.loads(control.control.read_text())
        self.assertTrue(saved['closed']);self.assertTrue(saved['safe'])

    def test_stop_before_any_host_start_needs_no_game_disconnect(self):
        with SafeShutdown(self.root,self.args,start_worker=False) as control:
            control.request();control.poll()
            self.assertTrue(self.args.stop_event.is_set())
            self.assertTrue(self.args.safe_stop_confirmed.is_set())

    def test_host_starting_is_not_mistaken_for_a_safe_empty_session(self):
        with SafeShutdown(self.root,self.args,start_worker=False) as control:
            self.args.host_starting=True
            control.request();control.poll()
            self.assertFalse(self.args.stop_event.is_set())
            self.assertFalse(self.args.safe_stop_confirmed.is_set())

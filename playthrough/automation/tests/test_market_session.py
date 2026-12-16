import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch
from playthrough.automation.common import session_control as control

class MarketAdmissionTests(unittest.TestCase):
    def test_idle_session_acquires_and_releases_without_replacement(self):
        with tempfile.TemporaryDirectory() as tmp,patch.object(control,'processes',return_value={}),patch.object(control,'stop_previous_sessions') as stop:
            with control.available_session(Path(tmp)/'runner.lock') as lock:self.assertFalse(lock.closed)
            self.assertTrue(lock.closed)
            stop.assert_not_called()
    def test_live_owner_is_preserved_and_no_lock_is_acquired(self):
        with tempfile.TemporaryDirectory() as tmp,patch.object(control,'processes',return_value={}),patch.object(control,'previous_sessions',return_value={1:object()}),patch.object(control,'stop_previous_sessions') as stop:
            with self.assertRaises(control.Error):
                with control.available_session(Path(tmp)/'runner.lock'):self.fail('Entered occupied session')
            self.assertFalse((Path(tmp)/'runner.lock').exists())
            stop.assert_not_called()
    def test_market_owner_participates_in_cooperative_shutdown(self):
        process=control.Process(10,1,'python3 '+str(control.ROOT/'playthrough/automation/market/session.py'))
        self.assertTrue(control.is_market(process))
        self.assertTrue(control.is_supervisor(process))


    def test_market_only_start_uses_generic_host_and_releases_it(self):
        from contextlib import nullcontext
        from queue import Queue
        from types import SimpleNamespace
        from unittest.mock import Mock
        from playthrough.automation.market import session
        events=Queue();events.put({'status':'ready'})
        host=SimpleNamespace(events=events,terminal_event=None,process=Mock())
        host.process.poll.return_value=None
        with patch.object(session,'available_session',return_value=nullcontext()),patch.object(session,'Host',return_value=host) as factory,patch.object(session,'available_spectator_port',return_value=54321),patch.object(session,'serve') as serve,patch.object(session,'release_host') as release,patch.object(session.signal,'signal'):
            self.assertEqual(session.main(),0)
            self.assertIn('--play',factory.call_args.args[0])
            serve.assert_called_once()
            release.assert_called_once_with(host)

    def test_persistent_start_has_no_inactivity_timeout(self):
        from contextlib import nullcontext
        from queue import Queue
        from types import SimpleNamespace
        from unittest.mock import Mock
        from playthrough.automation.market import session
        events=Queue();events.put({'status':'ready'})
        host=SimpleNamespace(events=events,terminal_event=None,process=Mock())
        host.process.poll.return_value=None
        with patch.object(session,'available_session',return_value=nullcontext()),patch.object(session,'Host',return_value=host),patch.object(session,'available_spectator_port',return_value=54321),patch.object(session,'serve') as serve,patch.object(session,'release_host') as release,patch.object(session.signal,'signal'):
            self.assertEqual(session.main(persistent=True),0)
            self.assertIsNone(serve.call_args.kwargs['idle_seconds'])
            release.assert_called_once_with(host)

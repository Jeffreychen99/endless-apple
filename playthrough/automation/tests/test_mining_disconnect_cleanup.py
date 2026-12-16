"""A disconnected host may be reaped and retried without claiming safe logout."""
from playthrough.automation.gathering import session as gather_session
from playthrough.automation.gathering.tool_resources import ToolResourceJob
import threading
import unittest
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import Mock, patch


from playthrough.automation.gathering import runner


class MiningDisconnectCleanupTests(unittest.TestCase):
    def fixture(self,notice=False):
        args=SimpleNamespace(login_file=Path('/fixture'),stop_event=threading.Event(),safe_stop=threading.Event(),safe_stop_confirmed=threading.Event())
        control=Mock();args.shutdown_control=control
        control.request.side_effect=args.safe_stop.set
        host=Mock();host.process.poll.return_value=1;host.process.wait.return_value=1
        host.terminal_event=dict(status='failed',sessionRetryable=True,failure='EndOfStreamException')
        host.server_notice_seen=notice
        job=Mock();job.snapshot=None;job.run.side_effect=runner.RetryableDisconnect('connection lost')
        return args,control,host,job

    def attempt(self,args,host,job):
        with patch.object(gather_session,'available_spectator_port',return_value=8765),patch.object(runner.router,'Host',return_value=host),patch.object(gather_session,'create_job',return_value=job),patch.object(gather_session,'await_ready',return_value=True):
            return gather_session.run_attempt(args,Mock())

    def test_reaped_disconnect_does_not_request_shutdown_or_block_retry(self):
        args,control,host,job=self.fixture()
        # Terminal event arrives before the native process finishes disposal.
        host.process.poll.return_value=None
        def reaped(timeout):
            host.process.poll.return_value=1
            return 1
        host.process.wait.side_effect=reaped
        with self.assertRaises(runner.RetryableDisconnect):self.attempt(args,host,job)
        host.process.wait.assert_called_once_with(timeout=10)
        control.request.assert_not_called();job.await_safe_shutdown.assert_not_called()
        self.assertFalse(args.safe_stop.is_set());self.assertFalse(args.safe_stop_confirmed.is_set())
        self.assertIsNone(args.active_host)
        job.save.assert_called_once()

    def test_explicit_stop_keeps_strict_shutdown_path(self):
        args,control,host,job=self.fixture()
        def interrupted():
            args.safe_stop.set()
            raise runner.RetryableDisconnect('connection lost during user stop')
        job.run.side_effect=interrupted
        job.await_safe_shutdown.return_value='user'
        self.assertEqual(self.attempt(args,host,job),'user')
        job.await_safe_shutdown.assert_called_once();host.process.wait.assert_not_called()

    def test_notice_never_becomes_reconnect(self):
        args,control,host,job=self.fixture(notice=True)
        job.run.side_effect=runner.router.RouteError('server notice')
        with self.assertRaises(runner.router.RouteError) as caught:self.attempt(args,host,job)
        self.assertNotIsInstance(caught.exception,runner.RetryableDisconnect)
        host.process.wait.assert_not_called()

    def test_live_unreaped_host_still_requires_native_safety(self):
        args,control,host,job=self.fixture()
        host.process.wait.side_effect=gather_session.subprocess.TimeoutExpired('fixture',10)
        host.process.poll.return_value=None
        job.await_safe_shutdown.side_effect=runner.router.RouteError('safety pending')
        with self.assertRaisesRegex(runner.router.RouteError,'safety pending'):self.attempt(args,host,job)
        control.request.assert_called_once();job.await_safe_shutdown.assert_called_once()
        self.assertFalse(args.safe_stop_confirmed.is_set())
        host.send.assert_not_called()

    def test_terminal_journal_does_not_echo_arbitrary_failure_text(self):
        job=ToolResourceJob.__new__(ToolResourceJob)
        job.report=Mock()
        job.diagnostic('event',dict(status='failed',failure='IOException',cause='session-failure',detail='private arbitrary text'))
        job.report.assert_called_once_with(status='failed',failure='IOException',cause='session-failure')

    def test_verification_reaps_then_reconnects_without_inventing_safety(self):
        args,control,host,job=self.fixture()
        host.terminal_event=dict(status='verification-required',cause='server-captcha',sessionRetryable=True)
        host.process.poll.return_value=None
        job.run.side_effect=runner.router.HumanVerificationRequired()
        def closed(timeout):host.process.poll.return_value=1
        host.process.wait.side_effect=closed
        with self.assertRaises(runner.RetryableDisconnect):self.attempt(args,host,job)
        control.request.assert_not_called();job.await_safe_shutdown.assert_not_called()
        host.send.assert_not_called()
        host.process.wait.assert_called_once_with(timeout=10)
        self.assertFalse(args.safe_stop_confirmed.is_set())

    def test_user_stop_during_captcha_closes_without_reconnecting(self):
        args,control,host,job=self.fixture()
        args.safe_stop.set()
        host.terminal_event=dict(status='verification-required',cause='server-captcha',sessionRetryable=True)
        job.run.side_effect=runner.router.HumanVerificationRequired()
        self.assertEqual(self.attempt(args,host,job),'user')
        job.await_safe_shutdown.assert_not_called()
        self.assertFalse(args.safe_stop_confirmed.is_set())

    def test_unconfirmed_auto_response_is_not_a_reconnect_loop(self):
        args,control,host,job=self.fixture()
        host.terminal_event=dict(status='verification-required',cause='captcha-unconfirmed',sessionRetryable=False)
        job.run.side_effect=runner.router.HumanVerificationRequired()
        with self.assertRaises(runner.router.HumanVerificationRequired):self.attempt(args,host,job)
        job.await_safe_shutdown.assert_not_called()
        control.request.assert_not_called()
        self.assertFalse(args.safe_stop_confirmed.is_set())

    def test_dash_timeout_confirms_safety_then_reconnects_without_replay(self):
        args,control,host,job=self.fixture()
        host.terminal_event=None;host.process.poll.return_value=None
        job.run.side_effect=runner.router.MovementRefreshRequired('dash unconfirmed')
        job.await_safe_shutdown.side_effect=args.safe_stop_confirmed.set
        def closed(timeout):host.process.poll.return_value=1
        host.process.wait.side_effect=closed
        with self.assertRaises(runner.RetryableDisconnect):self.attempt(args,host,job)
        self.assertTrue(args.runtime.disable_dash)
        self.assertEqual(host.send.call_args_list,[unittest.mock.call(dict(op='safe-stop')),unittest.mock.call(dict(op='stop'))])
        self.assertFalse(args.safe_stop.is_set())
        self.assertIsNone(args.active_host)

    def test_live_inventory_refresh_confirms_safety_then_reconnects(self):
        args,control,host,job=self.fixture()
        host.terminal_event=None
        host.process.poll.return_value=None
        job.run.side_effect=runner.InventoryRefreshRequired('uncertain harvest')
        job.await_safe_shutdown.side_effect=args.safe_stop_confirmed.set
        def closed(timeout):host.process.poll.return_value=1
        host.process.wait.side_effect=closed
        with self.assertRaises(runner.RetryableDisconnect):self.attempt(args,host,job)
        self.assertEqual(host.send.call_args_list,[unittest.mock.call(dict(op='safe-stop')),unittest.mock.call(dict(op='stop'))])
        control.request.assert_not_called()
        self.assertFalse(args.safe_stop.is_set())
        self.assertFalse(args.safe_stop_confirmed.is_set())
        self.assertIsNone(args.active_host)

    def test_observation_deadline_releases_owner_before_retry(self):
        args,control,host,job=self.fixture()
        host.terminal_event=None
        host.process.poll.return_value=None
        job.run.side_effect=runner.router.SessionRefreshRequired('Observation deadline')
        job.await_safe_shutdown.side_effect=args.safe_stop_confirmed.set
        def closed(timeout):host.process.poll.return_value=1
        host.process.wait.side_effect=closed
        with self.assertRaises(runner.RetryableDisconnect):self.attempt(args,host,job)
        job.run.assert_called_once()
        job.await_safe_shutdown.assert_called_once()
        host.process.wait.assert_called_once_with(timeout=10)
        self.assertIsNone(args.active_host)
        self.assertFalse(args.safe_stop.is_set())

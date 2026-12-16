"""Mining startup silence, terminal classification and cancellation regressions."""
from playthrough.automation.gathering import session as gather_session
import queue
import threading
import unittest
from pathlib import Path
from types import SimpleNamespace


from playthrough.automation.gathering import runner

class MiningStartupTests(unittest.TestCase):
    def run_startup(self, events=(), terminal=None, notice=False, deadline=100, cancel=False):
        now=[0]
        pending=list(events)
        class Events:
            def get(self, timeout):
                now[0]+=timeout
                if pending:
                    event=pending.pop(0)
                    if event is not None:return event
                raise queue.Empty
        stop=threading.Event()
        if cancel:stop.set()
        host=SimpleNamespace(events=Events(), terminal_event=terminal,server_notice_seen=notice)
        args=SimpleNamespace(deadline=deadline, stop_event=stop)
        return gather_session.await_ready(host,args,clock=lambda:now[0])

    def test_silent_intervals_do_not_abort_delayed_ready(self):
        self.assertTrue(self.run_startup([None]*40+[dict(status='ready')]))

    def test_bounded_silent_startup_is_retryable(self):
        with self.assertRaises(runner.RetryableDisconnect):self.run_startup()

    def test_run_deadline_does_not_start_another_session(self):
        self.assertFalse(self.run_startup(deadline=20))

    def test_cancel_is_immediate_and_not_retryable(self):
        with self.assertRaises(runner.router.RequestCancelled):self.run_startup(cancel=True)

    def test_explicit_login_refusal_is_never_retried(self):
        with self.assertRaises(runner.router.RouteError) as caught:
            self.run_startup([dict(status='login-closed')])
        self.assertNotIsInstance(caught.exception,runner.RetryableDisconnect)

    def test_classified_transient_startup_can_retry(self):
        for key in ('sessionRetryable','startupRetryable','portRetryable'):
            event=dict(status='failed',**{key:True})
            with self.subTest(key=key),self.assertRaises(runner.RetryableDisconnect):
                self.run_startup([event],terminal=event)

    def test_server_notice_overrides_retry_flags(self):
        event=dict(status='failed',sessionRetryable=True)
        with self.assertRaises(runner.router.RouteError) as caught:
            self.run_startup([event],terminal=event,notice=True)
        self.assertNotIsInstance(caught.exception,runner.RetryableDisconnect)

    def test_verification_during_startup_is_not_a_retryable_disconnect(self):
        with self.assertRaises(runner.router.HumanVerificationRequired):
            self.run_startup([dict(status='verification-required')])

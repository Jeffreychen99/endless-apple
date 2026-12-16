"""A final stopped event must not hide the failure that caused shutdown."""
import io
import json
import queue
import threading
import unittest
from types import SimpleNamespace

from playthrough.automation.routing.session import SessionHost
from playthrough.automation.routing.errors import SessionRefreshRequired, ResponseTimeout
from playthrough.automation.farming.retry_policy import SessionFailure, plan_session_retry


class HostFailureRetentionTests(unittest.TestCase):
    def test_deadline_refreshes_only_read_only_observations_without_replay(self):
        for operation in ('observe', 'equip', 'pickup', 'walk', 'harvest'):
            with self.subTest(operation=operation):
                host = SessionHost.__new__(SessionHost)
                host.terminal_event = None
                sent = []
                host.send = lambda command: sent.append(command) or 1
                command = dict(op=operation)
                expected = SessionRefreshRequired if operation == 'observe' else ResponseTimeout
                with self.assertRaises(expected):
                    host._request(command, timeout=0)
                self.assertEqual(sent, [command])
                self.assertEqual(host.pending_operation, operation)

    def read(self, events):
        host=SessionHost.__new__(SessionHost)
        host.process=SimpleNamespace(stdout=io.StringIO(''.join(json.dumps(e)+'\n' for e in events)))
        host.events=queue.Queue();host.cancelled=threading.Event()
        host.terminal_event=None;host.world_ready=False;host.server_notice_seen=False
        host.death_revision=0;host.diagnostic_sink=None
        host.read()
        return host

    def test_retryable_write_failure_survives_safe_shutdown_and_remains_retryable(self):
        failure=dict(status='failed',sessionRetryable=True,failure='IOException')
        host=self.read([dict(status='ready'),failure,dict(status='safe-stop-confirmed'),dict(status='stopped',startupRetryable=False)])
        self.assertEqual(host.terminal_event,failure)
        plan=plan_session_retry(SessionFailure(terminal=host.terminal_event,pending_operation='observe',retry_candidate=True),
                                startup_attempts=0,reconnects=0,remaining=1000)
        self.assertIsNotNone(plan.delay)

    def test_command_refusal_does_not_mask_later_session_failure(self):
        failure=dict(status='failed',sessionRetryable=True,cause='movement-confirmation-timeout')
        host=self.read([dict(status='ready'),
                        dict(id=778,status='rejected',reasonCode='pickup-unavailable'),
                        failure])
        self.assertEqual(host.terminal_event,failure)
        plan=plan_session_retry(SessionFailure(terminal=host.terminal_event,pending_operation='observe'),
                                startup_attempts=0,reconnects=0,remaining=1000)
        self.assertIsNotNone(plan.delay)

    def test_map_change_command_stop_does_not_hide_unexpected_eof(self):
        host=self.read([dict(status='ready'),dict(id=8,status='stopped',reasonCode='map-changed')])
        self.assertEqual(host.terminal_event['failure'],'HostExited')
        self.assertTrue(host.terminal_event['sessionRetryable'])

    def test_nonretryable_failure_is_not_upgraded_by_later_shutdown(self):
        failure=dict(status='failed',sessionRetryable=False,failure='Refused')
        host=self.read([failure,dict(status='failed',sessionRetryable=True),dict(status='stopped')])
        self.assertEqual(host.terminal_event,failure)
        plan=plan_session_retry(SessionFailure(terminal=host.terminal_event,pending_operation='observe',retry_candidate=True),
                                startup_attempts=0,reconnects=0,remaining=1000)
        self.assertIsNone(plan.delay)

    def test_world_warning_does_not_block_verified_transport_refresh(self):
        host=self.read([dict(status='ready'),dict(status='world-warning'),dict(status='stopped')])
        self.assertFalse(host.server_notice_seen)
        plan=plan_session_retry(SessionFailure(terminal=host.terminal_event,pending_operation=None,
            server_notice=host.server_notice_seen,refresh_needed=True),
            startup_attempts=0,reconnects=0,remaining=1000)
        self.assertIsNotNone(plan.delay)

    def test_sign_in_notice_still_blocks_refresh(self):
        host=self.read([dict(status='server-notice'),dict(status='stopped')])
        plan=plan_session_retry(SessionFailure(terminal=host.terminal_event,pending_operation=None,
            server_notice=host.server_notice_seen,refresh_needed=True),
            startup_attempts=0,reconnects=0,remaining=1000)
        self.assertIsNone(plan.delay)

    def test_idle_failure_still_requires_classification_and_safe_operation(self):
        def delay(terminal,op=None,notice=False):
            return plan_session_retry(SessionFailure(terminal=terminal,pending_operation=op,server_notice=notice),
                                      startup_attempts=0,reconnects=0,remaining=1000).delay
        failure=dict(status='failed',sessionRetryable=True)
        self.assertIsNotNone(delay(failure))
        self.assertIsNone(delay(failure,notice=True))
        self.assertIsNone(delay(failure,op='craft'))
        self.assertIsNone(delay(dict(status='failed')))
        self.assertIsNone(delay(dict(status='stopped',sessionRetryable=True)))

    def test_verification_and_deliberate_stop_remain_terminal(self):
        host=self.read([dict(status='verification-required'),dict(status='stopped')])
        self.assertEqual(host.terminal_event['status'],'verification-required')
        host=self.read([dict(status='ready'),dict(status='stopped')])
        self.assertEqual(host.terminal_event['status'],'stopped')

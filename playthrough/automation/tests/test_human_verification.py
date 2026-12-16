"""CAPTCHA closes the playtest; its supervisor reconnects only after cleanup."""
import io
import json
import queue
import threading
import unittest
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import Mock


from playthrough.automation.routing import router

class HumanVerificationTests(unittest.TestCase):
    def host(self,events):
        host=router.Host.__new__(router.Host)
        host.process=SimpleNamespace(stdout=io.StringIO(''.join(json.dumps(e)+'\n' for e in events)))
        host.events=queue.Queue();host.cancelled=threading.Event()
        host.world_ready=False;host.server_notice_seen=False;host.terminal_event=None
        host.death_revision=0;host.send=Mock(return_value=1)
        return host

    def test_reader_preserves_challenge_through_all_shutdown_messages(self):
        host=self.host([dict(status='ready'),dict(status='verification-required',cause='server-captcha'),
                        dict(status='stopped'),dict(status='play-ended'),dict(status='failed',sessionRetryable=True)])
        host.read()
        self.assertEqual(host.terminal_event,dict(status='verification-required',cause='server-captcha'))
        for action in (lambda:host.request(dict(op='walk')),lambda:host.wait_until_safe()):
            with self.assertRaises(router.HumanVerificationRequired):action()
        host.send.assert_not_called()

    def test_waiting_request_receives_challenge_without_retry(self):
        for method in ('request','wait_until_safe'):
            host=self.host([])
            host.events.put(dict(status='verification-required'))
            with self.assertRaises(router.HumanVerificationRequired):
                if method=='request':host.request(dict(op='walk'))
                else:host.wait_until_safe()
            self.assertLessEqual(host.send.call_count,1)

    def test_farmer_reconnects_captcha_after_idle_or_action_and_respects_stop(self):
        from playthrough.automation.farming.retry_policy import SessionFailure,plan_session_retry
        event=dict(status='verification-required',cause='server-captcha',sessionRetryable=True)
        for pending in (None,'observe','walk','fight','sit','stand','pickup'):
            failure=SessionFailure(terminal=event,pending_operation=pending,retry_candidate=False)
            self.assertEqual(plan_session_retry(failure,startup_attempts=0,reconnects=0,remaining=1000).delay,5)
        from playthrough.automation.farming.retry_policy import retry_delay
        self.assertIsNone(retry_delay(event,'fight',0,1000,stopped=True,continuous=True))
        self.assertIsNone(retry_delay(event,'fight',0,30,continuous=True))
        for pending in ('buy','craft','locker-deposit'):
            failure=SessionFailure(terminal=event,pending_operation=pending,retry_candidate=True)
            self.assertIsNone(plan_session_retry(failure,startup_attempts=0,reconnects=0,remaining=1000).delay)
        failure=SessionFailure(terminal=event,pending_operation='walk',server_notice=True,retry_candidate=True)
        self.assertIsNone(plan_session_retry(failure,startup_attempts=0,reconnects=0,remaining=1000).delay)

    def test_auto_response_progress_is_passive_not_an_action_reply(self):
        host=self.host([dict(status='verification-packet',rawAction=31,rawFamily=81,length=34),
                        dict(status='verification-progress',phase='submitted'),
                        dict(status='verification-progress',phase='confirmed'),
                        dict(status='observed',id=7)])
        host.read()
        events=[]
        while not host.events.empty():events.append(host.events.get_nowait())
        self.assertEqual([e['status'] for e in events],['observed','host-exited'])

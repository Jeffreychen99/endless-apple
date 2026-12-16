"""A dash timeout is a one-time refresh, not an endless same-session walk retry."""
import io
import json
from pathlib import Path
import queue
import threading
from types import SimpleNamespace
import unittest
from unittest.mock import Mock


from playthrough.automation.routing import router
from playthrough.automation.farming.relocation import RelocationPlan, Relocator


class DashRefreshTests(unittest.TestCase):
    def host(self):
        h=object.__new__(router.Host)
        h.terminal_event=None;h.cancelled=threading.Event();h.lock=threading.Lock();h.serial=0
        h.pending_operation=None;h.diagnostic_sink=None
        h.process=SimpleNamespace(stdin=io.StringIO())
        h.events=queue.Queue()
        return h

    def test_native_dash_failure_is_typed_and_never_retried(self):
        h=self.host();h.events.put(dict(id=1,status='unconfirmed',reasonCode='dash-unconfirmed',detail='Dash unconfirmed. Reconnect before moving.'))
        with self.assertRaises(router.MovementRefreshRequired):h.request(dict(op='walk',mapId=392,x=20,y=30))
        self.assertTrue(h.disable_dash);self.assertIsNone(h.pending_operation)
        self.assertEqual(len(h.process.stdin.getvalue().splitlines()),1)

    def test_ordinary_walk_timeout_requires_refresh_without_same_session_retry(self):
        h=self.host();h.events.put(dict(id=1,status='unconfirmed',detail='Action timed out; no retry was sent.'))
        with self.assertRaises(router.MovementRefreshRequired):
            h.request(dict(op='walk',mapId=19,x=10,y=20,useDash=False))
        self.assertIsNone(h.pending_operation)
        self.assertEqual(len(h.process.stdin.getvalue().splitlines()),1)

    def test_fallback_disables_dash_for_walk_mine_and_ground_approach(self):
        h=self.host();h.disable_dash=True
        for op in ('walk','mine','gather-ground'):h.send(dict(op=op,useDash=True))
        h.send(dict(op='safe-stop'))
        sent=[json.loads(line) for line in h.process.stdin.getvalue().splitlines()]
        self.assertTrue(all(c['useDash'] is False for c in sent[:3]))
        self.assertNotIn('useDash',sent[3])

    def test_normal_sessions_keep_dash_behavior(self):
        h=self.host();h.send(dict(op='walk'))
        self.assertNotIn('useDash',json.loads(h.process.stdin.getvalue()))

    def test_unverified_inventory_requires_refresh_without_replaying(self):
        h=self.host()
        h.events.put(dict(id=1,status='rejected',reasonCode='inventory-unverified'))
        with self.assertRaises(router.SessionRefreshRequired):
            h.request(dict(op='gather-ground',target=7))
        self.assertIsNone(h.pending_operation)
        self.assertEqual(len(h.process.stdin.getvalue().splitlines()),1)
        self.assertFalse(getattr(h,'disable_dash',False))


    def test_return_after_death_propagates_refresh_to_session_owner(self):
        farmer = Mock()
        farmer.clock.return_value = 100
        farmer.host.travel_to.side_effect = router.MovementRefreshRequired("Dash unconfirmed")
        relocator = Relocator(farmer)
        relocator.schedule(RelocationPlan("death", {"mapId": 680}))
        with self.assertRaises(router.MovementRefreshRequired):
            relocator.step({"map": 15, "player": {"Sitting": False}})
        farmer.host.travel_to.assert_called_once_with(15, 680)
        farmer.reconciliation.wait.assert_not_called()

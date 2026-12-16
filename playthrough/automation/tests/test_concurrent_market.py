import json
import sys
import threading
import unittest
from pathlib import Path
from tempfile import TemporaryDirectory
from playthrough.automation.routing.session import SessionHost
from playthrough.automation.farming.auction import AuctionDesk

class ConcurrentMarketTests(unittest.TestCase):
    def test_market_reply_does_not_consume_active_fight_reply(self):
        child = """
import json,sys
fight=json.loads(sys.stdin.readline())
market=json.loads(sys.stdin.readline())
assert fight['op']=='fight' and market['op']=='market-read'
print(json.dumps(dict(id=market['id'],status='received',changes=dict(mapId=9,data=dict(items=[]),controllerAction='fight'))),flush=True)
print(json.dumps(dict(id=fight['id'],status='confirmed',changes=dict(kills=1))),flush=True)
sys.stdin.readline()
"""
        host=SessionHost([sys.executable,'-u','-c',child])
        self.addCleanup(host.process.stdout.close)
        self.addCleanup(host.process.stdin.close)
        def close():
            host.cancelled.set();host.process.terminate();host.process.wait(timeout=3);host.reader.join(timeout=3)
        self.addCleanup(close)
        sent=threading.Event()
        host.diagnostic_sink=lambda kind,value: sent.set() if kind=='command' and value['op']=='fight' else None
        fight=[]
        thread=threading.Thread(target=lambda:fight.append(host.request(dict(op='fight'),timeout=3)))
        thread.start();self.assertTrue(sent.wait(2))
        with TemporaryDirectory() as directory:
            desk=AuctionDesk(Path(directory)/'intent.json');desk.host=host
            reply=desk.submit(dict(mode='sell'))
            self.assertEqual(reply['status'],'ready')
            self.assertEqual(reply['controllerAction'],'fight')
            self.assertEqual(reply['rows'],[])
            self.assertFalse(desk.intent.exists())
        thread.join(timeout=3)
        self.assertFalse(thread.is_alive())
        self.assertEqual(fight[0]['status'],'confirmed')
        self.assertEqual(fight[0]['changes']['kills'],1)
        self.assertEqual(host.read_waiters,{})
        self.assertIsNone(host.pending_operation)

    def test_reviewed_write_uses_its_own_reply_lane(self):
        from unittest.mock import Mock
        host=SessionHost.__new__(SessionHost)
        host._market_request=Mock(return_value={'status':'confirmed'})
        result=host.market_write(dict(op='auction-sell',mapId=9,target=37,index=50,key='review'))
        self.assertEqual(result['status'],'confirmed')
        host._market_request.assert_called_once_with(dict(op='market-write',section='auction-sell',mapId=9,target=37,index=50,key='review'),28)
        with self.assertRaises(ValueError):host.market_write(dict(op='drop'))

    def test_market_lane_rejects_mutations_before_sending(self):
        host=SessionHost.__new__(SessionHost)
        with self.assertRaises(ValueError):host.market_read('confirm')

    def test_disconnected_desk_does_not_queue_a_read_or_write_intent(self):
        with TemporaryDirectory() as directory:
            desk=AuctionDesk(Path(directory)/'intent.json')
            self.assertEqual(desk.submit(dict(mode='sell'))['status'],'busy')
            self.assertFalse(desk.tick(None))
            self.assertFalse(desk.intent.exists())

    def test_read_timeout_unregisters_reply_without_replaying_or_changing_fight(self):
        from playthrough.automation.routing.errors import ResponseTimeout
        child="import sys;sys.stdin.readline();sys.stdin.readline()"
        host=SessionHost([sys.executable,'-u','-c',child])
        self.addCleanup(host.process.stdout.close)
        self.addCleanup(host.process.stdin.close)
        def close():
            host.cancelled.set();host.process.terminate();host.process.wait(timeout=3);host.reader.join(timeout=3)
        self.addCleanup(close)
        host.pending_operation='fight'
        commands=[];host.diagnostic_sink=lambda kind,value:commands.append(value) if kind=='command' else None
        with self.assertRaises(ResponseTimeout):host.market_read('sell',timeout=.03)
        self.assertEqual(host.read_waiters,{})
        self.assertEqual(host.pending_operation,'fight')
        self.assertEqual(len(commands),1)
        self.assertEqual(commands[0]['op'],'market-read')

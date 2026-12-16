"""Pearl collection identity, on-demand exchange and durable no-replay tests."""
import copy
import json
from pathlib import Path
import tempfile
import threading
from types import SimpleNamespace
import unittest

from playthrough.automation.gathering.pearl_redemption import PearlRedemption
from playthrough.automation.gathering.dashboard import GatherStatus
from playthrough.automation.gathering import resource_profiles


class PearlTests(unittest.TestCase):
    def setUp(self):
        self.tmp=tempfile.TemporaryDirectory();self.addCleanup(self.tmp.cleanup)
        self.profile=resource_profiles.select(resource_profiles.catalog(resource_profiles.DEFAULT_CATALOG),'pearls')
        self.now=0;self.sent=[];self.gives=0;self.accept=False;self.wrong=False;self.cap=False;self.delay=False
        self.dialog=None;self.key=0
        self.state=dict(ready=True,map=392,player=dict(Sitting=False,X=58,Y=39),pending={},
            levelProgress=dict(Level=32),experience=dict(Total=1000),
            inventory=dict(items=[dict(id=676,Amount=35),dict(id=828,Amount=0),dict(id=1,Amount=100)]))
        self.status=GatherStatus(0,clock=lambda:self.now,profile=self.profile)
        self.status.observe(self.state,35)
        self.job=SimpleNamespace(host=SimpleNamespace(request=self.request),
            memory_path=Path(self.tmp.name)/'resource-state.json',args=SimpleNamespace(stop_event=threading.Event()),
            scene=lambda:copy.deepcopy(self.state),clock=lambda:self.now,end=float('inf'),sleep=self.sleep,
            dashboard=self.status,exchange=self.status.exchange,profile=self.profile,report=lambda **kw:None)

    def test_long_collector_approach_keeps_one_native_walk_in_flight(self):
        sent=[]
        def request(command,**kwargs):
            sent.append((command,kwargs['timeout']))
            if command['op']=='walk':
                self.assertGreaterEqual(kwargs['timeout'],30)
                self.now+=30
                return dict(status='arrived')
            return dict(status='closed')
        self.job.host.request=request
        exchange=PearlRedemption(self.job)
        self.assertEqual(exchange.command('walk',x=58,y=39)['status'],'arrived')
        exchange.command('close')
        self.assertEqual([c[0]['op'] for c in sent],['walk','close'])
        self.assertEqual(sent[1][1],20)

    def sleep(self,n):self.now+=n

    def page(self,text):
        self.key+=1
        self.dialog=dict(QuestId=3208,key=str(self.key),Choices=[dict(Id=7,Text=text)])

    def request(self,c,**kw):
        self.sent.append(c)
        op=c['op']
        if op=='observe':
            if c['section']=='landmarks':return dict(changes=[dict(Id=9,name='Ancient Collector',X=58,Y=38)])
            return dict(changes=copy.deepcopy(self.dialog))
        if op=='close':self.dialog=None;return dict(status='closed')
        if op=='walk':
            self.assertTrue(c['groundCollection'])
            self.state['player'].update(X=c['x'],Y=c['y'])
            return dict(status='arrived')
        if op=='talk':
            if self.cap:
                self.state['quest-limit']=dict(QuestId=3208,kind='daily',revision=1)
                return dict(status='notice')
            self.page('Unexpected choice' if self.wrong else "I'll work on it" if self.accept else 'Give 10 ancient pearls')
            return dict(status='received')
        if op=='reply':
            self.assertEqual(c['key'],self.dialog['key'])
            if self.accept:
                self.accept=False;self.dialog=None;return dict(status='sent')
            # The intent must already exist on disk when the host sees a give.
            pending=json.loads((Path(self.tmp.name)/'ancient-pearl-redemption.json').read_text())
            self.assertEqual(pending['pending']['pearls'],self.state['inventory']['items'][0]['Amount'])
            self.gives+=1;self.state['inventory']['items'][0]['Amount']-=10
            if not self.delay:self.reward()
            self.dialog=None;return dict(status='sent')
        raise AssertionError(c)

    def reward(self):
        self.state['inventory']['items'][1]['Amount']+=1
        self.state['experience']['Total']+=2000

    def test_redeem_click_attempts_at_most_two_server_checked_batches(self):
        outcome=PearlRedemption(self.job).run()
        self.assertEqual(outcome,'complete')
        self.assertEqual(self.gives,2)
        self.assertEqual(self.state['inventory']['items'][0]['Amount'],15)
        self.assertEqual(self.state['inventory']['items'][1]['Amount'],2)

    def test_remaining_one_exchange_does_not_submit_a_second_give(self):
        self.assertEqual(PearlRedemption(self.job).run(max_exchanges=1),'complete')
        self.assertEqual(self.gives,1)
        self.assertEqual(self.state['inventory']['items'][0]['Amount'],25)

    def test_invalid_exchange_limit_sends_nothing(self):
        for value in (0,3,True,'2'):
            with self.subTest(value=value),self.assertRaises(ValueError):
                PearlRedemption(self.job).run(max_exchanges=value)
        self.assertEqual(self.sent,[])

    def test_finished_conversation_is_closed_before_next_exchange(self):
        original = self.job.host.request
        occupied = False
        def request(command, **kw):
            nonlocal occupied
            if command['op'] == 'talk' and occupied:
                return dict(status='rejected', detail='This interaction is unavailable.')
            result = original(command, **kw)
            if command['op'] == 'talk':occupied = True
            if command['op'] == 'close':occupied = False
            return result
        self.job.host.request = request
        self.assertEqual(PearlRedemption(self.job).run(), 'complete')
        self.assertEqual(self.gives, 2)

    def test_shipwreck_redemption_routes_to_collector_before_talking(self):
        self.state['map']=409
        legs=[]
        def travel(source, destination):
            legs.append((source,destination))
            self.state['map']=destination
        self.job.host.travel_to=travel
        original=self.job.host.request
        def request(command, **kw):
            if command['op']=='talk':self.assertEqual(self.state['map'],392)
            return original(command, **kw)
        self.job.host.request=request
        self.assertEqual(PearlRedemption(self.job).run(),'complete')
        self.assertEqual(legs,[(409,392)])
        self.assertEqual(self.gives,2)

    def test_redemption_refreshes_actual_bag_balances_without_counting_collection(self):
        self.state['inventory']['items'][1]['Amount']=4
        self.status.observe(self.state,35)
        self.assertEqual(self.status.snapshot()['ancientCoins'],4)
        PearlRedemption(self.job).run()
        stats=self.status.snapshot()
        self.assertEqual((stats['have'],stats['ancientCoins'],stats['redeemedCoins']),(15,6,2))
        self.assertEqual(stats['mined'],0)

    def test_unknown_inventory_clears_balances_instead_of_showing_stale_totals(self):
        self.status.observe(self.state,35)
        self.status.observe(dict(ready=True,map=392,inventory=dict(unsupported=True)))
        stats=self.status.snapshot()
        self.assertIsNone(stats['have'])
        self.assertIsNone(stats['ancientCoins'])
        self.status.observe(self.state)
        self.assertEqual(self.status.snapshot()['have'],35)
        self.assertEqual(self.status.snapshot()['ancientCoins'],0)

    def test_profile_only_selects_real_pearl_nodes_and_never_equips_tool(self):
        resource_profiles.validate(self.profile);resource_profiles.verify_map(self.profile)
        self.assertEqual(self.profile['collectionMode'],'hand')
        self.assertIsNone(self.profile['toolItemId'])
        self.assertEqual(self.profile['mapId'],409)
        self.assertEqual([(n['id'],n['x'],n['y']) for n in self.profile['nodes']],[(0,18,13),(1,26,22),(2,32,6),(3,42,21)])

    def test_redemption_is_on_demand_and_button_needs_batch(self):
        self.assertFalse(self.status.exchange.requested())
        self.status.data['have']=9
        self.assertFalse(self.status.request_redemption())
        self.status.data['have']=10
        self.assertTrue(self.status.request_redemption())
        self.assertFalse(self.status.request_redemption())

    def test_exchange_two_batches_retains_leftovers_and_cash(self):
        PearlRedemption(self.job).run()
        self.assertEqual(self.gives,2)
        self.assertEqual([i['Amount'] for i in self.state['inventory']['items']],[15,2,100])
        self.assertEqual(self.status.data['redeemedCoins'],2)
        self.assertEqual(self.status.data['redemptionState'],'idle')

    def test_acceptance_then_fresh_hand_in(self):
        self.accept=True
        PearlRedemption(self.job).run()
        self.assertEqual(self.gives,2)

    def test_walks_to_collector_using_guarded_route_before_talking(self):
        self.state['player'].update(X=77,Y=53)
        PearlRedemption(self.job).run()
        ops=[c['op'] for c in self.sent]
        self.assertLess(ops.index('walk'),ops.index('talk'))
        self.assertEqual(self.gives,2)

    def test_cap_never_submits_and_returns_control_to_collection(self):
        self.cap=True
        PearlRedemption(self.job).run()
        self.assertEqual(self.gives,0)
        self.assertEqual(self.status.data['redemptionState'],'idle')
        self.assertIn('allowance',self.status.data['note'])

    def test_unknown_dialogue_never_spends_and_is_visible(self):
        self.wrong=True
        PearlRedemption(self.job).run()
        self.assertEqual(self.gives,0)
        self.assertIn('choice absent',self.status.data['note'])

    def test_insufficient_level_never_talks_or_spends(self):
        self.state['levelProgress']['Level']=31
        PearlRedemption(self.job).run()
        self.assertFalse(self.sent)

    def test_wrong_cash_delta_does_not_confirm_reward(self):
        original=self.reward
        def changed_cash():
            original();self.state['inventory']['items'][2]['Amount']-=1
        self.reward=changed_cash
        PearlRedemption(self.job).run()
        self.assertEqual(self.gives,1)
        self.assertTrue(self.status.data['redemptionPending'])
        self.assertEqual(self.status.data['redeemedCoins'],0)

    def test_blocked_approaches_do_not_submit(self):
        self.state['player'].update(X=77,Y=53)
        original=self.job.host.request
        self.job.host.request=lambda c,**kw: dict(status='blocked') if c['op']=='walk' else original(c,**kw)
        PearlRedemption(self.job).run()
        self.assertEqual(self.gives,0)
        self.assertIn('safe reachable',self.status.data['note'])

    def test_saved_give_not_replayed_on_click_or_restart(self):
        self.delay=True
        PearlRedemption(self.job).run()
        PearlRedemption(self.job).run()
        PearlRedemption(self.job).run(resume=True)
        self.assertEqual(self.gives,1)
        self.assertTrue(self.status.data['redemptionPending'])

    def test_delayed_reward_reconciles_even_after_more_collection(self):
        self.delay=True
        PearlRedemption(self.job).run()
        self.state['inventory']['items'][0]['Amount']+=4
        self.reward()
        PearlRedemption(self.job).run(resume=True)
        self.assertEqual(self.gives,1)
        self.assertFalse(self.status.data['redemptionPending'])
        self.assertEqual(self.status.data['redeemedCoins'],1)

    def test_reconnect_reopens_actual_reward_page_and_acknowledges_without_another_give(self):
        self.delay=True
        PearlRedemption(self.job).run()
        original=self.job.host.request
        def request(command,**kw):
            if command['op']=='talk':
                self.key+=1
                self.dialog=dict(QuestId=3208,key=str(self.key),Choices=[],Pages=[
                    'Thank you for bringing the ancient pearls, your efforts are truly appreciated. Please accept this humble random reward.'])
                return dict(status='received')
            if command['op']=='reply' and command['target'] is None:
                saved=json.loads((Path(self.tmp.name)/'ancient-pearl-redemption.json').read_text())
                self.assertTrue(saved['pending']['rewardAckDispatched'])
                self.reward();self.dialog=None
                return dict(status='sent')
            return original(command,**kw)
        self.job.host.request=request
        self.assertEqual(PearlRedemption(self.job).run(resume=True),'reconciled')
        self.assertEqual(self.gives,1)
        self.assertFalse(self.status.data['redemptionPending'])

    def test_pending_reward_claim_uses_current_balances_after_other_activity(self):
        self.delay=True
        PearlRedemption(self.job).run()
        self.state['inventory']['items'][2]['Amount']=63  # Travel expense.
        self.state['inventory']['items'][1]['Amount']=4   # Other confirmed activity.
        self.state['experience']['Total']=9000
        original=self.job.host.request
        def request(command,**kw):
            if command['op']=='talk':
                self.key+=1
                self.dialog=dict(QuestId=3208,key=str(self.key),Choices=[],Pages=['An ancient coin for your efforts.'])
                return dict(status='received')
            if command['op']=='reply' and command.get('target') is None:
                saved=json.loads((Path(self.tmp.name)/'ancient-pearl-redemption.json').read_text())['pending']
                self.assertEqual(saved['rewardBaseline'],dict(coins=4,eons=63,xp=9000))
                self.reward();self.dialog=None
                return dict(status='sent')
            return original(command,**kw)
        self.job.host.request=request
        self.assertEqual(PearlRedemption(self.job).run(resume=True),'reconciled')
        self.assertEqual(self.gives,1)
        self.assertEqual(self.state['inventory']['items'][1]['Amount'],5)
        self.assertEqual(self.state['inventory']['items'][2]['Amount'],63)
        self.assertFalse(self.status.data['redemptionPending'])

    def test_pending_can_be_checked_with_fewer_than_ten_pearls(self):
        self.state['inventory']['items'][0]['Amount']=10;self.delay=True
        PearlRedemption(self.job).run()
        self.status.data['have']=0
        self.assertTrue(self.status.request_redemption())

    def test_no_automatic_hand_in_on_resume_without_pending(self):
        PearlRedemption(self.job).run(resume=True)
        self.assertEqual(self.gives,0)

    def test_stopping_prevents_a_give(self):
        from playthrough.automation.routing import router
        self.job.args.stop_event.set()
        with self.assertRaises(router.RequestCancelled):PearlRedemption(self.job).run()
        self.assertEqual(self.gives,0)


if __name__=='__main__':unittest.main()

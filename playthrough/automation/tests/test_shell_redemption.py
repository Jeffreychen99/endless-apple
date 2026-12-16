"""Redeem intent, batch accounting and durable no-replay boundaries."""
import copy
import json
from pathlib import Path
import tempfile
import threading
import unittest
from types import SimpleNamespace
from unittest.mock import patch
import urllib.request
import urllib.error


from playthrough.automation.gathering.shell_redemption import ShellRedemption
from playthrough.automation.gathering.dashboard import GatherStatus, Display, PAGE
from playthrough.automation.gathering import resource_profiles
from playthrough.automation.routing import router


class RedemptionTests(unittest.TestCase):
    def setUp(self):
        self.tmp=tempfile.TemporaryDirectory();self.addCleanup(self.tmp.cleanup)
        self.profile=resource_profiles.select(resource_profiles.catalog(resource_profiles.DEFAULT_CATALOG),'rare-shell')
        self.now=0;self.gives=0;self.routes=[];self.dialog=None;self.key=0;self.fail=False;self.missing_reward=False;self.awaiting_reward=False
        self.state=dict(ready=True,map=392,player=dict(Hp=430,MaxHp=430),pending={},experience=dict(Total=100000),inventory=dict(Weight=10,Capacity=142,items=[dict(id=865,Amount=35),dict(id=1,Amount=1000)]),nearby=dict(npcs=[dict(Id=6,name='Shelldon',dead=False)]))
        self.status=GatherStatus(0,clock=lambda:self.now,profile=self.profile);self.status.observe(self.state,35)
        self.assertTrue(self.status.request_redemption())
        def route(steps):
            self.routes.extend(steps);self.state['map']=steps[-1]['arrivalMap']
        host=SimpleNamespace(request=self.request,route=route,
            travel_to=lambda source,dest:route(router.destination_route(source,dest)))
        self.job=SimpleNamespace(host=host,args=SimpleNamespace(stop_event=threading.Event(),safe_stop=threading.Event()),memory_path=Path(self.tmp.name)/'resource-state.json',map_id=392,clock=lambda:self.now,end=float('inf'),sleep=self.sleep,scene=lambda:copy.deepcopy(self.state),dashboard=self.status,exchange=self.status.exchange,profile=self.profile,report=lambda **kw:None)
        self.patch=patch('playthrough.automation.gathering.shell_redemption.router.destination_route',side_effect=lambda source,dest:[dict(arrivalMap=dest)])
        self.patch.start();self.addCleanup(self.patch.stop)

    def sleep(self,n):self.now+=n

    def page(self,choices):
        self.key+=1;self.dialog=dict(QuestId=235,key=str(self.key),Pages=['Thanks a lot for the shells.'] if not choices else [],Choices=[dict(Id=1,Text=text) for text in choices])

    def request(self,c,**kw):
        if c['op']=='observe':return dict(changes=self.dialog)
        if c['op']=='close':self.dialog=None;return dict(status='closed')
        if c['op']=='talk':self.page([] if self.awaiting_reward else ['Give 10 rare shells']);return dict(status='received')
        if c['op']=='reply':
            assert c['key']==self.dialog['key']
            if c.get('target') is None:
                if self.awaiting_reward and not self.missing_reward:
                    self.state['inventory']['items'][1]['Amount']+=400
                    self.state['experience']['Total']+=5400
                    self.awaiting_reward=False
                if self.missing_reward and self.state.get('quest-limit'):
                    self.state['quest-limit']['revision']=self.state['quest-limit'].get('revision',0)+1
                self.dialog=None;return dict(status='sent')
            self.gives+=1;self.state['inventory']['items'][0]['Amount']-=10
            self.awaiting_reward=True
            self.page([])
            if self.fail:self.fail=False;raise router.RouteError('Connection lost after reply write')
            return dict(status='sent')
        raise AssertionError(c)

    def test_shared_opener_releases_retained_dialogue_without_replying(self):
        calls=[]
        original=self.job.host.request
        self.page(['Give 10 rare shells'])
        def request(command, **kw):
            calls.append(command['op'])
            if command['op']=='talk':self.assertIsNone(self.dialog)
            return original(command, **kw)
        self.job.host.request=request
        self.assertEqual(ShellRedemption(self.job).open_conversation(9)['status'],'received')
        self.assertEqual(calls,['close','talk'])
        self.assertEqual(self.gives,0)

    def test_redeem_all_batches_keep_leftovers_and_return(self):
        ShellRedemption(self.job).run()
        self.assertEqual((self.gives,self.state['inventory']['items'][0]['Amount'],self.state['inventory']['items'][1]['Amount']),(3,5,2200))
        self.assertEqual([r['arrivalMap'] for r in self.routes],[391,392])
        self.status.observe(self.state,5)
        stats=self.status.snapshot()
        self.assertEqual((stats['redeemedBatches'],stats['redemptionEons'],stats['mined'],stats['redemptionState']),(3,1200,0,'idle'))
        self.assertIsNone(json.loads((Path(self.tmp.name)/'rare-shell-redemption.json').read_text()))


    def test_disconnect_after_success_reconciles_without_replaying(self):
        self.fail=True
        with self.assertRaises(router.RouteError):ShellRedemption(self.job).run()
        self.assertEqual(self.gives,1)
        self.dialog=None # A reconnect loses the client dialogue, not server quest state.
        ShellRedemption(self.job).run()
        self.assertEqual(self.gives,3)
        self.assertEqual(self.status.snapshot()['redeemedBatches'],3)

    def test_missing_reward_is_bounded_and_does_not_send_another_batch(self):
        self.missing_reward=True
        ShellRedemption(self.job).run()
        self.assertEqual(self.state['map'],392)
        self.assertEqual(self.status.snapshot()['redemptionState'],'idle')
        self.assertEqual(self.gives,1);self.assertLess(self.now,13)
        self.assertIsNotNone(json.loads((Path(self.tmp.name)/'rare-shell-redemption.json').read_text())['pending'])
        ShellRedemption(self.job).run()
        self.assertEqual(self.gives,1)

    def test_server_limit_defers_reward_and_returns_without_more_gives(self):
        self.missing_reward=True
        self.state['quest-limit']=dict(kind='Overall',QuestId=None,message='Daily limit reached')
        ShellRedemption(self.job).run()
        self.assertEqual(self.gives,1)
        self.assertEqual(self.state['map'],392)
        record=json.loads((Path(self.tmp.name)/'rare-shell-redemption.json').read_text())
        self.assertEqual(record['stage'],'deferred')
        self.assertIsNotNone(record['pending'])
        ShellRedemption(self.job).run(resume=True)
        self.assertEqual(self.gives,1)
        self.assertEqual(self.status.snapshot()['redemptionState'],'idle')
        self.state['inventory']['items'][0]['Amount']+=2 # Collection continues while reward is deferred.
        self.state['experience']['Total']+=17
        self.missing_reward=False
        self.state.pop('quest-limit')
        ShellRedemption(self.job).run()
        self.assertEqual(self.gives,3)
        self.assertIsNone(json.loads((Path(self.tmp.name)/'rare-shell-redemption.json').read_text()))

    def test_changed_wallet_preserves_old_intent_and_resumes_collection(self):
        path=Path(self.tmp.name)/'rare-shell-redemption.json'
        pending=dict(id='old-hand-in',shells=350,eons=28106,xp=3449349,deductionConfirmed=True)
        path.write_text(json.dumps(dict(version=1,stage='redeeming',pending=pending)))
        self.state['experience']['Total']=5000000
        ShellRedemption(self.job).run(resume=True)
        self.assertEqual(self.gives,0)
        self.assertEqual(self.state['map'],392)
        saved=json.loads(path.read_text())
        self.assertEqual(saved['pending'],pending)
        self.assertEqual(saved['stage'],'deferred')
        self.assertIn('reconciliationRequired',saved)
        # Restarting must not repeat the trip or submit another hand-in.
        self.routes.clear()
        ShellRedemption(self.job).run(resume=True)
        self.assertEqual((self.gives,self.routes),(0,[]))

    def test_pending_reward_uses_fresh_baseline_after_travel_and_gathering(self):
        path=Path(self.tmp.name)/'rare-shell-redemption.json'
        pending=dict(id='old-hand-in',shells=350,eons=28106,xp=3449349,deductionConfirmed=True)
        path.write_text(json.dumps(dict(version=1,stage='redeeming',pending=pending)))
        self.state['inventory']['items'][0]['Amount']=7
        self.state['experience']['Total']=5000000
        self.awaiting_reward=True
        ShellRedemption(self.job).run(resume=True)
        self.assertEqual(self.gives,0)
        self.assertEqual(self.state['inventory']['items'][0]['Amount'],7)
        self.assertEqual(self.state['inventory']['items'][1]['Amount'],1400)
        self.assertEqual(self.state['experience']['Total'],5005400)
        self.assertIsNone(json.loads(path.read_text()))
        self.assertEqual(self.status.snapshot()['redeemedBatches'],1)

    def test_reward_ack_disconnect_reconciles_without_another_ack(self):
        path=Path(self.tmp.name)/'rare-shell-redemption.json'
        pending=dict(id='old-hand-in',shells=350,eons=28106,xp=3449349,deductionConfirmed=True)
        path.write_text(json.dumps(dict(version=1,stage='redeeming',pending=pending)))
        self.state['inventory']['items'][0]['Amount']=7
        self.awaiting_reward=True
        original=self.request
        acknowledgments=[]
        def request(command, **kwargs):
            if command['op']=='reply' and command.get('target') is None:
                saved=json.loads(path.read_text())['pending']
                self.assertTrue(saved['rewardAckDispatched'])
                self.assertEqual(saved['rewardBaseline'],dict(eons=1000,xp=100000))
                acknowledgments.append(command)
                original(command,**kwargs)
                raise router.RouteError('Disconnect after reward write')
            return original(command,**kwargs)
        self.job.host.request=request
        with self.assertRaises(router.RouteError):ShellRedemption(self.job).run(resume=True)
        ShellRedemption(self.job).run(resume=True)
        self.assertEqual(len(acknowledgments),1)
        self.assertEqual(self.gives,0)
        self.assertIsNone(json.loads(path.read_text()))

    def test_pending_reward_can_be_requested_with_less_than_a_batch(self):
        path=Path(self.tmp.name)/'rare-shell-redemption.json'
        path.write_text(json.dumps(dict(version=1,stage='deferred',pending=dict(id='old'))))
        self.state['inventory']['items'][0]['Amount']=2
        self.status.observe(self.state,2)
        ShellRedemption(self.job)
        self.status.exchange.update('idle')
        self.assertTrue(self.status.snapshot()['redemptionPending'])
        self.assertTrue(self.status.request_redemption())

    def test_startup_claims_pending_reward_without_spending_new_shells(self):
        path=Path(self.tmp.name)/'rare-shell-redemption.json'
        pending=dict(id='old',shells=350,eons=28106,xp=3449349,deductionConfirmed=True)
        path.write_text(json.dumps(dict(version=1,stage='redeeming',pending=pending)))
        self.awaiting_reward=True
        ShellRedemption(self.job).run(resume=True)
        self.assertEqual(self.gives,0)
        self.assertEqual(self.state['inventory']['items'][0]['Amount'],35)
        self.assertEqual(self.status.snapshot()['redeemedBatches'],1)
        self.assertIsNone(json.loads(path.read_text()))

    def test_too_few_shells_does_not_travel(self):
        self.state['inventory']['items'][0]['Amount']=9
        ShellRedemption(self.job).run()
        self.assertEqual((self.gives,self.routes),(0,[]))

    def test_unexpected_dialogue_sends_no_reply(self):
        original=self.request
        def changed(c,**kw):
            result=original(c,**kw)
            if c['op']=='talk':self.page(['Unrecognized option'])
            return result
        self.job.host.request=changed
        with self.assertRaises(router.RouteError):ShellRedemption(self.job).run()
        self.assertEqual(self.gives,0)

    def test_stop_before_dispatch_preserves_inventory(self):
        self.job.args.safe_stop.set()
        with self.assertRaises(router.RequestCancelled):ShellRedemption(self.job).run()
        self.assertEqual((self.gives,self.routes),(0,[]))

    def test_dashboard_duplicate_clicks_and_http_routing(self):
        self.status.exchange.update('idle')
        self.status.redemption('idle','')
        display=Display(8765,lambda:None,self.status.snapshot,page=PAGE,actions={'redeem':self.status.request_redemption})
        self.addCleanup(display.shutdown)
        def post(path,origin=None):
            return urllib.request.urlopen(urllib.request.Request(display.url+'/'+path,method='POST',headers={'Origin':origin} if origin else {}))
        with post('redeem') as response:self.assertEqual(response.status,202)
        with self.assertRaises(urllib.error.HTTPError) as error:post('redeem')
        self.assertEqual(error.exception.code,409)
        with self.assertRaises(urllib.error.HTTPError) as error:post('redeem','https://unrelated.example')
        self.assertEqual(error.exception.code,403)
        with self.assertRaises(urllib.error.HTTPError) as error:post('unknown')
        self.assertEqual(error.exception.code,404)
        self.assertIn('id="redeemShells"',PAGE)

    def test_button_unavailable_for_other_resources(self):
        profile=resource_profiles.DEFAULT_RESOURCE
        status=GatherStatus(0,profile=profile);status.data.update(have=100)
        self.assertFalse(status.request_redemption())

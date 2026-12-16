"""Daily eligibility, durable writes and manual objectives without game sessions."""
import copy
import json
from pathlib import Path
from types import SimpleNamespace
import tempfile
import unittest
from unittest.mock import patch
from playthrough.automation.dailies import catalog,handlers,quest_route
from playthrough.automation.dailies.ledger import Ledger
from playthrough.automation.common.quest_usage import QuestUsage
from playthrough.automation.routing import router


class DailyTests(unittest.TestCase):
    def setUp(self):
        self.tmp=tempfile.TemporaryDirectory();self.addCleanup(self.tmp.cleanup)
        self.path=Path(self.tmp.name)/'ledger.json';self.ledger=Ledger(self.path)
        # Tests must not depend on the user's optional/private daily selection.
        path=Path(self.tmp.name)/'dailies.json'
        tasks=[dict(id='ancient-coins',name='Ancient Coin exchanges',handler='pearl-exchange',questId=3208,dailyLimit=2,minimumLevel=32,reset='server'),
            dict(id='royal-writs',name='Royal Writs',handler='quest-route',questId=3204,dailyLimit=1,minimumLevel=30,reset='server',npcMap=73,huntMap=74,huntName='Test hunt',monsterId=281,rewardItem=908,rewardAmount=1,rewardExperience=2000,quota=10,prerequisite=75,acceptChoices=['I will help'],npcPosition=[1,1],npcName='Quest giver')]
        path.write_text(json.dumps(dict(version=1,tasks=tasks)))
        self.tasks=catalog.load(path);self.task=copy.deepcopy(self.tasks[1])
        self.state=dict(map=73,ready=True,player=dict(Hp=500,MaxHp=500),experience=dict(Total=1000),inventory=dict(items=[dict(id=908,Amount=2)]))
        self.entry=dict(QuestId=3204,StateId=2,Current=0,Target=10)
        self.context=SimpleNamespace(ledger=self.ledger,scene=lambda:copy.deepcopy(self.state),history=lambda:[75],
            journal=lambda q:copy.deepcopy(self.entry),check=lambda:None,travel=lambda m:self.state.update(map=m),
            command=lambda *a,**k:dict(status='closed'),exchange=SimpleNamespace(usage=QuestUsage()))
    def test_catalog_has_only_exchange_and_manual_route(self):
        self.assertEqual([t['handler'] for t in self.tasks],['pearl-exchange','quest-route'])
    def test_duplicate_task_rejected_before_login(self):
        path=Path(self.tmp.name)/'bad.json';path.write_text(json.dumps(dict(version=1,tasks=[self.tasks[0]]*2)))
        with self.assertRaises(ValueError):catalog.load(path)
    def test_local_midnight_cannot_reset_tasks(self):
        task=dict(self.tasks[0],reset='local-midnight');p=Path(self.tmp.name)/'bad.json';p.write_text(json.dumps(dict(version=1,tasks=[task])))
        with self.assertRaises(ValueError):catalog.load(p)
    def test_ledger_keeps_pending_across_restart(self):
        self.ledger.pending('royal-writs',dict(id='x',target=1));self.ledger.update('royal-writs','waiting')
        self.assertEqual(Ledger(self.path).row('royal-writs')['pending']['id'],'x')
    def test_existing_quota_routes_without_combat(self):
        with patch.object(quest_route.Conversation,'open',return_value=dict(QuestId=3204,key='a',Choices=[])):
            result=quest_route.run(self.context,self.task)
        self.assertEqual(result['status'],'ready-for-player');self.assertEqual(self.state['map'],74)
        self.assertEqual(self.context.exchange.usage.recent(3204),0)
    def test_missing_prerequisite_never_opens_conversation(self):
        self.context.history=lambda:[]
        with patch.object(quest_route.Conversation,'open') as opened:
            self.assertEqual(quest_route.run(self.context,self.task)['status'],'prerequisite')
        opened.assert_not_called()
    def test_uncertain_reply_not_replayed(self):
        self.ledger.pending('royal-writs',dict(state=self.entry,rewardBefore=2))
        with patch.object(quest_route.Conversation,'open',return_value=dict(QuestId=3204,key='a')):
            self.assertEqual(quest_route.run(self.context,self.task)['status'],'pending')
    def test_reward_needs_item_and_xp_confirmation(self):
        a=dict(id='reward',rewardBefore=2,xpBefore=1000)
        self.state['inventory']['items'][0]['Amount']=3
        self.assertFalse(quest_route.confirm_reward(self.context,self.task,a))
        self.state['experience']['Total']=3000
        self.assertTrue(quest_route.confirm_reward(self.context,self.task,a))
        self.assertTrue(quest_route.confirm_reward(self.context,self.task,a))
        self.assertEqual(self.context.exchange.usage.recent(3204),1)
    def test_confirmed_reward_reconciles_before_opening_again(self):
        self.ledger.row('royal-writs')['attempt']=dict(id='ack',rewardBefore=1,xpBefore=0);self.ledger.save()
        self.state['experience']['Total']=2000
        with patch.object(quest_route.Conversation,'open') as opened:
            result=quest_route.run(self.context,self.task)
        opened.assert_not_called();self.assertTrue(result['reconciled'])
    def test_no_pearls_is_not_daily_complete(self):
        self.context.exchange.usage=QuestUsage()
        fake=SimpleNamespace(run=lambda:'complete')
        with patch.object(handlers,'PearlRedemption',return_value=fake):
            result=handlers.pearls(self.context,self.tasks[0])
        self.assertEqual(result['status'],'needs-supplies')
    def test_server_refusal_is_distinct_from_local_date(self):
        fake=SimpleNamespace(run=lambda:'daily-limit')
        with patch.object(handlers,'PearlRedemption',return_value=fake):
            self.assertEqual(handlers.pearls(self.context,self.tasks[0])['status'],'server-limited')


if __name__=='__main__':unittest.main()

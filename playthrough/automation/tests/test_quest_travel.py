"""Verified Scuba travel uses fresh offers and never replays uncertain replies."""
import threading
import unittest
from pathlib import Path
from unittest.mock import Mock,patch


from playthrough.automation.routing import router


class QuestTravelTests(unittest.TestCase):
    def setUp(self):
        self.step=dict(op='quest-travel',mapId=307,npc=1,questId=225,requiredQuest=188,choiceText='Take me there',arrivalMap=391)
        self.host=object.__new__(router.Host);self.host.cancelled=threading.Event()
        self.host.approach_quest_npc=Mock()
        self.sent=[];self.history=[188];self.quest=225;self.timeout=False
        self.host.state=Mock(return_value=dict(ready=True,map=391,player=dict(Hp=480,MaxHp=480)))
        self.host.farm_state=Mock(return_value=dict(ready=True,map=391))
        def request(c):
            self.sent.append(c)
            if c['op']=='quest-history':return dict(status='received')
            if c['op']=='observe':return dict(changes=dict(questIds=self.history,pending=False))
            if c['op']=='close':return dict(status='closed')
            if c['op']=='talk':return dict(status='received',changes=dict(dialogue=dict(QuestId=self.quest,key='fresh-offer',Choices=[dict(Id=7,Text='Take me there')])) )
            if c['op']=='reply':
                if self.timeout:raise router.ResponseTimeout('unknown result')
                return dict(status='sent')
            raise AssertionError(c)
        self.host.request=request

    def test_verified_offer_and_arrival(self):
        result=self.host.quest_travel_command(self.step)
        self.assertEqual(result['status'],'stopped')
        replies=[c for c in self.sent if c['op']=='reply']
        self.assertEqual(replies,[dict(op='reply',mapId=307,key='fresh-offer',target=7)])
        self.host.state.assert_called_once_with(391)

    def test_repeat_acceptance_uses_exact_fresh_pages_then_arrival(self):
        self.step.update(questId=165,requiredQuest=164,dialogueHeaderQuestId=164,
                         choiceText='I am ready!',acceptChoices=['Can I help?','I will rescue them'])
        self.history=[164]
        first=dict(QuestId=164,Titles=[dict(Id=165)],key='first',Choices=[dict(Id=2,Text='Can I help?')])
        second=dict(QuestId=164,Titles=[dict(Id=165)],key='second',Choices=[dict(Id=2,Text='I will rescue them')])
        original=self.host.request
        def request(c):
            if c['op']=='talk':
                self.sent.append(c);return dict(status='received',changes=dict(dialogue=first))
            return original(c)
        self.host.request=request
        self.host.farm_state.side_effect=[dict(ready=True,map=307,quests=dict(Entries=[])),
            dict(ready=True,map=307,dialogue=second),dict(ready=True,map=391)]
        self.assertEqual(self.host.quest_travel_command(self.step)['status'],'stopped')
        self.assertEqual([c['key'] for c in self.sent if c['op']=='reply'],['first','second'])

    def test_unknown_journal_never_starts_repeat_acceptance(self):
        self.step['acceptChoices']=['Take me there']
        with self.assertRaisesRegex(router.RouteError,'confirmed active journal'):
            self.host.quest_travel_command(self.step)
        self.assertFalse(any(c['op'] in ('talk','reply') for c in self.sent))

    def test_active_repeat_quest_skips_acceptance(self):
        self.quest=165;self.history=[164]
        self.step.update(questId=165,requiredQuest=164,acceptChoices=['Can I help?','I will rescue them'])
        self.host.farm_state.side_effect=[dict(ready=True,map=307,quests=dict(Entries=[dict(QuestId=165)])),
            dict(ready=True,map=391)]
        self.host.quest_travel_command(self.step)
        self.assertEqual([c['target'] for c in self.sent if c['op']=='reply'],[7])

    def test_repeat_header_alias_cannot_select_another_offered_quest(self):
        from playthrough.automation.common.quest_dialogue import matches_quest
        task=dict(questId=165,dialogueHeaderQuestId=164)
        self.assertTrue(matches_quest(dict(QuestId=164,Titles=[dict(Id=165)]),task))
        self.assertFalse(matches_quest(dict(QuestId=164,Titles=[dict(Id=166)]),task))
        self.assertFalse(matches_quest(dict(QuestId=164,Titles=[dict(Id=165),dict(Id=166)]),task))

    def test_acceptance_schema_is_bounded_and_completed_only(self):
        base=dict(self.step,acceptChoices=['Can I help?'])
        router.validate([base])
        for choices in [[],[''],['x']*9,'Can I help?']:
            with self.assertRaises(router.RouteError):router.validate([dict(base,acceptChoices=choices)])
        active=dict(base,requiredActiveQuest=188);active.pop('requiredQuest')
        with self.assertRaises(router.RouteError):router.validate([active])

    def test_wrong_followup_never_sends_a_second_reply(self):
        self.step['acceptChoices']=['Take me there','Expected followup']
        self.host.farm_state.side_effect=[dict(ready=True,map=307,quests=dict(Entries=[])),
            dict(ready=True,map=307,dialogue=dict(QuestId=225,key='unexpected',Choices=[dict(Id=9,Text='Different action')]))]
        with self.assertRaisesRegex(router.RouteError,'next configured'):
            self.host.quest_travel_command(self.step)
        self.assertEqual(sum(c['op']=='reply' for c in self.sent),1)

    def test_locked_character_never_sends_dialogue_reply(self):
        self.history=[]
        with self.assertRaisesRegex(router.RouteError,'prerequisite'):self.host.quest_travel_command(self.step)
        self.assertFalse(any(c['op'] in ('talk','reply') for c in self.sent))

    def test_changed_quest_never_selects_other_quest(self):
        self.quest=188
        with self.assertRaises(router.RouteError):self.host.quest_travel_command(self.step)
        self.assertFalse(any(c['op']=='reply' for c in self.sent))

    def test_uncertain_reply_is_not_replayed(self):
        self.timeout=True
        with self.assertRaises(router.ResponseTimeout):self.host.quest_travel_command(self.step)
        self.assertEqual(sum(c['op']=='reply' for c in self.sent),1)

    def test_missing_arrival_refreshes_session_without_replaying_reply(self):
        self.host.farm_state.return_value = dict(ready=True, map=307)
        with patch('playthrough.automation.routing.transport.time.monotonic', side_effect=[0, 0, 31]):
            with self.assertRaises(router.SessionRefreshRequired):
                self.host.quest_travel_command(self.step)
        self.assertEqual(sum(c['op'] == 'reply' for c in self.sent), 1)

    def test_new_quota_refusal_does_not_reconnect_or_replay(self):
        self.host.farm_state.side_effect=[dict(map=307,ready=True),dict(map=307,ready=True,**{'quest-limit':dict(revision=1,kind='Overall',message='Daily limit reached')})]
        with self.assertRaisesRegex(router.RouteError,'Daily limit reached') as caught:
            self.host.quest_travel_command(self.step)
        self.assertNotIsInstance(caught.exception,router.SessionRefreshRequired)
        with self.assertRaisesRegex(router.RouteError,'Daily limit reached'):
            self.host.quest_travel_command(self.step)
        self.assertEqual(sum(c['op']=='reply' for c in self.sent),1)

    def test_refusal_expires_without_clearing_uncertain_transactions(self):
        self.host.quest_travel_refusals={(307,1,225):dict(message='limit',retryAt=100)}
        with patch('playthrough.automation.routing.transport.time.monotonic',return_value=99):
            self.assertTrue(self.host.active_travel_refusals())
        with patch('playthrough.automation.routing.transport.time.monotonic',return_value=100):
            self.assertEqual(self.host.active_travel_refusals(),{})
        self.assertEqual(self.host.quest_travel_command(self.step)['status'],'stopped')

    def test_old_quota_notice_does_not_reject_new_arrival(self):
        self.host.farm_state.return_value=dict(map=391,ready=True,**{'quest-limit':dict(revision=1,kind='Daily')})
        self.assertEqual(self.host.quest_travel_command(self.step)['status'],'stopped')

    def test_wrong_arrival_is_rejected(self):
        self.host.farm_state.return_value=dict(ready=True,map=381)
        with self.assertRaises(router.RouteError):self.host.quest_travel_command(self.step)
        self.assertEqual(sum(c['op']=='reply' for c in self.sent),1)

    def test_published_map14_ocean_route_keeps_josand_boarding_and_clearance(self):
        import json
        from pathlib import Path
        path=Path(__file__).resolve().parents[1]/'routing/routes/validated-map-links.json'
        network=json.loads(path.read_text())
        steps=router.plan_journey(14,392,network['links'],network['itineraries'])
        router.validate(steps)
        self.assertEqual(steps[0]['mapId'],14);self.assertEqual(steps[-1]['arrivalMap'],392)
        self.assertEqual([s['name'] for s in steps if s['op']=='ferry'],['Josand Port'])
        scuba=[s for s in steps if s['op']=='quest-travel']
        self.assertEqual(scuba,[self.step])
        self.assertIn(dict(op='walk',mapId=289,x=58,y=45,arrivalMap=289),steps)
        self.assertEqual(steps[-1]['op'],'walk')
        self.assertEqual((steps[-1]['mapId'],steps[-1]['arrivalMap']),(392,392))
        self.assertTrue(any(s.get('mapId')==391 and s.get('arrivalMap')==392 for s in steps))


class QuestApproachTests(unittest.TestCase):
    def test_walks_to_nearest_reachable_side_before_interaction(self):
        from types import SimpleNamespace
        from playthrough.automation.routing.transport import TransportMixin
        host = object.__new__(router.Host)
        host.state = Mock(side_effect=[dict(player=dict(X=1,Y=1)), dict(player=dict(X=4,Y=5))])
        host.request = Mock(side_effect=[dict(changes=[dict(Id=8,X=5,Y=5)]),dict(status='arrived')])
        entry = (Path('/synthetic.emf'), SimpleNamespace(st_mtime_ns=1,st_size=1), SimpleNamespace(portals=[]), 'hash')
        costs = {(5,6):(9,True),(4,5):(7,True),(5,4):None,(6,5):(9,True)}
        with patch('playthrough.automation.routing.costs.CostModel') as model, patch('playthrough.automation.routing.costs.distance', side_effect=lambda *a:costs[a[-1]]):
            model.return_value.metadata.return_value = entry
            TransportMixin.approach_quest_npc(host,dict(mapId=99,npc=8))
        self.assertEqual(host.request.call_args.args[0],dict(op='walk',mapId=99,x=4,y=5))

    def test_adjacent_npc_does_not_move(self):
        from playthrough.automation.routing.transport import TransportMixin
        host = object.__new__(router.Host)
        host.state = Mock(return_value=dict(player=dict(X=4,Y=5)))
        host.request = Mock(return_value=dict(changes=[dict(Id=8,X=5,Y=5)]))
        TransportMixin.approach_quest_npc(host,dict(mapId=99,npc=8))
        self.assertEqual(host.request.call_count,1)

class TravelScrollTests(unittest.TestCase):
    def state(self, map_id, amount):
        return dict(map=map_id,ready=True,inventory=dict(items=[dict(id=99,Amount=amount,key='owned')]))

    def host(self, result='confirmed', amount=2, destination=14):
        host=object.__new__(router.Host)
        host.farm_state=Mock(side_effect=[self.state(384,3),self.state(destination,amount)])
        host.request=Mock(side_effect=[dict(status='closed'),dict(status=result)])
        host.state=Mock()
        return host

    def test_requires_consumption_and_arrival(self):
        host=self.host()
        self.assertEqual(host.use_travel_scroll(99),14)
        host.state.assert_called_once_with(14)
        self.assertEqual(host.request.call_args.args[0],dict(op='use-scroll',mapId=384,key='owned'))

    def test_missing_consumption_or_arrival_is_never_replayed(self):
        for result,amount,destination in [('unconfirmed',2,14),('confirmed',3,14),('confirmed',2,384)]:
            host=self.host(result,amount,destination)
            with self.assertRaises(router.SessionRefreshRequired):host.use_travel_scroll(99)
            self.assertEqual(host.request.call_count,2)

class DeferredPlanningTests(unittest.TestCase):
    def test_wait_does_not_repeat_walks_or_plan_until_eligibility_recheck(self):
        from playthrough.automation.routing.errors import NoKnownRoute
        host=object.__new__(router.Host)
        host.quest_travel_refusals={(307,1,225):dict(message='daily limit',retryAt=float('inf'))}
        host.plan_destination=Mock(side_effect=NoKnownRoute('no alternative'))
        host.route=Mock()
        for _ in range(2):
            with self.assertRaisesRegex(router.RouteError,'Waiting for transport'):
                host.travel_to(307,392)
        host.plan_destination.assert_called_once()
        host.route.assert_not_called()

    def test_refused_service_is_ineligible_for_cost_planning(self):
        import math
        from playthrough.automation.routing.costs import CostModel
        step=dict(op='quest-travel',mapId=10,npc=2,questId=30,arrivalMap=11,requiredQuest=1)
        model=CostModel(context=dict(deferredTransports=[(10,2,30)]))
        self.assertEqual(model.step(step,None)[0],math.inf)

    def test_planner_uses_alternative_when_quest_transport_is_deferred(self):
        from playthrough.automation.routing.costs import CostModel, fastest_journey
        quest=dict(op='quest-travel',mapId=10,npc=2,questId=30,arrivalMap=11,requiredQuest=1)
        alternative=dict(op='ferry',mapId=10,npc=3,name='Alternative',arrivalMap=11,requireFree=True)
        model=CostModel(context=dict(deferredTransports=[(10,2,30)]))
        self.assertEqual(fastest_journey(10,11,[],[dict(startMap=10,destinationMap=11,steps=[s]) for s in (quest,alternative)],model=model),[alternative])

class ActiveQuestTravelTests(unittest.TestCase):
    def setUp(self):
        QuestTravelTests.setUp(self)
        self.step.pop('requiredQuest')
        self.step.update(requiredActiveQuest=164,acknowledge=True)
        self.host.farm_state=Mock(side_effect=[dict(quests=dict(Entries=[dict(QuestId=164)])),dict(ready=True,map=391)])

    # Completed-prerequisite tests above apply only to the legacy completed route.
    def test_locked_character_never_sends_dialogue_reply(self):
        self.host.farm_state.side_effect=None
        self.host.farm_state.return_value=dict(quests=dict(Entries=[]))
        with self.assertRaisesRegex(router.RouteError,'active prerequisite'):self.host.quest_travel_command(self.step)
        self.assertFalse(any(c['op'] in ('talk','reply') for c in self.sent))

    def test_acknowledges_fresh_choice_free_page_before_warp(self):
        self.host.farm_state.side_effect=[dict(quests=dict(Entries=[dict(QuestId=164)])),
            dict(ready=True,map=307,dialogue=dict(QuestId=225,key='ack-page',Pages=['Ready'],Choices=[])),
            dict(ready=True,map=391)]
        self.host.quest_travel_command(self.step)
        self.assertEqual([c['key'] for c in self.sent if c['op']=='reply'],['fresh-offer','ack-page'])
        self.assertFalse(any(c['op']=='quest-history' for c in self.sent))

    def test_confirmed_arrival_refresh_does_not_replay_travel_choice(self):
        with self.assertRaises(router.SessionRefreshRequired):
            self.host.quest_travel_command(dict(self.step,refreshAfterArrival=True))
        self.assertEqual(sum(c['op']=='reply' for c in self.sent),1)

    def test_unchanged_ack_page_is_not_replayed(self):
        page=dict(ready=True,map=307,dialogue=dict(QuestId=225,key='ack-page',Pages=['Ready'],Choices=[]))
        self.host.farm_state.side_effect=[dict(quests=dict(Entries=[dict(QuestId=164)])),page,page,dict(ready=True,map=391)]
        self.host.quest_travel_command(self.step)
        self.assertEqual(sum(c.get('key')=='ack-page' for c in self.sent),1)

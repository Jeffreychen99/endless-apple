"""Bed travel reconciles the scene, never replaying an uncertain posture write."""
import threading
import tempfile
from pathlib import Path
import unittest
from unittest.mock import Mock,patch
from playthrough.automation.routing import router
from playthrough.automation.routing.costs import CostModel

class SeatTravelTests(unittest.TestCase):
    def setUp(self):
        self.step=dict(op='seat-travel',mapId=64,x=2,y=7,arrivalMap=1160)
        self.host=object.__new__(router.Host)
        self.host.cancelled=threading.Event()
        self.temp=tempfile.TemporaryDirectory();self.addCleanup(self.temp.cleanup)
        self.host.seat_intent_path=Path(self.temp.name)/'seat.json'
        self.host.request=Mock(return_value=dict(status='confirmed'))
        self.host.state=Mock()
        self.host.farm_state=Mock(side_effect=[dict(ready=True,map=64),dict(ready=True,map=1160)])

    def test_only_authoritative_arrival_confirms_travel(self):
        router.validate([self.step])
        self.assertEqual(self.host.seat_travel_command(self.step)['status'],'stopped')
        self.host.request.assert_called_once_with(dict(op='sit',mapId=64,x=2,y=7))
        self.host.state.assert_called_once_with(1160)

    def test_uncertain_sit_can_reconcile_arrival_without_resending(self):
        self.host.request.return_value=dict(status='unconfirmed')
        self.host.seat_travel_command(self.step)
        self.assertEqual(self.host.request.call_count,1)

    def test_still_seated_is_not_arrival_or_a_second_sit(self):
        self.host.farm_state.side_effect=None
        self.host.farm_state.return_value=dict(ready=True,map=64,player=dict(Sitting=True))
        with patch('playthrough.automation.routing.transport.time.monotonic',side_effect=[0,0,121]):
            with self.assertRaises(router.SessionRefreshRequired):self.host.seat_travel_command(self.step)
        self.assertEqual(self.host.request.call_count,1)

    def test_wrong_arrival_never_continues_route(self):
        self.host.farm_state.side_effect=[dict(ready=True,map=64),dict(ready=True,map=14)]
        with self.assertRaisesRegex(router.RouteError,'unexpected'):self.host.seat_travel_command(self.step)

    def test_rejected_seat_never_waits_or_retries(self):
        self.host.request.return_value=dict(status='rejected')
        with self.assertRaises(router.RouteError):self.host.seat_travel_command(self.step)
        self.assertEqual(self.host.farm_state.call_count,1)

    def test_active_prerequisite_is_checked_before_talk(self):
        step=dict(op='quest-travel',mapId=1160,npc=1,questId=164,requiredActiveQuest=164,choiceText='Enter',arrivalMap=1170)
        router.validate([step])
        self.host.farm_state.side_effect=None
        self.host.farm_state.return_value=dict(quests=dict(Entries=[]))
        with self.assertRaisesRegex(router.RouteError,'active prerequisite'):self.host.quest_travel_command(step)
        self.host.request.assert_not_called()

    def test_active_and_completed_prerequisites_are_not_interchangeable(self):
        step=dict(op='quest-travel',mapId=1160,npc=1,questId=164,requiredActiveQuest=164,choiceText='Enter',arrivalMap=1170)
        model=CostModel(context=dict(completedQuests=[164],activeQuests=[]))
        self.assertEqual(model.step(step,None)[2],'quest prerequisite unmet')
        with self.assertRaises(router.RouteError):router.validate([dict(step,requiredQuest=164)])

    def test_pending_seat_survives_reconnect_without_another_write(self):
        from playthrough.automation.routing.transition_intent import record,reconcile
        record(self.host,self.step,'pending')
        with self.assertRaisesRegex(router.RouteError,'unconfirmed'):
            self.host.seat_travel_command(self.step)
        self.host.request.assert_not_called()
        reconcile(self.host,dict(ready=True,map=1160))
        import json
        self.assertEqual(json.loads(self.host.seat_intent_path.read_text())['status'],'confirmed')

    def test_confirmed_stand_cancels_interrupted_source_bed(self):
        from playthrough.automation.routing.transition_intent import record,reconcile
        import json
        record(self.host,self.step,'pending')
        state=dict(ready=True,map=64,player=dict(X=2,Y=8,Sitting=False))
        self.host.farm_state.side_effect=None
        self.host.farm_state.return_value=state
        reconcile(self.host,state)
        self.host.request.assert_called_once_with(dict(op='stand',mapId=64))
        self.assertEqual(json.loads(self.host.seat_intent_path.read_text())['status'],'interrupted')

    def test_unconfirmed_stand_retains_pending_bed(self):
        from playthrough.automation.routing.transition_intent import record,reconcile
        import json
        record(self.host,self.step,'pending')
        state=dict(ready=True,map=64,player=dict(X=2,Y=8,Sitting=False))
        self.host.farm_state.side_effect=None
        self.host.farm_state.return_value=state
        self.host.request.return_value=dict(status='unconfirmed')
        with self.assertRaisesRegex(router.RouteError,'unconfirmed'):reconcile(self.host,state)
        self.assertEqual(json.loads(self.host.seat_intent_path.read_text())['status'],'pending')

    def test_missing_key_refuses_before_gate_movement(self):
        step=dict(op='walk',mapId=63,x=0,y=3,arrivalMap=64,requiredItemId=2082)
        self.host.state=Mock(return_value=dict(ready=True,map=63,inventory=dict(items=[])))
        with self.assertRaises(router.TravelSupplyError):self.host.route([step])
        self.host.request.assert_not_called()

    def test_known_missing_access_item_excludes_the_route_cost(self):
        step=dict(op='walk',mapId=63,x=0,y=3,arrivalMap=64,requiredItemId=2082)
        self.assertEqual(CostModel(context=dict(tickets={})).step(step,None)[2],'required access item absent')

    def test_published_dream_access_keeps_the_keyed_room_and_bed_together(self):
        import json
        catalog=json.loads((Path(__file__).resolve().parents[1]/'routing/routes/validated-map-links.json').read_text())
        steps=router.plan_journey(63,1170,catalog['links'],catalog['itineraries'])
        router.validate(steps)
        self.assertEqual([(s['mapId'],s['x'],s['y']) for s in steps if s['op']=='seat-travel'],[(64,2,7)])
        self.assertEqual(steps[0]['requiredItemId'],2082)
        self.assertEqual(steps[0]['arrivalMap'],64)
        self.assertEqual(steps[-1]['requiredActiveQuest'],164)
        self.assertTrue(steps[-1]['refreshAfterArrival'])

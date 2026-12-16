"""Map-only routing completes outside the final two-way portal apron."""
import unittest
from types import SimpleNamespace
from unittest.mock import patch
from playthrough.automation.routing.travel import clear_destination_apron,TravelMixin
from playthrough.automation.routing.topology import Metadata,Portal
from playthrough.automation.routing.errors import RouteError

class Host:
    def __init__(self,point=(8,5),outcome='arrived'):
        self.point,self.outcome=point,outcome;self.commands=[];self.reports=[]
    def state(self,mid):
        return dict(ready=True,map=mid,player=dict(X=self.point[0],Y=self.point[1],Sitting=False,Hp=890,MaxHp=890))
    def request(self,command):
        self.commands.append(command)
        if self.outcome=='arrived':self.point=(command['x'],command['y'])
        return dict(status=self.outcome)
    def report(self,row):self.reports.append(row)

def model(metadata=None):
    metadata=metadata or Metadata(10,10,{},[Portal(9,5,0,0,0,15,1,5,0)],False)
    return SimpleNamespace(metadata=lambda mid:(None,None,metadata,'fixture'))

class ArrivalClearanceTests(unittest.TestCase):
    def test_moves_beyond_final_portal_and_confirms(self):
        host=Host();state=clear_destination_apron(host,55,model=model())
        self.assertEqual(host.point,(7,5));self.assertEqual(state['player']['X'],7)
        self.assertEqual(len(host.commands),1)
        self.assertTrue(host.commands[0]['travelOnly']);self.assertFalse(host.commands[0]['useDash'])
        self.assertEqual(host.reports[0]['status'],'route-arrival-cleared')
    def test_clear_position_requires_no_input(self):
        host=Host((5,5));clear_destination_apron(host,55,model=model())
        self.assertEqual(host.commands,[])
    def test_preserves_selected_hunt_health_budget(self):
        host=Host();host.health_floor_map=55;host.health_floor_fraction=.5
        host.local_emergency_policy=dict(emergencyMeleeDefinitions=[838],recoveryMeleeLoadout=[1004,1158])
        clear_destination_apron(host,55,model=model());command=host.commands[0]
        self.assertEqual((command['minFightHp'],command['combatReserveHp']),(446,445))
        self.assertEqual(command['recoveryMeleeLoadout'],[1004,1158])
    def test_unconfirmed_clearance_is_not_replayed(self):
        host=Host(outcome='unconfirmed')
        with self.assertRaises(RouteError):clear_destination_apron(host,55,model=model())
        self.assertEqual(len(host.commands),1);self.assertEqual(host.point,(8,5))
    def test_no_invented_clearance_in_tiny_room(self):
        host=Host((0,1));terrain=Metadata(3,3,{},[Portal(1,1,0,0,0,15,1,5,0)],False)
        with self.assertRaises(RouteError):clear_destination_apron(host,55,model=model(terrain))
        self.assertEqual(host.commands,[])
    def test_map_only_live_route_invokes_clearance(self):
        class RouteHost(TravelMixin):
            process=object();route_context={}
            def state(self,mid):return dict(player=dict(X=1,Y=1),inventory=dict(items=[]),quests=dict(Entries=[]))
            def request(self,command):return dict(status='unconfirmed')
            def active_travel_refusals(self):return {}
            def plan_destination(self,*a,**k):return [dict(op='walk',mapId=15,x=9,y=5,arrivalMap=55)]
            def route(self,steps):self.steps=steps
        host=RouteHost()
        with patch('playthrough.automation.routing.transition_intent.reconcile'), \
                patch('playthrough.automation.routing.travel.clear_destination_apron') as clear:
            host.travel_to(15,55)
        clear.assert_called_once_with(host,55)

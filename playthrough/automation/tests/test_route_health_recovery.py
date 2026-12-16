import unittest
from threading import Event
from unittest.mock import Mock

from playthrough.automation.routing.travel import TravelMixin


class RouteHealthRecoveryTests(unittest.TestCase):
    def test_confirmed_health_stop_replans_same_destination_after_recovery(self):
        route = TravelMixin()
        route.report = Mock()
        route.recover_travel_health = Mock()
        route.state = Mock(side_effect=[
            {"map": 15, "player": {"X": 2, "Y": 3, "Hp": 400, "Sitting": False}},
            {"map": 15, "player": {"X": 4, "Y": 3, "Hp": 700, "Sitting": False}},
        ])
        route.request = Mock(side_effect=[
            {"status": "stopped", "reasonCode": "route-health-reserve"},
            {"status": "arrived"},
        ])
        route.route([dict(op="walk", mapId=15, x=4, y=3, arrivalMap=15)])
        route.recover_travel_health.assert_called_once_with(15)
        self.assertEqual(route.request.call_args_list[0], route.request.call_args_list[1])

    def test_rest_waits_for_healing_and_confirms_stand(self):
        route = TravelMixin()
        route.cancelled = Mock(spec=Event)
        route.cancelled.wait.return_value = False
        pending = dict(controllerActivity="Idle", controllerAction=None, MovePending=False,
                       TransitionPending=False, PosturePending=False, EquipmentPending=False)
        route.farm_state = Mock(side_effect=[
            dict(map=15, ready=True, pending=pending,
                 player=dict(X=2, Y=3, Hp=290, MaxHp=700, Sitting=False)),
            dict(map=15, ready=True, pending=pending,
                 player=dict(X=2, Y=3, Hp=700, MaxHp=700, Sitting=True)),
        ])
        site = {"changes": {"mapId": 15, "x": 2, "y": 3, "safe": True}}
        route.request = Mock(side_effect=[site, {"status": "confirmed"}, site, {"status": "confirmed"}])
        route.recover_travel_health(15)
        self.assertEqual([call.args[0]["op"] for call in route.request.call_args_list],
                         ["observe", "sit", "observe", "stand"])

    def test_finished_escape_restarts_if_rest_is_no_longer_safe(self):
        route = TravelMixin()
        route.cancelled = Mock(spec=Event)
        route.cancelled.wait.return_value = False
        pending = dict(controllerActivity="Idle", controllerAction=None, MovePending=False,
                       TransitionPending=False, PosturePending=False, EquipmentPending=False)
        low = dict(map=15, ready=True, pending=pending,
                   player=dict(X=2, Y=3, Hp=500, MaxHp=700, Sitting=False))
        route.farm_state = Mock(side_effect=[low, low,
            dict(map=15, ready=True, pending=pending,
                 player=dict(X=4, Y=3, Hp=700, MaxHp=700, Sitting=False))])
        unsafe = {"changes": {"mapId":15, "x":2, "y":3, "safe":False}}
        safe = {"changes": {"mapId":15, "x":4, "y":3, "safe":True}}
        route.request = Mock(side_effect=[unsafe,{"status":"recovering"},
                                          unsafe,{"status":"recovering"},safe])
        route.recover_travel_health(15)
        self.assertEqual([call.args[0]["op"] for call in route.request.call_args_list],
                         ["observe","recover","observe","recover","observe"])

    def test_healthy_departure_does_not_require_a_safe_resting_site(self):
        route = TravelMixin()
        route.cancelled = Mock(spec=Event)
        pending = dict(controllerActivity="Idle", controllerAction=None, MovePending=False,
                       TransitionPending=False, PosturePending=False, EquipmentPending=False)
        route.farm_state = Mock(return_value=dict(map=15, ready=True, pending=pending,
            safety=dict(immediateDanger=False),
            player=dict(X=2,Y=3,Hp=700,MaxHp=700,Sitting=False)))
        route.request = Mock()
        route.recover_travel_health(15)
        route.request.assert_not_called()

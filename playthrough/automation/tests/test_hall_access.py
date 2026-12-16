import unittest
from unittest.mock import Mock, patch
from pathlib import Path
from tempfile import TemporaryDirectory
from playthrough.automation.routing.costs import CostModel
from playthrough.automation.routing.hall import DIRECTIONS, cross, follow, open_gate, reach, safe_path, stock_hats, floor, door_order, ready_room
from playthrough.automation.routing.errors import RequestCancelled, RouteError, SafetyRetreat, TravelSupplyError
from playthrough.automation.routing.hall import ClosedHallGate, DoorTransitionUnconfirmed, MissingSwitchHats, wait_for_gate

class HallAccessTests(unittest.TestCase):
    def test_live_blocker_on_upper_hall_route_gets_a_detour(self):
        terrain = CostModel().metadata(666)[2]
        start, goal = (43, 55), (16, 30)
        blocked = safe_path(terrain, start, goal)[0][0]
        steps = safe_path(terrain, start, goal, occupied={blocked})
        self.assertEqual(steps[-1][0], goal)
        self.assertNotEqual(steps[0][0], blocked)
        previous = start
        for tile, direction, dash in steps:
            dx, dy = DIRECTIONS[direction]
            self.assertNotEqual((previous[0] + dx, previous[1] + dy), blocked)
            self.assertNotEqual(tile, blocked)
            previous = tile

    def test_banshee_resume_from_inner_hall_descends_without_restock_trip(self):
        host = Mock(route_only=False)
        state = dict(ready=True, map=667, player=dict(X=11, Y=80, Hp=849, MaxHp=920))
        host.farm_state.return_value = state
        host.request.side_effect = [dict(status='received'), dict(changes=dict(questIds=[44]))]
        crossings = iter([(667, (8,104), 666, (40,2)), (666, (42,57), 666, (42,61)),
                          (666, (33,65), 666, (27,64))])

        def descend(host, mid, door, terrain):
            expected_mid, expected_door, arrival, coords = next(crossings)
            self.assertEqual((mid, door), (expected_mid, expected_door))
            state['map'] = arrival
            state['player'].update(X=coords[0], Y=coords[1])
            return state

        with patch('playthrough.automation.routing.hall.cross', side_effect=descend), patch(
                'playthrough.automation.routing.hall.floor') as walk:
            follow(host, dict(monsterDefinitionId=886, combatPotionStock=1000,
                              combatPosition=dict(x=28,y=58)))
        self.assertIsNone(next(crossings, None))
        self.assertEqual(walk.call_args.args[1:3], (666, (28,58)))
        host.travel_to.assert_not_called()

    def test_leave_hall_replans_after_each_shuffled_door(self):
        from playthrough.automation.routing.hall import leave_hall
        def scene(mid, x, y):
            return dict(ready=True, map=mid, player=dict(X=x, Y=y))
        host = Mock()
        host.farm_state.side_effect = [
            scene(666,25,98), scene(666,17,97), scene(665,3,27),
            scene(665,13,87), scene(663,2,17),
        ]
        with patch('playthrough.automation.routing.hall.cross') as cross_door:
            self.assertEqual(leave_hall(host,680),663)
        self.assertEqual([call.args[2] for call in cross_door.call_args_list],
                         [(12,78),(27,63),(3,47),(2,87)])

    def test_both_hunt_positions_are_reachable_without_stepping_on_spikes(self):
        terrain=CostModel().metadata(666)[2]
        for goal in ((16,30),(10,2)):
            previous=(43,57)
            steps=safe_path(terrain,previous,goal)
            self.assertEqual(steps[-1][0],goal)
            self.assertTrue(any(dash for _,_,dash in steps))
            for tile,direction,dash in steps:
                dx,dy=DIRECTIONS[direction]
                stride=2 if dash else 1
                self.assertEqual(tile,(previous[0]+stride*dx,previous[1]+stride*dy))
                self.assertNotIn(tile,terrain.trap_tiles)
                if dash:
                    self.assertIn((previous[0]+dx,previous[1]+dy),terrain.trap_tiles)
                previous=tile

    def test_shuffled_door_spike_room_has_a_bounded_escape(self):
        terrain = CostModel().metadata(665)[2]
        with self.assertRaises(RouteError):
            safe_path(terrain, (49, 46), (44, 43))
        steps = safe_path(terrain, (49, 46), (44, 43), spike_room=True)
        self.assertEqual(steps[-1][0], (44, 43))
        self.assertLessEqual(len(steps), 5)

    def test_closed_gate_stops_before_spending_without_consent(self):
        host = Mock(use_hall_hats=False)
        host.request.return_value = {"status": "observed", "changes": {"openPortals": []}}
        host.state.return_value = {"inventory": {"items": []}, "nearby": {"items": []}}
        with TemporaryDirectory() as temp, patch(
            "playthrough.automation.routing.hall.OFFERING_RECEIPT", Path(temp) / "receipt.json"
        ), patch("playthrough.automation.routing.hall.floor"):
            with self.assertRaises(TravelSupplyError):
                open_gate(host, None)
        self.assertEqual([call.args[0]["op"] for call in host.request.call_args_list], ["observe"])

    def test_already_open_gate_needs_no_offering(self):
        host = Mock()
        host.request.return_value = {"status": "observed", "changes": {"openPortals": [{"X": 51, "Y": 3}]}}
        open_gate(host, None)
        host.state.assert_not_called()

    def test_shuffled_room_outcomes_select_the_next_leg_for_either_hunt(self):
        # These arrivals were recorded on separate live runs, including a Hall
        # door that sent the player back into storage instead of upstairs.
        passages = [
            (665, (12, 87), (665, 4, 47)),
            (665, (14, 2), (665, 49, 46)),
            (665, (43, 43), (665, 3, 27)),
            (665, (2, 16), (665, 43, 12)),
            (665, (51, 3), (666, 24, 103)),
            (666, (12, 68), (665, 3, 27)),
            (665, (2, 14), (665, 43, 12)),
            (665, (51, 3), (666, 24, 103)),
            (666, (17, 78), (666, 36, 65)),
            (666, (42, 60), (666, 43, 55)),
        ]
        for monster, goal in [(886, (16, 30)), (888, (10, 2))]:
            with self.subTest(monster=monster):
                state = dict(ready=True, map=665, player=dict(X=3, Y=87, Hp=890, MaxHp=890))
                host = Mock()
                host.farm_state.return_value = state
                host.request.side_effect = [dict(status="received"), dict(changes=dict(questIds=[44]))]
                doors = iter(passages)

                def crossing(host, mid, door, terrain):
                    source, warp, (arrival, x, y) = next(doors)
                    self.assertEqual((mid, door), (source, warp))
                    state.update(map=arrival)
                    state["player"].update(X=x, Y=y)
                    return state

                with patch("playthrough.automation.routing.hall.cross", side_effect=crossing), patch(
                    "playthrough.automation.routing.hall.open_gate"
                ) as gate, patch("playthrough.automation.routing.hall.floor") as final_walk:
                    follow(host, dict(monsterDefinitionId=monster, combatPosition=dict(x=goal[0], y=goal[1])))
                self.assertIsNone(next(doors, None))
                gate.assert_not_called()  # Both ordinary gate crossings succeeded.
                self.assertEqual(final_walk.call_args.args[1:3], (666, goal))

    def test_recovery_keeps_the_door_search_position(self):
        host = Mock()
        host.farm_state.return_value = {"ready": True, "map": 665}
        attempts = []
        def interrupted_trip(host, profile, turns):
            attempts.append(turns[665])
            if len(attempts) == 1:
                turns[665] += 1
                raise SafetyRetreat("Recover after first crossing")
        with patch("playthrough.automation.routing.hall.follow", side_effect=interrupted_trip):
            reach(host, {})
        self.assertEqual(attempts, [0, 1])
        host.recover_travel_health.assert_called_once_with(665, full=True)

    def test_retreat_displacement_is_not_a_shuffled_door_arrival(self):
        host = Mock()
        host.state.return_value = dict(player=dict(X=14, Y=3))
        host.request.return_value = dict(status="arrived")
        host.farm_state.return_value = dict(ready=True, map=665, player=dict(X=4, Y=19))
        terrain = CostModel().metadata(665)[2]
        with patch("playthrough.automation.routing.hall.floor"), patch(
                "playthrough.automation.routing.hall.monotonic", side_effect=[0, 5]):
            with self.assertRaisesRegex(RouteError, "did not confirm a transition"):
                cross(host, 665, (14, 2), terrain)
        host.request.return_value = dict(status="stopped", reasonCode="map-changed")
        with patch("playthrough.automation.routing.hall.floor"):
            self.assertEqual(cross(host, 665, (14, 2), terrain), host.farm_state.return_value)

    def test_stale_step_after_escape_returns_to_health_recovery(self):
        host = Mock()
        def at(x, y):
            return dict(map=665, player=dict(X=x,Y=y))
        host.state.side_effect = [at(3,27), at(9,41)]
        host.request.return_value = dict(status='blocked', reasonCode='route-unreachable')
        with self.assertRaises(SafetyRetreat):
            floor(host,665,(3,26),CostModel().metadata(665)[2])
        self.assertEqual(host.request.call_count,1)

    def test_hat_purchase_uses_the_current_offer_identity(self):
        host = Mock()
        def bag(hats,cash):
            return dict(inventory=dict(items=[dict(id=1757,Amount=hats),dict(id=1,Amount=cash)]),
                        nearby=dict(npcs=[dict(DefinitionId=873,Id=4)]),
                        shop=dict(purchases=[dict(ItemId=1757,BuyPrice=1800,key='fresh-offer')]))
        host.state.side_effect = [bag(1,2000),bag(1,2000),bag(1,2000),bag(2,200)]
        host.request.side_effect = [dict(changes=dict(shop=dict(Name='Clown&Chicken',
                                         Items=[dict(ItemId=1757,BuyPrice=1800)]))),
                                    dict(status='confirmed'),{}]
        with TemporaryDirectory() as tmp, patch("playthrough.automation.routing.hall.OFFERING_RECEIPT",
                                              Path(tmp)/'offering.json'):
            stock_hats(host)
        self.assertEqual(host.request.call_args_list[1].args[0]['key'],'fresh-offer')

    def test_recent_door_outcomes_guide_next_run_until_shuffle(self):
        now = 10000
        doors = [(14,2), (2,16), (2,14)]
        history = {'665/14/2': dict(at=now-1, forward=False),
                   '665/2/14': dict(at=now-2, forward=True)}
        self.assertEqual(door_order(665, doors, history, now), [(2,14), (2,16), (14,2)])
        self.assertEqual(door_order(665, doors, history, now+1800), doors)

    def test_room_loading_after_crossing_waits_for_server(self):
        host = Mock()
        expected = dict(ready=True, map=665, player=dict(X=3,Y=27))
        host.farm_state.side_effect = [dict(ready=False, player=None), expected]
        host.cancelled.wait.return_value = False
        self.assertEqual(ready_room(host), expected)
        host.request.assert_not_called()

    def test_short_of_hats_waits_for_fresh_stock_without_retrying_actions(self):
        host = Mock()
        host.cancelled.wait.return_value = False
        host.request.return_value = dict(status='observed', changes=dict(openPortals=[]))

        def bag(hats):
            return dict(ready=True, map=665, player=dict(X=49, Y=4, Hp=910, MaxHp=910),
                        inventory=dict(items=[dict(id=1757, Amount=hats)] if hats else []),
                        nearby=dict(items=[]))

        host.farm_state.side_effect = [bag(0), bag(2)]
        wait_for_gate(host, MissingSwitchHats(2, 0))

        self.assertEqual(host.farm_state.call_count, 2)
        self.assertEqual([call.args[0]['op'] for call in host.request.call_args_list],
                         ['observe', 'observe'])
        self.assertEqual([call.args[0]['status'] for call in host.report.call_args_list],
                         ['hall-gate-waiting', 'hall-gate-wait-ended'])

    def test_wait_accepts_a_gate_opened_without_offerings_and_can_be_stopped(self):
        host = Mock()
        host.cancelled.wait.return_value = False
        host.farm_state.return_value = dict(ready=True, map=665,
                                            player=dict(X=49, Y=4, Hp=910, MaxHp=910))
        host.request.return_value = dict(status='observed', changes=dict(openPortals=[dict(X=51, Y=3)]))
        wait_for_gate(host, ClosedHallGate('Gate closed.'))
        self.assertEqual(host.request.call_count, 1)

        host.cancelled.wait.return_value = True
        host.request.reset_mock()
        with self.assertRaises(RequestCancelled):
            wait_for_gate(host, ClosedHallGate('Gate closed.'))
        host.request.assert_not_called()
        self.assertEqual(host.report.call_args.args[0]['status'], 'hall-gate-wait-ended')

    def test_farmer_keeps_the_route_when_the_gate_is_missing_hats(self):
        host = Mock(buy_hall_hats=False, wait_for_hall_gate=True)
        storage = dict(ready=True, map=665, player=dict(X=49, Y=4, Hp=910, MaxHp=910))
        hall = dict(ready=True, map=666, player=dict(X=10, Y=2, Hp=910, MaxHp=910))
        host.farm_state.side_effect = [storage, storage, storage, storage, storage, hall]
        host.request.side_effect = [dict(status='received'), dict(changes=dict(questIds=[44]))]
        blocker = MissingSwitchHats(2, 0)
        with patch('playthrough.automation.routing.hall.cross',
                   side_effect=[DoorTransitionUnconfirmed(), hall]), patch(
                   'playthrough.automation.routing.hall.open_gate', side_effect=blocker), patch(
                   'playthrough.automation.routing.hall.wait_for_gate') as wait_gate, patch(
                   'playthrough.automation.routing.hall.stock_hats') as purchase, patch(
                   'playthrough.automation.routing.hall.floor'):
            follow(host, dict(monsterDefinitionId=888, combatPosition=dict(x=10, y=2)))
        wait_gate.assert_called_once_with(host, blocker)
        purchase.assert_not_called()
        self.assertEqual(host.report.call_args.args[0]['status'], 'hunt-area-arrived')

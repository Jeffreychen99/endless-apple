"""Pure health arithmetic, geometry and complete-cycle scoring."""
import unittest
from pathlib import Path


from playthrough.automation.gathering import mining_policy as policy


class OrePlanningTests(unittest.TestCase):
    def test_entry_uses_quarter_reserve_and_next_observed_hit(self):
        player=dict(MaxHp=430)
        self.assertEqual(policy.entry_hp(player,99),208)
        self.assertEqual(policy.entry_hp(player,54),163)
        self.assertEqual(policy.entry_hp(player),131)

    def test_single_hit_too_large_for_reserve_is_not_clamped(self):
        self.assertIsNone(policy.entry_hp(dict(MaxHp=430),330))
        self.assertEqual(policy.entry_hp(dict(MaxHp=430),180),289)

    def test_changed_geometry_stops_before_a_harvest(self):
        with self.assertRaises(policy.router.RouteError):
            policy.validate_resource(dict(Id=2,X=48,Y=8,Type=3))

    def test_actual_route_length_and_risk_outweigh_straight_line_distance(self):
        state=dict(player=dict(X=50,Y=8))
        risky=dict(x=50,y=8,steps=10,routeRisk=200,exposure=0)
        safer=dict(x=54,y=28,steps=30,routeRisk=0,exposure=0)
        self.assertGreater(policy.score_approach(state,risky,{}),policy.score_approach(state,safer,{}))

    def test_complete_cycle_cost_includes_failed_trips_and_recovery(self):
        state=dict(player=dict(X=50,Y=8));a=dict(x=50,y=8)
        self.assertGreater(policy.score_approach(state,a,dict(attempts=3,ore=1,seconds=500)),
                           policy.score_approach(state,a,dict(attempts=2,ore=2,seconds=40)))

    def test_quick_zero_yield_failure_is_not_rewarded_over_an_untested_route(self):
        state=dict(player=dict(X=50,Y=8));a=dict(x=50,y=8)
        self.assertGreater(policy.score_approach(state,a,dict(attempts=1,ore=0,seconds=10)),
                           policy.score_approach(state,a,{}))
        self.assertLess(policy.score_approach(state,a,dict(attempts=1,ore=1,seconds=10)),
                        policy.score_approach(state,a,{}))

    def test_server_known_exposure_is_counted_beyond_the_nearby_list(self):
        state=dict(player=dict(X=50,Y=8),nearby=dict(npcs=[]))
        self.assertGreater(policy.score_approach(state,dict(x=50,y=8,exposure=6),{}),
                           policy.score_approach(state,dict(x=48,y=8,exposure=0),{}))

    def test_missing_inventory_is_not_zero_ore(self):
        with self.assertRaises(policy.router.RouteError):policy.count({})

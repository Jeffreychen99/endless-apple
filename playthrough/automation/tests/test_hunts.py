from playthrough.automation.common.locations import LocationSelector
from pathlib import Path
import unittest
import time

from playthrough.automation.farming import hunts
from playthrough.automation.farming import hunt_manager as manager_module


def profile(mid, rate=100):
    return dict(
        mapId=mid,
        monsterDefinitionId=12,
        build={"hp": 100},
        benchmark={"seconds": 60, "expGained": rate},
    )


class Tests(unittest.TestCase):
    def test_sustained_competition_and_scarcity_are_both_required(self):
        now = [0]
        c = hunts.Competition(clock=lambda: now[0])
        for t in range(0, 90, 10):
            now[0] = t
            self.assertFalse(c.observe("a", dict(alive=8, competitors=5), True))
        now[0] = 90
        self.assertTrue(c.observe("a", dict(alive=2, competitors=5), True))
        self.assertEqual(c.saved["a"]["peak"], 8)
        now[0] = 100
        self.assertFalse(c.observe("a", dict(alive=2, competitors=4), True))
        now[0] = 110
        self.assertFalse(c.observe("a", dict(alive=2, competitors=5), True))

    def test_available_targets_and_sparse_observations_do_not_trigger(self):
        now = [0]
        c = hunts.Competition(clock=lambda: now[0])
        for t in range(0, 200, 10):
            now[0] = t
            self.assertFalse(c.observe("a", dict(alive=4, competitors=8), False))
        now[0] = 300
        self.assertFalse(c.observe("a", dict(alive=4, competitors=8), True))

    def test_ranking_cooldowns_and_unreachable_hunts(self):
        now = [0]
        c = hunts.Competition(clock=lambda: now[0])
        a, b, d = profile(1), profile(2, 200), profile(3, 180)

        def route(start, end):
            if end == 4:
                raise ValueError("No route")
            return [{}] * (10 if end == 2 else 1)

        self.assertEqual(
            [p["mapId"] for p in c.alternatives(a, [a, b, d, profile(4, 500)], route)],
            [3, 2],
        )
        c.departed(hunts.key(d))
        self.assertEqual([p["mapId"] for p in c.alternatives(a, [b, d], route)], [2])
        c.departed(hunts.key(b))
        self.assertEqual(c.alternatives(a, [b, d], route), [])
        now[0] = 601
        self.assertEqual(len(c.alternatives(a, [b, d], route)), 2)

    def test_peak_survives_visits_and_increased_population_updates_it(self):
        c = hunts.Competition({"a": {"peak": 8, "cooldownUntil": 0}})
        c.observe("a", dict(alive=1, competitors=1), True)
        c.reset()
        self.assertEqual(c.saved["a"]["peak"], 8)
        c.observe("a", dict(alive=10, competitors=1), True)
        self.assertEqual(c.saved["a"]["peak"], 10)

    def test_switch_confirms_travel_before_changing_profile_and_resets_target_state(
        self,
    ):
        self.check_switch(False)

    def test_failed_travel_does_not_replace_profile_or_replay(self):
        self.check_switch(True)

    def check_switch(self, fail):
        import copy
        from unittest.mock import patch
        from playthrough.automation.tests.test_farm import f, profile as fixture, Host

        p = fixture()
        destination = copy.deepcopy(p)
        destination["mapId"] = 51
        h = Host()
        sent = []
        original = h.request

        def request(c, **kw):
            if c.get("section") == "competition":
                return dict(
                    status="observed", changes=dict(mapId=50, alive=8, competitors=5)
                )
            return original(c, **kw)

        h.request = request

        def travel(start, end):
            sent.append((start, end))
            if fail:
                raise f.Error("Uncertain travel")
            h.s["map"] = end

        h.travel_to = travel
        farmer = f.Farmer(h, p, 1000)
        farmer.blocked_targets = {5: 999}
        farmer.skipped_drops = {(1, 2, 3): 999}
        m = object.__new__(f.HuntManager)
        m.location_selector = LocationSelector()
        m.path = Path("/synthetic")
        m.profiles = [destination]
        m.clock = time.monotonic
        m.live_builds = {}
        m.trials = {}
        m.last_tick = time.monotonic()
        m.last_check = m.clock() - 10  # Do not assume a particular monotonic-clock epoch.
        m.switches = 0
        m.competition = hunts.Competition()
        farmer.hunt_manager = m
        with patch.object(m.competition, "observe", return_value=True), patch.object(
            manager_module, "save"
        ), patch.object(manager_module, "maps_match"), patch.object(
            f.route, "destination_route", return_value=[{}]
        ), patch.object(
            f.route, "emit"
        ):
            selected = m.consider(farmer, None)
            self.assertEqual(p["mapId"], 50)
            if fail:
                from playthrough.automation.farming.relocation import RelocationPlan

                farmer.flow.relocator.schedule(RelocationPlan("competition", selected))
                farmer.flow.relocator.step(h.s)
                self.assertEqual(p["mapId"], 50)
            else:
                from playthrough.automation.farming.relocation import RelocationPlan

                farmer.flow.relocator.schedule(RelocationPlan("competition", selected))
                farmer.flow.relocator.step(h.s)
                self.assertEqual(p["mapId"], 51)
                self.assertEqual(farmer.blocked_targets, {})
                self.assertEqual(farmer.skipped_drops, {})
                self.assertEqual(m.switches, 1)
            self.assertEqual(sent, [(50, 51)])

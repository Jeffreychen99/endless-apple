"""Regression checks for observation reuse and shared hunt-selection policy."""

import time
import unittest
from unittest.mock import patch

from playthrough.automation.tests.test_farm import f, Host, profile
from playthrough.automation.farming import hunt_manager
from playthrough.automation.farming import hunts


class LootObservationTests(unittest.TestCase):
    def collect(self, *, distant=False, arrival_change=None):
        host = Host()
        host.s.update(issues={}, pending={})
        drop = dict(Id=9, X=5 if distant else 2, Y=3, Amount=1)
        if not distant:
            drop.update(Amount=8, ItemId=665)
        host.s["nearby"]["items"] = [drop]
        original = host.request

        def request(command, **kwargs):
            result = original(command, **kwargs)
            if command["op"] == "walk":
                host.s["player"].update(X=command["x"], Y=command["y"])
                result = dict(status="arrived")
                if arrival_change:
                    arrival_change(host.s)
            if command["op"] == "pickup":
                result["detail"] = "Picked up 5x Airguard Feathers"
            return result

        host.request = request
        farmer = f.Farmer(host, profile(), 100)
        with patch.object(farmer, "raw_state", wraps=farmer.raw_state) as observe:
            farmer.loot()
        pickups = [command for command in host.sent if command["op"] == "pickup"]
        return farmer, observe.call_count, pickups

    def test_adjacent_pickup_uses_one_snapshot_then_checks_remaining_items(self):
        farmer, observations, pickups = self.collect()
        self.assertEqual(farmer.pickups, 1)
        self.assertEqual(len(pickups), 1)
        self.assertEqual(farmer.summary()["collectedMaterials"], [
            dict(itemId=665, name="Airguard Feathers", collected=5),
        ])
        self.assertEqual(observations, 2)  # Pre-pickup, then post-pickup empty ground.

    def test_distant_pickup_uses_verified_walk_arrival(self):
        farmer, observations, pickups = self.collect(distant=True)
        self.assertEqual(farmer.pickups, 1)
        self.assertEqual(len(pickups), 1)
        self.assertEqual(observations, 3)  # Selection reused for walk; fresh arrival and empty ground.

    def test_threat_appearing_during_walk_prevents_pickup(self):
        def threat(snapshot):
            snapshot["nearby"]["npcs"] = [dict(aggressive=True, dead=False)]

        farmer, _, pickups = self.collect(distant=True, arrival_change=threat)
        self.assertEqual(farmer.pickups, 0)
        self.assertEqual(pickups, [])

    def test_drop_disappearing_during_walk_is_not_picked_up(self):
        def disappear(snapshot):
            snapshot["nearby"]["items"] = []

        farmer, _, pickups = self.collect(distant=True, arrival_change=disappear)
        self.assertEqual(farmer.pickups, 0)
        self.assertEqual(pickups, [])


class HuntRankingTests(unittest.TestCase):
    def manager(self, *profiles):
        manager = f.HuntManager.__new__(f.HuntManager)
        manager.profiles = list(profiles)
        manager.live_builds = {}
        manager.competition = hunts.Competition()
        return manager

    def test_shared_ranking_is_stable_and_returns_a_copy(self):
        earlier, later = profile(), profile()
        earlier["mapId"], later["mapId"] = 51, 52
        selected = hunts.best_hunt([
            (10, hunts.key(later), later), (10, hunts.key(earlier), earlier)
        ])
        self.assertEqual(selected, earlier)
        self.assertIsNot(selected, earlier)
        self.assertIsNone(hunts.best_hunt([]))

    def test_empty_route_is_valid_and_eligibility_is_rechecked(self):
        candidate = profile()
        with patch.object(hunt_manager, "maps_match") as maps, patch.object(
            f.route, "destination_route", return_value=[]
        ):
            self.assertEqual(self.manager().validated_route(candidate, 50), [])
            candidate["expiresAt"] = 0
            self.assertIsNone(self.manager().validated_route(candidate, 50))
        self.assertEqual(maps.call_count, 1)

    def test_start_prefers_uncool_hunt_but_falls_back_when_all_cooling(self):
        current, better = profile(), profile()
        better["mapId"] = 51
        better["benchmark"]["expGained"] = 100
        manager = self.manager(current, better)
        now = time.time()
        with patch.object(hunt_manager, "maps_match"), patch.object(
            f.route, "destination_route", return_value=[]
        ), patch.object(hunt_manager.time, "time", return_value=now):
            manager.competition.saved[hunts.key(better)] = dict(cooldownUntil=now + 100)
            self.assertEqual(manager.select_start(current, 50), current)
            manager.competition.saved[hunts.key(current)] = dict(cooldownUntil=now + 100)
            self.assertEqual(manager.select_start(current, 50), better)

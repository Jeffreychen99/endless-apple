"""Refactor regressions: preserve evidence and fresh command policy."""

import copy
from pathlib import Path
import unittest
from unittest.mock import Mock, patch

from playthrough.automation.tests.test_farm import f, Host, profile
from playthrough.automation.farming import hunt_manager
from playthrough.automation.farming import profiles
from playthrough.automation.farming import hunts


class Tests(unittest.TestCase):
    def manager(self):
        manager = object.__new__(f.HuntManager)
        manager.live_builds = {}
        manager.trials = {}
        return manager

    def test_unchanged_observations_do_not_rehash_trial_evidence(self):
        p = profile()
        manager = self.manager()
        with patch.object(hunt_manager, "hunt_digest", wraps=hunt_manager.hunt_digest) as digest:
            for _ in range(100):
                manager.set_build(p, copy.deepcopy(p["build"]))
                manager.trial(p)
            self.assertEqual(digest.call_count, 1)
            build = copy.deepcopy(p["build"])
            build["maxHp"] += 10
            manager.set_build(p, build)
            manager.trial(p)
            self.assertEqual(digest.call_count, 2)

    def test_mutating_source_build_cannot_relabel_previous_measurements(self):
        p = profile()
        manager = self.manager()
        build = copy.deepcopy(p["build"])
        manager.set_build(p, build)
        old = manager.trial(p)
        old["kills"] = 3
        build["maxHp"] += 10
        new = manager.trial(p)
        self.assertIsNot(old, new)
        self.assertEqual(old["build"]["maxHp"], p["build"]["maxHp"])
        self.assertEqual(new["kills"], 0)
        manager.set_build(p, copy.deepcopy(p["build"]))
        self.assertIs(manager.trial(p), old)
        self.assertEqual(old["kills"], 3)

    def test_trial_cache_does_not_mix_hunts(self):
        p = profile()
        other = dict(p, mapId=51)
        manager = self.manager()
        first = manager.trial(p)
        second = manager.trial(other)
        self.assertIsNot(first, second)
        self.assertEqual((first["mapId"], second["mapId"]), (50, 51))

    def test_state_computes_build_signature_once(self):
        farmer = f.Farmer(Host(), profile(), 60)
        with patch.object(profiles, "signature", wraps=profiles.signature) as signature:
            farmer.state()
            self.assertEqual(signature.call_count, 1)

    def test_busy_command_uses_fresh_health_limits_before_each_dispatch(self):
        p = profile()
        p["healthPolicy"] = {"fixture": True}
        host = Host()
        # Avoid constructing health limits from the deliberately minimal policy.
        with patch.object(f, "health_limits", create=True):
            pass
        from unittest.mock import Mock, patch as mock_patch
        with mock_patch("playthrough.automation.farming.farmer.health_limits", return_value=dict(start=25, resume=50, reserve=10)):
            farmer = f.Farmer(host, p, 60)
        farmer.state = lambda: {"pending": {}}
        farmer.health_limits = Mock(side_effect=[dict(start=25, reserve=10), dict(start=40, reserve=15)])
        host.cancelled.wait = lambda seconds: None
        sent = []
        def request(command):
            sent.append(dict(command))
            return {"status": "busy" if len(sent) == 1 else "confirmed"}
        host.request = request
        farmer.action("fight", target=7)
        self.assertEqual([(c["minFightHp"], c["combatReserveHp"]) for c in sent], [(25,10),(40,15)])

    def test_permanent_busy_state_refreshes_without_action_replay(self):
        from unittest.mock import Mock
        from playthrough.automation.farming.outcomes import SessionRefreshNeeded
        farmer = f.Farmer(Host(), profile(), 1000, clock=lambda: 100)
        farmer.clock = lambda: 100
        def settled_observation():
            farmer.clock = lambda: 251
            return {"pending": {"MovePending": True}}
        farmer.state = settled_observation
        farmer.host.cancelled.wait = lambda seconds: None
        farmer.host.request = Mock(return_value={"status": "busy"})
        with self.assertRaises(SessionRefreshNeeded):
            farmer.action("walk", x=5, y=6)
        self.assertEqual(farmer.host.request.call_count, 1)

    def test_competition_persists_only_when_saved_values_change(self):
        p = profile()
        farmer = f.Farmer(Host(), p, 1000, clock=lambda: 100)
        manager = self.manager()
        manager.clock = lambda: 100
        manager.last_check = 0
        manager.competition = hunts.Competition(clock=lambda: 100)
        manager.path = Path("/synthetic")
        farmer.host.request = lambda command: dict(status="observed", changes=dict(mapId=50, alive=3, competitors=0))
        with patch.object(hunt_manager, "save") as save:
            manager.consider(farmer, None)
            self.assertEqual(save.call_count, 1)
            manager.last_check = 0
            manager.consider(farmer, None)
            self.assertEqual(save.call_count, 1)
            farmer.host.request = lambda command: dict(status="observed", changes=dict(mapId=50, alive=4, competitors=0))
            manager.last_check = 0
            manager.consider(farmer, None)
            self.assertEqual(save.call_count, 2)

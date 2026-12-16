"""Finite recovery decisions when observed damage no longer fits a hunt policy."""

import copy
import time
import unittest
from unittest.mock import patch

from playthrough.automation.tests.test_farm import f, Host, profile, state
from playthrough.automation.farming.flow import FarmState
from playthrough.automation.farming.outcomes import HealthBudgetExceeded
from playthrough.automation.farming import hunt_manager


def calibrated(map_id=50, monster=12):
    result = profile()
    result.update(mapId=map_id, monsterDefinitionId=monster)
    result["healthPolicy"] = dict(
        startPercent=25, resumePercent=50, reserveHp=14,
        measuredLossHp=7, sampleKills=3, evidence="synthetic",
    )
    return result


class Tests(unittest.TestCase):
    def manager(self, *candidates):
        manager = f.HuntManager.__new__(f.HuntManager)
        manager.clock = time.monotonic
        manager.last_tick = manager.clock()
        manager.profiles = list(candidates)
        manager.competition = f.hunts.Competition({})
        manager.trials = {}
        manager.live_builds = {}
        return manager

    def farmer(self, manager=None, hp=100, loss=30):
        host = Host()
        host.s["player"]["Hp"] = hp
        farmer = f.Farmer(host, calibrated(), 60)
        farmer.observed_fight_loss = loss
        farmer.hunt_manager = manager
        farmer.flow.current = FarmState.CHECK
        farmer.target = lambda: dict(Id=7, DefinitionId=12)
        return farmer

    def routes(self, start, destination):
        return ["synthetic"] * (destination - start)

    def test_selects_eligible_reachable_profile_without_mutating_evidence(self):
        incumbent, near, far = calibrated(), calibrated(51, 13), calibrated(60, 14)
        far["benchmark"].update(kills=11)
        manager = self.manager(incumbent, far, near)
        farmer = self.farmer(manager)
        evidence = copy.deepcopy(manager.profiles)
        with patch.object(hunt_manager, "maps_match"), patch.object(
            hunt_manager.route, "destination_route", side_effect=self.routes
        ):
            selected = manager.after_health_budget(farmer, farmer.host.s)
        self.assertEqual(selected, near)
        self.assertIsNot(selected, near)
        self.assertEqual(manager.profiles, evidence)
        self.assertEqual(manager.trials, {})
        self.assertEqual(farmer.observed_fight_loss, 30)
        self.assertEqual(farmer.health_limits()["reserve"], 60)

    def test_rejects_invalid_build_expired_unreachable_and_cooling_hunts(self):
        for why in ("build", "expired", "route", "cooldown", "map-hash"):
            with self.subTest(why=why):
                candidate = calibrated(51, 13)
                manager = self.manager(candidate)
                farmer = self.farmer(manager)
                if why == "build":
                    candidate["build"]["equipment"][0]["id"] = 999
                if why == "expired":
                    candidate["expiresAt"] = time.time() - 1
                if why == "cooldown":
                    manager.competition.saved[f.hunts.key(candidate)] = dict(cooldownUntil=time.time() + 60)
                with patch.object(
                    hunt_manager, "maps_match",
                    side_effect=f.Error("Synthetic invalid map") if why == "map-hash" else None,
                ), patch.object(
                    hunt_manager.route, "destination_route",
                    side_effect=f.Error("Synthetic unavailable route") if why == "route" else None,
                ):
                    self.assertIsNone(manager.after_health_budget(farmer, farmer.host.s))

    def test_candidate_keeps_its_own_observed_damage_budget(self):
        candidate = calibrated(51, 13)
        manager = self.manager(candidate)
        farmer = self.farmer(manager)
        identity = f.hunts.key(candidate) + ":" + f.hunt_digest(f.signature(farmer.host.s))
        manager.trials[identity] = dict(
            liveMaxDamageHp=30,
            fightMeasurements={"13": dict(maxDamageHp=30)},
        )
        original = copy.deepcopy(manager.trials)
        with patch.object(hunt_manager, "maps_match"), patch.object(
            hunt_manager.route, "destination_route", return_value=[]
        ):
            self.assertIsNone(manager.after_health_budget(farmer, farmer.host.s))
        self.assertEqual(manager.trials, original)

    def test_recovers_fully_before_relocation_and_retains_current_reserve(self):
        candidate = calibrated(51, 13)
        manager = self.manager(candidate)
        farmer = self.farmer(manager, hp=40)
        farmer.host.cancelled.wait = lambda _: farmer.host.s["player"].update(Hp=100)
        original = copy.deepcopy(farmer.profile)
        with patch.object(hunt_manager, "maps_match"), patch.object(
            hunt_manager.route, "destination_route", return_value=["synthetic"]
        ), patch.object(hunt_manager.route, "emit") as emitted:
            farmer.flow.tick()
        self.assertEqual(farmer.flow.current, FarmState.ACT)
        self.assertEqual(farmer.flow.relocator.plan.reason, "health-budget")
        self.assertEqual(farmer.flow.relocator.plan.profile, candidate)
        self.assertEqual(farmer.host.s["player"]["Hp"], 100)
        self.assertEqual([c["op"] for c in farmer.host.sent if c["op"] != "observe"], ["sit"])
        self.assertEqual(farmer.profile, original)
        self.assertEqual(farmer.observed_fight_loss, 30)
        self.assertEqual(farmer.health_limits()["reserve"], 60)
        self.assertEqual(emitted.call_args.args[0]["reserveHp"], 60)

    def test_no_alternative_is_an_explicit_stop_not_a_wait_loop(self):
        for manager in (None, self.manager()):
            farmer = self.farmer(manager)
            farmer.host.cancelled.wait = lambda _: self.fail("No indefinite recovery wait")
            with self.assertRaisesRegex(HealthBudgetExceeded, "No validated.*alternative"):
                farmer.flow.tick()
            self.assertFalse(any(c["op"] != "observe" for c in farmer.host.sent))
            self.assertEqual(farmer.observed_fight_loss, 30)

    def test_reserve_at_maximum_cannot_authorize_travel_even_to_an_alternative(self):
        farmer = self.farmer(self.manager(calibrated(51, 13)), loss=50)
        with patch.object(farmer.hunt_manager, "after_health_budget") as choose:
            with self.assertRaisesRegex(HealthBudgetExceeded, "no safe travel budget"):
                farmer.flow.tick()
        choose.assert_not_called()
        self.assertFalse(any(c["op"] != "observe" for c in farmer.host.sent))
        self.assertEqual(farmer.health_limits()["reserve"], 100)

    def test_forced_recovery_cannot_bypass_the_incompatible_budget(self):
        farmer = self.farmer(self.manager())
        farmer.flow.force_recovery = True
        with self.assertRaises(HealthBudgetExceeded):
            farmer.flow.tick()
        with self.assertRaises(HealthBudgetExceeded):
            farmer.recover(farmer.host.s)

    def test_ordinary_compatible_recovery_retains_existing_behavior(self):
        farmer = self.farmer(loss=7)
        farmer.flow.tick()
        self.assertEqual(farmer.flow.current, FarmState.ACT)
        self.assertIsNone(farmer.flow.relocator.plan)
        self.assertEqual(farmer.health_limits(), dict(start=25, resume=50, reserve=14))


if __name__ == "__main__":
    unittest.main()

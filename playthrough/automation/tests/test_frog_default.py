"""Explicit defaults must not silently become a different ranked hunt."""
from playthrough.automation.gathering import session
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

from playthrough.automation.tests.test_farm import profile, f
from playthrough.automation.farming import profiles
from playthrough.automation.farming import hunt_manager
from playthrough.automation.farming import hunts


class DefaultHuntTests(unittest.TestCase):
    def test_saved_kiting_mode_is_preserved_and_invalid_mode_rejected(self):
        document = self.catalog()
        document['hunts'][1]['combatMode'] = 'kite'
        selected, _ = self.load(document)
        self.assertEqual(selected['combatMode'], 'kite')
        document['hunts'][1]['combatMode'] = 'unknown'
        with self.assertRaisesRegex(f.Error, 'combatMode'):
            self.load(document)

    def catalog(self, default="166:202"):
        selected = dict(version=1, status="selected", mapId=166, mapName="Swamp",
                        monsterDefinitionId=202, monsterName="Frog",
                        primaryMonsters=[dict(id=202, name="Frog", aggressive=False)],
                        secondaryMonsters=[], mapFiles={".local/swamp.emf": "a"*64},
                        trial=dict(kills=1, experience=750))
        return dict(version=1, defaultHunt=default, hunts=[profile(), selected])

    def load(self, document):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder)/"hunts.json"
            path.write_text(json.dumps(document))
            with patch.object(profiles, "maps_match"):
                return f.load_profile(path), profiles.validated_catalog(path)

    def test_selected_default_is_used_without_invented_benchmark(self):
        selected, ranked = self.load(self.catalog())
        self.assertEqual(selected["mapId"], 166)
        self.assertEqual(selected["build"], {})
        self.assertNotIn("benchmark", selected)
        self.assertEqual([p["mapId"] for p in ranked], [50])

    def test_invalid_default_does_not_fall_back(self):
        with self.assertRaisesRegex(f.Error, "exactly one"):
            self.load(self.catalog("999:202"))

    def test_broken_default_map_does_not_fall_back(self):
        document = self.catalog()
        document["hunts"][1]["mapFiles"] = {}
        with self.assertRaisesRegex(f.Error, "map file hashes"):
            self.load(document)

    def test_default_overrides_startup_ranking_and_route_availability(self):
        selected = self.catalog()["hunts"][1]
        manager = object.__new__(hunt_manager.HuntManager)
        manager.default_hunt = hunts.key(selected)
        manager.profiles = [profile()]
        with patch.object(manager, "validated_route", side_effect=AssertionError("must retain default")):
            self.assertEqual(manager.select_start(selected, 49), selected)

    def test_unbenchmarked_entry_needs_explicit_selection(self):
        document = self.catalog()
        document["hunts"][1]["status"] = "candidate"
        with self.assertRaisesRegex(f.Error, "No validated"):
            self.load(document)

    def test_default_survives_republication(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder)/"hunts.json"
            path.write_text(json.dumps(self.catalog()))
            with patch.object(profiles, "HERE", Path(folder)), patch.object(profiles, "HUNTS", path), patch.object(profiles, "ROOT", Path(folder)), patch.object(profiles, "maps_match"):
                f.publish_profile(profile())
            self.assertEqual(json.loads(path.read_text())["defaultHunt"], "166:202")

    def test_selected_hunt_resumes_at_half_health(self):
        from playthrough.automation.farming.health import health_limits
        selected = self.catalog()["hunts"][1]
        selected["build"] = dict(maxHp=470)
        self.assertEqual(health_limits(selected), dict(start=188, resume=235, reserve=118))
        self.assertEqual(health_limits(selected, 150)["reserve"], 150)

    def test_selected_health_limits_reach_combat_and_native_floor(self):
        from playthrough.automation.tests.test_farm import Host, state
        selected = self.catalog()["hunts"][1]
        selected["build"] = f.signature(state())
        farmer = f.Farmer(Host(), selected, 60)
        command = dict(op="fight")
        farmer.apply_action_health(command)
        self.assertEqual(command["minFightHp"], 40)
        self.assertEqual(command["combatReserveHp"], 25)
        self.assertEqual(farmer.host.health_floor_fraction, .25)

    def test_selected_recovers_enough_to_complete_observed_fight(self):
        from playthrough.automation.farming.health import health_limits
        selected = self.catalog()["hunts"][1]
        selected["build"] = dict(maxHp=470)
        limits = health_limits(selected, 153, largest_hit=50)
        self.assertEqual(limits, dict(start=356, resume=403, reserve=153))
        self.assertGreater(limits['resume'] - 153, limits['reserve'] + 50)

    def test_selected_impossible_fight_budget_is_not_clamped_to_permission(self):
        from playthrough.automation.farming.health import health_limits
        selected = self.catalog()["hunts"][1]
        selected["build"] = dict(maxHp=470)
        limits = health_limits(selected, 200, largest_hit=109)
        self.assertGreaterEqual(limits['start'], limits['resume'])

    def test_kiting_is_opt_in_and_only_applies_to_actual_fights(self):
        from playthrough.automation.tests.test_farm import Host, state
        selected = self.catalog()["hunts"][1]
        selected["build"] = f.signature(state())
        farmer = f.Farmer(Host(), selected, 60)
        command = dict(op="fight")
        farmer.apply_action_health(command)
        self.assertNotIn("kite", command)
        farmer.kite = True
        farmer.last_snapshot = {"equipment": [{"slot": "Weapon", "id": 1117}]}
        command = dict(op="fight")
        farmer.apply_action_health(command)
        self.assertEqual((command['attackRange'], command['kite']), (2, True))
        command = dict(op="fight", approachOnly=True)
        farmer.apply_action_health(command)
        self.assertTrue(command['kite'])

    def test_startup_does_not_read_unbound_selected_hp(self):
        from types import SimpleNamespace
        from playthrough.automation.farming import session
        runner = object.__new__(session.SessionRunner)
        runner.options = SimpleNamespace(port=8765, minutes=0, login_file=Path("private-file"), assets=Path("assets"))
        runner.profile = dict(self.catalog()["hunts"][1], build={})
        runner.run_log = None
        runner.clock = lambda: 0
        with patch.object(session, "available_spectator_port", return_value=8765), patch.object(session.route, "Host") as host:
            runner.start_host()
            host.assert_called_once()
            self.assertNotIn("health_floor_fraction", host.return_value.__dict__)

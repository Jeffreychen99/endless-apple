from playthrough.automation.common.locations import LocationSelector
import copy
import json
from pathlib import Path
import tempfile
import threading
import unittest
import time

from playthrough.automation.farming import farm as f
from playthrough.automation.farming import profiles as profile_store


def state():
    return {
        "ready": True,
        "map": 50,
        "attributes": {"Armor": 10},
        "equipment": [{"slot": "Weapon", "id": 970}],
        "player": {"X": 2, "Y": 2, "Hp": 100, "MaxHp": 100, "Sitting": False},
        "inventory": {"Weight": 5, "Capacity": 100, "unsupported": False},
        "nearby": {"items": [], "npcs": []},
    }


def profile():
    return {
        "version": 1,
        "status": "ready",
        "expiresAt": time.time() + 3600,
        "mapId": 50,
        "monsterDefinitionId": 12,
        "monsterName": "Fixture",
        "build": f.signature(state()),
        "routes": {},
        "patrol": [{"x": 2, "y": 2}],
        "recovery": {"x": 2, "y": 2},
        "mapFiles": {".local/fixture.emf": "a" * 64},
        "benchmark": {
            "kills": 10,
            "seconds": 300,
            "deaths": 0,
            "restFraction": 0.1,
            "lootConfirmed": True,
            "recoveryConfirmed": True,
            "evidence": "synthetic test only",
        },
    }


class Host:
    def __init__(self, s=None, result="confirmed"):
        self.s = s or state()
        self.result = result
        self.sent = []
        self.cancelled = threading.Event()

    def state(self, expected):
        return copy.deepcopy(self.s)

    def request(self, command, **kw):
        self.sent.append(command)
        if command["op"] == "observe":
            if command.get("section") in ("wait-site", "rest-site"):
                p = self.s["player"]
                return {
                    "status": "observed",
                    "changes": {
                        "safe": not any(
                            n.get("aggressive") for n in self.s["nearby"]["npcs"]
                        ),
                        "mapId": self.s["map"],
                        "x": p["X"],
                        "y": p["Y"],
                    },
                }
            if command.get("section") == "hunt-target":
                primary = command.get("primaryDefinitions", [command["target"]])
                matches = [
                    n
                    for n in self.s["nearby"]["npcs"]
                    if n.get("DefinitionId") in primary
                    and not n["dead"]
                    and n["Id"] not in command.get("excludeTargets", [])
                ]
                best = (
                    min(matches, key=lambda n: (n.get("steps", 0), n["Id"]))
                    if matches
                    else None
                )
                preferred = next(
                    (n for n in matches if n["Id"] == command.get("preferredTarget")),
                    None,
                )
                if preferred and best:
                    old, new = preferred.get("steps", 0), best.get("steps", 0)
                    if command.get("huntContinuation") or old - new < 3 or new > old * 0.75:
                        best = preferred
                return {
                    "status": "observed",
                    "changes": {
                        "available": True,
                        "grouped": True,
                        "mapId": self.s["map"],
                        "target": best,
                    },
                }
            return {"changes": {}}
        if command["op"] in ("sit", "stand") and self.result == "confirmed":
            self.s["player"]["Sitting"] = command["op"] == "sit"
        if command["op"] == "pickup" and self.result == "confirmed":
            self.s["nearby"]["items"] = []
        return {"status": self.result}


class Tests(unittest.TestCase):

    def test_own_zero_exp_kill_counts_without_fabricating_rewards(self):
        from unittest.mock import Mock
        farmer = f.Farmer(Host(), profile(), 60)
        farmer.action = Mock(return_value=dict(status='confirmed',changes=dict(combat=dict(
            definitionId=12,ownKillingBlow=True,experienceDelta=0,targetX=2,targetY=3))))
        result = farmer.fight(dict(Id=8, DefinitionId=12))
        self.assertEqual(result.kind, f.FightKind.KILLED)
        self.assertEqual((farmer.kills,farmer.pickups,farmer.summary()['killsWithoutExp']), (1,0,1))
        self.assertEqual(farmer.collected_materials, {})

    def test_recovery_classification_uses_reason_codes_not_error_wording(self):
        error = f.ActionError(
            "walk",
            dict(
                status="blocked",
                reasonCode="route-unreachable",
                detail="Copy changed completely",
            ),
        )
        self.assertTrue(f.Farmer.no_route(error))
        self.assertFalse(
            f.Farmer.no_route(
                f.Error(
                    "walk was not confirmed; no replay (blocked): No supported route."
                )
            )
        )
        h = Host()
        original = h.request
        h.request = lambda command, **kwargs: (
            dict(
                status="blocked",
                reasonCode="target-contested",
                detail="Different user-facing wording",
            )
            if command["op"] == "fight"
            else original(command, **kwargs)
        )
        farmer = f.Farmer(h, profile(), 60)
        self.assertEqual(
            farmer.fight(dict(Id=8, DefinitionId=12)).kind, f.FightKind.UNAVAILABLE
        )
        self.assertEqual(farmer.kills, 0)

    def test_same_pickup_is_not_resent_after_timeout_and_new_identity_can_be_collected(
        self,
    ):
        h = Host(result="unconfirmed")
        item = dict(Id=9, X=2, Y=3, Amount=5)
        h.s["nearby"]["items"] = [item]
        farmer = f.Farmer(h, profile(), 60)
        farmer.loot()
        farmer.loot()
        self.assertEqual(sum(command["op"] == "pickup" for command in h.sent), 1)
        self.assertEqual(farmer.pickups, 0)
        h.s["nearby"]["items"] = []
        farmer.loot()
        self.assertEqual(farmer.uncertain_pickups, set())
        h.result = "confirmed"
        h.s["nearby"]["items"] = [item]
        farmer.loot()
        self.assertEqual(sum(command["op"] == "pickup" for command in h.sent), 2)
        self.assertEqual(farmer.pickups, 1)

    def test_pickup_with_unresolved_engine_ownership_does_not_continue(self):
        h = Host(result="unconfirmed")
        h.s["nearby"]["items"] = [dict(Id=9, X=2, Y=3, Amount=5)]
        h.s["pending"] = dict(PendingPickup=9)
        farmer = f.Farmer(h, profile(), 60)
        with self.assertRaises(f.ActionError):
            farmer.loot()
        self.assertEqual(sum(command["op"] == "pickup" for command in h.sent), 1)
        self.assertEqual(farmer.pickups, 0)

    def test_many_unconfirmed_items_pause_looting_without_stopping_farming(self):
        h = Host()
        items = [dict(Id=index, X=2, Y=3, Amount=1) for index in range(128)]
        h.s["nearby"]["items"] = items
        farmer = f.Farmer(h, profile(), 60)
        farmer.uncertain_pickups = {farmer.drop_identity(item) for item in items}
        farmer.loot()
        self.assertEqual(len(farmer.uncertain_pickups), 128)
        self.assertFalse(any(command["op"] == "pickup" for command in h.sent))

    def test_profile_does_not_require_unused_fixed_patrol_coordinates(self):
        p = profile()
        p.pop("patrol")
        f.validate(p)

    def test_exclusions_expire_without_forgetting_live_blocked_targets(self):
        h = Host(result="target-unavailable")
        now = [10]
        farmer = f.Farmer(h, profile(), 60, clock=lambda: now[0])
        farmer.blocked_targets = {key: 30 for key in range(128)}
        farmer.approach_target = 999
        self.assertFalse(farmer.fight({"Id": 999, "DefinitionId": 12, "steps": 20}))
        self.assertEqual(len(farmer.blocked_targets), 129)
        self.assertEqual(farmer.blocked_targets[999], 20)
        self.assertIsNone(farmer.approach_target)
        now[0] = 31
        farmer.exclude_target(1000, 10)
        self.assertEqual(farmer.blocked_targets, {1000: 41})

    def test_combined_pending_snapshot_avoids_extra_diagnostic_request(self):
        h = Host()
        farmer = f.Farmer(h, profile(), 60)
        pending = {
            "MovePending": False,
            "PosturePending": False,
            "TransitionPending": False,
        }
        self.assertEqual(farmer.pending_state({"pending": pending}), pending)
        self.assertEqual(h.sent, [])
        farmer.pending_state({})
        self.assertEqual(h.sent, [{"op": "observe", "section": "diagnostics"}])

    def test_stale_preflight_reselects_without_replay_or_kill_credit(self):
        h = Host(result="target-unavailable")
        farmer = f.Farmer(h, profile(), 60)
        self.assertFalse(farmer.fight({"Id": 8, "DefinitionId": 12}))
        self.assertEqual(farmer.kills, 0)
        self.assertIn(8, farmer.blocked_targets)
        self.assertEqual(len([c for c in h.sent if c["op"] == "fight"]), 1)

    def test_not_ready_preflight_stands_and_reselects(self):
        h = Host()
        h.s["player"]["Sitting"] = True
        original = h.request

        def request(c, **kw):
            if c["op"] == "fight":
                h.sent.append(c)
                return {"status": "fight-not-ready"}
            return original(c, **kw)

        h.request = request
        farmer = f.Farmer(h, profile(), 60)
        self.assertFalse(farmer.fight({"Id": 8, "DefinitionId": 12}))
        self.assertEqual([c["op"] for c in h.sent if c["op"] != "observe"], ["fight"])
        self.assertEqual(
            farmer.fight({"Id": 8, "DefinitionId": 12}).kind, f.FightKind.NEEDS_RECOVERY
        )
        self.assertEqual(farmer.kills, 0)

    def test_uncertain_fight_still_stops(self):
        h = Host(result="unconfirmed")
        farmer = f.Farmer(h, profile(), 60)
        with self.assertRaises(f.Error):
            farmer.fight({"Id": 8, "DefinitionId": 12})
        self.assertEqual(farmer.blocked_targets, {})

    def test_health_policy_derivation_and_adaptive_reserve(self):
        p = profile()
        trial = dict(
            status="completed",
            mapId=p["mapId"],
            build=p["build"],
            kills=3,
            seconds=120,
            minimumHp=93,
            fightMeasurements={
                "12": dict(
                    attempts=3,
                    confirmedKills=3,
                    maxDamageHp=7,
                    largestHitHp=4,
                    totalDurationMs=12000,
                    maxDurationMs=5000,
                )
            },
        )
        p["healthPolicy"] = f.derive_health_policy(p, trial, "measured.json")
        self.assertEqual(f.health_limits(p), dict(start=25, resume=50, reserve=14))
        self.assertEqual(f.health_limits(p, 20), dict(start=41, resume=50, reserve=40))
        f.validate(p)
        p["healthPolicy"]["reserveHp"] = 1
        with self.assertRaises(f.Error):
            f.validate(p)
        p["healthPolicy"]["reserveHp"] = 25
        with self.assertRaises(f.Error):
            f.validate(p)
        trial["kills"] = 2
        with self.assertRaises(f.Error):
            f.derive_health_policy(p, trial, "measured.json")

    def test_large_hit_cannot_wedge_recovery_above_the_resume_target(self):
        p = profile()
        p["build"]["maxHp"] = 340
        p["healthPolicy"] = dict(
            startPercent=25,
            resumePercent=50,
            reserveHp=50,
            measuredLossHp=25,
            sampleKills=3,
            evidence="fixture",
        )
        h = Host()
        h.s["player"].update(Hp=203, MaxHp=360)
        farmer = f.Farmer(h, p, 60)
        farmer.max_hp = 360
        farmer.observed_fight_loss = 61
        self.assertEqual(
            farmer.health_limits(), dict(start=144, resume=180, reserve=122)
        )
        h.cancelled.wait = lambda _: self.fail(
            "Healthy player must resume instead of waiting"
        )
        farmer.recover(farmer.state())
        self.assertFalse(any(c["op"] == "sit" for c in h.sent))
        h.s["player"]["Hp"] = 140
        h.cancelled.wait = lambda _: h.s["player"].update(Hp=180)
        farmer.recover(farmer.state())
        self.assertEqual(h.s["player"]["Hp"], 180)
        self.assertEqual(
            [c["op"] for c in h.sent if c["op"] != "observe"], ["sit"]
        )

    def test_damage_measurements_include_interrupted_cost_and_ignore_missing_data(self):
        samples = {}

        def event(status, damage, hit, definition=12):
            return dict(
                status=status,
                changes=dict(
                    combat=dict(
                        definitionId=definition,
                        fightDamage=damage,
                        fightLargestHit=hit,
                        elapsedMs=5000,
                    )
                ),
            )

        self.assertTrue(f.record_fight_measurement(samples, event("confirmed", 7, 4)))
        self.assertTrue(f.record_fight_measurement(samples, event("blocked", 15, 8)))
        self.assertTrue(
            f.record_fight_measurement(samples, event("confirmed", 0, 0, 13))
        )
        self.assertFalse(f.record_fight_measurement(samples, dict(status="confirmed")))
        self.assertFalse(
            f.record_fight_measurement(samples, event("fight-not-ready", 0, 0))
        )
        self.assertEqual(
            samples["12"],
            dict(
                attempts=2,
                confirmedKills=1,
                maxDamageHp=15,
                largestHitHp=8,
                totalDurationMs=10000,
                maxDurationMs=5000,
            ),
        )
        self.assertEqual(samples["13"]["maxDamageHp"], 0)

    def test_minimum_hp_does_not_substitute_for_fight_damage(self):
        p = profile()
        trial = dict(
            status="completed",
            mapId=p["mapId"],
            build=p["build"],
            kills=3,
            seconds=120,
            minimumHp=100,
        )
        with self.assertRaises(f.Error):
            f.derive_health_policy(p, trial, "old.json")
        trial["fightMeasurements"] = {
            "12": dict(
                attempts=3,
                confirmedKills=3,
                maxDamageHp=12,
                largestHitHp=5,
                totalDurationMs=12000,
                maxDurationMs=5000,
            )
        }
        policy = f.derive_health_policy(p, trial, "new.json")
        self.assertEqual(policy["startPercent"], 36)
        self.assertEqual(policy["measuredLossHp"], 12)
        self.assertEqual(policy["byMonster"]["12"]["confirmedKills"], 3)
        trial["fightMeasurements"]["12"]["confirmedKills"] = 2
        with self.assertRaises(f.Error):
            f.derive_health_policy(p, trial, "missing.json")

    def test_hunt_policy_delays_rest_then_heals_to_resume_threshold(self):
        h = Host()
        p = profile()
        p["healthPolicy"] = dict(
            startPercent=25,
            resumePercent=50,
            reserveHp=14,
            measuredLossHp=7,
            sampleKills=3,
            evidence="measured.json",
        )
        farmer = f.Farmer(h, p, 60)
        h.s["player"]["Hp"] = 60
        farmer.recover(farmer.state())
        self.assertFalse(any(c["op"] == "sit" for c in h.sent))
        h.s["player"]["Hp"] = 25
        h.cancelled.wait = lambda _: h.s["player"].update(Hp=50)
        farmer.recover(farmer.state())
        actions = [c for c in h.sent if c["op"] != "observe"]
        self.assertEqual([c["op"] for c in actions], ["sit"])
        self.assertNotIn("minFightHp", actions[0])
        self.assertEqual(farmer.health_limits()["start"], 25)
        self.assertEqual(farmer.health_limits()["reserve"], 14)
        self.assertEqual(h.s["player"]["Hp"], 50)

    def test_split_publication_round_trip_and_mismatch_rejection(self):
        from unittest.mock import patch

        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            here = root / "playthrough/farming"
            with patch.object(profile_store, "ROOT", root), patch.object(
                profile_store, "HERE", here
            ), patch.object(profile_store, "HUNTS", here / "hunts.json"), patch.object(profile_store, "maps_match", lambda p: None):
                original = profile()
                f.publish_profile(original)
                path = here / "hunts.json"
                hunt = json.loads(path.read_text())["hunts"][0]
                self.assertFalse((here / "hunt.json").exists())
                self.assertNotIn("build", hunt)
                self.assertNotIn("benchmark", hunt)
                self.assertNotIn("mapFiles", hunt)
                self.assertEqual(
                    f.load_profile(path),
                    {
                        k: v
                        for k, v in original.items()
                        if k not in ("recovery", "patrol")
                    },
                )
                self.assertNotIn("recovery", json.loads(path.read_text()))
                self.assertNotIn("patrol", json.loads(path.read_text()))
                first = copy.deepcopy(hunt)
                changed = copy.deepcopy(original)
                changed["build"]["maxHp"] = 101
                f.publish_profile(changed)
                self.assertEqual(
                    f.resolve_profile(first),
                    {
                        k: v
                        for k, v in original.items()
                        if k not in ("recovery", "patrol")
                    },
                )
                self.assertEqual(
                    f.load_profile(path),
                    {
                        k: v
                        for k, v in changed.items()
                        if k not in ("recovery", "patrol")
                    },
                )
                hunt["mapId"] = 99
                with self.assertRaisesRegex(f.Error, "Hunt changed"):
                    f.resolve_profile(hunt)
                hunt = copy.deepcopy(first)
                hunt["validationRecord"] = "outside.json"
                with self.assertRaisesRegex(f.Error, "under playthrough/state"):
                    f.resolve_profile(hunt)
                hunt = copy.deepcopy(first)
                hunt["build"] = {}
                with self.assertRaisesRegex(f.Error, "referenced record"):
                    f.resolve_profile(hunt)
                (root / first["validationRecord"]).unlink()
                with self.assertRaises(OSError):
                    f.resolve_profile(first)

    def test_single_catalog_publication_upserts_ranks_and_preserves_alternatives(self):
        from unittest.mock import patch

        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            here = root / "playthrough"
            with patch.object(profile_store, "ROOT", root), patch.object(
                profile_store, "HERE", here
            ), patch.object(profile_store, "HUNTS", here / "hunts.json"), patch.object(profile_store, "maps_match"):
                first = profile()
                first["benchmark"]["expGained"] = 100
                second = copy.deepcopy(first)
                second["mapId"] = 51
                second["monsterDefinitionId"] = 13
                second["monsterName"] = "Other enemy"
                second["benchmark"]["expGained"] = 200
                f.publish_profile(first)
                f.publish_profile(second)
                catalog = here / "hunts.json"
                self.assertEqual(f.load_profile(catalog)["mapId"], 51)
                self.assertEqual(len(json.loads(catalog.read_text())["hunts"]), 2)
                first["benchmark"]["expGained"] = 300
                f.publish_profile(first)
                self.assertEqual(f.load_profile(catalog)["mapId"], 50)
                self.assertEqual(len(json.loads(catalog.read_text())["hunts"]), 2)
                f.publish_profile(
                    dict(
                        version=1, status="blocked", reason="No new validated candidate"
                    )
                )
                self.assertEqual(f.load_profile(catalog)["mapId"], 50)
                self.assertFalse((here / "hunt.json").exists())

    def test_empty_catalog_reports_its_reason_without_legacy_fallback(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "hunts.json"
            (Path(folder) / "hunt.json").write_text(json.dumps(profile()))
            path.write_text(
                json.dumps(
                    dict(version=1, hunts=[], unavailableReason="Needs a measured hunt")
                )
            )
            with self.assertRaisesRegex(f.Error, "Needs a measured hunt"):
                f.load_profile(path)

    def test_publisher_does_not_overwrite_a_malformed_catalog(self):
        from unittest.mock import patch

        with tempfile.TemporaryDirectory() as folder:
            here = Path(folder)
            path = here / "hunts.json"
            path.write_text('{"version":1,"hunts":null}')
            before = path.read_text()
            with patch.object(profile_store, "HERE", here), patch.object(profile_store, "HUNTS", here / "hunts.json"):
                with self.assertRaisesRegex(f.Error, "Invalid hunt catalog"):
                    f.publish_profile(profile())
            self.assertEqual(path.read_text(), before)

    def grouped_profile(self):
        p = profile()
        p.update(
            mapName="Test Map",
            primaryMonsters=[
                {"id": 12, "name": "Fixture", "aggressive": False},
                {"id": 13, "name": "Variant", "aggressive": False},
            ],
            secondaryMonsters=[{"id": 18, "name": "Rabbit", "aggressive": False}],
        )
        return p

    def test_groups_prefer_nearest_primary_then_explicit_secondary(self):
        h = Host()
        p = self.grouped_profile()
        farmer = f.Farmer(h, p, 60)
        h.s["nearby"]["npcs"] = [
            {"Id": 1, "DefinitionId": 12, "name": "Fixture", "steps": 9, "dead": False},
            {"Id": 2, "DefinitionId": 13, "name": "Variant", "steps": 2, "dead": False},
        ]
        self.assertEqual(farmer.target()["Id"], 2)
        self.assertEqual(farmer.easy_monsters, {18: "Rabbit"})
        self.assertEqual(len(h.sent), 1)
        self.assertEqual(h.sent[0]["primaryDefinitions"], [12, 13])
        h.request = lambda c, **kw: {
            "status": "observed",
            "changes": {
                "available": True,
                "grouped": True,
                "mapId": 50,
                "target": {"Id": 3, "DefinitionId": 18, "name": "Rabbit", "steps": 1},
            },
        }
        self.assertEqual(farmer.target()["Id"], 3)
        h.request = lambda c, **kw: {
            "status": "observed",
            "changes": {
                "available": True,
                "grouped": True,
                "mapId": 50,
                "target": {"Id": 4, "DefinitionId": 99, "name": "Unknown"},
            },
        }
        with self.assertRaises(f.Error):
            farmer.target()

    def test_long_approach_retains_target_until_it_is_unavailable(
        self,
    ):
        h = Host()
        farmer = f.Farmer(h, self.grouped_profile(), 60)
        farmer.approach_target = 1
        h.s["nearby"]["npcs"] = [
            dict(Id=1, DefinitionId=12, name="Fixture", steps=20, dead=False),
            dict(Id=2, DefinitionId=13, name="Variant", steps=18, dead=False),
        ]
        self.assertEqual(farmer.target()["Id"], 1)
        self.assertTrue(all(c.get("preferredTarget") == 1 for c in h.sent))
        h.s["nearby"]["npcs"][1]["steps"] = 15
        self.assertEqual(farmer.target()["Id"], 1)
        h.s["nearby"]["npcs"][0]["dead"] = True
        self.assertEqual(farmer.target()["Id"], 2)
        self.assertIsNone(farmer.approach_target)

    def test_committed_exploration_starts_immediately_and_moves_one_step(self):
        h = Host()
        now = [0]
        farmer = f.Farmer(h, profile(), 600, clock=lambda: now[0])
        calls = []
        h.request = lambda c, **kw: dict(
            status="observed",
            changes=dict(
                mapId=50,
                mode="explore",
                position=dict(x=18, y=2, nextX=3, nextY=2, steps=16),
            ),
        )
        farmer.walk = lambda p, **kwargs: calls.append(p)
        self.assertTrue(farmer.reposition())
        self.assertEqual(calls, [dict(x=3, y=2)])

    def test_explicit_empty_secondary_disables_catalog_inference(self):
        p = self.grouped_profile()
        p["secondaryMonsters"] = []
        p["build"]["attributes"]["MinDamage"] = 99999
        self.assertEqual(f.Farmer(Host(), p, 60).easy_monsters, {})

    def test_group_validation_rejects_duplicates_missing_behavior_and_alias_drift(self):
        p = self.grouped_profile()
        f.validate(p)
        for change in ("duplicate", "behavior", "alias"):
            q = copy.deepcopy(p)
            if change == "duplicate":
                q["secondaryMonsters"][0]["id"] = 12
            elif change == "behavior":
                del q["primaryMonsters"][0]["aggressive"]
            else:
                q["monsterName"] = "Wrong"
            with self.assertRaises(f.Error):
                f.validate(q)

    def test_contested_fight_retargets_without_counting_a_kill(self):
        h = Host()
        now = [0]
        farmer = f.Farmer(h, self.grouped_profile(), 60, clock=lambda: now[0])
        original = h.request
        h.request = lambda c, **kw: (
            {
                "status": "blocked",
                "reasonCode": "target-contested",
                "detail": "Another player is fighting this target.",
            }
            if c["op"] == "fight"
            else original(c, **kw)
        )
        self.assertFalse(farmer.fight({"Id": 8, "DefinitionId": 12}))
        self.assertEqual(farmer.kills, 0)
        self.assertEqual(farmer.blocked_targets[8], 15)
        now[0] = 16
        farmer.target()
        self.assertEqual(farmer.blocked_targets, {})

    def test_unreachable_drop_is_skipped_but_no_pickup_is_replayed(self):
        h = Host()
        h.s["nearby"]["items"] = [{"Id": 8, "X": 5, "Y": 5, "name": "Eon", "Amount": 1}]
        farmer = f.Farmer(h, profile(), 60)

        def blocked(point, **kwargs):
            raise f.ActionError(
                "walk",
                {
                    "status": "blocked",
                    "reasonCode": "route-unreachable",
                    "detail": "No supported route.",
                },
            )

        farmer.walk = blocked
        farmer.loot()
        self.assertFalse(any(c["op"] == "pickup" for c in h.sent))
        self.assertEqual(len(farmer.skipped_drops), 1)
        farmer.skipped_drops.clear()

        def uncertain(point, **kwargs):
            raise f.Error("Movement did not reach requested tile")

        farmer.walk = uncertain
        with self.assertRaises(f.Error):
            farmer.loot()
        self.assertEqual(farmer.skipped_drops, {})

    def test_spawn_wait_resumes_combat_without_llm(self):
        h = Host()
        now = [0]
        farmer = f.Farmer(h, profile(), 600, clock=lambda: now[0])
        original = h.request

        def request(command, **kw):
            result = original(command, **kw)
            if command["op"] in ("sit", "stand"):
                h.s["player"]["Sitting"] = command["op"] == "sit"
            if command["op"] == "fight":
                h.cancelled.set()
            return result

        h.request = request

        def wait(seconds):
            now[0] += seconds
            if now[0] >= 4:
                h.s["nearby"]["npcs"] = [
                    {
                        "Id": 9,
                        "DefinitionId": 12,
                        "name": "Fixture",
                        "dead": False,
                        "HealthPercent": 100,
                        "X": 2,
                        "Y": 3,
                    }
                ]

        h.cancelled.wait = wait
        with self.assertRaises(f.Error):
            farmer.run()
        ops = [c["op"] for c in h.sent if c["op"] != "observe"]
        self.assertEqual(ops, ["sit", "stand", "fight"])
        self.assertEqual(farmer.kills, 1)
        self.assertEqual(farmer.summary()["waitingSeconds"], 4)
        self.assertEqual(farmer.summary()["recoverySeconds"], 0)

    def test_spawn_wait_has_no_three_minute_no_kill_stop(self):
        h = Host()
        now = [0]
        farmer = f.Farmer(h, profile(), 600, clock=lambda: now[0])
        h.cancelled.wait = lambda seconds: now.__setitem__(0, now[0] + seconds)
        self.assertIsNone(farmer.wait_for_spawn(seconds=200))
        self.assertEqual(farmer.summary()["waitingSeconds"], 200)
        self.assertEqual([c["op"] for c in h.sent if c["op"] != "observe"], ["sit"])

    def test_spawn_wait_stops_for_damage_and_user_cancel(self):
        for cancel in (False, True):
            h = Host()
            farmer = f.Farmer(h, profile(), 600)

            def wait(seconds):
                if cancel:
                    h.cancelled.set()
                else:
                    h.s["player"]["Hp"] = 99

            h.cancelled.wait = wait
            with self.assertRaises(f.Error):
                farmer.wait_for_spawn()
            self.assertFalse(any(c["op"] == "fight" for c in h.sent))

    def test_spawn_wait_never_sits_near_aggressive_creatures(self):
        h = Host()
        h.s["nearby"]["npcs"] = [{"aggressive": True, "dead": False}]
        farmer = f.Farmer(h, profile(), 600)
        with self.assertRaises(f.Error):
            farmer.wait_for_spawn()
        self.assertFalse(any(c["op"] == "sit" for c in h.sent))

    def test_spawn_wait_at_safe_current_tile_never_walks_to_recovery(self):
        h = Host()
        p = profile()
        p["recovery"] = {"x": 40, "y": 20}
        now = [0]
        farmer = f.Farmer(h, p, 600, clock=lambda: now[0])

        def blocked(point, **kwargs):
            raise AssertionError("Safe local waiting must not request a walk")

        farmer.walk = blocked
        h.cancelled.wait = lambda seconds: now.__setitem__(0, now[0] + seconds)
        self.assertIsNone(farmer.wait_for_spawn(seconds=4))
        self.assertEqual([c["op"] for c in h.sent if c["op"] != "observe"], ["sit"])

    def test_unsuitable_wait_position_stays_standing_and_rechecks_targets(self):
        h = Host()
        now = [0]
        farmer = f.Farmer(h, profile(), 600, clock=lambda: now[0])
        farmer.safe_rest_site = lambda s: False
        farmer.walk = lambda point: self.fail("Waiting must not walk to a fixed spot")

        def spawn(seconds):
            now[0] += seconds
            h.s["nearby"]["npcs"] = [
                {"Id": 8, "DefinitionId": 12, "name": "Fixture", "dead": False}
            ]

        h.cancelled.wait = spawn
        self.assertEqual(farmer.wait_for_spawn()["Id"], 8)
        self.assertFalse(any(c["op"] == "sit" for c in h.sent))

    def test_waiting_below_resume_hp_does_not_force_full_healing(self):
        h = Host()
        p = profile()
        now = [0]
        p["healthPolicy"] = dict(
            startPercent=25,
            resumePercent=75,
            reserveHp=14,
            measuredLossHp=7,
            sampleKills=3,
            evidence="fixture",
        )
        h.s["player"]["Hp"] = 60
        farmer = f.Farmer(h, p, 600, clock=lambda: now[0])

        def spawn(seconds):
            now[0] += seconds
            h.s["nearby"]["npcs"] = [
                {"Id": 8, "DefinitionId": 12, "name": "Fixture", "dead": False}
            ]

        h.cancelled.wait = spawn
        self.assertEqual(farmer.wait_for_spawn()["Id"], 8)
        self.assertEqual(h.s["player"]["Hp"], 60)
        self.assertEqual(
            [c["op"] for c in h.sent if c["op"] != "observe"], ["sit"]
        )

    def test_idle_waiting_at_60_percent_sits_without_forcing_more_healing(self):
        h = Host()
        p = profile()
        now = [0]
        p["healthPolicy"] = dict(
            startPercent=25,
            resumePercent=50,
            reserveHp=14,
            measuredLossHp=7,
            sampleKills=3,
            evidence="fixture",
        )
        h.s["player"]["Hp"] = 60
        farmer = f.Farmer(h, p, 600, clock=lambda: now[0])

        def spawn(_):
            now[0] += 2
            h.s["nearby"]["npcs"] = [
                {"Id": 8, "DefinitionId": 12, "name": "Fixture", "dead": False}
            ]

        h.cancelled.wait = spawn
        target = farmer.wait_for_spawn()
        self.assertEqual(target["Id"], 8)
        checks = [c for c in h.sent if c.get("section") == "wait-site"]
        self.assertFalse(checks)
        self.assertEqual([c["op"] for c in h.sent if c["op"] != "observe"], ["sit"])
        self.assertEqual(h.s["player"]["Hp"], 60)

    def test_positioning_needs_two_checks_and_moves_one_confirmed_step(self):
        h = Host()
        now = [0]
        farmer = f.Farmer(h, profile(), 600, clock=lambda: now[0])
        calls = []
        original = h.request

        def request(c, **kw):
            if c.get("section") == "hunt-position":
                return dict(
                    status="observed",
                    changes=dict(
                        mapId=50, position=dict(x=8, y=2, nextX=3, nextY=2, steps=6)
                    ),
                )
            return original(c, **kw)

        h.request = request
        farmer.walk = lambda point, **kwargs: calls.append(point)
        self.assertFalse(farmer.reposition())
        self.assertEqual(calls, [])
        now[0] = 9
        self.assertFalse(farmer.reposition())
        now[0] = 10
        self.assertTrue(farmer.reposition())
        self.assertEqual(calls, [dict(x=3, y=2)])
        # Once committed, re-observe immediately instead of adding a two-second
        # idle wait after every confirmed tile. Initial confirmation stays intact.
        self.assertTrue(farmer.reposition())
        self.assertEqual(len(calls), 2)

    def test_blocked_positioning_cools_down_without_replaying_ambiguous_move(self):
        for error in (
            f.ActionError(
                "walk", {"status": "blocked", "reasonCode": "route-unreachable"}
            ),
            "Movement unconfirmed",
        ):
            h = Host()
            now = [10]
            farmer = f.Farmer(h, profile(), 600, clock=lambda: now[0])
            h.request = lambda c, **kw: dict(
                status="observed",
                changes=dict(
                    mapId=50, position=dict(x=8, y=2, nextX=3, nextY=2, steps=6)
                ),
            )
            farmer.position_candidate = (8, 2)
            calls = []

            def walk(point, **kwargs):
                calls.append(point)
                raise error if isinstance(error, Exception) else f.Error(error)

            farmer.walk = walk
            if error == "Movement unconfirmed":
                with self.assertRaises(f.Error):
                    farmer.reposition()
            else:
                self.assertFalse(farmer.reposition())
                now[0] = 20
                self.assertFalse(farmer.reposition())
            self.assertEqual(len(calls), 1)

    def test_positioning_declines_low_health_and_invalid_nonadjacent_step(self):
        h = Host()
        p = profile()
        p["healthPolicy"] = dict(
            startPercent=25,
            resumePercent=50,
            reserveHp=14,
            measuredLossHp=7,
            sampleKills=3,
            evidence="fixture",
        )
        farmer = f.Farmer(h, p, 600)
        h.s["player"]["Hp"] = 49
        self.assertFalse(farmer.reposition())
        self.assertFalse(any(c.get("section") == "hunt-position" for c in h.sent))
        h.s["player"]["Hp"] = 50
        farmer.position_check_at = 0
        h.request = lambda c, **kw: dict(
            status="observed",
            changes=dict(mapId=50, position=dict(x=8, y=2, nextX=8, nextY=2, steps=6)),
        )
        with self.assertRaisesRegex(f.Error, "Invalid positioning step"):
            farmer.reposition()

    def test_blocked_fight_selects_another_enemy_and_cooldown_expires(self):
        h = Host()
        now = [0]
        farmer = f.Farmer(h, profile(), 60, clock=lambda: now[0])
        h.s["nearby"]["npcs"] = [
            {"Id": i, "DefinitionId": 12, "name": "Fixture", "dead": False}
            for i in (8, 9)
        ]
        original = h.request

        def request(command, **kw):
            if command["op"] == "fight":
                return {
                    "status": (
                        "target-unreachable" if command["target"] == 8 else "confirmed"
                    )
                }
            return original(command, **kw)

        h.request = request
        self.assertFalse(farmer.fight(farmer.target()))
        self.assertEqual(farmer.kills, 0)
        self.assertEqual(farmer.target()["Id"], 9)
        self.assertTrue(farmer.fight(farmer.target()))
        self.assertEqual(farmer.kills, 1)
        now[0] = 11
        self.assertEqual(farmer.target()["Id"], 8)

    def test_only_unreachable_fights_can_be_abandoned(self):
        for status in ("blocked", "unconfirmed", "stopped", "rejected"):
            h = Host(result=status)
            farmer = f.Farmer(h, profile(), 60)
            with self.assertRaises(f.Error):
                farmer.fight({"Id": 8})
            self.assertEqual(farmer.kills, 0)
            self.assertEqual(farmer.blocked_targets, {})

    def test_blocked_last_target_enters_spawn_wait(self):
        h = Host()
        now = [0]
        farmer = f.Farmer(h, profile(), 60, clock=lambda: now[0])
        h.s["nearby"]["npcs"] = [
            {"Id": 8, "DefinitionId": 12, "name": "Fixture", "dead": False}
        ]
        original = h.request

        def request(command, **kw):
            if command["op"] == "fight":
                return {"status": "target-unreachable"}
            return original(command, **kw)

        h.request = request
        h.cancelled.wait = lambda _: h.cancelled.set()
        with self.assertRaisesRegex(f.Error, "[Ss]topped by user"):
            farmer.run()
        self.assertEqual([c["op"] for c in h.sent if c["op"] == "sit"], ["sit"])
        self.assertEqual(farmer.kills, 0)

    def test_primary_fight_keeps_its_target_and_loots_without_secondary_detours(self):
        h = Host()
        p = profile()
        p.update(mapId=77, monsterDefinitionId=6, monsterName="Snake")
        h.s["map"] = 77
        farmer = f.Farmer(h, p, 60)
        farmer.easy_monsters = {7: "Goat", 18: "Rabbit"}
        original = h.request
        commands = []

        def request(command, **kw):
            if command["op"] == "fight":
                commands.append(command)
                h.s["nearby"]["items"] = [
                    {"Id": 10, "X": 2, "Y": 3, "name": "Goat Horn", "Amount": 1}
                ]
                return {"status": "confirmed"}
            return original(command, **kw)

        h.request = request
        from playthrough.automation.farming.flow import FarmState

        farmer.flow.current = FarmState.ACT
        farmer.flow.target = {"Id": 8, "DefinitionId": 6}
        farmer.flow.tick()
        self.assertEqual([c["target"] for c in commands], [8])
        self.assertNotIn("opportunityDefinitions", commands[0])
        self.assertEqual((farmer.kills, farmer.pickups), (1, 1))

    def test_reconciled_refusal_skips_approach_without_replaying_step(self):
        h = Host()
        farmer = f.Farmer(h, profile(), 60)
        original = h.request

        def request(c, **kw):
            if c["op"] == "walk":
                h.sent.append(c)
                return dict(
                    status="blocked",
                    detail="Movement did not reach the requested tile; reconcile before replanning.",
                    changes=dict(
                        movement=dict(
                            cause="position-refused",
                            settled=True,
                            mapId=50,
                            x=2,
                            y=2,
                            attemptedX=3,
                            attemptedY=2,
                        )
                    ),
                )
            if c.get("section") == "diagnostics":
                return dict(
                    status="observed",
                    changes=dict(
                        MovePending=False,
                        TransitionPending=False,
                        PosturePending=False,
                        controllerAction=None,
                    ),
                )
            return original(c, **kw)

        h.request = request
        with self.assertRaises(f.ReconciledMovement):
            farmer.walk(dict(x=3, y=2))
        self.assertIsNone(farmer.approach_target)
        self.assertEqual(sum(c["op"] == "walk" for c in h.sent), 2)
        self.assertEqual(farmer.kills, 0)

    def test_unconfirmed_walk_retries_once_then_accepts_confirmed_arrival(self):
        h = Host()
        farmer = f.Farmer(h, profile(), 60)
        calls = []

        def request(c, **kw):
            if c["op"] == "walk":
                calls.append(c)
                if len(calls) == 1:
                    return dict(status="unconfirmed", detail="Action timed out")
                h.s["player"].update(X=3, Y=2)
                return dict(status="arrived")
            return dict(
                status="observed",
                changes=dict(
                    MovePending=False,
                    TransitionPending=False,
                    PosturePending=False,
                    controllerAction=None,
                ),
            )

        h.request = request
        s = farmer.walk(dict(x=3, y=2))
        self.assertEqual(s["player"]["X"], 3)
        self.assertEqual(len(calls), 2)

    def test_unconfirmed_walk_already_at_destination_does_not_resend(self):
        h = Host()
        farmer = f.Farmer(h, profile(), 60)
        calls = []

        def request(c, **kw):
            if c["op"] == "walk":
                calls.append(c)
                h.s["player"].update(X=3, Y=2)
                return dict(status="unconfirmed")
            return dict(
                status="observed",
                changes=dict(
                    MovePending=False,
                    TransitionPending=False,
                    PosturePending=False,
                    controllerAction=None,
                ),
            )

        h.request = request
        farmer.walk(dict(x=3, y=2))
        self.assertEqual(len(calls), 1)

    def test_unsettled_or_mismatched_refusal_still_stops(self):
        for pending, position, settled in [
            (True, 2, True),
            (False, 3, True),
            (False, 2, False),
        ]:
            h = Host()
            farmer = f.Farmer(h, profile(), 60)

            def request(c, **kw):
                if c["op"] == "walk":
                    return dict(
                        status="blocked",
                        detail="Refused",
                        changes=dict(
                            movement=dict(
                                cause="position-refused",
                                settled=settled,
                                mapId=50,
                                x=position,
                                y=2,
                                attemptedX=3,
                                attemptedY=2,
                            )
                        ),
                    )
                return dict(
                    status="observed",
                    changes=dict(
                        MovePending=pending,
                        TransitionPending=False,
                        PosturePending=False,
                        controllerAction=None,
                    ),
                )

            h.request = request
            with self.assertRaises(f.Error):
                farmer.walk(dict(x=3, y=2))
            self.assertEqual(farmer.blocked_targets, {})

    def test_continuous_farming_checks_health_and_loot_once_per_kill(self):
        h = Host()
        now = [0]
        farmer = f.Farmer(h, profile(), 2, clock=lambda: now[0])
        events = []
        def recover(snapshot):
            events.append("health")
            return snapshot

        farmer.recover = recover
        farmer.loot = lambda scope: events.append("loot")
        farmer.target = lambda: dict(Id=8, DefinitionId=12)

        def fight(target, **kwargs):
            events.append("fight")
            now[0] += 1
            return f.FightOutcome(f.FightKind.KILLED)

        farmer.fight = fight
        farmer.run()
        self.assertEqual(events, ["health", "fight", "loot", "health", "fight", "loot"])

    def test_farmer_requests_continuous_hunt_confirmation(self):
        h = Host()
        farmer = f.Farmer(h, profile(), 60)
        self.assertTrue(farmer.fight(dict(Id=8, DefinitionId=12)))
        command = next(c for c in h.sent if c["op"] == "fight")
        self.assertTrue(command["huntContinuation"])
        self.assertEqual(farmer.summary()["killsByEnemy"],
                         [{"definitionId": 12, "name": "Fixture", "kills": 1}])

    def test_secondary_yields_to_reappearing_primary_without_kill_credit(self):
        hunt = profile()
        hunt["secondaryMonsters"] = [{"id": 18, "name": "Secondary", "aggressive": True}]
        host = Host(result="primary-ready")
        host.s["equipment"] = [{"slot": "Weapon", "id": 1123}]
        farmer = f.Farmer(host, hunt, 60)
        farmer.kite = True
        farmer.last_snapshot = host.s

        outcome = farmer.fight({"Id": 9, "DefinitionId": 18}, allow_opportunity=False)

        self.assertEqual(outcome.kind, f.FightKind.APPROACHED)
        self.assertEqual(farmer.kills, 0)
        command = next(c for c in host.sent if c["op"] == "fight")
        self.assertEqual(command["primaryDefinitions"], [12])

    def test_distant_target_uses_bounded_approach_burst_without_kill_credit(self):
        h = Host(result="approached")
        farmer = f.Farmer(h, profile(), 60)
        self.assertFalse(farmer.fight(dict(Id=8, DefinitionId=12, steps=20)))
        actions = [c for c in h.sent if c["op"] != "observe"]
        self.assertEqual(len(actions), 1)
        self.assertTrue(actions[0]["approachOnly"])
        self.assertEqual(farmer.kills, 0)
        self.assertEqual(farmer.fight_measurements, {})
        h.result = "target-unreachable"
        self.assertFalse(farmer.fight(dict(Id=8, steps=20)))
        self.assertIn(8, farmer.blocked_targets)

    def test_busy_command_waits_for_pending_move_and_retries_without_failure(self):
        h = Host()
        farmer = f.Farmer(h, profile(), 60)
        requests = []
        waits = []
        original = h.request

        def request(c, **kw):
            if c["op"] == "walk":
                requests.append(c)
                if len(requests) == 1:
                    return dict(status="busy")
                h.s["player"].update(X=3, Y=2)
                return dict(status="arrived")
            return original(c, **kw)

        h.request = request
        h.s["pending"] = dict(
            MovePending=True,
            TransitionPending=False,
            PosturePending=False,
            EquipmentPending=False,
            harvestPending=False,
        )

        def settle(seconds):
            waits.append(seconds)
            if len(waits) >= 2:
                h.s["pending"]["MovePending"] = False

        h.cancelled.wait = settle
        self.assertEqual(farmer.walk(dict(x=3, y=2))["player"]["X"], 3)
        self.assertEqual(len(requests), 2)
        self.assertEqual(len(waits), 2)

    def test_easy_monsters_use_hp_and_damage_not_species_or_map(self):
        p = profile()
        p["build"]["attributes"]["MinDamage"] = 139
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "monsters.csv"
            path.write_text(
                "monster_external_id,monster,monster_hp,base_xp\n7,Goat,130,20\n18,Rabbit,50,10\n19,Dragon,9000,500\n20,Unknown,,20\n12,Fixture,10,50\n"
            )
            self.assertEqual(f.easy_monsters(p, path), {7: "Goat", 18: "Rabbit"})

    def test_explicit_empty_secondaries_skip_extra_lookup_and_keep_spawn_watch(self):
        hunt = profile()
        hunt["secondaryMonsters"] = []
        farmer = f.Farmer(Host(), hunt, 60)
        farmer.positioning_destination = lambda snapshot: None
        farmer.target = lambda: self.fail("No secondary lookup was needed.")
        farmer.wait_for_spawn = lambda seconds: {"Id": 22}
        farmer.flow.choose_fallback_work(farmer.host.s, False)
        self.assertEqual(farmer.approach_target, 22)

    def test_configured_kite_secondary_takes_priority_over_exploration(self):
        hunt = profile()
        hunt["combatMode"] = "kite"
        hunt["secondaryMonsters"] = [{"id": 18, "name": "Secondary", "aggressive": True}]
        farmer = f.Farmer(Host(), hunt, 60)
        farmer.kite = True
        secondary = {"Id": 9, "DefinitionId": 18}
        farmer.target = lambda: secondary

        def unexpected_exploration(snapshot):
            self.fail("Exploration ran before checking the configured secondary.")

        farmer.positioning_destination = unexpected_exploration
        farmer.flow.choose_fallback_work(farmer.host.s, False)
        self.assertEqual(farmer.flow.target, secondary)

    def test_secondary_is_selected_before_sitting_and_after_spawning(self):
        for already_present in (True, False):
            h = Host()
            farmer = f.Farmer(h, profile(), 60)
            farmer.easy_monsters = {18: "Rabbit"}
            other = {"Id": 22, "DefinitionId": 18, "name": "Rabbit"}
            now = [0]
            farmer.clock = lambda: now[0]
            original = h.request

            def request(c, **kw):
                if c.get("section") == "hunt-target":
                    self.assertEqual(c["opportunityDefinitions"], [18])
                    return {
                        "status": "observed",
                        "changes": {
                            "available": True,
                            "grouped": True,
                            "mapId": 50,
                            "target": other if already_present or now[0] > 0 else None,
                        },
                    }
                return original(c, **kw)

            h.request = request
            h.cancelled.wait = lambda seconds: now.__setitem__(0, now[0] + seconds)
            self.assertEqual(farmer.wait_for_spawn(), other)
            self.assertEqual(any(c["op"] == "sit" for c in h.sent), not already_present)
            self.assertFalse(any(c["op"] == "stand" for c in h.sent))

    def test_unapproved_opportunity_is_never_attacked(self):
        h = Host()
        farmer = f.Farmer(h, profile(), 60)
        h.request = lambda *a, **k: {
            "status": "opportunity",
            "changes": {
                "opportunityTarget": {"Id": 9, "DefinitionId": 999, "name": "Dragon"}
            },
        }
        with self.assertRaisesRegex(f.Error, "Unexpected opportunistic"):
            farmer.fight({"Id": 8})
        self.assertEqual(farmer.kills, 0)

    def test_blocked_profile_cannot_start(self):
        with self.assertRaises(f.Error):
            f.validate({"version": 1, "status": "blocked", "reason": "unmeasured"})

    def test_profile_requires_measured_cycles(self):
        p = profile()
        f.validate(p)
        for key, value in [
            ("kills", 2),
            ("seconds", 119),
            ("deaths", 1),
            ("lootConfirmed", False),
            ("restFraction", 0.5),
        ]:
            q = copy.deepcopy(p)
            q["benchmark"][key] = value
            with self.assertRaises(f.Error):
                f.validate(q)

    def test_map_paths_work_without_python39_path_api(self):
        from unittest.mock import patch

        with patch.object(Path, "is_relative_to", None, create=True):
            f.validate(profile())
            for name in (
                "../outside.emf",
                ".local/../outside.emf",
                ".local-other/map.emf",
            ):
                p = profile()
                p["mapFiles"] = {name: "a" * 64}
                with self.assertRaises(f.Error):
                    f.validate(p)

    def test_expired_profile(self):
        p = profile()
        p["expiresAt"] = 1
        with self.assertRaises(f.Error):
            f.validate(p)

    def test_stale_build_and_low_health_fail_before_mutation(self):
        for key, value in [("Hp", 69), ("MaxHp", 99)]:
            h = Host()
            h.s["player"][key] = value
            with self.assertRaises(f.Error):
                f.Farmer(h, profile(), 60).state()
            self.assertTrue(all(c["op"] == "observe" for c in h.sent))

    def test_level_up_hp_gain_continues_and_scales_thresholds_without_changing_validation(
        self,
    ):
        p = profile()
        p["healthPolicy"] = dict(
            startPercent=25,
            resumePercent=75,
            reserveHp=14,
            measuredLossHp=7,
            sampleKills=3,
            evidence="fixture",
        )
        original = copy.deepcopy(p)
        h = Host()
        farmer = f.Farmer(h, p, 60)
        h.s["player"].update(MaxHp=110, Hp=110)
        farmer.state()
        self.assertEqual(farmer.health_limits(), dict(start=28, resume=83, reserve=16))
        farmer.action("fight", target=7)
        self.assertEqual(h.sent[-1]["minFightHp"], 28)
        self.assertEqual(p, original)
        self.assertTrue(f.compatible_build(f.signature(h.s), p["build"]))

    def test_compatible_stat_gains_reject_gear_and_weaker_stats(self):
        base = f.signature(state())
        live = copy.deepcopy(base)
        live["maxHp"] = 110
        live["attributes"]["Armor"] = 11
        self.assertTrue(f.compatible_build(live, base))
        live["attributes"]["Armor"] = 9
        self.assertFalse(f.compatible_build(live, base))
        live = copy.deepcopy(base)
        live["equipment"][0]["id"] = 123
        self.assertFalse(f.compatible_build(live, base))

    def test_point_values_are_ignored_and_not_recorded_in_build_signature(self):
        baseline = state()
        baseline["attributes"]["Strength"] = 10
        baseline["attributes"]["UnspentPoints"] = 5
        live = copy.deepcopy(baseline)
        live["attributes"]["Strength"] = 1
        live["attributes"]["UnspentPoints"] = 0
        self.assertEqual(f.signature(live), f.signature(baseline))
        legacy = copy.deepcopy(f.signature(baseline))
        legacy["attributes"].update(Strength=99, UnspentPoints=100)
        self.assertTrue(f.compatible_build(f.signature(live), legacy))
        legacy["attributes"]["Armor"] = 11
        self.assertFalse(f.compatible_build(f.signature(live), legacy))

    def test_paused_build_still_updates_observed_counters_and_logs_reason(self):
        h = Host()
        p = profile()
        h.s["attributes"]["Armor"] = 9
        farmer = f.Farmer(h, p, 60)
        observations, diagnostics = [], []
        farmer.observer = lambda snapshot, counts: observations.append(snapshot)
        h.diagnostic = lambda kind, data: diagnostics.append((kind, data))
        h.cancelled.wait = lambda seconds: None
        farmer.flow.tick()
        farmer.flow.tick()
        self.assertGreaterEqual(len(observations), 2)  # State and decision updates share the observer.
        pauses = [data for kind, data in diagnostics if kind == "pause"]
        self.assertEqual(len(pauses), 1)
        self.assertIn("Armor 10 -> 9", pauses[0]["cause"])
        self.assertTrue(all(c["op"] == "observe" for c in h.sent))

    def test_verified_weapon_change_resumes_and_keeps_validation_immutable(self):
        p = profile()
        p["build"]["attributes"].update(MinDamage=139, MaxDamage=158,
                                         Accuracy=100, Evade=20)
        original = copy.deepcopy(p)
        h = Host()
        h.s["attributes"] = dict(p["build"]["attributes"], MinDamage=137, MaxDamage=156)
        h.s["equipment"][0]["id"] = 1026
        farmer = f.Farmer(h, p, 60)
        farmer.observed_fight_loss = 7
        diagnostics = []
        h.diagnostic = lambda kind, data: diagnostics.append(kind)
        farmer.state()
        self.assertTrue(farmer.flow.force_recovery)
        self.assertEqual(farmer.observed_fight_loss, 7)
        self.assertEqual(p, original)
        farmer.flow.force_recovery = False
        farmer.state()
        self.assertFalse(farmer.flow.force_recovery)
        self.assertEqual(diagnostics.count("build-adapted"), 1)
        # Arrival must accept the same observed build, rather than reintroducing
        # the pause when the shared router reaches the hunt map.
        f.check_state(h.s, p, allow_build_change=True)
        with self.assertRaises(f.Error):
            f.check_state(h.s, p)  # Publication compatibility remains strict.

    def test_changed_build_routes_into_hunt_and_starts_new_measurement_trial(self):
        from unittest.mock import patch
        from playthrough.automation.farming import hunt_manager
        from playthrough.automation.farming import hunts

        p = profile()
        p["build"]["attributes"].update(MinDamage=139, MaxDamage=158,
                                         Accuracy=100, Evade=20)
        h = Host()
        h.s["attributes"] = dict(p["build"]["attributes"], MinDamage=137, MaxDamage=156)
        h.s["equipment"][0]["id"] = 1026
        farmer = f.Farmer(h, p, 60)
        manager = object.__new__(f.HuntManager)
        manager.location_selector = LocationSelector()
        manager.clock = time.monotonic
        manager.last_tick = manager.clock()
        manager.trials, manager.live_builds = {}, {}
        manager.switches = 0
        manager.competition = hunts.Competition()
        manager.path = Path("/synthetic")
        manager.set_build(p, p["build"])
        old_trial = manager.trial(p)
        farmer.hunt_manager = manager
        farmer.state()
        self.assertIsNot(manager.trial(p), old_trial)
        self.assertEqual(old_trial["build"], p["build"])
        self.assertEqual(manager.trial(p)["build"]["equipment"][0]["id"], 1026)
        with patch.object(hunt_manager, "maps_match"), patch.object(hunt_manager, "save"):
            manager.adopt(farmer, copy.deepcopy(p), h.s)
        farmer.target = lambda: dict(Id=8, DefinitionId=12)
        manager.consider = lambda *args: None
        farmer.flow.tick()  # Check includes health and selects the next action.
        self.assertEqual(farmer.phase, "act")
        farmer.action("fight", target=7)
        self.assertEqual(h.sent[-1]["op"], "fight")

    def test_build_adaptation_requires_complete_armed_settled_observation(self):
        p = profile()
        for change in ("missing-stat", "unarmed", "equipment-pending"):
            h = Host()
            h.s["attributes"].update(MinDamage=137, MaxDamage=156,
                                      Accuracy=100, Evade=20)
            h.s["equipment"][0]["id"] = 1026
            if change == "missing-stat":
                del h.s["attributes"]["Accuracy"]
            elif change == "unarmed":
                h.s["equipment"][0]["id"] = 0
            else:
                h.s["pending"] = dict(EquipmentPending=True)
            farmer = f.Farmer(h, p, 60)
            with self.subTest(change=change), self.assertRaises(f.Error):
                farmer.state()
            self.assertEqual(farmer.live_build, p["build"])
            self.assertTrue(all(c["op"] == "observe" for c in h.sent))

    def test_health_measurements_are_separated_by_live_build_after_level_up(self):
        p = profile()
        manager = object.__new__(f.HuntManager)
        manager.location_selector = LocationSelector()
        manager.trials = {}
        manager.live_builds = {}
        manager.set_build(p, p["build"])
        old = manager.trial(p)
        new = copy.deepcopy(p["build"])
        new["maxHp"] = 110
        manager.set_build(p, new)
        current = manager.trial(p)
        self.assertIsNot(old, current)
        self.assertEqual(old["build"]["maxHp"], 100)
        self.assertEqual(current["build"]["maxHp"], 110)
        self.assertEqual(len(manager.trials), 2)

    def test_full_bag_skips_loot_but_keeps_farming(self):
        h = Host()
        h.s["inventory"]["Weight"] = 97
        h.s["nearby"]["items"] = [dict(Id=9, X=2, Y=3, Amount=1)]
        farmer = f.Farmer(h, profile(), 60)
        farmer.loot()
        self.assertFalse(any(c["op"] == "pickup" for c in h.sent))
        self.assertTrue(farmer.fight(dict(Id=8, DefinitionId=12)))
        self.assertEqual(farmer.kills, 1)

    def test_pickup_confirmation_counts_and_removes(self):
        h = Host()
        h.s["nearby"]["items"] = [{"Id": 9, "X": 2, "Y": 3, "name": "Eon", "Amount": 5}]
        farmer = f.Farmer(h, profile(), 60)
        farmer.loot()
        self.assertEqual(farmer.pickups, 1)
        self.assertEqual(sum(c["op"] == "pickup" for c in h.sent), 1)

    def test_ambiguous_pickup_never_replayed(self):
        h = Host(result="unconfirmed")
        h.s["nearby"]["items"] = [{"Id": 9, "X": 2, "Y": 3, "name": "Eon", "Amount": 5}]
        farmer = f.Farmer(h, profile(), 60)
        farmer.loot()
        farmer.loot()
        self.assertEqual(farmer.pickups, 0)
        self.assertEqual(sum(c["op"] == "pickup" for c in h.sent), 1)
        self.assertEqual(len(farmer.uncertain_pickups), 1)

    def test_server_route_selection_overrides_coordinate_nearest(self):
        h = Host()
        farmer = f.Farmer(h, profile(), 60)
        selected = {"Id": 22, "DefinitionId": 12, "name": "Fixture", "steps": 4}
        h.request = lambda *args, **kw: {
            "status": "observed",
            "changes": {
                "available": True,
                "grouped": True,
                "mapId": 50,
                "target": selected,
            },
        }
        self.assertEqual(farmer.target()["Id"], 22)
        h.request = lambda *args, **kw: {
            "status": "observed",
            "changes": {"available": False},
        }
        with self.assertRaises(f.Error):
            farmer.target()
        h.request = lambda *args, **kw: {
            "status": "observed",
            "changes": {
                "available": True,
                "grouped": True,
                "mapId": 51,
                "target": selected,
            },
        }
        with self.assertRaises(f.Error):
            farmer.target()

    def test_timeout_prevents_actions(self):
        h = Host()
        farmer = f.Farmer(h, profile(), 0)
        with self.assertRaises(f.Error):
            farmer.action("fight", target=1)
        self.assertEqual(h.sent, [])

    def test_wrong_route_end_rejected(self):
        p = profile()
        p["routes"] = {
            "1": [{"op": "walk", "mapId": 1, "arrivalMap": 2, "x": 1, "y": 1}]
        }
        with self.assertRaises(f.Error):
            f.validate(p)

    def test_atomic_profile_write(self):
        with tempfile.TemporaryDirectory() as d:
            p = Path(d) / "profile.json"
            f.save(p, {"status": "blocked"})
            self.assertEqual(json.loads(p.read_text()), {"status": "blocked"})
            self.assertEqual(len(list(Path(d).iterdir())), 1)

    def test_changed_map_refuses(self):
        p = profile()
        p["mapFiles"] = {"playthrough/automation/farming/farm.py": "0" * 64}
        with self.assertRaises(f.Error):
            f.maps_match(p)

    def test_wrong_monster_is_never_attacked(self):
        h = Host()
        h.s["nearby"]["npcs"] = [
            {
                "Id": 9,
                "DefinitionId": 999,
                "name": "Fixture",
                "dead": False,
                "HealthPercent": 100,
                "X": 2,
                "Y": 3,
            }
        ]
        farmer = f.Farmer(h, profile(), 60)

        def end_wait(_):
            h.cancelled.set()

        h.cancelled.wait = end_wait
        with self.assertRaises(f.Error):
            farmer.run()
        self.assertFalse(any(c["op"] == "fight" for c in h.sent))

    def test_confirmed_kill_followed_by_loot(self):
        h = Host()
        h.s["nearby"]["npcs"] = [
            {
                "Id": 9,
                "DefinitionId": 12,
                "name": "Fixture",
                "dead": False,
                "HealthPercent": 100,
                "X": 2,
                "Y": 3,
            }
        ]
        original = h.request

        def request(command, **kw):
            result = original(command, **kw)
            if command["op"] == "fight":
                h.s["nearby"]["npcs"] = []
                h.s["nearby"]["items"] = [
                    {"Id": 8, "X": 2, "Y": 3, "name": "Eon", "Amount": 1}
                ]
            if command["op"] == "loot-end":
                h.cancelled.set()
            return result

        h.request = request
        farmer = f.Farmer(h, profile(), 60)
        with self.assertRaises(f.Error):
            farmer.run()
        self.assertEqual((farmer.kills, farmer.pickups), (1, 1))
        loot_commands = [c["op"] for c in h.sent if c["op"] in ("pickup", "loot-end")]
        self.assertEqual(loot_commands, ["pickup", "loot-end"])

    def test_full_recovery_trial_preserves_normal_threshold(self):
        h = Host()
        h.s["player"]["Hp"] = 98
        farmer = f.Farmer(h, profile(), 60)
        farmer.recover(h.s)
        self.assertFalse(any(c["op"] == "sit" for c in h.sent))
        original = h.request

        def request(command, **kw):
            reply = original(command, **kw)
            if command["op"] == "sit":
                h.s["player"]["Hp"] = 100
            return reply

        h.request = request
        h.cancelled.wait = lambda _: False
        farmer.recover(h.s, full=True)
        self.assertEqual(
            [c["op"] for c in h.sent if c["op"] != "observe"], ["sit"]
        )

    def test_recovery_sits_in_place_instead_of_walking_to_distant_rest_tile(self):
        h = Host()
        p = profile()
        p["recovery"] = {"x": 40, "y": 20}
        h.s["player"]["Hp"] = 80
        farmer = f.Farmer(h, p, 600)
        h.cancelled.wait = lambda _: h.s["player"].update(Hp=95)
        farmer.recover(farmer.state())
        self.assertEqual(
            [c["op"] for c in h.sent if c["op"] != "observe"], ["sit"]
        )
        self.assertEqual((h.s["player"]["X"], h.s["player"]["Y"]), (2, 2))

    def test_unsuitable_recovery_position_is_rechecked_without_walking(self):
        p = profile()
        p.pop("recovery")
        f.validate(p)
        h = Host()
        h.s["player"]["Hp"] = 80
        now = [0]
        farmer = f.Farmer(h, p, 600, clock=lambda: now[0])
        farmer.safe_rest_site = lambda s: now[0] >= 2
        farmer.walk = lambda point: self.fail("Recovery must not walk to a fixed spot")

        def heal(seconds):
            now[0] += seconds
            if now[0] >= 3:
                h.s["player"]["Hp"] = 95

        h.cancelled.wait = heal
        farmer.recover(farmer.state())
        self.assertGreaterEqual(now[0], 3)
        self.assertEqual(
            [c["op"] for c in h.sent if c["op"] != "observe"], ["sit"]
        )

    def test_recovery_continues_past_two_minutes_while_hp_increases(self):
        h = Host()
        p = profile()
        now = [0]
        p["healthPolicy"] = dict(
            startPercent=25,
            resumePercent=95,
            reserveHp=14,
            measuredLossHp=7,
            sampleKills=3,
            evidence="fixture",
        )
        h.s["player"]["Hp"] = 25
        farmer = f.Farmer(h, p, 1000, clock=lambda: now[0])

        def heal(_):
            now[0] += 30
            h.s["player"]["Hp"] += 5

        h.cancelled.wait = heal
        farmer.recover(farmer.state())
        self.assertEqual(now[0], 420)
        self.assertEqual(h.s["player"]["Hp"], 95)
        self.assertEqual(farmer.rest_seconds, 420)
        self.assertIsNone(farmer.recovery_started)
        self.assertEqual(
            [c["op"] for c in h.sent if c["op"] != "observe"], ["sit"]
        )

    def test_recovery_stall_timer_resets_on_health_gain(self):
        h = Host()
        now = [0]
        h.s["player"]["Hp"] = 80
        farmer = f.Farmer(h, profile(), 1000, clock=lambda: now[0])

        def wait(_):
            now[0] += 30
            if now[0] == 90:
                h.s["player"]["Hp"] += 1
            if now[0] == 240:
                h.s["player"]["Hp"] = 95

        h.cancelled.wait = wait
        farmer.recover(farmer.state())
        self.assertEqual(now[0], 240)
        self.assertEqual(
            [c["op"] for c in h.sent if c["op"] != "observe"], ["sit", "stand", "sit"]
        )

    def test_recovery_yields_to_reconciliation_when_damage_is_observed(self):
        h = Host()
        h.s["player"]["Hp"] = 85
        farmer = f.Farmer(h, profile(), 1000)
        h.cancelled.wait = lambda _: h.s["player"].update(Hp=84)
        with self.assertRaisesRegex(f.Error, "danger"):
            farmer.recover(farmer.state())

    def test_threatened_recovery_never_sits(self):
        h = Host()
        h.s["player"]["Hp"] = 80
        h.s["nearby"]["npcs"] = [{"Id": 9, "aggressive": True, "dead": False}]
        farmer = f.Farmer(h, profile(), 60)
        with self.assertRaises(f.Error):
            farmer.recover(h.s)
        self.assertFalse(any(c["op"] == "sit" for c in h.sent))


if __name__ == "__main__":
    unittest.main()

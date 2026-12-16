"""Failure recovery sequences, including death, partial travel and no replay."""
from playthrough.automation.gathering import session
from playthrough.automation.common.locations import LocationSelector

from playthrough.automation.farming import retry_policy
import copy
from pathlib import Path
from types import SimpleNamespace
import unittest
from unittest.mock import patch

from playthrough.automation.tests.test_farm import f, Host, profile, state
from playthrough.automation.farming.flow import FarmState
from playthrough.automation.farming.outcomes import ActionError, RecoveryNeeded, StateUnavailable, RunStopped, SessionRefreshNeeded
from playthrough.automation.farming import hunt_manager
from playthrough.automation.farming import hunts
from playthrough.automation.farming import session


def measured_profile():
    p = profile()
    p["healthPolicy"] = dict(
        startPercent=25,
        resumePercent=75,
        reserveHp=14,
        measuredLossHp=7,
        sampleKills=3,
        evidence="fixture",
    )
    return p


class Tests(unittest.TestCase):
    def farmer(self):
        self.now = 0
        host = Host()
        host.s["pending"] = {}
        host.s["issues"] = {}
        host.death_revision = 0
        host.cancelled.wait = lambda seconds: setattr(self, "now", self.now + seconds)
        host.travel_to = lambda start, end: host.s.update(map=end)
        return f.Farmer(host, measured_profile(), 1000, clock=lambda: self.now)

    def test_tactical_and_emergency_room_recovery_use_distinct_health_targets(self):
        farmer = self.farmer()
        snap = farmer.host.s
        farmer.profile.update(mapId=snap['map'], fixedCornerPull=True, minPullHealthPercent=85,
                              roomRecovery={'retreatPercent':50,'resumePercent':100})
        snap['player'].update(Hp=770, MaxHp=920)
        with patch.object(farmer, 'health_limits', return_value=dict(start=460,resume=920,reserve=100)), patch.object(
                farmer, 'recover', return_value=snap) as recover:
            farmer.flow.force_recovery=True
            farmer.flow.prepare_health(snap)
            recover.assert_called_once_with(snap, for_pull=True)
            self.assertFalse(farmer.flow.healing_to_resume)
            snap['player']['Hp']=440
            farmer.flow.prepare_health(snap)
            self.assertTrue(farmer.flow.healing_to_resume)
            snap['player']['Hp']=810
            farmer.flow.prepare_health(snap)
            recover.assert_called_with(snap, resume=True)

    def test_pull_recovery_sits_until_pull_floor_without_a_potion(self):
        farmer = self.farmer()
        farmer.profile['minPullHealthPercent'] = 85
        initial = farmer.host.s
        initial['player'].update(Hp=741, MaxHp=920, Sitting=False)
        initial['safety'] = {'immediateDanger': False}
        rested = copy.deepcopy(initial)
        rested['player'].update(Hp=782, Sitting=True)
        with patch.object(farmer, 'safe_rest_site', return_value=True), patch.object(
                farmer, 'state', return_value=rested), patch.object(farmer, 'action') as action:
            self.assertIs(farmer.recover(initial, for_pull=True), rested)
            action.assert_called_once_with('sit', mapId=initial['map'])

    def test_shutdown_death_is_counted_once_even_after_action_loop_exits(self):
        farmer=self.farmer()
        self.assertFalse(farmer.reconciliation.reconcile_shutdown_death())
        farmer.host.death_revision=1
        self.assertTrue(farmer.reconciliation.reconcile_shutdown_death())
        self.assertFalse(farmer.reconciliation.reconcile_shutdown_death())
        self.assertEqual(farmer.deaths,1)

    def test_respawn_with_unconfirmed_inventory_refreshes_without_another_write(self):
        farmer = self.farmer()
        farmer.reconciliation.begin("player-dead")
        farmer.host.s["inventory"]["unsupported"] = True
        with self.assertRaisesRegex(SessionRefreshNeeded, "Inventory is unconfirmed after respawn"):
            farmer.state(at_hunt=False, allow_low_health=True)

    def test_native_separation_does_not_latch_visible_aggressive_as_danger(self):
        from playthrough.automation.farming.resting import has_threats
        snapshot=dict(safety=dict(immediateDanger=False),nearby=dict(npcs=[dict(aggressive=True,dead=False)]))
        self.assertFalse(has_threats(snapshot))
        snapshot['safety']['immediateDanger']=True
        self.assertTrue(has_threats(snapshot))
        snapshot['safety']['immediateDanger']=None
        self.assertTrue(has_threats(snapshot))

    def test_unsupported_loot_skips_pickups_but_allows_combat(self):
        farmer = self.farmer()
        farmer.host.s["issues"] = {"GroundItemIssue": "Unsupported ground item layout"}
        farmer.host.s["nearby"]["items"] = [dict(Id=8, X=2, Y=2, Amount=1)]
        farmer.loot()
        self.assertFalse(farmer.loot_available)
        self.assertFalse(any(c["op"] == "pickup" for c in farmer.host.sent))
        farmer.action("fight", target=12)
        self.assertEqual(farmer.host.sent[-1]["op"], "fight")
        farmer.host.s["issues"] = {}
        farmer.state()
        self.assertTrue(farmer.loot_available)

    def test_persistent_combat_issue_refreshes_after_settled_grace(self):
        farmer = self.farmer()
        farmer.host.s["issues"] = {"NpcCombatIssue": "Unsupported attack record"}
        with self.assertRaises(StateUnavailable):
            farmer.state()
        self.now = 15
        farmer.host.s["pending"] = {"MovePending": True}
        with self.assertRaises(StateUnavailable):
            farmer.state()
        farmer.host.s["pending"] = {}
        with self.assertRaises(SessionRefreshNeeded):
            farmer.state()
        self.assertTrue(all(c["op"] == "observe" for c in farmer.host.sent))

    def test_transient_combat_issue_clears_its_timer(self):
        farmer = self.farmer()
        farmer.host.s["issues"] = {"NpcCombatIssue": "Unsupported attack record"}
        with self.assertRaises(StateUnavailable):
            farmer.state()
        self.now = 12
        farmer.host.s["issues"] = {}
        farmer.state()
        self.now = 20
        farmer.host.s["issues"] = {"NpcCombatIssue": "Unsupported attack record"}
        with self.assertRaises(StateUnavailable):
            farmer.state()
        self.assertEqual(farmer.combat_issue_since, 20)

    def test_challenge_lock_never_uses_combat_refresh(self):
        farmer = self.farmer()
        farmer.host.s["issues"] = dict(CutsceneInputLocked=True, NpcCombatIssue="Unsupported attack record")
        for self.now in (0, 30, 300):
            with self.assertRaises(StateUnavailable):
                farmer.state()
            self.assertIsNone(farmer.combat_issue_since)

    def tick(self, farmer, count=1):
        with patch.object(f.route, "emit"):
            for _ in range(count):
                farmer.flow.tick()

    def advance_until(self, farmer, predicate, maximum=30):
        for _ in range(maximum):
            if predicate():
                return
            self.tick(farmer)
        self.fail("Flow did not reach the expected condition")

    def resume(self, farmer):
        self.advance_until(
            farmer,
            lambda: not farmer.reconciliation.awaiting_respawn
            and farmer.flow.relocator.plan is None
            and farmer.flow.current == FarmState.CHECK,
        )

    def test_death_waits_without_input_then_returns_after_ten_kills(self):
        farmer = self.farmer()
        farmer.life_kills = 10
        farmer.host.s["player"]["Hp"] = 0
        self.tick(farmer, 3)
        self.assertEqual(farmer.deaths, 1)
        self.assertEqual(farmer.life_kills, 0)
        self.assertEqual(farmer.flow.current, FarmState.CHECK)
        self.assertFalse(any(c["op"] != "observe" for c in farmer.host.sent))
        farmer.host.s["map"] = 21
        farmer.host.s["player"]["Hp"] = 100
        moves = []

        def travel(start, end):
            moves.append((start, end))
            farmer.host.s["map"] = end

        farmer.host.travel_to = travel
        self.resume(farmer)
        self.assertEqual(moves, [(21, 50)])
        self.assertEqual(farmer.flow.current, FarmState.CHECK)
        self.assertEqual(farmer.deaths, 1)

    def test_early_death_uses_next_eligible_hunt_and_commits_only_at_arrival(self):
        farmer = self.farmer()
        alternative = copy.deepcopy(farmer.profile)
        alternative["mapId"] = 51
        choices = []
        adopted = []

        def choose(current, respawn):
            choices.append(respawn)
            return alternative

        def adopt(farmer, destination, arrival):
            adopted.append(arrival["map"])
            farmer.profile = copy.deepcopy(destination)

        farmer.hunt_manager = SimpleNamespace(
            trial=lambda p: self.trial, after_death=choose, adopt=adopt
        )
        self.trial = {"fightMeasurements": {}}
        farmer.hunt_manager.tick = lambda p: None
        farmer.hunt_manager.set_build = lambda *args: None
        farmer.life_kills = 9
        farmer.host.s["player"]["Hp"] = 0
        self.tick(farmer)
        farmer.host.s["map"] = 21
        farmer.host.s["player"]["Hp"] = 100
        self.tick(farmer)
        self.assertEqual(choices, [21])
        self.assertEqual(farmer.profile["mapId"], 50)
        self.assertEqual(adopted, [])
        self.resume(farmer)
        self.assertEqual(adopted, [51])
        self.assertEqual(farmer.profile["mapId"], 51)
        self.assertEqual(self.trial["deaths"], 1)

    def test_death_notification_survives_respawn_before_next_observation(self):
        farmer = self.farmer()
        farmer.host.death_revision = 1
        self.tick(farmer)
        self.resume(farmer)
        self.assertEqual(farmer.deaths, 1)
        self.assertEqual(farmer.flow.current, FarmState.CHECK)
        self.tick(farmer)
        self.assertEqual(farmer.deaths, 1)

    def test_new_death_during_return_is_counted_and_reselects_again(self):
        farmer = self.farmer()
        farmer.host.s["player"]["Hp"] = 0
        self.tick(farmer, 2)
        farmer.host.s["player"]["Hp"] = 100
        farmer.host.s["map"] = 21
        self.advance_until(farmer, lambda: farmer.flow.current == FarmState.ACT)
        farmer.host.s["player"]["Hp"] = 0
        self.tick(farmer, 2)
        self.assertEqual(farmer.deaths, 2)
        self.assertTrue(farmer.reconciliation.choose_after_death)

    def test_lethal_damage_does_not_make_the_new_life_health_gate_impossible(self):
        farmer = self.farmer()
        farmer.observed_fight_loss = 100
        self.assertGreater(farmer.health_limits()["start"], 100)
        farmer.host.s["player"]["Hp"] = 0
        self.tick(farmer)
        self.assertEqual(farmer.observed_fight_loss, 0)
        farmer.host.s["player"]["Hp"] = 75
        self.resume(farmer)
        self.assertEqual(farmer.health_limits()["start"], 25)

    def test_low_hp_heals_without_looting_or_attempting_a_fight(self):
        farmer = self.farmer()
        farmer.host.s["player"]["Hp"] = 9

        def heal(seconds):
            self.now += seconds
            farmer.host.s["player"]["Hp"] = 75

        farmer.host.cancelled.wait = heal
        self.tick(farmer, 2)
        actions = [c["op"] for c in farmer.host.sent if c["op"] != "observe"]
        self.assertEqual(actions, ["sit"])
        self.assertEqual(farmer.flow.current, FarmState.CHECK)

    def test_existing_seated_recovery_does_not_stand_and_sit_again(self):
        farmer = self.farmer()
        farmer.host.s["player"].update(Hp=25, Sitting=True)

        def heal(seconds):
            self.now += seconds
            farmer.host.s["player"]["Hp"] = 75

        farmer.host.cancelled.wait = heal
        farmer.recover(farmer.state())
        actions = [c["op"] for c in farmer.host.sent if c["op"] != "observe"]
        self.assertEqual(actions, [])

    def test_same_healing_routine_uses_the_observed_respawn_map(self):
        farmer = self.farmer()
        farmer.host.s["map"] = 21
        farmer.host.s["player"]["Hp"] = 25

        def heal(seconds):
            self.now += seconds
            farmer.host.s["player"]["Hp"] = 75

        farmer.host.cancelled.wait = heal
        farmer.recover(farmer.state(at_hunt=False, allow_low_health=True), resume=True)
        commands = [c for c in farmer.host.sent if c["op"] != "observe"]
        self.assertEqual(
            [(c["op"], c["mapId"]) for c in commands], [("sit", 21)]
        )
        self.assertEqual(farmer.profile["mapId"], 50)

    def test_interrupted_healing_counts_elapsed_time_and_clears_active_timer(self):
        farmer = self.farmer()
        farmer.host.s["player"]["Hp"] = 25

        def damage(seconds):
            self.now += 3
            farmer.host.s["player"]["Hp"] = 24

        farmer.host.cancelled.wait = damage
        with self.assertRaises(RecoveryNeeded):
            farmer.recover(farmer.state())
        self.assertEqual(farmer.rest_seconds, 3)
        self.assertIsNone(farmer.recovery_started)

    def test_busy_controller_is_reconciled_before_new_actions(self):
        farmer = self.farmer()
        farmer.flow.current = FarmState.CHECK
        farmer.host.s["pending"] = dict(controllerAction="fight")
        self.tick(farmer, 2)
        self.assertEqual(farmer.flow.current, FarmState.CHECK)
        self.assertEqual(farmer.host.sent, [])
        farmer.host.s["pending"] = {}
        self.tick(farmer)
        self.assertEqual(farmer.flow.current, FarmState.CHECK)

    def test_unconfirmed_posture_refreshes_without_replay_or_healing_watchdog_reset(self):
        for operation in ('sit','stand'):
            with self.subTest(operation=operation):
                farmer=self.farmer()
                error=ActionError(operation,dict(status='unconfirmed'))
                with self.assertRaisesRegex(SessionRefreshNeeded,'Posture was not confirmed'):
                    farmer.reconciliation.action_failed(error)
                self.assertEqual(farmer.host.sent,[])
                self.assertEqual(farmer.kills,0)

    def test_pending_pickup_never_resends_or_counts_after_clearing(self):
        farmer = self.farmer()
        drop = dict(Id=9, X=2, Y=3, Amount=1)
        farmer.host.s["nearby"]["items"] = [drop]
        original_request = farmer.host.request

        def request(command, **kwargs):
            result = original_request(command, **kwargs)
            if command["op"] == "pickup":
                farmer.host.s["pending"] = dict(PendingPickup=9)
            return result

        farmer.host.request = request
        farmer.host.result = "unconfirmed"
        from playthrough.automation.farming.outcomes import FightKind, FightOutcome
        farmer.flow.current = FarmState.ACT
        farmer.flow.target = dict(Id=8, DefinitionId=12)
        farmer.fight = lambda *args, **kwargs: FightOutcome(FightKind.KILLED)
        original_state = farmer.state
        # The drop appears after the simulated kill, not in its pre-fight snapshot.
        def before_fight(**kwargs):
            farmer.state = original_state
            snapshot = original_state(**kwargs)
            snapshot["nearby"]["items"] = []
            return snapshot
        farmer.state = before_fight
        self.tick(farmer, 2)
        self.assertEqual(farmer.flow.current, FarmState.CHECK)
        farmer.host.s["pending"] = {}
        farmer.host.result = "confirmed"
        self.tick(farmer, 3)
        self.assertEqual(len([c for c in farmer.host.sent if c["op"] == "pickup"]), 1)
        self.assertEqual(farmer.pickups, 0)
        self.assertIn(farmer.drop_identity(drop), farmer.uncertain_pickups)

    def test_repeated_settled_walk_failures_refresh_after_a_minute(self):
        farmer = self.farmer()
        snapshot = farmer.state()
        farmer.reconciliation.movement_failed(snapshot)
        farmer.reconciliation.movement_failed(snapshot)
        self.now = 59
        farmer.state()
        self.now = 60
        with self.assertRaises(SessionRefreshNeeded):
            farmer.state()

    def test_idle_waiting_and_pending_actions_do_not_trigger_movement_refresh(self):
        farmer = self.farmer()
        self.now = 120
        snapshot = farmer.state()
        farmer.reconciliation.movement_failed(snapshot)
        farmer.reconciliation.movement_failed(snapshot)
        self.now = 181
        farmer.host.s["pending"] = dict(MovePending=True)
        farmer.state()
        farmer.host.s["pending"] = {}
        farmer.host.s["player"]["Sitting"] = True
        farmer.state()
        farmer.host.s["player"]["X"] += 1
        farmer.host.s["player"]["Sitting"] = False
        farmer.state()
        self.assertEqual(farmer.reconciliation.movement_failures, 0)
        self.now = 999
        farmer.state()

    def test_combat_progress_clears_stale_movement_failures(self):
        farmer = self.farmer()
        snapshot = farmer.state()
        farmer.reconciliation.movement_failed(snapshot)
        farmer.reconciliation.movement_failed(snapshot)
        farmer.kills += 1
        self.now = 61
        farmer.state()
        self.assertEqual(farmer.reconciliation.movement_failures, 0)

    def test_partial_return_route_replans_from_actual_map(self):
        farmer = self.farmer()
        farmer.host.s["map"] = 21
        attempts = []

        def travel(start, end):
            attempts.append((start, end))
            if start == 21:
                farmer.host.s["map"] = 15
                raise f.Error("Refused later route step")
            farmer.host.s["map"] = end

        farmer.host.travel_to = travel
        self.tick(farmer, 3)
        self.assertEqual(attempts, [(21, 50)])
        self.now += 15
        self.advance_until(farmer, lambda: farmer.host.s["map"] == 50)
        self.assertEqual(attempts, [(21, 50), (15, 50)])
        self.assertEqual(farmer.flow.current, FarmState.CHECK)

    def test_no_route_keeps_waiting_with_backoff_and_manual_stop_works(self):
        farmer = self.farmer()
        farmer.host.s["map"] = 21
        attempts = []

        def travel(*args):
            attempts.append(args)
            raise f.Error("No validated route")

        farmer.host.travel_to = travel
        self.tick(farmer, 6)
        self.assertEqual(len(attempts), 1)
        self.assertEqual(farmer.flow.current, FarmState.CHECK)
        self.assertIn("No validated route", farmer.flow.relocator.wait_reason)
        self.assertIn("No validated route", farmer.reconciliation.reason)
        farmer.host.cancelled.set()
        with self.assertRaises(RunStopped):
            self.tick(farmer)

    def test_route_backoff_does_not_announce_travel_or_retry(self):
        from unittest.mock import Mock
        farmer=self.farmer()
        farmer.host.s['map']=21
        farmer.host.travel_to=Mock(side_effect=f.Error('No validated route'))
        self.tick(farmer,3)
        farmer.explain=Mock()
        self.tick(farmer,4)
        self.assertEqual(farmer.host.travel_to.call_count,1)
        self.assertFalse(any(call.args[0]=='relocating' for call in farmer.explain.call_args_list))

    def test_atlantis_neptune_return_route_is_published(self):
        steps=f.route.destination_route(400,392)
        self.assertEqual([(s['mapId'],s['arrivalMap']) for s in steps if s['mapId']!=s['arrivalMap']],[(400,394),(394,393),(393,392)])

    def test_changed_build_pauses_without_actions_and_resumes_when_restored(self):
        farmer = self.farmer()
        farmer.host.s["attributes"]["Armor"] = 1
        self.tick(farmer, 2)
        self.assertEqual(farmer.flow.current, FarmState.CHECK)
        self.assertFalse(any(c["op"] not in ("observe", "sit") for c in farmer.host.sent))
        farmer.host.s["attributes"]["Armor"] = 10
        self.tick(farmer)
        self.assertEqual(farmer.flow.current, FarmState.CHECK)

    def test_interrupted_fight_gets_no_kill_credit_and_defers_target(self):
        farmer = self.farmer()
        original=farmer.host.request
        def request(command,**kwargs):
            farmer.host.result="unconfirmed" if command['op']=='fight' else "confirmed"
            return original(command,**kwargs)
        farmer.host.request=request
        farmer.flow.current = FarmState.ACT
        farmer.flow.target = dict(Id=7, DefinitionId=12)
        self.tick(farmer, 2)
        self.assertEqual(farmer.kills, 0)
        self.assertIn(7, farmer.blocked_targets)
        self.assertEqual(len([c for c in farmer.host.sent if c["op"] == "fight"]), 1)

    def test_death_hunt_selection_wraps_skips_invalid_and_falls_back(self):
        manager = object.__new__(hunt_manager.HuntManager)
        manager.location_selector = LocationSelector()
        manager.live_builds = {}
        manager.competition = hunts.Competition()
        first, current, last = [measured_profile() for _ in range(3)]
        for p, mid, gain in ((first, 1, 300), (current, 2, 200), (last, 3, 100)):
            p["mapId"] = mid
            p["benchmark"]["expGained"] = gain
        manager.profiles = [last, first, current]
        with patch.object(hunt_manager, "validate"), patch.object(
            hunt_manager, "maps_match"
        ), patch.object(f.route, "destination_route", return_value=[]):
            self.assertEqual(manager.after_death(current, 21)["mapId"], 3)
            self.assertEqual(manager.after_death(last, 21)["mapId"], 1)
            manager.competition.departed(hunts.key(last))
            self.assertEqual(manager.after_death(current, 21)["mapId"], 1)
            manager.profiles = [current]
            self.assertEqual(manager.after_death(current, 21), current)

    def test_zero_pickup_identity_is_still_a_pending_mutation(self):
        from playthrough.automation.farming.recovery import has_pending

        self.assertTrue(has_pending(dict(PendingPickup=0)))
        self.assertFalse(has_pending(dict(PendingPickup=None)))

    def test_reinstalling_same_map_hunt_does_not_clear_uncertain_pickups(self):
        farmer = self.farmer()
        excluded = (9, 2, 3, 1)
        farmer.uncertain_pickups.add(excluded)
        manager = object.__new__(hunt_manager.HuntManager)
        manager.location_selector = LocationSelector()
        manager.clock = lambda: self.now
        manager.live_builds = {}
        manager.trials = {}
        manager.last_tick = self.now
        manager.competition = hunts.Competition()
        manager.path = Path("/synthetic")
        manager.switches = 0
        with patch.object(hunt_manager, "save"), patch.object(
            hunt_manager, "maps_match"
        ), patch.object(f.route, "emit"):
            manager.adopt(farmer, copy.deepcopy(farmer.profile), farmer.host.s)
        self.assertIn(excluded, farmer.uncertain_pickups)

    def test_raw_farming_observation_can_read_death_without_relaxing_routes(self):
        host = object.__new__(f.route.Host)
        snapshot = state()
        snapshot["player"]["Hp"] = 0
        host.request = lambda *args, **kwargs: dict(status="observed", changes=snapshot)
        self.assertEqual(host.farm_state()["player"]["Hp"], 0)
        with self.assertRaisesRegex(f.Error, "Health below route floor"):
            host.state(50)

    def test_death_event_interrupts_input_and_retreat_without_replay(self):
        from playthrough.automation.tests.test_farm_flow import Tests as FlowTests

        helper = FlowTests()
        host = helper.transport([dict(status="player-dead")])
        with self.assertRaises(f.route.PlayerDied):
            host.request(dict(op="fight"))
        self.assertEqual(helper.sent, [dict(op="fight")])
        host = helper.transport([dict(status="player-dead")])
        with self.assertRaises(f.route.PlayerDied):
            host.wait_until_safe()
        self.assertEqual(helper.sent, [])

    def test_pickup_in_flight_is_quarantined_when_death_or_timeout_interrupts_it(self):
        for reason in ("player-dead", "response-timeout"):
            farmer = self.farmer()
            drop = dict(Id=9, X=2, Y=3, Amount=1)
            farmer.pickup_in_flight = {farmer.drop_identity(drop)}
            farmer.host.s["nearby"]["items"] = [drop]
            farmer.reconciliation.begin(reason)
            farmer.flow.current = FarmState.CHECK
            self.tick(farmer, 4)
            self.assertIn(farmer.drop_identity(drop), farmer.uncertain_pickups)
            self.assertFalse(any(c["op"] == "pickup" for c in farmer.host.sent))

    def test_abrupt_host_exit_recovers_only_after_readiness_without_notice_or_cancel(
        self,
    ):
        import io
        import queue
        import threading

        for events, cancelled, eligible in (
            ('{"status":"ready"}\n', False, True),
            ("", False, False),
            ('{"status":"ready"}\n{"status":"server-notice"}\n', False, False),
            ('{"status":"ready"}\n{"status":"stopped"}\n', False, False),
            ('{"status":"ready"}\n', True, False),
        ):
            host = object.__new__(f.route.Host)
            host.process = SimpleNamespace(stdout=io.StringIO(events))
            host.events = queue.Queue()
            host.cancelled = __import__("threading").Event()
            if cancelled:
                host.cancelled.set()
            host.terminal_event = None
            host.world_ready = host.server_notice_seen = False
            host.death_revision = 0
            host.read()
            self.assertEqual(
                bool((host.terminal_event or {}).get("sessionRetryable")), eligible
            )

    def test_continuous_reconnect_has_capped_backoff_without_attempt_limit(self):
        event = dict(status="failed", sessionRetryable=True)
        self.assertEqual(
            [
                retry_policy.retry_delay(event, "observe", i, 1000, continuous=True)
                for i in range(7)
            ],
            [5, 15, 30, 60, 60, 60, 60],
        )
        self.assertEqual(
            retry_policy.retry_delay(event, "pickup", 8, 1000, continuous=True), 60
        )
        self.assertIsNone(
            retry_policy.retry_delay(
                dict(status="login-closed"), "observe", 8, 1000, continuous=True
            )
        )

    def test_death_trial_is_not_published_as_completed_calibration(self):
        from playthrough.automation.tests.test_session import Tests as SessionTests

        helper = SessionTests()
        runner = helper.runner()
        runner.manager.trial(runner.profile)["deaths"] = 1
        runner.request_stop()
        _, writes = helper.report(runner)
        self.assertEqual(writes[0]["trials"][0]["status"], "incomplete")

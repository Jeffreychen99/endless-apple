"""State transitions and progress recovery, independent of live server timing."""

import queue
import threading
import unittest

from playthrough.automation.tests.test_farm import f, Host, profile
from playthrough.automation.farming.flow import FarmState


class Tests(unittest.TestCase):
    def farmer(self, result="confirmed"):
        self.now = 0
        host = Host(result=result)
        host.cancelled.wait = lambda seconds: setattr(self, "now", self.now + seconds)
        return f.Farmer(host, profile(), 60, clock=lambda: self.now)

    def test_exactly_two_active_states(self):
        self.assertEqual(
            {s.value for s in FarmState if s != FarmState.STOPPED},
            {"check", "act"},
        )

    def test_explicit_normal_cycle_and_transition_diagnostics(self):
        farmer = self.farmer()
        seen = []
        farmer.host.diagnostic = lambda kind, data: seen.append((kind, data))
        farmer.target = lambda: dict(Id=8, DefinitionId=12)
        expected = [FarmState.ACT, FarmState.CHECK]
        for state in expected:
            farmer.flow.tick()
            self.assertEqual(farmer.flow.current, state)
        self.assertEqual(farmer.kills, 1)
        self.assertEqual(
            [data["toState"] for kind, data in seen if kind == "transition"], [s.value for s in expected]
        )

    def test_action_helpers_cannot_change_the_fsm_phase(self):
        farmer = self.farmer()
        original_phase = farmer.phase
        farmer.recover(farmer.state())
        self.assertEqual(farmer.phase, original_phase)
        with self.assertRaises(AttributeError):
            farmer.phase = "hunt"

    def test_recovery_is_scheduled_by_fsm_after_a_preflight_outcome(self):
        farmer = self.farmer("fight-not-ready")
        farmer.target = lambda: dict(Id=8, DefinitionId=12)
        farmer.flow.current = FarmState.ACT
        farmer.flow.target = dict(Id=8, DefinitionId=12)
        calls = []
        farmer.recover = lambda state, **kwargs: calls.append("recover")
        farmer.flow.tick()
        self.assertEqual(calls, [])
        self.assertEqual(farmer.flow.current, FarmState.CHECK)
        farmer.flow.tick()
        self.assertEqual(calls, ["recover"])
        self.assertEqual(farmer.flow.current, FarmState.ACT)

    def test_competition_uses_the_same_recovery_and_relocation_path(self):
        import copy
        from types import SimpleNamespace

        farmer = self.farmer()
        destination = copy.deepcopy(farmer.profile)
        destination["mapId"] = 51
        calls = []
        current_map = [50]
        farmer.target = lambda: None
        farmer.hunt_manager = SimpleNamespace(
            consider=lambda *args: destination,
            depart=lambda *args: calls.append("depart"),
            adopt=lambda *args: calls.append("adopt"),
        )

        def travel(start, end):
            calls.append(("travel", start, end))
            current_map[0] = end

        farmer.host.travel_to = travel
        farmer.recover = lambda state, **kwargs: calls.append(("recover", kwargs))
        farmer.state = lambda **kwargs: dict(
            map=current_map[0], player=dict(Hp=100, MaxHp=100, Sitting=False)
        )
        farmer.flow.current = FarmState.CHECK
        # Check settles before deciding competition; keep this fixture focused on travel.
        farmer.reconciliation.settle = lambda snapshot: True
        farmer.flow.tick()
        self.assertEqual(farmer.flow.current, FarmState.CHECK)
        farmer.flow.tick()
        self.assertEqual(farmer.flow.current, FarmState.ACT)
        farmer.flow.tick()
        self.assertEqual(
            calls,
            [
                ("recover", {}),
                "depart",
                ("recover", dict(resume=True)),
                ("travel", 50, 51),
                "adopt",
            ],
        )
        self.assertEqual(farmer.flow.current, FarmState.CHECK)

    def test_competition_travel_does_not_wait_for_full_health(self):
        from playthrough.automation.farming.relocation import RelocationPlan

        farmer = self.farmer()
        farmer.profile["healthPolicy"] = dict(
            startPercent=25,
            resumePercent=50,
            reserveHp=14,
            measuredLossHp=7,
            sampleKills=3,
            evidence="fixture",
        )
        farmer.host.s["player"]["Hp"] = 50
        farmer.flow.relocator.plan = RelocationPlan("competition", dict(mapId=51))
        farmer.flow.current = FarmState.CHECK
        farmer.host.cancelled.wait = lambda seconds: self.fail(
            "50% HP should not wait for healing"
        )
        farmer.flow.tick()
        self.assertEqual(farmer.flow.current, FarmState.ACT)
        self.assertFalse(any(c["op"] in ("sit", "stand") for c in farmer.host.sent))

    def test_stopped_state_never_dispatches_more_work(self):
        farmer = self.farmer()
        farmer.flow.transition(FarmState.STOPPED)
        farmer.flow.tick()
        self.assertEqual(farmer.host.sent, [])
        with self.assertRaises(RuntimeError):
            farmer.flow.transition(FarmState.CHECK)

    def test_adjacent_drop_is_collected_before_recovery_uses_fresh_health(self):
        farmer = self.farmer()
        farmer.profile["healthPolicy"] = dict(
            startPercent=25,
            resumePercent=75,
            reserveHp=14,
            measuredLossHp=7,
            sampleKills=3,
            evidence="fixture",
        )
        farmer.host.s["player"]["Hp"] = 100
        farmer.host.s["nearby"]["items"] = []
        seen = []
        original = farmer.host.request

        def request(command):
            result = original(command)
            if command["op"] == "fight":
                farmer.host.s["player"]["Hp"] = 25
                farmer.host.s["nearby"]["items"] = [dict(Id=9, X=2, Y=3, Amount=1)]
            if command["op"] == "pickup":
                seen.append("pickup")
                farmer.host.s["player"]["Hp"] = 24
            return result

        farmer.host.request = request

        def recover(state):
            seen.append("heal")
            self.assertEqual(state["player"]["Hp"], 24)

        farmer.recover = recover
        farmer.flow.target = dict(Id=8, DefinitionId=12)
        farmer.flow.current = FarmState.ACT
        farmer.target = lambda: dict(Id=8, DefinitionId=12)
        for _ in range(2):
            farmer.flow.tick()
        self.assertEqual(seen, ["pickup", "heal"])

    def test_low_health_does_not_chase_distant_drop_before_healing(self):
        farmer = self.farmer()
        farmer.profile["healthPolicy"] = dict(
            startPercent=25,
            resumePercent=75,
            reserveHp=14,
            measuredLossHp=7,
            sampleKills=3,
            evidence="fixture",
        )
        farmer.host.s["player"]["Hp"] = 25
        farmer.host.s["nearby"]["items"] = [dict(Id=9, X=20, Y=3, Amount=1)]
        farmer.walk = lambda point: self.fail("Low-health looting must not chase")
        fresh = farmer.loot()
        self.assertEqual(fresh["player"]["Hp"], 25)
        self.assertFalse(any(c["op"] == "pickup" for c in farmer.host.sent))

    def test_observed_aggressive_threat_skips_pickup(self):
        farmer = self.farmer()
        farmer.host.s["nearby"]["npcs"] = [dict(aggressive=True, dead=False)]
        farmer.host.s["nearby"]["items"] = [dict(Id=9, X=2, Y=3, Amount=1)]
        farmer.loot()
        self.assertFalse(any(c["op"] == "pickup" for c in farmer.host.sent))

    def test_approach_and_combat_share_hunt_state(self):
        farmer = self.farmer("approached")
        farmer.flow.target = dict(Id=8, DefinitionId=12, steps=20)
        farmer.flow.current = FarmState.ACT
        farmer.flow.tick()
        commands = [c for c in farmer.host.sent if c["op"] == "fight"]
        self.assertTrue(commands[0]["approachOnly"])
        self.assertEqual(farmer.kills, 0)
        self.assertEqual(farmer.flow.current, FarmState.CHECK)

    def test_illegal_transition_is_rejected(self):
        farmer = self.farmer()
        farmer.flow.current = FarmState.STOPPED
        with self.assertRaises(RuntimeError):
            farmer.flow.transition(FarmState.ACT)

    def test_stalled_target_uses_relocate_without_kill_or_attack_replay(self):
        farmer = self.farmer("target-stalled")
        farmer.flow.current = FarmState.ACT
        farmer.flow.target = dict(Id=8, DefinitionId=12)
        original = farmer.host.request
        farmer.host.request = lambda c, **kw: (
            dict(status="observed", changes=dict(mapId=50, position=None))
            if c.get("section") == "hunt-unstuck"
            else original(c, **kw)
        )
        farmer.flow.tick()
        self.assertEqual(farmer.flow.current, FarmState.CHECK)
        farmer.flow.tick()
        self.assertEqual(farmer.flow.current, FarmState.ACT)
        farmer.flow.tick()
        self.assertEqual(farmer.flow.current, FarmState.CHECK)
        self.assertEqual(farmer.blocked_targets, {8: 15})
        self.assertEqual((farmer.kills, farmer.unstuck_attempts), (0, 1))
        self.assertEqual(len([c for c in farmer.host.sent if c["op"] == "fight"]), 1)

    def test_unstuck_takes_only_one_legal_correction_destination(self):
        farmer = self.farmer()
        farmer.host.s["pending"] = dict(
            MovePending=False, TransitionPending=False, PosturePending=False
        )
        farmer.host.request = lambda c: dict(
            status="observed", changes=dict(mapId=50, position=dict(x=3, y=2))
        )
        moves = []
        farmer.walk = moves.append
        farmer.unstick(8)
        self.assertEqual(moves, [dict(x=3, y=2)])

    def test_unstuck_never_adds_a_step_while_engine_movement_is_pending(self):
        farmer = self.farmer()
        farmer.host.s["pending"] = dict(
            MovePending=True, TransitionPending=False, PosturePending=False
        )
        farmer.host.request = lambda c: dict(
            status="observed", changes=dict(mapId=50, position=dict(x=3, y=2))
        )
        farmer.walk = lambda point: self.fail(
            "Pending movement cannot accept a correction"
        )
        farmer.unstick(8)
        self.assertEqual(farmer.blocked_targets, {8: 15})

    def test_invalid_correction_is_rejected_before_movement(self):
        farmer = self.farmer()
        farmer.host.s["pending"] = {}
        farmer.host.request = lambda c: dict(
            status="observed", changes=dict(mapId=50, position=dict(x=30, y=2))
        )
        farmer.walk = lambda point: self.fail("Invalid step must not dispatch")
        with self.assertRaisesRegex(f.Error, "Invalid unstuck"):
            farmer.unstick(8)

    def test_retreat_state_waits_then_reobserves_without_replaying_fight(self):
        farmer = self.farmer()
        farmer.flow.current = FarmState.ACT
        farmer.flow.target = dict(Id=8, DefinitionId=12)
        calls = []

        def fight(target, **kwargs):
            calls.append(target["Id"])
            raise f.route.SafetyRetreat("Synthetic retreat")

        farmer.fight = fight
        safe = iter([False, True])
        farmer.host.wait_until_safe = lambda **kw: next(safe)
        farmer.flow.tick()
        self.assertEqual(farmer.flow.current, FarmState.CHECK)
        farmer.flow.tick()
        self.assertEqual(farmer.flow.current, FarmState.CHECK)
        farmer.flow.tick()
        self.assertEqual(farmer.flow.current, FarmState.CHECK)
        self.assertEqual(calls, [8])
        self.assertIsNone(farmer.flow.target)

    def transport(self, events, opt_in=True):
        host = object.__new__(f.route.Host)
        host.events = queue.Queue()
        for event in events:
            host.events.put(event)
        host.cancelled = threading.Event()
        host.recover_retreats = opt_in
        host.terminal_event = None
        host.pending_operation = None
        self.sent = []
        host.send = lambda command: self.sent.append(command) or 1
        return host

    def test_observation_reads_current_state_past_historical_retreat_notices(self):
        host = self.transport([dict(status="retreating"),dict(status="retreat-blocked"),
                               dict(status="safe"),dict(id=1,status="observed",changes=dict(map=72,recovery="None"))])
        result=host.request(dict(op="observe",section="all"))
        self.assertEqual(result["changes"]["recovery"],"None")
        self.assertEqual(self.sent,[dict(op="observe",section="all")])

    def test_prior_or_idle_retreat_cannot_discard_current_walk_arrival(self):
        for action in (None, 0):
            host=self.transport([dict(status="retreating",actionId=action),
                                 dict(id=1,status="arrived",changes=dict(player=dict(X=20,Y=5)))],opt_in=False)
            host.report=lambda event:None
            self.assertEqual(host.request(dict(op="walk"))["status"],"arrived")
            self.assertEqual(self.sent,[dict(op="walk")])

    def test_correlated_current_retreat_still_interrupts(self):
        host=self.transport([dict(status="retreating",actionId=1)])
        with self.assertRaises(f.route.SafetyRetreat):host.request(dict(op="walk"))
        self.assertEqual(self.sent,[dict(op="walk")])

    def test_transport_retreat_wait_consumes_old_reply_without_resend(self):
        host = self.transport(
            [
                dict(status="retreating"),
                dict(id=1, status="cancelled"),
                dict(status="safe"),
            ]
        )
        with self.assertRaises(f.route.SafetyRetreat):
            host.request(dict(op="fight"))
        self.assertTrue(host.wait_until_safe())
        self.assertEqual(self.sent, [dict(op="fight")])
        self.assertIsNone(host.pending_operation)

    def test_cancelled_before_retreat_notice_is_also_recoverable(self):
        host = self.transport(
            [
                dict(
                    id=1,
                    status="cancelled",
                    detail="Emergency retreat superseded input.",
                ),
                dict(status="retreating"),
                dict(status="safe"),
            ]
        )
        with self.assertRaises(f.route.SafetyRetreat):
            host.request(dict(op="fight"))
        self.assertTrue(host.wait_until_safe())
        self.assertEqual(len(self.sent), 1)

    def test_shared_routes_keep_strict_retreat_handling_by_default(self):
        host = self.transport([dict(status="retreating")], opt_in=False)
        with self.assertRaises(f.Error) as caught:
            host.request(dict(op="walk"))
        self.assertNotIsInstance(caught.exception, f.route.SafetyRetreat)

    def test_session_failure_during_retreat_is_not_hidden(self):
        host = self.transport([dict(status="failed")])
        with self.assertRaises(f.Error):
            host.wait_until_safe()

    def test_timeout_yields_and_user_stop_still_interrupts_retreat(self):
        host = self.transport([])
        self.assertFalse(host.wait_until_safe(timeout=0))
        host.cancelled.set()
        with self.assertRaises(f.Error):
            host.wait_until_safe()


if __name__ == "__main__":
    unittest.main()

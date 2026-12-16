"""Behavioral contracts for centralized decisions and confirmed-kill-only looting."""

import copy
import unittest
from unittest.mock import patch

from playthrough.automation.tests.test_farm import f, Host, profile
from playthrough.automation.farming.flow import FarmState
from playthrough.automation.farming.loot import KillLoot


class Tests(unittest.TestCase):
    def farmer(self, result="confirmed"):
        self.now = 0
        p = profile()
        p["healthPolicy"] = dict(startPercent=25, resumePercent=50, reserveHp=14,
                                 measuredLossHp=7, sampleKills=3, evidence="fixture")
        host = Host(result=result)
        host.s["issues"] = {}
        host.s["pending"] = {}
        host.cancelled.wait = lambda seconds: setattr(self, "now", self.now+seconds)
        return f.Farmer(host, p, 1000, clock=lambda: self.now)

    def test_death_before_final_fight_reply_retains_damage_without_kill_credit(self):
        from playthrough.automation.routing.errors import PlayerDied
        farmer = self.farmer()
        farmer.host.s['nearby']['npcs'] = [dict(Id=7, DefinitionId=12)]
        farmer.state()
        event = dict(cause='fight', mapId=50, hp=0, maxHp=100, largestHit=45)
        farmer.host.request = lambda command: (_ for _ in ()).throw(PlayerDied('dead', event=event))
        with self.assertRaises(PlayerDied):
            farmer.action('fight', target=7)
        self.assertEqual(farmer.observed_fight_loss, 100)
        self.assertEqual(farmer.observed_largest_hit, 45)
        self.assertEqual(farmer.fight_measurements['12']['confirmedKills'], 0)
        self.assertEqual(farmer.kills, 0)

    def test_check_selects_hunt_without_scanning_existing_floor_loot(self):
        farmer = self.farmer()
        farmer.host.s["nearby"]["items"] = [dict(Id=99,X=2,Y=2,Amount=1)]
        farmer.target = lambda: dict(Id=7,DefinitionId=12)
        farmer.flow.tick()
        self.assertEqual(farmer.phase, "act")
        self.assertEqual(farmer.flow.target["Id"], 7)
        self.assertFalse(any(c["op"] == "pickup" for c in farmer.host.sent))

    def test_hunt_cannot_select_its_own_missing_target(self):
        farmer = self.farmer()
        farmer.flow.current = FarmState.ACT
        farmer.target = lambda: self.fail("Only Check selects a target")
        with self.assertRaisesRegex(RuntimeError, "selected by Check"):
            farmer.flow.tick()

    def test_approach_revalidates_committed_target_without_looting(self):
        farmer = self.farmer("approached")
        farmer.host.s["nearby"]["npcs"] = [
            dict(Id=7,DefinitionId=12,name="Fixture",steps=20,dead=False),
            dict(Id=8,DefinitionId=12,name="Fixture",steps=1,dead=False)]
        farmer.flow.target = dict(farmer.host.s["nearby"]["npcs"][0])
        farmer.flow.current = FarmState.ACT
        farmer.flow.tick()
        self.assertEqual(farmer.phase, "check")
        self.assertEqual(farmer.approach_target, 7)
        farmer.flow.tick()
        self.assertEqual(farmer.flow.target["Id"], 7)
        self.assertEqual(farmer.phase, "act")
        self.assertEqual(farmer.kills, 0)
        self.assertFalse(any(c["op"] == "pickup" for c in farmer.host.sent))

    def test_unavailable_target_returns_to_check_without_looting(self):
        farmer = self.farmer("target-unavailable")
        farmer.flow.current = FarmState.ACT
        farmer.flow.target = dict(Id=7,DefinitionId=12)
        farmer.flow.tick()
        self.assertEqual(farmer.phase, "check")
        self.assertEqual(farmer.kills, 0)

    def test_kill_collects_new_nearby_drop_before_health_check(self):
        farmer = self.farmer()
        old = dict(Id=90,X=2,Y=3,Amount=1)
        near = dict(Id=91,X=3,Y=2,Amount=1)
        unrelated = dict(Id=92,X=20,Y=20,Amount=1)
        farmer.host.s["nearby"]["items"] = [old]
        farmer.flow.current = FarmState.ACT
        farmer.flow.target = dict(Id=7,DefinitionId=12)
        original = farmer.host.request
        sent = []
        def request(command, **kwargs):
            sent.append(copy.deepcopy(command))
            if command["op"] == "fight":
                farmer.host.s["nearby"]["items"] += [near, unrelated]
                return dict(status="confirmed",changes=dict(combat=dict(targetX=3,targetY=2)))
            if command["op"] == "pickup":
                farmer.host.s["nearby"]["items"] = [i for i in farmer.host.s["nearby"]["items"] if i["Id"] != command["target"]]
                return dict(status="confirmed")
            return original(command, **kwargs)
        farmer.host.request = request
        farmer.recover = lambda *args, **kwargs: self.fail("Loot must precede ordinary healing")
        farmer.flow.tick()
        self.assertEqual(farmer.phase, "check")
        self.assertEqual([c["target"] for c in sent if c["op"] == "pickup"], [91])
        self.assertEqual((farmer.kills,farmer.pickups), (1,1))
        self.assertFalse(any(c["op"] == "walk" for c in sent))

    def test_critical_health_after_kill_skips_loot_and_returns_to_check(self):
        farmer = self.farmer()
        farmer.flow.current = FarmState.ACT
        farmer.flow.target = dict(Id=7, DefinitionId=12)
        original = farmer.host.request

        def request(command, **kwargs):
            if command["op"] == "fight":
                farmer.host.s["player"]["Hp"] = 5
                farmer.host.s["nearby"]["items"] = [dict(Id=91, X=2, Y=2, Amount=1)]
                return dict(status="confirmed")
            return original(command, **kwargs)

        farmer.host.request = request
        with patch.object(f.route, "emit"):
            farmer.flow.tick()
        self.assertEqual(farmer.phase, "check")
        self.assertEqual(farmer.kills, 1)
        self.assertFalse(any(c["op"] == "pickup" for c in farmer.host.sent))

    def test_pending_action_precedes_healing_and_target_selection(self):
        farmer = self.farmer()
        farmer.host.s["pending"] = dict(MovePending=True)
        farmer.recover = lambda *args, **kwargs: self.fail("Must settle first")
        farmer.target = lambda: self.fail("Must settle first")
        with patch.object(f.route, "emit"):
            farmer.flow.tick()
        self.assertEqual(farmer.phase, "check")
        self.assertFalse(any(c["op"] != "observe" for c in farmer.host.sent))

    def test_idle_rechecks_targets_within_two_seconds(self):
        farmer = self.farmer()
        farmer.positioning_destination = lambda snapshot: None
        original_wait = farmer.host.cancelled.wait
        def spawn(seconds):
            original_wait(seconds)
            farmer.host.s["nearby"]["npcs"] = [dict(Id=7,DefinitionId=12,name="Fixture",steps=1,dead=False)]
        farmer.host.cancelled.wait = spawn
        farmer.flow.tick()
        self.assertLessEqual(self.now, 2)
        self.assertEqual(farmer.phase, "check")
        farmer.flow.tick()
        self.assertEqual(farmer.phase, "act")
        self.assertEqual(farmer.flow.target["Id"], 7)

    def test_loot_scope_cannot_drift_or_include_preexisting_stack_changes(self):
        snapshot = dict(map=50,player=dict(X=2,Y=2),nearby=dict(items=[dict(Id=90,X=2,Y=2,Amount=1)]))
        scope = KillLoot.from_fight(snapshot).at_arrival(snapshot)
        self.assertFalse(scope.includes(dict(Id=90,X=2,Y=2,Amount=10)))
        self.assertTrue(scope.includes(dict(Id=91,X=3,Y=2,Amount=1)))
        snapshot["player"].update(X=10,Y=10)
        self.assertIs(scope.at_arrival(snapshot), scope)
        self.assertFalse(scope.includes(dict(Id=92,X=10,Y=10,Amount=1)))

    def test_legacy_exact_entry_health_can_fight_without_check_oscillation(self):
        farmer = f.Farmer(Host(), profile(), 1000, clock=lambda: 0)
        farmer.host.s["player"]["Hp"] = 95
        farmer.target = lambda: dict(Id=7,DefinitionId=12)
        farmer.flow.tick()
        self.assertEqual(farmer.phase, "act")
        farmer.flow.tick()
        self.assertEqual(farmer.phase, "check")
        self.assertEqual(farmer.kills, 1)

    def test_new_death_interrupts_wait_for_old_retreat(self):
        farmer = self.farmer()
        farmer.flow.waiting_for_safety = True
        farmer.host.death_revision = 1
        farmer.host.s["player"]["Hp"] = 0
        farmer.host.wait_until_safe = lambda **kwargs: self.fail("Old retreat must not block death handling")
        with patch.object(f.route, "emit"):
            farmer.flow.tick()
        self.assertEqual(farmer.deaths, 1)
        self.assertEqual(farmer.phase, "check")
        self.assertFalse(farmer.flow.waiting_for_safety)


class IdlePostureTests(unittest.TestCase):
    """Use real posture-confirming actions and the actual check/act dispatcher."""

    farmer = Tests.farmer

    def mutations(self, farmer):
        return [command["op"] for command in farmer.host.sent if command["op"] != "observe"]

    def idle_farmer(self, *, sitting=False, hp=100):
        farmer = self.farmer()
        farmer.host.s["player"].update(Sitting=sitting, Hp=hp)
        farmer.positioning_destination = lambda snapshot: None
        return farmer

    def test_full_health_idle_remains_seated_across_multiple_checks(self):
        farmer = self.idle_farmer(sitting=True)
        for _ in range(4):
            farmer.flow.tick()
            self.assertEqual(farmer.phase, "check")
        self.assertEqual(self.mutations(farmer), [])
        self.assertTrue(farmer.host.s["player"]["Sitting"])
        self.assertEqual(self.now, 8)

    def test_standing_idle_sits_once_without_timeout_standing(self):
        farmer = self.idle_farmer()
        for _ in range(4):
            farmer.flow.tick()
        self.assertEqual(self.mutations(farmer), ["sit"])
        self.assertTrue(farmer.host.s["player"]["Sitting"])

    def test_healing_finishes_seated_and_stands_only_for_selected_target(self):
        farmer = self.idle_farmer(sitting=True, hp=25)
        farmer.target = lambda: dict(Id=7, DefinitionId=12)
        farmer.host.cancelled.wait = lambda seconds: farmer.host.s["player"].update(Hp=50)
        farmer.flow.tick()
        self.assertEqual(farmer.phase, "act")
        self.assertEqual(self.mutations(farmer), [])
        farmer.flow.tick()
        self.assertEqual(self.mutations(farmer), ["stand", "fight", "loot-end"])
        self.assertEqual(farmer.phase, "check")
        self.assertEqual(farmer.kills, 1)

    def test_enemy_disappearing_before_next_check_does_not_stand(self):
        farmer = self.idle_farmer(sitting=True)
        farmer.host.s["nearby"]["npcs"] = []
        farmer.approach_target = 7
        farmer.flow.tick()
        self.assertEqual(self.mutations(farmer), [])
        self.assertIsNone(farmer.approach_target)

    def test_low_health_during_stand_rechecks_without_fighting(self):
        farmer = self.idle_farmer(sitting=True)
        farmer.flow.current = FarmState.ACT
        farmer.flow.target = dict(Id=7, DefinitionId=12)
        original = farmer.host.request

        def request(command, **kwargs):
            result = original(command, **kwargs)
            if command["op"] == "stand":
                farmer.host.s["player"]["Hp"] = 25
            return result

        farmer.host.request = request
        farmer.flow.tick()
        self.assertEqual(farmer.phase, "check")
        self.assertEqual(self.mutations(farmer), ["stand"])
        self.assertEqual(farmer.kills, 0)

    def test_exploration_plan_is_read_only_until_relocate(self):
        farmer = self.farmer()
        farmer.host.s["player"]["Sitting"] = True
        destination = dict(x=8, y=2, nextX=3, nextY=2, steps=6)
        farmer.positioning_destination = lambda snapshot: destination
        farmer.flow.tick()
        self.assertEqual(farmer.phase, "act")
        self.assertEqual(self.mutations(farmer), [])
        original = farmer.host.request

        def request(command, **kwargs):
            if command["op"] == "walk":
                farmer.host.sent.append(command)
                farmer.host.s["player"].update(X=command["x"], Y=command["y"])
                return dict(status="arrived")
            return original(command, **kwargs)

        farmer.host.request = request
        with patch.object(f.route, "emit"):
            farmer.flow.tick()
        self.assertEqual(farmer.phase, "check")
        self.assertEqual(self.mutations(farmer), ["stand", "walk"])

    def test_stale_exploration_plan_is_discarded_without_standing(self):
        farmer = self.idle_farmer(sitting=True)
        self.assertFalse(farmer.reposition(dict(x=8, y=2, nextX=5, nextY=2, steps=6)))
        self.assertEqual(self.mutations(farmer), [])

    def test_five_virtual_minutes_idle_sits_once_then_stops_on_deadline(self):
        farmer = self.farmer()
        farmer.deadline = 300
        from playthrough.automation.farming.outcomes import RunStopped, StopReason
        with patch.object(f.route, "emit"), self.assertRaises(RunStopped) as stopped:
            farmer.run()
        self.assertEqual(stopped.exception.reason, StopReason.DURATION)
        self.assertEqual(farmer.phase, "stopped")
        self.assertEqual(self.mutations(farmer), ["sit"])
        self.assertEqual(farmer.summary()["waitingSeconds"], 300)
        self.assertEqual(farmer.kills, 0)

    def test_native_safety_wait_is_timed_as_retreating(self):
        farmer=self.farmer()
        farmer.flow.waiting_for_safety=True
        farmer.host.wait_until_safe=lambda **kwargs: (setattr(self,'now',self.now+3) or False)
        farmer.reconciliation.recovery_finished=lambda snapshot:False
        farmer.reconciliation.resume_hunt=lambda snapshot:False
        farmer.flow.check()
        self.assertEqual(farmer.activity.snapshot()['retreating'],3)
        self.assertEqual(farmer.activity.snapshot()['fighting'],0)
        self.assertEqual(farmer.activity.current,'checking')

    def test_native_recovery_overrides_checking_and_does_not_double_count(self):
        from playthrough.automation.farming.telemetry import ActivityTime
        now=[0]
        activity=ActivityTime(lambda:now[0])
        with activity.measure('fighting'):
            now[0]=2
            activity.observe_state({'pending':{'controllerActivity':'Recovery'},'player':{'Sitting':False}})
            now[0]=7
            self.assertEqual(activity.current,'retreating')
        self.assertEqual(activity.current,'retreating')
        now[0]=9
        activity.observe_state({'pending':{'controllerActivity':'Idle'},'player':{'Sitting':False}})
        now[0]=10
        totals=activity.snapshot()
        self.assertEqual(totals['fighting'],2)
        self.assertEqual(totals['retreating'],7)
        self.assertEqual(totals['checking'],1)
        self.assertEqual(sum(totals.values()),10)

    def test_injured_spawn_wait_counts_as_recovery_only_while_seated(self):
        from playthrough.automation.farming.telemetry import ActivityTime
        now=[0]
        activity=ActivityTime(lambda:now[0])
        activity.switch('waiting')
        snapshot=dict(pending=dict(controllerActivity='Idle'),player=dict(Sitting=True,Hp=901,MaxHp=920))
        activity.observe_state(snapshot)
        self.assertEqual(activity.current,'healing')
        now[0]=5
        snapshot['player']['Hp']=920
        activity.observe_state(snapshot)
        self.assertEqual(activity.current,'waiting')
        self.assertEqual(activity.snapshot()['healing'],5)

    def test_native_seated_recovery_is_healing_and_restores_requested_activity(self):
        from playthrough.automation.farming.telemetry import ActivityTime
        now=[0]
        activity=ActivityTime(lambda:now[0])
        with activity.measure('waiting'):
            now[0]=1
            activity.observe_state({'pending':{'controllerActivity':'Recovery'},'player':{'Sitting':True}})
            self.assertEqual(activity.current,'healing')
            now[0]=4
            activity.observe_state({'pending':{'controllerActivity':'Idle'},'player':{'Sitting':True}})
            self.assertEqual(activity.current,'waiting')
        self.assertEqual(activity.snapshot()['healing'],3)

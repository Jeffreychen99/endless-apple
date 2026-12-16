"""Bounded efficiency metrics and evidence-based inactivity recovery."""
from playthrough.automation.gathering import session

import copy
from pathlib import Path
import unittest
from unittest.mock import Mock, patch

from playthrough.automation.farming.telemetry import ActivityTime, RecentExperience, sum_activity
from playthrough.automation.tests.test_farm import f, Host, profile
from playthrough.automation.farming.flow import FarmState
from playthrough.automation.farming import watch_display


class ActivityTests(unittest.TestCase):
    def test_nested_work_is_exclusive_and_stops_on_exception(self):
        now = [0]
        metric = ActivityTime(lambda: now[0])
        now[0] = 2
        with self.assertRaises(ValueError), metric.measure("looting"):
            now[0] = 5
            with metric.measure("moving"):
                now[0] = 12
            now[0] = 15
            raise ValueError("synthetic")
        metric.stop()
        now[0] = 100
        totals = metric.snapshot()
        self.assertEqual((totals["checking"], totals["looting"], totals["moving"]), (2, 6, 7))
        self.assertEqual(sum(totals.values()), 15)
        self.assertEqual(sum_activity(totals, {"moving": 5})["moving"], 12)


class RecentExperienceTests(unittest.TestCase):
    def test_five_minute_window_excludes_early_burst_and_allows_real_zero(self):
        metric = RecentExperience()
        for second in range(401):
            metric.observe(second, 1000 + min(second, 50) * 10)
        self.assertEqual(metric.rate(400), 0)
        self.assertLessEqual(len(metric.samples), 301)

    def test_warmup_rate_and_negative_exp(self):
        metric = RecentExperience()
        for second in range(61):
            metric.observe(second, 1000 + second * 2)
        self.assertEqual(metric.rate(60), 7200)
        self.assertIsNone(metric.rate(76))
        metric.observe(77, 800)
        self.assertIsNone(metric.rate(77))
        for second in range(78, 138):
            metric.observe(second, 800 - (second - 77))
        self.assertEqual(metric.rate(137), -3600)
        metric.observe(138, None)
        self.assertIsNone(metric.rate(138))

    def test_same_second_updates_do_not_grow_history(self):
        metric = RecentExperience()
        for tick in range(1000):
            metric.observe(tick / 10000, 1000 + tick)
        self.assertEqual(len(metric.samples), 1)


class InactivityTests(unittest.TestCase):
    def farmer(self):
        self.now = 0
        p = profile()
        p["healthPolicy"] = dict(startPercent=25, resumePercent=50, reserveHp=14,
                                  measuredLossHp=7, sampleKills=3, evidence="fixture")
        host = Host()
        host.s.update(issues={}, pending={})
        host.cancelled.wait = lambda seconds: setattr(self, "now", self.now + seconds)
        farmer = f.Farmer(host, p, 1000, clock=lambda: self.now)
        farmer.state()
        return farmer

    def test_reassessment_preserves_live_exclusions_and_uncertain_pickups(self):
        farmer = self.farmer()
        farmer.blocked_targets = {1: 100, 2: 140}
        farmer.uncertain_pickups.add((9, 2, 3, 1))
        farmer.skipped_drops[(9, 2, 3)] = 300
        farmer.position_cooldown = 999
        farmer.approach_target = 2
        self.now = 120
        with patch.object(f.route, "emit"):
            self.assertTrue(farmer.reconciliation.reassess_inactivity(farmer.state()))
            self.assertFalse(farmer.reconciliation.reassess_inactivity(farmer.state()))
        self.assertEqual(farmer.blocked_targets, {2: 140})
        self.assertEqual(farmer.uncertain_pickups, {(9, 2, 3, 1)})
        self.assertEqual(farmer.skipped_drops, {(9, 2, 3): 300})
        self.assertEqual(farmer.position_cooldown, 0)
        self.assertIsNone(farmer.approach_target)
        self.assertEqual(farmer.reconciliation.inactivity_rechecks, 1)
        self.assertFalse(any(c["op"] != "observe" for c in farmer.host.sent))

    def test_healing_and_pending_postpone_reassessment(self):
        for why in ("healing", "pending"):
            with self.subTest(why=why):
                farmer = self.farmer()
                self.now = 115
                if why == "healing":
                    farmer.host.s["player"]["Hp"] = 30
                elif why == "pending":
                    farmer.host.s["pending"] = dict(MovePending=True)
                farmer.state()
                farmer.host.s["player"]["Hp"] = 100
                farmer.host.s["pending"] = {}
                self.now = 120
                self.assertFalse(farmer.reconciliation.reassess_inactivity(farmer.state()))

    def test_repeated_scout_movement_is_not_productive_progress(self):
        farmer=self.farmer()
        with patch.object(f.route,'emit'):
            for moment in range(15,121,15):
                self.now=moment
                farmer.host.s['player']['X']=2+(moment//15)%2
                snapshot=farmer.state()
            self.assertTrue(farmer.reconciliation.reassess_inactivity(snapshot))
        self.assertEqual(farmer.reconciliation.inactivity_rechecks,1)
        self.assertEqual(farmer.reconciliation.last_progress_at,120)
        self.assertEqual(farmer.reconciliation.last_productive_at,0)

    def test_real_kill_pickup_or_experience_postpones_reassessment(self):
        for kind in ('kill','pickup','experience'):
            with self.subTest(kind=kind):
                farmer=self.farmer()
                if kind=='experience':
                    farmer.host.s['experience']=dict(Total=100);farmer.state()
                self.now=115
                if kind=='kill':farmer.kills+=1
                elif kind=='pickup':farmer.pickups+=1
                else:farmer.host.s['experience']['Total']+=10
                farmer.state();self.now=120
                self.assertFalse(farmer.reconciliation.reassess_inactivity(farmer.state()))

    def test_empty_map_never_refreshes_session_for_inactivity_alone(self):
        farmer = self.farmer()
        with patch.object(f.route, "emit"):
            for moment in (120, 240, 360, 480):
                self.now = moment
                farmer.flow.tick()
        self.assertEqual(farmer.phase, "check")
        self.assertEqual(farmer.reconciliation.inactivity_rechecks, 4)
        self.assertEqual([c["op"] for c in farmer.host.sent if c["op"] != "observe"], ["sit"])

    def test_second_recheck_queues_validated_alternative_through_relocate(self):
        farmer = self.farmer()
        destination = copy.deepcopy(farmer.profile)
        destination["mapId"] = 51
        manager = Mock()
        manager.consider.return_value = None
        manager.trial.return_value = {}
        manager.after_inactivity.return_value = destination
        farmer.hunt_manager = manager
        # Keep this scenario focused on flow decisions, not manager trial accounting.
        farmer.update_build = lambda *args: None
        with patch.object(f.route, "emit"):
            self.now = 120
            farmer.flow.tick()
            manager.after_inactivity.assert_not_called()
            self.now = 240
            farmer.flow.tick()
        self.assertEqual(farmer.flow.relocator.plan.reason, "inactivity")
        self.assertEqual(farmer.flow.relocator.plan.profile, destination)
        self.assertEqual(farmer.phase, "check")


class DashboardTests(unittest.TestCase):
    def setUp(self):
        with patch.object(watch_display.threading.Thread, "start"), patch.object(watch_display.time, "monotonic", return_value=0):
            self.status = watch_display.Status("Fixture")

    def test_decision_overrides_old_note_and_current_activity_is_extrapolated(self):
        self.status.data["note"] = "Old target was contested"
        with patch.object(watch_display.time, "monotonic", return_value=10):
            self.status.observe({}, dict(phase="check", activity="waiting",
                activitySeconds={"waiting": 5}, decisionNote="No reachable enemies; resting."))
        with patch.object(watch_display.time, "monotonic", return_value=12):
            stats = self.status.snapshot()
        self.assertEqual(stats["status"], "Waiting for enemies")
        self.assertEqual(stats["note"], "No reachable enemies; resting.")
        self.assertEqual(stats["activitySeconds"]["waiting"], 7)
        self.assertEqual(stats["activityPercent"]["waiting"], 100)
        self.assertEqual(self.status.data["activitySeconds"]["waiting"], 5)

    def test_visible_but_avoided_targets_are_not_reported_as_missing_enemies(self):
        self.status.observe({},dict(activity="waiting",decisionCode="targets-deferred",
            decisionNote="Targets are present, but no clear firing position is reachable."))
        self.assertEqual(self.status.snapshot()['status'],'Waiting for an opening')

    def test_cached_decision_updates_cannot_refresh_stale_exp(self):
        for second in range(61):
            with patch.object(watch_display.time, "monotonic", return_value=second):
                self.status.observe(dict(experience=dict(Total=1000 + second)), {})
        with patch.object(watch_display.time, "monotonic", return_value=80):
            self.status.observe(dict(experience=dict(Total=1060)), dict(freshObservation=False))
            self.assertIsNone(self.status.snapshot()["recentExpPerHour"])

    def test_finished_activity_and_recent_rate_freeze(self):
        for second in range(61):
            with patch.object(watch_display.time, "monotonic", return_value=second):
                self.status.observe(dict(experience=dict(Total=1000 + second)), {})
        with patch.object(watch_display.time, "monotonic", return_value=60):
            self.status.event(dict(status="duration-complete", finishedAt=1, kills=1,
                pickups=0, recoverySeconds=0, reconnects=0, seconds=60,
                activitySeconds=dict(fighting=20, waiting=40)))
        with patch.object(watch_display.time, "monotonic", return_value=1000):
            stats = self.status.snapshot()
        self.assertEqual(stats["recentExpPerHour"], 3600)
        self.assertEqual(stats["activitySeconds"], dict(fighting=20, waiting=40))


class SessionMetricsTests(unittest.TestCase):
    def test_reconnect_aggregation_preserves_activity_and_decision_fields(self):
        from playthrough.automation.farming import session
        from types import SimpleNamespace
        now = [0]
        runner = session.SessionRunner.__new__(session.SessionRunner)
        runner.disconnected_snapshot = None
        runner.clock = lambda: now[0]
        runner.profile = profile()
        runner.host = Host()
        runner.host.s.update(issues={}, pending={})
        runner.manager = Mock()
        runner.manager.trial.return_value = dict(fightMeasurements={})
        runner.report = dict.fromkeys(session.COUNTERS, 0)
        runner.report.update(reconnects=1, lifeKills=5, kills=5,
                             activitySeconds=dict(fighting=20, waiting=10))
        runner.deadline = 1000
        runner.options = SimpleNamespace(death_switch_kills=10)
        runner.uncertain_pickups = set()
        runner.dashboard = Mock()
        with patch.object(session, "maps_match"), patch.object(f.route, "emit"):
            farmer = runner.prepare_farmer(50)
        farmer.state()
        with farmer.activity.measure("fighting"):
            now[0] = 5
            farmer.explain("fighting", "Fighting the selected enemy.")
        counts = runner.dashboard.observe.call_args.args[1]
        self.assertEqual(counts["kills"], 5)
        self.assertEqual(counts["activitySeconds"]["fighting"], 25)
        self.assertEqual(counts["activitySeconds"]["waiting"], 10)
        self.assertEqual(counts["decisionCode"], "fighting")
        self.assertFalse(counts["freshObservation"])
        self.assertEqual(runner.report["activitySeconds"]["fighting"], 20)

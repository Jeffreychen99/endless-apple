"""Policy boundaries that must survive handler and coordinator reorganization."""

import unittest

from playthrough.automation.tests.test_farm import f
from types import SimpleNamespace
from playthrough.automation.farming.combat import restore_evidence, record_result
from playthrough.automation.farming.decisions import HealingMode, healing_mode, plan_rest, can_start_fight
from playthrough.automation.farming.outcomes import ActionError, recoverable_action
from playthrough.automation.farming.retry_policy import SessionFailure, plan_session_retry


class Tests(unittest.TestCase):
    limits = dict(start=25, resume=50, reserve=10)

    def test_policy_heals_at_entry_threshold_and_never_fights_at_it(self):
        for hp in (24, 25, 26):
            with self.subTest(hp=hp):
                rest = plan_rest(hp, 100, self.limits, policy_enabled=True)
                self.assertEqual(rest.needed, hp <= 25)
                self.assertEqual(can_start_fight(hp, self.limits, policy_enabled=True), hp > 25)
                self.assertEqual(rest.target_hp, 50)

    def test_legacy_threshold_equality_is_preserved(self):
        self.assertFalse(plan_rest(25, 100, self.limits, policy_enabled=False).needed)
        self.assertTrue(can_start_fight(25, self.limits, policy_enabled=False))

    def test_forced_recovery_and_travel_use_resume_without_demanding_full_hp(self):
        for reason in ('forced', 'travelling'):
            self.assertEqual(healing_mode(self.limits, policy_enabled=True, **{reason: True}), HealingMode.RESUME)
        self.assertTrue(plan_rest(49, 100, self.limits, policy_enabled=True, resume=True).needed)
        self.assertFalse(plan_rest(50, 100, self.limits, policy_enabled=True, resume=True).needed)

    def test_impossible_budget_requires_alternative_and_full_recovery(self):
        limits = dict(start=60, resume=50, reserve=40)
        self.assertEqual(healing_mode(limits, policy_enabled=True), HealingMode.FULL)
        self.assertTrue(plan_rest(80, 100, limits, policy_enabled=True).budget_exceeded)
        full = plan_rest(80, 100, limits, policy_enabled=True, full=True)
        self.assertFalse(full.budget_exceeded)
        self.assertTrue(full.needed)
        self.assertEqual(full.target_hp, 100)

    def test_unknown_rejections_cannot_become_silent_retry_loops(self):
        def error(status, reason, operation='fight'):
            return ActionError(operation, dict(status=status, reasonCode=reason))
        self.assertTrue(recoverable_action(error('rejected', 'target-contested')))
        self.assertTrue(recoverable_action(error('unconfirmed', None, 'pickup')))
        self.assertFalse(recoverable_action(error('rejected', 'new-unknown-reason')))
        self.assertFalse(recoverable_action(error('blocked', None, 'buy')))

    def retry(self, failure, **kwargs):
        values = dict(startup_attempts=0, reconnects=0, remaining=1000)
        values.update(kwargs)
        return plan_session_retry(failure, **values)

    def test_startup_and_session_failure_have_separate_backoff_counters(self):
        startup = self.retry(SessionFailure(dict(status='invalid-initialization'), None), startup_attempts=2)
        self.assertEqual((startup.delay, startup.startup), (30, True))
        lost = self.retry(SessionFailure(dict(status='failed', sessionRetryable=True), 'fight', retry_candidate=True), reconnects=5)
        self.assertEqual((lost.delay, lost.startup), (60, False))

    def test_explicit_refusal_unknown_failure_and_short_deadline_do_not_retry(self):
        self.assertIsNone(self.retry(SessionFailure(None, 'observe')).delay)
        self.assertIsNone(self.retry(SessionFailure(None, 'observe', refresh_needed=True, server_notice=True)).delay)
        self.assertIsNone(self.retry(SessionFailure(None, None, startup_timeout=True), remaining=65).delay)

    def test_known_refresh_reconnects_without_claiming_an_action_succeeded(self):
        plan = self.retry(SessionFailure(None, 'observe', refresh_needed=True))
        self.assertEqual(plan.delay, 5)
        self.assertFalse(plan.startup)


class EvidenceTests(unittest.TestCase):
    def test_new_life_live_reset_overrides_previous_fatal_measurements(self):
        samples = {"202": dict(largestHitHp=90, maxDamageHp=300)}
        farmer = SimpleNamespace()
        restore_evidence(farmer, dict(
            fightMeasurements=samples, liveLargestHitHp=0, liveMaxDamageHp=0,
        ))
        self.assertIs(farmer.fight_measurements, samples)
        self.assertEqual(farmer.observed_largest_hit, 0)
        self.assertEqual(farmer.observed_fight_loss, 0)

    def test_older_trial_without_live_values_restores_worst_observed_damage(self):
        farmer = SimpleNamespace()
        restore_evidence(farmer, dict(fightMeasurements={
            "202": dict(largestHitHp=30, maxDamageHp=80),
            "204": dict(largestHitHp=45, maxDamageHp=120),
        }))
        self.assertEqual(farmer.observed_largest_hit, 45)
        self.assertEqual(farmer.observed_fight_loss, 120)


class DamageScopeTests(unittest.TestCase):
    def test_unrelated_session_hit_cannot_poison_future_hunt_limits(self):
        farmer = SimpleNamespace(max_hp=420, hunt_manager=None, fight_measurements={},
            observed_fight_loss=0, observed_largest_hit=0)
        record_result(farmer, 'fight', {}, dict(status='blocked', changes=dict(combat=dict(
            largestHit=251, fightLargestHit=0, fightDamage=0,
        ))))
        self.assertEqual(farmer.observed_largest_hit, 0)
        record_result(farmer, 'fight', {}, dict(status='confirmed', changes=dict(combat=dict(
            largestHit=251, fightLargestHit=20, fightDamage=40,
        ))))
        self.assertEqual(farmer.observed_largest_hit, 20)
        self.assertEqual(farmer.observed_fight_loss, 40)


class RelativeHealthTests(unittest.TestCase):
    def test_measured_policy_keeps_its_percentages_when_maximum_hp_changes(self):
        from playthrough.automation.farming.health import health_limits
        p = dict(build=dict(maxHp=100), healthPolicy=dict(
            startPercent=25, resumePercent=50, reserveHp=14, measuredLossHp=7,
        ))
        self.assertEqual(health_limits(p, maximum=100), dict(start=25, resume=50, reserve=14))
        self.assertEqual(health_limits(p, maximum=200), dict(start=50, resume=100, reserve=28))
        self.assertEqual(health_limits(p, maximum=50), dict(start=13, resume=25, reserve=7))

    def test_new_observed_damage_can_raise_a_percentage_based_reserve(self):
        from playthrough.automation.farming.health import health_limits
        p = dict(build=dict(maxHp=100), healthPolicy=dict(
            startPercent=25, resumePercent=50, reserveHp=14, measuredLossHp=7,
        ))
        self.assertEqual(health_limits(p, observed_loss=20, maximum=200)['reserve'], 40)


    def test_fractional_scaling_rounds_wire_thresholds_to_whole_hp(self):
        from playthrough.automation.farming.health import health_limits
        p = dict(build=dict(maxHp=100), healthPolicy=dict(
            startPercent=25, resumePercent=50, reserveHp=22, measuredLossHp=11,
        ))
        limits = health_limits(p, maximum=150)
        self.assertTrue(all(type(value) is int for value in limits.values()))
        self.assertEqual(limits['start'], 50)

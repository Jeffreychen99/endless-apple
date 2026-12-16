"""Reuse only a validated read-only snapshot; mutations require fresh observations."""

import unittest
from unittest.mock import patch

from playthrough.automation.tests.test_farm import f, Host, profile
from playthrough.automation.farming.flow import FarmState
from playthrough.automation.farming.relocation import RelocationPlan


class Tests(unittest.TestCase):
    def farmer(self):
        host = Host()
        host.s.update(pending={}, issues={})
        original = host.request

        def request(command, **kwargs):
            result = original(command, **kwargs)
            if command['op'] == 'walk':
                host.s['player'].update(X=command['x'], Y=command['y'])
                return dict(status='arrived')
            return result

        host.request = request
        return f.Farmer(host, profile(), 60)

    def test_relocation_reads_once_before_moving_and_once_after_arrival(self):
        farmer = self.farmer()
        farmer.flow.relocator.schedule(RelocationPlan('explore', position=dict(
            x=8, y=2, nextX=3, nextY=2, steps=6,
        )))
        farmer.flow.current = FarmState.ACT
        with patch.object(farmer, 'raw_state', wraps=farmer.raw_state) as observe, patch.object(f.route, 'emit'):
            farmer.flow.tick()
        self.assertEqual(observe.call_count, 2)
        self.assertEqual(farmer.host.s['player']['X'], 3)
        self.assertEqual(farmer.flow.current, FarmState.CHECK)

    def test_health_change_while_standing_is_rechecked_before_any_step(self):
        farmer = self.farmer()
        farmer.host.s['player']['Sitting'] = True
        original = farmer.host.request

        def request(command, **kwargs):
            result = original(command, **kwargs)
            if command['op'] == 'stand':
                farmer.host.s['player']['Hp'] = 1
            return result

        farmer.host.request = request
        with self.assertRaisesRegex(f.Error, 'health-low'):
            farmer.reposition(dict(x=8, y=2, nextX=3, nextY=2, steps=6))
        self.assertFalse(any(c['op'] == 'walk' for c in farmer.host.sent))

    def test_reused_snapshot_still_enforces_map_validation(self):
        farmer = self.farmer()
        snapshot = farmer.raw_state()
        snapshot['map'] = 99
        with self.assertRaisesRegex(f.Error, 'return-to-hunt'):
            farmer.walk(dict(x=3, y=2), snapshot=snapshot)
        self.assertFalse(any(c['op'] == 'walk' for c in farmer.host.sent))


    def test_reused_snapshot_does_not_refresh_experience_observation_time(self):
        farmer = self.farmer()
        published = []
        farmer.observer = lambda snapshot, counts: published.append(counts['freshObservation'])
        snapshot = farmer.state()
        farmer.state(snapshot=snapshot)
        self.assertEqual(published, [True, False])


    def test_exploration_arrival_does_not_start_a_rest_cooldown(self):
        farmer = self.farmer()
        farmer.position_active = True
        farmer.host.request = lambda command: dict(
            status='observed', changes=dict(mapId=50, mode='explore', position=None),
        )
        self.assertIsNone(farmer.positioning_destination(farmer.raw_state()))
        self.assertEqual(farmer.position_cooldown, 0)
        self.assertFalse(farmer.position_active)

    def test_activity_cluster_still_requires_independent_confirmation(self):
        farmer = self.farmer()
        farmer.host.request = lambda command: dict(
            status='observed', changes=dict(mapId=50, mode='activity', position=dict(
                x=8, y=2, nextX=3, nextY=2, steps=6,
            )),
        )
        self.assertIsNone(farmer.positioning_destination(farmer.raw_state()))
        self.assertEqual(farmer.position_candidate, (8, 2))
        self.assertFalse(farmer.position_active)

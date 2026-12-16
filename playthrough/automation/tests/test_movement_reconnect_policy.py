"""Offline recovery policies; no account or socket access."""
import unittest

from playthrough.automation.common.reconnect import reconnect_backoff
from playthrough.automation.farming.retry_policy import likely_respawn

class MovementReconnectPolicyTests(unittest.TestCase):
    def test_backoff_is_exponential_capped_and_jittered(self):
        self.assertEqual([reconnect_backoff(n, 1000) for n in range(6)], [5, 10, 20, 40, 60, 60])
        self.assertEqual(reconnect_backoff(0, 1000, random_fraction=0), 4)
        self.assertAlmostEqual(reconnect_backoff(0, 1000, random_fraction=1), 6)
        self.assertIsNone(reconnect_backoff(0, 65))
        self.assertEqual(reconnect_backoff(1000000), 60)
        self.assertEqual(reconnect_backoff(-1), 5)

    def test_respawn_requires_new_map_live_low_health_and_ready_scene(self):
        previous = dict(map=166, player=dict(Hp=257, MaxHp=430))
        current = dict(ready=True, map=15, player=dict(Hp=50, MaxHp=430))
        self.assertTrue(likely_respawn(previous, current))
        self.assertFalse(likely_respawn(previous, dict(current, map=166)))
        self.assertFalse(likely_respawn(previous, dict(current, ready=False)))
        self.assertFalse(likely_respawn(previous, dict(current, player=dict(Hp=300, MaxHp=430))))
        self.assertFalse(likely_respawn(None, current))

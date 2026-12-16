"""Low-health startup must reach recovery without weakening travel guards."""
from playthrough.automation.gathering import session

import copy
from types import SimpleNamespace
import unittest
from unittest.mock import Mock, patch

from playthrough.automation.tests.test_farm import Host, profile, state
from playthrough.automation.farming import session
from playthrough.automation.farming.flow import FarmState
from playthrough.automation.farming.profiles import COMBAT_ATTRIBUTES, signature
from playthrough.automation.farming.runtime_support import route


class Tests(unittest.TestCase):
    def host(self, hp=70):
        snapshot = state()
        snapshot['player'].update(Hp=hp, MaxHp=410)
        snapshot['attributes'] = dict.fromkeys(COMBAT_ATTRIBUTES, 10)
        snapshot.update(pending={}, issues={}, experience=dict(Total=1000))
        host = Host(snapshot)
        original = host.request

        def request(command, **kwargs):
            if command == dict(op='observe', section='all'):
                host.sent.append(command)
                return dict(status='observed', changes=copy.deepcopy(host.s))
            return original(command, **kwargs)

        host.request = request
        host.farm_state = lambda: route.Host.farm_state(host)
        host.state = lambda expected, **kwargs: route.Host.state(host, expected, **kwargs)
        return host

    def test_travel_still_refuses_low_health_before_movement(self):
        host = self.host()
        with self.assertRaisesRegex(route.RouteError, 'Health below route floor'):
            host.route = lambda steps: route.Host.route(host, steps)
            host.route([dict(op='walk', mapId=50, x=3, y=2, arrivalMap=50)])
        self.assertTrue(all(c['op'] == 'observe' for c in host.sent))

    def test_recovery_observation_preserves_map_guard(self):
        with self.assertRaisesRegex(route.RouteError, 'Expected map 51'):
            self.host().state(51, allow_low_health=True)

    def test_selected_startup_heals_before_hunting(self):
        now = [0]
        host = self.host()
        selected = dict(profile(), status='selected', build={})
        runner = session.SessionRunner.__new__(session.SessionRunner)
        runner.disconnected_snapshot = None
        runner.profile = selected
        runner.host = host
        runner.clock = lambda: now[0]
        runner.deadline = 1000
        runner.manager = Mock()
        runner.manager.select_start.return_value = copy.deepcopy(selected)
        runner.manager.trial.return_value = dict(fightMeasurements={})
        runner.report = dict(reconnects=0, lifeKills=0)
        runner.options = SimpleNamespace()
        runner.uncertain_pickups = set()
        runner.dashboard = None
        with patch.object(session, 'maps_match'), patch.object(route, 'emit'):
            farmer = runner.prepare_farmer(50)
        self.assertEqual(farmer.profile['build'], signature(host.s))
        self.assertEqual(host.s['player']['Hp'], 70)
        self.assertTrue(all(c['op'] == 'observe' for c in host.sent))
        farmer.hunt_manager = None
        resume = farmer.health_limits()['resume']

        def heal(seconds):
            now[0] += seconds
            self.assertTrue(host.s['player']['Sitting'])
            self.assertFalse(any(c['op'] in ('walk', 'fight') for c in host.sent))
            host.s['player']['Hp'] += 20

        def target():
            self.assertGreaterEqual(host.s['player']['Hp'], resume)
            return dict(Id=7, DefinitionId=12)

        host.cancelled.wait = heal
        farmer.target = target
        with patch.object(route, 'emit'):
            farmer.flow.tick()
        self.assertEqual(farmer.flow.current, FarmState.ACT)
        self.assertGreaterEqual(host.s['player']['Hp'], resume)
        self.assertEqual([c['op'] for c in host.sent if c['op'] != 'observe'], ['sit'])

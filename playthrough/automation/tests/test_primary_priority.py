"""Primary work outranks secondaries without adding gameplay states."""

import unittest
from unittest.mock import Mock

from playthrough.automation.tests import test_activity_flow as workflow
from playthrough.automation.farming.flow import FarmState


class Tests(unittest.TestCase):
    def farmer(self):
        farmer = workflow.Tests().farmer()
        farmer.easy_monsters = {18: 'Rabbit'}
        farmer.target = Mock(return_value=dict(Id=8, DefinitionId=18))
        farmer.primary_target = Mock(return_value=None)
        farmer.positioning_destination = Mock(return_value=None)
        return farmer

    def test_reachable_primary_outranks_a_proposed_secondary_detour(self):
        farmer = self.farmer()
        primary = dict(Id=7, DefinitionId=12)
        farmer.primary_target.return_value = primary
        farmer.flow.tick()
        self.assertEqual(farmer.flow.target, primary)
        farmer.positioning_destination.assert_not_called()
        farmer.target.assert_not_called()

    def test_confirmed_primary_reposition_outranks_secondary_hunting(self):
        farmer = self.farmer()
        position = dict(x=8, y=2, nextX=3, nextY=2, steps=6)
        farmer.positioning_destination.return_value = position
        farmer.flow.tick()
        self.assertEqual(farmer.flow.current, FarmState.ACT)
        self.assertEqual(farmer.flow.relocator.plan.position, position)
        farmer.target.assert_not_called()
        self.assertFalse(any(c['op'] in ('stand', 'fight', 'walk') for c in farmer.host.sent))

    def test_secondary_is_used_when_no_primary_move_is_confirmed(self):
        farmer = self.farmer()
        farmer.position_candidate = (8, 2)
        farmer.flow.tick()
        self.assertEqual(farmer.flow.current, FarmState.ACT)
        self.assertEqual(farmer.flow.target['Id'], 8)

    def test_secondary_kill_returns_to_primary_selection_after_loot(self):
        farmer = self.farmer()
        farmer.flow.tick()
        farmer.flow.tick()
        self.assertEqual(farmer.kills, 1)
        self.assertEqual(farmer.flow.current, FarmState.CHECK)
        farmer.primary_target.return_value = dict(Id=7, DefinitionId=12)
        farmer.flow.tick()
        self.assertEqual(farmer.flow.target['Id'], 7)

    def test_primary_observation_cannot_request_secondary_detours(self):
        from playthrough.automation.tests.test_farm import f, Host, profile
        host = Host()
        farmer = f.Farmer(host, profile(), 60)
        farmer.easy_monsters = {18: 'Rabbit'}
        farmer.primary_target()
        command = host.sent[-1]
        self.assertEqual(command['opportunityDefinitions'], [])
        self.assertEqual(command['primaryDefinitions'], [12])

    def test_kite_check_selects_primary_and_secondary_in_one_query(self):
        for candidate in (None, dict(Id=7, DefinitionId=12), dict(Id=8, DefinitionId=18)):
            with self.subTest(candidate=candidate):
                farmer = self.farmer()
                farmer.kite = True
                farmer.profile['secondaryMonsters'] = [dict(id=18, name='Rabbit')]
                farmer.target.return_value = candidate
                # Idle spawn watching deliberately performs later fresh queries.
                farmer.wait_for_spawn = Mock(return_value=None)
                farmer.flow.tick()
                farmer.target.assert_called_once_with()
                farmer.primary_target.assert_not_called()
                self.assertEqual(farmer.flow.target, candidate)

    def test_kite_secondary_is_not_reported_as_primary_to_hunt_manager(self):
        farmer = self.farmer()
        farmer.kite = True
        farmer.profile['secondaryMonsters'] = [dict(id=18, name='Rabbit')]
        farmer.state()
        farmer.hunt_manager = Mock()
        farmer.hunt_manager.consider.return_value = None
        farmer.hunt_manager.trial.return_value = dict(fightMeasurements=[])
        farmer.flow.tick()
        farmer.hunt_manager.consider.assert_called_once_with(farmer, None)
        self.assertEqual(farmer.flow.target['DefinitionId'], 18)

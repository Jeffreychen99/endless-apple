import copy
import unittest
from unittest.mock import patch

from playthrough.automation.farming import hunts
from playthrough.automation.farming.hunt_manager import HuntManager


class SelectedHuntRecoveryTests(unittest.TestCase):
    def profile(self):
        return dict(status="selected",mapId=53,monsterDefinitionId=293,build={})

    def test_selected_hunt_without_benchmark_has_unknown_ranking_yield(self):
        self.assertEqual(hunts.rate(self.profile()),0)
        self.assertEqual(hunts.travel_score(self.profile(),3),0)
        self.assertEqual(hunts.rate(dict(benchmark=dict(expGained=540,seconds=120))),270)

    def test_locked_hunt_survives_death_without_ranking_or_target_switch(self):
        manager=HuntManager.__new__(HuntManager)
        manager.target_locked=True
        current=self.profile()
        with patch.object(hunts,"rate",side_effect=AssertionError("must not rank")):
            destination=manager.after_death(current,15)
        self.assertEqual(destination,current)
        self.assertIsNot(destination,current)

    def test_unlocked_selected_hunt_falls_back_without_missing_benchmark_crash(self):
        manager=HuntManager.__new__(HuntManager)
        current=self.profile()
        manager.profiles=[copy.deepcopy(current)]
        manager.live_builds={}
        self.assertEqual(manager.after_death(current,15),current)

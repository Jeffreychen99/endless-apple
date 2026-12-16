"""The mining lure returns hand gathers to collection, with no tool/attack input."""
import unittest
from types import SimpleNamespace as NS
from unittest.mock import Mock,patch
from playthrough.automation.gathering.activities import BaitManeuver
from playthrough.automation.gathering.mining_lure import lure_step

class HandLureTests(unittest.TestCase):
    def job(self,valid=True,depleted=False):
        rock=dict(Id=0,amount=0,depleted=depleted)
        approach=dict(node=0,x=5,y=5,direction=2,valid=valid)
        return NS(work=BaitManeuver(node=0,x=5,y=5,direction=2,stage='circle'),
            profile=dict(collectionMode='hand',threatRadius=8),largest_hit=0,focus=None,
            section=lambda s:[rock] if s=='resources' else [approach],
            history=NS(set_guarded=Mock()),schedule=Mock(),transition=Mock(),report=Mock(),
            dashboard=NS(activity=Mock()))

    def test_clear_window_schedules_hand_collection_not_mining(self):
        job=self.job()
        info=dict(guardians=[],guardianAttackSteps=10,nodeDistance=1)
        with patch('playthrough.automation.gathering.mining_lure.observe_lure',return_value=info):
            lure_step(job,dict(player=dict(Hp=100,MaxHp=100,X=5,Y=5)))
        job.schedule.assert_called_once_with('hand',node=0,x=5,y=5,direction=2)

    def test_confirmed_depletion_prevents_lure_and_collection(self):
        job=self.job(depleted=True)
        with patch('playthrough.automation.gathering.mining_lure.observe_lure') as observe:
            lure_step(job,dict(player=dict(Hp=100,MaxHp=100)))
        observe.assert_not_called();job.schedule.assert_not_called()

    def test_guarded_return_never_schedules_an_unsafe_hand_action(self):
        job=self.job(valid=False)
        with patch('playthrough.automation.gathering.mining_lure.observe_lure',
                   return_value=dict(guardians=[],guardianAttackSteps=10,nodeDistance=1)):
            lure_step(job,dict(player=dict(Hp=100,MaxHp=100,X=5,Y=5)))
        job.schedule.assert_not_called()

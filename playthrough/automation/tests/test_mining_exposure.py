import unittest
import importlib

class ExposureTests(unittest.TestCase):
    def test_native_exposure_skips_redundant_npc_scan(self):
        policy=importlib.import_module('playthrough.automation.gathering.mining_policy')
        class Unreadable:
            def __iter__(self):raise AssertionError('Redundant threat scan')
        state={'player':{'X':1,'Y':1},'nearby':{'npcs':Unreadable()}}
        approach={'x':1,'y':1,'exposure':0,'steps':0}
        self.assertEqual(policy.score_approach(state,approach,{}),120)
        state['nearby']['npcs']=[{'X':2,'Y':1,'aggressive':True}]
        self.assertEqual(policy.score_approach(state,{'x':1,'y':1,'steps':0},{}),470)

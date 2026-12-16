import unittest
from pathlib import Path

from playthrough.automation.farming.material_goals import parse_goal, goals_reached, goal_progress
from types import SimpleNamespace
from playthrough.automation.farming.flow import FarmFlow
from playthrough.automation.farming.outcomes import RunStopped, StopReason, StateUnavailable

class MaterialGoalsTests(unittest.TestCase):
    def test_parse(self):
        self.assertEqual(parse_goal('376:20'), (376,20))
        for value in ('0:2', '376:0', 'a:2', '1:2:3'):
            with self.assertRaises(ValueError): parse_goal(value)

    def test_inventory_totals_and_all_goals(self):
        s={'inventory':{'items':[{'id':376,'Amount':8},{'id':376,'Amount':12},{'id':362,'Amount':23}]}}
        self.assertTrue(goals_reached(s, [(376,20)]))
        self.assertFalse(goals_reached(s, [(376,20),(362,24)]))
        self.assertFalse(goals_reached(s, [(563,1)]))
        self.assertFalse(goals_reached(s, []))
        self.assertEqual(goal_progress(s, [(376,20)]), [{'itemId':376,'have':20,'goal':20}])

    def test_unknown_never_means_complete(self):
        for s in ({}, {'inventory':{}}, {'inventory':{'items':[],'unsupported':True}},
                  {'inventory':{'items':[{'id':376,'Amount':-1}]}}):
            self.assertIsNone(goals_reached(s, [(376,20)]))

    def test_goal_stops_before_another_fight_or_relocation(self):
        farmer=SimpleNamespace(material_goals=((376,20),),
            state=lambda **kw:{'inventory':{'items':[{'id':376,'Amount':20}]}},
            reconciliation=SimpleNamespace(settle=lambda s:True), explain=lambda *a:None)
        flow=FarmFlow(farmer)
        with self.assertRaises(RunStopped) as stopped: flow.check()
        self.assertEqual(stopped.exception.reason, StopReason.GOAL)
        farmer.state=lambda **kw:{}
        with self.assertRaises(StateUnavailable): flow.check()

if __name__=='__main__': unittest.main()

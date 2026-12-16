"""Input, task and diagnostics contracts; no game session."""
from playthrough.automation.gathering import session
import json
import tempfile
import unittest
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import Mock, patch



from playthrough.automation.farming import profiles
from playthrough.automation.gathering.activities import make_task, MineTask, EquipTask, ReturnTask, RecoveryTask, GroundTask, ExploreTask
from playthrough.automation.gathering.tool_resources import ToolResourceJob as MiningJob
from playthrough.automation.farming.session import SessionRunner
from playthrough.automation.gathering.mining_planner import MiningPlan, plan_mining
from playthrough.automation.gathering.mining_metrics import harvest_outcome


class ImprovementsTests(unittest.TestCase):
    def test_all_hunt_inputs_have_the_same_normalized_shape(self):
        entry=dict(version=1,status='selected',mapId=50,monsterDefinitionId=1,monsterName='Fixture',
                   mapFiles={'.local/fixture.emf':'a'*64})
        with tempfile.TemporaryDirectory() as directory, patch.object(profiles,'maps_match'):
            path=Path(directory)/'hunts.json'
            inputs=[(entry,None),(dict(entry,build=None),None),(entry,'Fixture'),(dict(version=1,defaultHunt=profiles.hunts.key(entry),hunts=[entry]),None),
                    (dict(version=1,hunts=[entry]),'Fixture')]
            for document,selector in inputs:
                path.write_text(json.dumps(document))
                result=profiles.load_profile(path,selector)
                self.assertEqual(result,dict(entry,build={}))
                with patch('playthrough.automation.farming.session.HuntManager'):
                    runner=SessionRunner(SimpleNamespace(minutes=0,port=8765),result)
                    self.assertEqual(runner.report['build'],{})
        self.assertNotIn('build',entry)

    def test_tasks_require_only_their_own_payload(self):
        for kind,values,expected in [('mine',dict(node=1,x=2,y=3,direction=0),MineTask),('equip',dict(key='item'),EquipTask),
                ('return',{},ReturnTask),('recover',{},RecoveryTask),('ground',dict(node=1,x=2,y=3,key='drop'),GroundTask),
                ('explore',dict(node=1,x=2,y=3),ExploreTask)]:
            task=make_task(kind,**values)
            self.assertIsInstance(task,expected)
            self.assertEqual(task['kind'],kind)
            with self.assertRaises(TypeError):make_task(kind,typo=True,**values)
        with self.assertRaises(TypeError):make_task('mine',node=1)
        with self.assertRaises(TypeError):make_task('equip')
        with self.assertRaises(ValueError):make_task('unknown')

    def test_unchanged_plan_does_not_rebuild_diagnostics(self):
        plan=MiningPlan('wait','depleted','Waiting',())
        job=SimpleNamespace(focus=None,profile={'id':'fixture'},last_plan_key=None,last_plan_report=0,
                            dashboard=SimpleNamespace(activity=Mock()),report=Mock())
        with patch.object(MiningPlan,'diagnostics',return_value=[]) as diagnostics:
            MiningJob.report_plan(job,plan,0)
            MiningJob.report_plan(job,plan,1)
            self.assertEqual(diagnostics.call_count,1)
            MiningJob.report_plan(job,plan,30)
            self.assertEqual(diagnostics.call_count,2)
            job.focus=dict(node=1,began=30)
            MiningJob.report_plan(job,plan,31)
            job.focus['began']=32
            MiningJob.report_plan(job,plan,32)
            self.assertEqual(diagnostics.call_count,4)
        self.assertEqual(job.dashboard.activity.call_count,5)

    def test_harvest_failure_is_not_inferred_from_a_display_zero(self):
        self.assertEqual(harvest_outcome(dict(remaining=0,strikes=6)), 'unconfirmed')
        self.assertEqual(harvest_outcome(dict(remaining=1,strikes=6,reasonCode='health-low')), 'interrupted')
        self.assertEqual(harvest_outcome(dict(depleted=True)), 'depleted')
        self.assertEqual(harvest_outcome(dict(confirmedOre=1,remaining=0)), 'confirmed')

    def test_planning_uses_depletion_evidence_rather_than_snapshot_zero(self):
        state=dict(player=dict(X=50,Y=8,Hp=430,MaxHp=430))
        resources=[dict(Id=2,X=49,Y=8,Type=3,amount=0,depleted=False)]
        approaches=[dict(node=2,x=50,y=8,direction=1,valid=True,terrainValid=True,steps=0,routeRisk=0)]
        self.assertEqual(plan_mining(resources,state,approaches,{},0).kind,'work')
        resources[0]['depleted']=True
        self.assertEqual(plan_mining(resources,state,approaches,{},0).reason,'depleted')
        del resources[0]['depleted']
        self.assertEqual(plan_mining(resources,state,approaches,{},0).reason,'depleted')

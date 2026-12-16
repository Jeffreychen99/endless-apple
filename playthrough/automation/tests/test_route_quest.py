import unittest
from types import SimpleNamespace
from unittest.mock import Mock, patch
from playthrough.automation.quests.route_flow import choose_stage, RouteContext, RouteQuestJob
from playthrough.automation.quests.conversation import matches_quest
from playthrough.automation.routing import router

class RouteQuestTests(unittest.TestCase):
    def test_route_admission_checks_quest_catalog_not_hunt_evidence(self):
        from playthrough.automation.quests.run import QuestRunner
        task={'id':'sos','kind':'route'}
        runner=SimpleNamespace(task=task, options=SimpleNamespace(catalog='quests.json'), manager=Mock())
        with patch('playthrough.automation.quests.run.load',return_value=[task]) as load:
            self.assertFalse(QuestRunner.ensure_activity_profile(runner))
        runner.manager.ensure_profile.assert_not_called()
        load.assert_called_once_with('quests.json')
        with patch('playthrough.automation.quests.run.load',return_value=[dict(task,name='changed')]):
            with self.assertRaises(router.RouteError):QuestRunner.ensure_activity_profile(runner)

    def test_only_explicit_states_dispatch(self):
        task={'stages':[{'id':'accept','stateIds':[None,0]}, {'id':'claim','stateIds':[12]}]}
        self.assertEqual(choose_stage(task,None)['id'],'accept')
        self.assertEqual(choose_stage(task,{'StateId':12})['id'],'claim')
        with self.assertRaises(router.RouteError):choose_stage(task,{'StateId':13})

    def test_header_exception_requires_unique_matching_title(self):
        t={'questId':220,'dialogueHeaderQuestId':217}
        self.assertTrue(matches_quest({'QuestId':217,'Titles':[{'Id':220}]},t))
        self.assertFalse(matches_quest({'QuestId':217,'Titles':[{'Id':220},{'Id':218}]},t))
        self.assertFalse(matches_quest({'QuestId':219,'Titles':[{'Id':220}]},t))

    def test_same_map_warp_uses_local_hint_without_global_route(self):
        route={'id':'down','fromMap':311,'toMap':311,'sourceBounds':[0,0,45,26],
               'targetBounds':[0,49,45,82],'steps':[{'op':'walk','mapId':311,'x':24,'y':26,'arrivalMap':311}]}
        host=SimpleNamespace(route=Mock(),travel_to=Mock())
        c=RouteContext.__new__(RouteContext)
        c.job=SimpleNamespace(runner=SimpleNamespace(task={'travelRoutes':[route]}))
        c.host=host
        c.scene=Mock(side_effect=[{'map':311,'player':{'X':25,'Y':16,'Hp':710,'MaxHp':710}}, {'map':311,'player':{'X':25,'Y':16,'Hp':710,'MaxHp':710}}, {'map':311,'player':{'X':25,'Y':16,'Hp':710,'MaxHp':710}},
                                  {'map':311,'player':{'X':24,'Y':50}},
                                  {'map':311,'player':{'X':22,'Y':50}}])
        c.navigate_point({'mapId':311,'x':22,'y':50})
        host.travel_to.assert_not_called()
        self.assertEqual(host.route.call_count,2)
        self.assertEqual(host.route.call_args_list[0].args[0],route['steps'])

    def test_low_health_uses_existing_safe_recovery_before_walk(self):
        host=SimpleNamespace(route=Mock(),recover_travel_health=Mock())
        c=RouteContext.__new__(RouteContext)
        c.job=SimpleNamespace(runner=SimpleNamespace(task={}),report=Mock())
        c.host=host
        low={'map':310,'player':{'X':6,'Y':40,'Hp':200,'MaxHp':710}}
        healthy={'map':310,'player':{'X':6,'Y':40,'Hp':700,'MaxHp':710}}
        c.scene=Mock(side_effect=[low,healthy,healthy,healthy])
        c.navigate_point({'mapId':310,'x':6,'y':52})
        host.recover_travel_health.assert_called_once_with(310)
        host.route.assert_called_once()

    def test_reward_needs_experience_and_state_change_and_counts_once(self):
        row={'reward':{'questId':220,'cash':100,'xp':1000,'objectiveState':11}}
        job=RouteQuestJob.__new__(RouteQuestJob)
        job.initial_cycles=0
        job.context=SimpleNamespace(ledger=SimpleNamespace(save=Mock()))
        job.runner=SimpleNamespace(quest_status={},report={})
        job.report=Mock()
        contract={'questId':220,'rewardItem':1,'rewardAmount':0,'rewardExperience':8000}
        # Match the compact inventory snapshot shape.
        state={'inventory':{'items':[{'id':1,'Amount':100}]},'experience':{'Total':8999},'quests':{'Entries':[]}}
        self.assertFalse(job.reward_confirmed(contract,row,state))
        state['experience']['Total']=9000
        self.assertTrue(job.reward_confirmed(contract,row,state))
        self.assertEqual(row['cycles'],1)
        self.assertFalse(job.reward_confirmed(contract,row,state))
        self.assertEqual(row['cycles'],1)

if __name__=='__main__':unittest.main()

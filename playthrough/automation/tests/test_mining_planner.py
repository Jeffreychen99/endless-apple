"""End-to-end pure planning: route budgets, guardians and explainable waiting."""
import json
import tempfile
import unittest
from pathlib import Path


from playthrough.automation.gathering.mining_history import MiningHistory, MiningCycle, approach_key
from playthrough.automation.gathering.mining_planner import plan_mining


class MiningPlannerTests(unittest.TestCase):
    def setUp(self):
        self.state=dict(player=dict(X=50,Y=8,Hp=430,MaxHp=430))
        self.resources=[dict(Id=2,X=49,Y=8,Type=3,amount=1)]
        self.approaches=[dict(node=2,x=50,y=8,direction=1,valid=True,terrainValid=True,
                              guardianDistance=None,exposure=0,steps=0,routeRisk=0)]
        self.metrics={}

    def plan(self,**kwargs):
        return plan_mining(self.resources,self.state,self.approaches,self.metrics,
                           kwargs.pop('largest_hit',0),**kwargs)

    def test_route_evidence_and_risk_do_not_raise_starting_health(self):
        self.state['player']['Hp']=330
        self.metrics['2']=dict(approaches={'3,1:50,8,1':dict(ore=2,damage=100,approachDamage=20)})
        self.assertEqual(self.plan(largest_hit=99).kind,'work')
        self.assertEqual(self.plan(largest_hit=99).selected.required_hp,208)
        self.approaches[0]['routeRisk']=8
        self.assertEqual(self.plan(largest_hit=99).selected.required_hp,208)
        self.approaches[0]['routeRisk']=0
        key=approach_key(self.state['player'],50,8,1)
        self.metrics['2']['approaches'][key]=dict(ore=0,damage=300,approachDamage=150)
        self.assertEqual(self.plan(largest_hit=99).selected.required_hp,208)

    def test_other_route_history_does_not_change_live_health_budget(self):
        self.state['player']['Hp']=330
        self.metrics['2']=dict(approaches={
            '3,2:50,8,1':dict(ore=2,damage=0),
            '3,1:48,8,3':dict(ore=2,damage=0)})
        self.assertEqual(self.plan(largest_hit=99).selected.required_hp,208)

    def test_failed_node_is_retained_instead_of_a_cheaper_remote_node(self):
        self.resources.append(dict(Id=1,X=24,Y=35,Type=3,amount=1))
        self.approaches.append(dict(node=1,x=24,y=34,direction=2,valid=True,terrainValid=True,steps=20,guardianAttackSteps=20))
        self.approaches[0].update(steps=25,guardianDistance=3,guardianAttackSteps=3)
        result=self.plan(focus=dict(node=2,mode='bait'))
        self.assertEqual((result.kind,result.selected.node),('lure',2))
        self.resources[0]['amount']=0
        self.assertEqual(self.plan(focus=dict(node=2,mode='bait')).selected.node,1)

    def test_356_hp_can_bait_without_full_health_gate(self):
        self.state['player']['Hp']=356
        self.approaches[0].update(steps=12,guardianDistance=4,guardianAttackSteps=4)
        self.resources.append(dict(Id=1,X=24,Y=35,Type=3,amount=1))
        self.approaches.append(dict(node=1,x=24,y=34,direction=0,valid=True,terrainValid=True,steps=35,guardianAttackSteps=20,routeRisk=0))
        key=approach_key(self.state['player'],24,34,0)
        self.metrics['1']=dict(approaches={key:dict(ore=1,damage=0,approachDamage=0)})
        result=self.plan(focus=dict(node=2,mode='bait'),largest_hit=99)
        self.assertEqual((result.kind,result.selected.node),('lure',2))
        self.assertEqual(result.selected.required_hp,208)
        self.state['player']['Hp']=430
        result=self.plan(focus=dict(node=2,mode='bait'),largest_hit=99)
        self.assertEqual((result.kind,result.selected.node),('lure',2))

    def test_blocked_focus_yields_to_nearby_ready_ore(self):
        self.approaches[0].update(steps=14,guardianDistance=1,guardianAttackSteps=1)
        self.resources.append(dict(Id=1,X=24,Y=35,Type=3,amount=1))
        alternative=dict(node=1,x=24,y=34,direction=0,valid=True,terrainValid=True,
                         steps=7,guardianDistance=4,guardianAttackSteps=3)
        self.approaches.append(alternative)
        self.assertEqual(self.plan(focus=dict(node=2,mode='bait')).selected.node,1)
        self.assertEqual(self.plan(guarded_nodes={2}).selected.node,1)
        alternative['guardianAttackSteps']=1
        self.assertEqual(self.plan(focus=dict(node=2,mode='bait')).kind,'lure')
        alternative.update(guardianAttackSteps=3,valid=False)
        self.assertEqual(self.plan(focus=dict(node=2,mode='bait')).selected.node,2)

    def test_bait_and_mining_share_the_live_escape_budget(self):
        self.state['player']['Hp']=330
        self.approaches[0].update(steps=20,guardianDistance=1,guardianAttackSteps=1)
        result=self.plan(focus=dict(node=2,mode='bait'),largest_hit=99)
        self.assertEqual(result.kind,'lure')
        self.approaches[0].update(steps=3,guardianAttackSteps=6)
        self.assertEqual(self.plan(focus=dict(node=2,mode='bait'),largest_hit=99).kind,'work')
        self.state['player']['Hp']=200
        result=self.plan(focus=dict(node=2,mode='bait'),largest_hit=99)
        self.assertEqual((result.kind,result.selected.required_hp),('heal',208))
        self.state['player']['Hp']=330
        self.approaches[0].update(guardianAttackSteps=20)
        self.assertEqual(self.plan(focus=dict(node=2,mode='retry'),largest_hit=99).kind,'work')

    def test_failed_nearby_node_requires_a_new_bait_opening(self):
        self.approaches[0].update(steps=7,guardianDistance=3,guardianAttackSteps=3)
        result=self.plan(focus=dict(node=2,mode='bait'))
        self.assertEqual(result.kind,'lure')
        self.approaches[0]['guardianAttackSteps']=6
        self.assertEqual(self.plan(focus=dict(node=2,mode='bait')).kind,'work')
        self.approaches[0]['guardianAttackSteps']=3
        self.assertEqual(self.plan().kind,'work')

    def test_farthest_guardian_approach_precedes_closest_player_side(self):
        self.approaches[0].update(guardianDistance=2, guardianAttackSteps=3, steps=1)
        self.approaches.append(dict(node=2,x=48,y=8,direction=3,valid=True,
                                   terrainValid=True,guardianDistance=2,
                                   guardianAttackSteps=5,steps=20,routeRisk=0))
        self.assertEqual(self.plan().selected.x,48)
        self.assertEqual(self.plan().diagnostics()[0]['x'],48)
        # Fresh guardian movement changes the preferred side immediately.
        self.approaches[0]['guardianAttackSteps']=6
        self.assertEqual(self.plan().selected.x,50)

    def test_equal_attack_reach_prefers_further_standing_tile(self):
        self.approaches[0].update(guardianDistance=2,guardianAttackSteps=4,steps=5)
        self.approaches.append(dict(node=2,x=48,y=8,direction=3,valid=True,
                                   terrainValid=True,guardianDistance=4,
                                   guardianAttackSteps=4,steps=2,routeRisk=0))
        self.assertEqual(self.plan().selected.x,48)
        self.assertEqual(self.plan(focus=dict(node=2,mode='retry')).selected.x,48)
        self.approaches[-1]['valid']=False
        self.assertEqual(self.plan().selected.x,50)

    def test_equal_guardian_reach_uses_trip_cost(self):
        self.approaches[0].update(guardianAttackSteps=5,steps=1)
        self.approaches.append(dict(node=2,x=48,y=8,direction=3,valid=True,
                                   terrainValid=True,guardianAttackSteps=5,steps=20))
        self.assertEqual(self.plan().selected.x,50)

    def test_safer_side_not_excluded_by_untested_history(self):
        self.state['player']['Hp']=350
        key=approach_key(self.state['player'],50,8,1)
        self.metrics['2']=dict(approaches={key:dict(ore=2,damage=10)})
        self.approaches[0]['guardianAttackSteps']=3
        self.approaches.append(dict(node=2,x=48,y=8,direction=3,valid=True,
                                   terrainValid=True,guardianAttackSteps=5,steps=20))
        self.assertEqual(self.plan().selected.x,48)

    def test_measured_recovery_cost_avoids_a_fast_but_damaging_route(self):
        self.approaches.append(dict(node=2,x=48,y=8,direction=3,valid=True,terrainValid=True,exposure=0,steps=0,routeRisk=0))
        routes={}
        for a,damage,seconds in zip(self.approaches,(100,0),(10,80)):
            routes[approach_key(self.state['player'],a['x'],a['y'],a['direction'])]=dict(attempts=1,ore=1,seconds=seconds,damage=damage)
        self.metrics['2']=dict(approaches=routes)
        self.assertEqual(self.plan().selected.x,50)
        self.assertEqual(self.plan(recovery_seconds_per_hp=1).selected.x,48)
        # Already-accounted recovery is not charged again.
        routes[next(iter(routes))]['seconds']=120
        self.assertEqual(self.plan(recovery_seconds_per_hp=1).selected.x,48)

    def test_remembered_guarded_node_uses_bait_instead_of_another_side(self):
        self.approaches[0]['guardianDistance']=6
        self.resources.append(dict(Id=3,X=54,Y=29,Type=3,amount=1))
        self.approaches.append(dict(node=3,x=54,y=28,direction=0,valid=True,terrainValid=True,guardianDistance=20))
        plan=self.plan(guarded_nodes={2})
        self.assertEqual((plan.kind,plan.selected.node),('lure',2))
        self.approaches[0]['guardianDistance']=12
        self.assertEqual(self.plan(guarded_nodes={2}).kind,'work')

    def test_guardian_path_steps_override_node_radius(self):
        self.approaches[0].update(guardianDistance=1,guardianAttackSteps=10)
        self.assertEqual(self.plan().kind,'work')
        self.approaches[0].update(guardianDistance=10,guardianAttackSteps=1)
        self.assertEqual(self.plan().kind,'lure')
        self.approaches[0]['guardianAttackSteps']=2
        self.assertEqual(self.plan().kind,'work')

    def test_unknown_availability_does_not_imply_depletion(self):
        self.resources[0]['amount']=None
        self.assertEqual((self.plan().kind,self.plan().reason),('work','ready'))
        self.assertIsNone(self.resources[0]['amount'])

    def test_explicit_depletion_is_explained(self):
        self.resources[0]['amount']=0
        plan=self.plan()
        self.assertEqual((plan.kind,plan.reason),('wait','depleted'))
        self.assertEqual(plan.diagnostics()[0]['reason'],'depleted')

    def test_four_tile_guard_matches_existing_idle_danger_boundary(self):
        for distance in range(1,8):
            with self.subTest(distance=distance):
                self.approaches[0].update(guardianDistance=distance,exposure=8-distance)
                self.assertEqual(self.plan().kind,'lure' if distance<=4 else 'work')

    def test_observed_wider_contacts_can_only_expand_the_guard(self):
        self.approaches[0]['guardianDistance']=5
        self.assertEqual(self.plan(guard_radius=6).reason,'guardian')

    def test_older_host_without_guard_distance_remains_conservative(self):
        self.approaches[0].pop('guardianDistance')
        self.approaches[0]['exposure']=1
        self.assertEqual(self.plan().reason,'guardian')

    def test_bad_route_does_not_exclude_another_cardinal_approach(self):
        key=approach_key(self.state['player'],50,8,1)
        self.metrics['2']=dict(damage=400,approachDamage=250,ore=10,
                              approaches={key:dict(damage=350,approachDamage=350,ore=1,attempts=1,seconds=1)})
        self.approaches.append(dict(node=2,x=48,y=8,direction=3,valid=True,terrainValid=True,exposure=0))
        alternate=approach_key(self.state['player'],48,8,3)
        self.metrics['2']['approaches'][alternate]=dict(attempts=1,ore=1,seconds=80,damage=0)
        plan=self.plan(recovery_seconds_per_hp=1)
        self.assertEqual(plan.kind,'work')
        self.assertEqual((plan.selected.x,plan.selected.y),(48,8))
        self.assertEqual(plan.selected.required_hp,131)
        self.assertEqual(self.metrics['2']['approaches'][key]['approachDamage'],350)

    def test_successful_route_uses_live_escape_budget(self):
        key=approach_key(self.state['player'],50,8,1)
        self.metrics['2']=dict(approaches={key:dict(damage=86,approachDamage=86,ore=2)})
        self.state['player']['Hp']=375
        plan=self.plan()
        self.assertEqual(plan.kind,'work')
        self.assertEqual(plan.selected.required_hp,131)

    def test_new_starting_area_does_not_inherit_another_route_loss(self):
        key=approach_key(self.state['player'],50,8,1)
        self.metrics['2']=dict(approaches={key:dict(damage=350,approachDamage=350,ore=1)})
        self.assertEqual(self.plan().kind,'work')
        self.state['player']['X']=10
        self.assertEqual(self.plan().kind,'work')
        self.assertNotEqual(self.plan().selected.key,key)

    def test_unknown_route_does_not_require_95_percent_hp(self):
        self.metrics['2']=dict(damage=400,approachDamage=250,ore=10)
        self.state['player']['Hp']=380
        plan=self.plan()
        self.assertEqual((plan.kind,plan.selected.required_hp),('work',131))

    def test_unusable_route_is_explained(self):
        self.approaches[0]['valid']=False
        self.assertEqual(self.plan().reason,'route')

    def test_nonwalkable_geometry_is_not_reported_as_a_health_failure(self):
        self.approaches[0].update(valid=False,terrainValid=False)
        plan=self.plan()
        self.assertEqual((plan.kind,plan.reason),('wait','terrain'))

    def test_complete_diagnostics_explain_mixed_wait_reasons(self):
        self.resources.append(dict(Id=3,X=54,Y=29,Type=3,amount=0))
        self.approaches.append(dict(node=3,x=54,y=28,direction=0,valid=True,terrainValid=True))
        self.approaches[0]['valid']=False
        plan=self.plan()
        self.assertEqual({row['reason'] for row in plan.diagnostics()},{'route','depleted'})
        self.assertIn('without a usable route',plan.note)
        self.assertIn('depleted',plan.note)
        json.dumps(plan.diagnostics())

    def test_unproductive_history_cannot_make_same_health_unaffordable(self):
        self.resources.append(dict(Id=3,X=54,Y=29,Type=3,amount=1))
        self.approaches.append(dict(node=3,x=54,y=28,direction=0,valid=True,terrainValid=True))
        key=approach_key(self.state['player'],54,28,0)
        self.metrics['3']=dict(approaches={key:dict(damage=10,approachDamage=10,ore=1)})
        self.state['player']['Hp']=350
        plan=self.plan()
        self.assertEqual((plan.kind,plan.selected.node),('work',2))


class MiningHistoryTests(unittest.TestCase):
    def test_legacy_evidence_is_preserved_and_new_routes_persist_separately(self):
        with tempfile.TemporaryDirectory() as directory:
            path=Path(directory)/'history.json'
            legacy=dict(nodes={'2':dict(damage=224,approachDamage=200,ore=3,attempts=4,seconds=500)},largestHit=68,cooldown={})
            path.write_text(json.dumps(legacy))
            history=MiningHistory(path,lambda:0)
            cycle=MiningCycle(2,0,20,430,'3,0:50,8,1')
            history.record_approach(cycle,420)
            history.record_damage(cycle,310)
            history.close_cycle(cycle,21,310,100)
            history.guardian_contact_distance=5
            history.save(68)
            restored=MiningHistory(path,lambda:0)
            node=restored.nodes['2'];route=node['approaches'][cycle.approach]
            self.assertEqual(node['approachDamage'],200)
            self.assertEqual(node['damage'],224)
            self.assertEqual(route['approachDamage'],10)
            self.assertEqual(route['damage'],120)
            self.assertEqual(route['ore'],1)
            self.assertEqual(route['attempts'],1)
            self.assertEqual(restored.guardian_contact_distance,5)

    def test_starting_area_identity_is_stable_within_an_area_and_changes_across_areas(self):
        a=approach_key(dict(X=50,Y=8),49,7,0)
        self.assertEqual(a,approach_key(dict(X=51,Y=9),49,7,0))
        self.assertNotEqual(a,approach_key(dict(X=10,Y=8),49,7,0))

"""Node clearing admission, native fight handoff and durable uncertainty."""
import copy
import json
import tempfile
import unittest
from pathlib import Path
from types import SimpleNamespace
from playthrough.automation.gathering.clearing import NodeClearing, blockers, matches_build, validate_policy
from playthrough.automation.gathering.activities import make_task


def policy():
    return dict(mapIds=[290],monsters=[329,330,331],equipment=dict(Weapon=1004,Shield=1160),
        minimumBuild=dict(MinDamage=382,Accuracy=182,Armor=101,Evade=106,MaxHp=740),
        measuredLossHp=91,largestHitHp=36,evidence='synthetic-measurement')


class ClearingTests(unittest.TestCase):
    def setUp(self):
        self.tmp=tempfile.TemporaryDirectory();self.addCleanup(self.tmp.cleanup)
        self.state=dict(map=290,player=dict(X=5,Y=5,Hp=740,MaxHp=740,Sitting=False),
            attributes=dict(MinDamage=382,Accuracy=182,Armor=101,Evade=106),pending={},inventory=dict(unsupported=False,items=[]),
            equipment=[dict(slot='Weapon',id=1004),dict(slot='Shield',id=1160)],
            nearby=dict(npcs=[dict(Id=7,DefinitionId=329,X=7,Y=5,HealthPercent=100,dead=False,name='Scorpion')]))
        self.profile=dict(id='fixture',mapId=290,threatRadius=8,clearing=policy(),nodes=[dict(id=0,x=8,y=5,type=1)])
        self.bundle=dict(state=self.state,resources=[dict(Id=0,X=8,Y=5,Type=1,amount=1)])
        self.sent=[];self.scheduled=[];self.rests=[];self.events=[]
        self.target=dict(Id=7,DefinitionId=329,steps=2)
        self.result=dict(status='confirmed',changes=dict(combat=dict(definitionId=329,fightDamage=72,fightLargestHit=36,elapsedMs=10514)))
        def request(command):
            self.sent.append(command)
            return dict(changes=dict(target=self.target))
        def action(op,**fields):
            self.sent.append(dict(op=op,**fields))
            return self.result
        def schedule(kind,**fields):
            self.scheduled.append((kind,fields));self.job.work=make_task(kind,**fields)
        self.job=SimpleNamespace(memory_path=Path(self.tmp.name)/'state.json',profile=self.profile,map_id=290,
            planning_snapshot=self.bundle,quarantined=set(),observe=lambda **k:self.state,
            schedule=schedule,rest=lambda *a,**k:self.rests.append((a,k)),report=lambda **r:self.events.append(r),
            request=action,host=SimpleNamespace(request=request),stand=lambda s:None,
            dashboard=SimpleNamespace(activity=lambda *a,**k:None),transition=lambda s:None)
        self.clearing=NodeClearing(self.job)

    def test_only_nonquarantined_usable_nodes_and_approved_uninjured_species(self):
        self.assertEqual(len(blockers(self.profile,self.bundle,set())),1)
        self.assertFalse(blockers(self.profile,self.bundle,{0}))
        self.bundle['resources'][0].update(amount=0,depleted=True)
        self.assertFalse(blockers(self.profile,self.bundle,set()))
        self.bundle['resources'][0].update(amount=1,depleted=False)
        for change in (dict(DefinitionId=900),dict(dead=True),dict(HealthPercent=50),dict(X=40)):
            original=copy.deepcopy(self.state['nearby']['npcs'][0]);self.state['nearby']['npcs'][0].update(change)
            self.assertFalse(blockers(self.profile,self.bundle,set()))
            self.state['nearby']['npcs'][0]=original

    def test_other_maps_and_wrong_gear_never_send_combat(self):
        self.job.map_id=287
        self.assertFalse(self.clearing.schedule(self.state))
        self.job.map_id=290;self.state['equipment'][0]['id']=1117
        self.assertFalse(matches_build(self.state,policy()))
        self.assertFalse(self.clearing.schedule(self.state));self.assertFalse(self.sent)

    def test_guardian_is_cleared_before_a_budgeted_hand_challenge_can_start(self):
        approaches=[dict(node=0,valid=True,budgetedHand=True),dict(node=99,valid=True)]
        self.assertEqual(self.clearing.safe_approaches(self.state,approaches),[approaches[1]])
        self.state['nearby']['npcs']=[]
        self.assertEqual(self.clearing.safe_approaches(self.state,approaches),approaches)

    def test_heal_before_clearing_and_keep_native_benchmark_reserve(self):
        self.state['player']['Hp']=650
        self.assertTrue(self.clearing.schedule(self.state));self.assertTrue(self.rests);self.assertFalse(self.scheduled)
        self.state['player']['Hp']=740
        self.assertTrue(self.clearing.schedule(self.state));self.clearing.step()
        command=next(c for c in self.sent if c['op']=='fight')
        self.assertEqual(command['target'],7);self.assertEqual(command['combatReserveHp'],518)
        self.assertGreaterEqual(command['minFightHp'],703);self.assertNotIn('handCollection',command)
        self.assertTrue(command['huntContinuation'])
        self.assertTrue(command['isolatedFight']);self.assertEqual(command['threatRadius'],8)
        self.assertFalse(self.clearing.saved['pending'])
        samples=next(iter(self.clearing.saved['builds'].values()))
        self.assertEqual(samples['329']['confirmedKills'],1)
        self.assertEqual(samples['329']['maxDamageHp'],72)

    def test_fresh_native_selection_cannot_substitute_an_unrelated_monster(self):
        self.clearing.schedule(self.state);self.target=dict(Id=99,DefinitionId=329,steps=1)
        self.clearing.step();self.assertFalse(any(c['op']=='fight' for c in self.sent))

    def test_other_monsters_prevent_admission_and_new_adds_cancel_queued_clearing(self):
        self.clearing.schedule(self.state)
        self.state['nearby']['npcs'].append(dict(Id=8,DefinitionId=331,X=8,Y=6,dead=False))
        self.assertFalse(self.clearing.schedule(self.state))
        self.clearing.step();self.assertFalse(self.sent)

    def test_old_pack_measurements_are_preserved_under_their_original_context(self):
        self.clearing.saved['builds']['old-pack-context']={'331':dict(maxDamageHp=185,largestHitHp=43)}
        self.clearing.schedule(self.state);self.clearing.step()
        restored=NodeClearing(self.job)
        self.assertEqual(restored.saved['builds']['old-pack-context']['331']['maxDamageHp'],185)
        self.assertEqual(len(restored.saved['builds']),2)

    def test_offscreen_known_monsters_are_considered_without_extra_server_requests(self):
        self.state['clearingCreatures']=self.state['nearby']['npcs']
        self.state['nearby']['npcs']=[]
        self.assertTrue(self.clearing.schedule(self.state))
        self.assertFalse(self.sent)

    def test_wounded_blocker_prevents_harvesting_but_cannot_be_attacked(self):
        self.state['nearby']['npcs'][0]['HealthPercent']=50
        self.assertFalse(self.clearing.schedule(self.state))
        self.assertEqual(self.clearing.safe_approaches(self.state,[dict(node=0)]),[])

    def test_distant_blocker_uses_existing_approach_control(self):
        self.target['steps']=12;self.result['status']='approached'
        self.clearing.schedule(self.state);self.clearing.step()
        self.assertTrue(next(c for c in self.sent if c['op']=='fight')['approachOnly'])
        self.assertNotIn(7,self.clearing.excluded)

    def test_interrupted_request_is_durable_and_never_automatically_replayed(self):
        self.clearing.schedule(self.state)
        def failure(*a,**k):raise OSError('synthetic closed connection')
        self.job.request=failure
        with self.assertRaises(OSError):self.clearing.step()
        restored=NodeClearing(self.job)
        self.assertIsNotNone(restored.saved['pending'])
        self.assertFalse(restored.schedule(self.state))

    def test_worse_damage_survives_reinitialization_and_can_block_further_combat(self):
        self.clearing.schedule(self.state)
        self.result['changes']['combat'].update(fightDamage=250,fightLargestHit=60)
        self.result['status']='stopped';self.clearing.step()
        self.assertIn(7,self.clearing.excluded)
        restored=NodeClearing(self.job)
        self.assertGreater(restored.budget(self.state)[0],740)
        self.assertTrue(restored.schedule(self.state));self.assertTrue(self.rests[-1][1]['waiting'])
        self.assertFalse(self.job.quarantined) # Combat cannot change harvest uncertainty.

    def test_invalid_policy_fails_before_launch(self):
        for change in (dict(monsters=[True]),dict(mapIds=[]),dict(equipment=dict(Weapon=1004)),dict(largestHitHp=1000),dict(evidence='')):
            with self.assertRaises(ValueError):validate_policy(dict(policy(),**change),'hand')
        with self.assertRaises(ValueError):validate_policy(policy(),'tool')

    def test_farmer_strategy_clears_clusters_and_retains_worst_pack_damage(self):
        self.profile['clearing']['strategy']='farmer-melee'
        self.state['nearby']['npcs'].append(dict(Id=8,DefinitionId=331,X=8,Y=6,dead=False))
        self.clearing.saved['builds']['old-pack']={'331':dict(maxDamageHp=185,largestHitHp=64)}
        self.assertEqual(self.clearing.budget(self.state),(434,185))
        self.state['player']['Hp']=637
        self.assertTrue(self.clearing.schedule(self.state));self.clearing.step()
        command=next(c for c in self.sent if c['op']=='fight')
        self.assertFalse(command['isolatedFight'])
        self.assertTrue(command['huntContinuation'])
        self.assertEqual(command['combatReserveHp'],185)
        self.assertEqual(self.clearing.saved['builds']['old-pack']['331']['maxDamageHp'],185)

    def test_farmer_strategy_still_blocks_when_observed_damage_exceeds_capacity(self):
        self.profile['clearing']['strategy']='farmer-melee'
        self.clearing.saved['builds']['older-build']={'331':dict(maxDamageHp=350,largestHitHp=64)}
        self.assertGreater(self.clearing.budget(self.state)[0],740)
        self.assertTrue(self.clearing.schedule(self.state))
        self.assertTrue(self.rests[-1][1]['waiting']);self.assertFalse(self.sent)

    def test_passive_neighbors_only_need_clearing_when_occupying_a_collection_tile(self):
        npc=self.state['nearby']['npcs'][0]
        npc.update(DefinitionId=330,aggressive=False,threatening=False,X=6)
        self.assertFalse(blockers(self.profile,self.bundle,set()))
        npc['X']=7
        self.assertEqual(len(blockers(self.profile,self.bundle,set())),1)
        open_side=dict(node=0,x=8,y=6)
        self.assertEqual(self.clearing.safe_approaches(self.state,[dict(node=0,x=7,y=5),open_side]),[open_side])
        npc.update(X=6,threatening=True)
        self.assertEqual(len(blockers(self.profile,self.bundle,set())),1)

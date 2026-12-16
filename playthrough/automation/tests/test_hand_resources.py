"""Hand node selection, complete-cycle counts and uncertain-write boundaries."""
import copy
import tempfile
import threading
import unittest
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import patch


from playthrough.automation.gathering import runner
from playthrough.automation.gathering import resource_profiles
from playthrough.automation.routing import router
from playthrough.automation.gathering.hand_resources import HandResourceJob, available_approaches
from playthrough.automation.gathering.dashboard import GatherStatus
from playthrough.automation.gathering.activities import GatherState


class HandTests(unittest.TestCase):
    def setUp(self):
        self.tmp=tempfile.TemporaryDirectory();self.addCleanup(self.tmp.cleanup)
        root=Path(self.tmp.name);(root/'playthrough/runs').mkdir(parents=True)
        p=patch.object(runner,'ROOT',root);p.start();self.addCleanup(p.stop)
        self.profile=copy.deepcopy(resource_profiles.select(resource_profiles.catalog(resource_profiles.DEFAULT_CATALOG),'eggs'))
        self.profile['nodes']=[dict(id=0,x=5,y=4,type=0)]
        self.state=dict(ready=True,map=15,player=dict(X=5,Y=5,Direction=2,Hp=100,MaxHp=100,Sitting=False),equipment=[],pending={},inventory=dict(Weight=10,Capacity=100,items=[dict(id=99,Amount=0)]))
        self.resource=dict(Id=0,X=5,Y=4,Type=0,amount=1)
        self.approach=dict(node=0,x=5,y=5,direction=2,valid=True,steps=0,guardianDistance=None)
        self.sent=[];self.outcome='confirmed';self.vanish=False
        def request(c):
            self.sent.append(c)
            if c['op']=='observe':
                return dict(changes=dict(state=copy.deepcopy(self.state),resources=[dict(self.resource)],approaches=[dict(self.approach)]))
            if c['op']=='face':
                self.state['player']['Direction']=c['direction']
                if self.vanish:self.resource['amount']=0
                return dict(status='sent')
            if c['op']=='walk':
                self.state['player'].update(X=c['x'],Y=c['y']);return dict(status='arrived')
            if c['op']=='collect' and self.outcome=='confirmed':self.state['inventory']['items'][0]['Amount']+=1
            return dict(status=self.outcome)
        self.host=SimpleNamespace(request=request,farm_state=lambda:copy.deepcopy(self.state))
        self.args=SimpleNamespace(resource_profile=self.profile,deadline=300,last_progress=0,goal=10,stop_event=threading.Event())
        self.dashboard=GatherStatus(10,clock=lambda:0,profile=self.profile)
        self.job=HandResourceJob(self.host,self.args,self.dashboard,clock=lambda:0,sleep=lambda _:None)

    def test_safe_collection_takes_priority_over_clearing(self):
        with patch.object(self.job.clearing,'schedule',side_effect=AssertionError('Unnecessary combat')):
            self.job.choose()
        self.assertEqual(self.job.work.kind,'hand')

    def test_blocked_collection_can_schedule_clearing_before_luring_or_waiting(self):
        self.approach['valid']=False
        with patch.object(self.job.clearing,'schedule',return_value=True) as clearing, \
             patch.object(self.job,'schedule_lure',side_effect=AssertionError('Wrong handoff')):
            self.job.choose()
        clearing.assert_called_once()

    def test_arrival_rechecks_clearing_before_writing_a_harvest(self):
        self.job.choose()
        with patch.object(self.job.clearing,'safe_approaches',return_value=[]):
            self.job.hand_step()
        self.assertFalse(any(c['op']=='collect' for c in self.sent))
        self.assertFalse(self.job.uncertain)
        self.assertEqual(self.job.state,GatherState.CHECK)

    def test_blocker_combat_admission_is_not_replaced_by_collection_health_threshold(self):
        self.state['player']['Hp']=80
        self.approach['valid']=False
        with patch.object(self.job.clearing,'schedule',return_value=True) as clearing, \
             patch.object(self.job,'rest',side_effect=AssertionError('Premature collection healing')):
            self.job.choose()
        clearing.assert_called_once()
        self.assertFalse(any(c['op']=='collect' for c in self.sent))

    def test_available_collection_still_heals_instead_of_starting_unnecessary_combat(self):
        self.state['player']['Hp']=80
        with patch.object(self.job.clearing,'schedule',side_effect=AssertionError('Unnecessary combat')):
            self.job.choose()
        self.assertEqual(self.job.work.kind,'rest')

    def test_confirmed_inventory_receipt_survives_immediate_escape(self):
        self.job.choose()
        request=self.host.request
        collected=[False]
        def reply(command):
            if collected[0] and command['op']=='observe':
                raise router.SafetyRetreat('Native post-harvest departure')
            result=request(command)
            if command['op']=='collect':
                collected[0]=True
                result['changes']=dict(inventory=copy.deepcopy(self.state['inventory']))
            return result
        self.host.request=reply
        self.job.hand_step()
        self.assertEqual(self.job.runtime.collected_count,1)
        self.assertFalse(self.job.uncertain)
        self.assertFalse(self.job.quarantined)

    def test_hand_approach_accounts_for_threat_exposure_before_shortest_path(self):
        near=dict(self.approach,budgetedHand=True,steps=2,exposure=7)
        safe=dict(self.approach,budgetedHand=True,x=6,steps=5,exposure=0)
        rows=available_approaches(self.profile,dict(resources=[self.resource],approaches=[near,safe]))
        self.assertEqual(rows[0]['x'],6)

    def test_retreat_during_error_reconciliation_keeps_owner_running(self):
        self.job.schedule('relocate',destination=dict(mapId=69))
        self.job.work_step=lambda: (_ for _ in ()).throw(router.RouteError('Path changed'))
        self.job.scene=lambda: (_ for _ in ()).throw(router.SafetyRetreat('Retreat superseded observation'))
        with patch.object(self.job.recovery,'begin') as begin:
            self.assertIsNone(self.job.tick())
        begin.assert_called_once()

    def test_redemption_away_from_collection_map_schedules_normal_return(self):
        self.job.resume_redemption=True
        self.job.redemption=SimpleNamespace(run=lambda **kw:self.state.update(map=392))
        self.job.scene=lambda:copy.deepcopy(self.state)
        self.job.choose()
        self.assertEqual(self.job.work.kind,'return')

    def test_idle_switch_adopts_only_after_arrival_and_isolates_node_history(self):
        from playthrough.automation.common.locations import LocationSelector
        now=[0]
        self.job.areas.selector=LocationSelector(lambda:now[0])
        home=dict(self.profile,validationStatus='reference-configured');home.pop('locations',None)
        other=dict(home,mapId=69,mapName='Other area')
        self.job.areas.profiles=[home,other]
        self.job.areas.selector.round_trip=lambda *a,**kw:10
        self.job.history.node(0)['attempts']=9
        self.job.uncertain=[dict(map=15,node=0,before=0,session='old')]
        def travel(source,destination):self.state['map']=destination
        self.host.travel_to=travel
        with patch.object(resource_profiles,'verify_map'):
            self.assertFalse(self.job.areas.consider(self.state,'Empty'))
            now[0]=11
            self.assertTrue(self.job.areas.consider(self.state,'Empty'))
            self.assertEqual(self.job.map_id,15)
            self.job.work_step()
            self.assertEqual(self.job.map_id,69)
            self.assertEqual(self.job.runtime.profile['mapId'],69)
            self.assertEqual(self.args.resource_profile['mapId'],15)
            self.assertEqual(self.job.profile['itemId'],99)
            self.assertEqual(self.job.history.node(0)['attempts'],0)
            self.assertEqual(self.job.quarantined,set())
            self.assertEqual(len(self.job.uncertain),1)
            self.job.areas.adopt(home)
            self.assertEqual(self.job.history.node(0)['attempts'],9)
            self.assertEqual(self.job.quarantined,{0})

    def test_pending_collection_never_rotates(self):
        self.state['pending']['harvestPending']=True
        with patch.object(self.job.areas.selector,'choose') as choose:
            self.assertFalse(self.job.areas.consider(self.state,'Empty'))
        choose.assert_not_called()

    def test_collection_window_begins_on_first_target_map_check_and_does_not_renew(self):
        self.args.minutes=5
        self.job.clock=lambda:100
        self.job.choose()
        self.assertEqual(self.job.runtime.started_at,100)
        self.assertEqual(self.job.runtime.deadline,400)
        self.job.clock=lambda:120
        self.job.choose()
        self.assertEqual(self.job.runtime.deadline,400)

    def test_wrong_map_does_not_start_collection_clock(self):
        self.args.minutes=5
        self.state['map']=14
        with self.assertRaises(runner.MineReturnRequired):self.job.choose()
        self.assertFalse(hasattr(self.args,'resource_started_at'))

    def test_hand_planning_uses_execution_threat_radius(self):
        self.profile['threatRadius']=12
        self.job.section('mining-check')
        self.assertEqual(self.sent[-1]['threatRadius'],12)
        self.assertEqual(self.sent[-1]['resourceTypes'],self.profile['resourceTypes'])

    def test_profile_avoids_known_failed_portals_on_own_host(self):
        self.profile['avoidPortals']=[[215,3,41,408]]
        job=HandResourceJob(self.host,self.args,self.dashboard,clock=lambda:0,sleep=lambda _:None)
        self.assertEqual(self.host.route_exclusions[(215,3,41,408)],float('inf'))

    def test_profile_is_tool_free_and_explicitly_gated(self):
        resource_profiles.validate(self.profile)
        with self.assertRaises(router.RouteError):resource_profiles.ensure_runnable(self.profile)
        bad=dict(self.profile,toolItemId=1071)
        with self.assertRaises(router.RouteError):resource_profiles.validate(bad)
        self.assertTrue(resource_profiles.validate(dict(self.profile,baiting=True))['baiting'])
        with self.assertRaises(router.RouteError):resource_profiles.validate(dict(self.profile,resourceTypes=[3]))

    def test_all_configured_available_nodes_are_ranked_by_reachable_distance(self):
        profile=dict(self.profile,nodes=[dict(id=0,x=5,y=4,type=0),dict(id=1,x=9,y=4,type=0)])
        other=dict(self.resource,Id=1,X=9)
        approaches=[dict(self.approach,steps=8),dict(self.approach,node=1,steps=2)]
        self.assertEqual([a['node'] for a in available_approaches(profile,dict(resources=[self.resource,other],approaches=approaches))],[1,0])
        for changed in [dict(self.resource,amount=0),dict(self.resource,X=8),dict(self.resource,Type=1)]:
            self.assertEqual(available_approaches(self.profile,dict(resources=[changed],approaches=[self.approach])),[])
        self.assertEqual(available_approaches(self.profile,dict(resources=[self.resource],approaches=[dict(self.approach,guardianDistance=8)])),[])

    def test_confirmed_collect_counts_only_actual_gain_and_clears_intent(self):
        self.job.choose();self.assertEqual(self.job.work.kind,'hand')
        self.job.work_step()
        self.assertEqual(self.state['inventory']['items'][0]['Amount'],1)
        self.assertFalse(self.job.intent_path.exists())
        self.assertEqual([c['op'] for c in self.sent if c['op']!='observe'],['collect'])
        self.assertTrue(next(c for c in self.sent if c['op']=='collect')['handCollection'])
        self.assertGreater(next(c for c in self.sent if c['op']=='collect')['gatherReserveHp'],0)

    def test_already_facing_node_does_not_queue_turn_that_cancels_harvest(self):
        original=self.host.request
        queued_turn=[]
        def request(c):
            if c['op']=='face':queued_turn.append(c)
            if c['op']=='collect' and queued_turn:return dict(status='unconfirmed')
            return original(c)
        self.host.request=request
        self.job.choose();self.job.work_step()
        self.assertEqual(queued_turn,[])
        self.assertEqual(self.state['inventory']['items'][0]['Amount'],1)

    def test_server_supplies_collection_facing_without_an_explicit_turn(self):
        self.state['player']['Direction']=0
        self.job.choose();self.job.work_step()
        self.assertEqual([c['op'] for c in self.sent if c['op']!='observe'],['collect'])
        self.assertEqual(self.state['inventory']['items'][0]['Amount'],1)

    def test_pending_arrival_move_replans_without_collecting(self):
        self.job.choose();self.state['pending']['MovePending']=True
        self.job.work_step()
        self.assertEqual(self.job.state,GatherState.CHECK)
        self.assertFalse(any(c['op']=='collect' for c in self.sent))
        self.assertFalse(self.job.intent_path.exists())

    def test_depleted_after_arrival_sends_no_collection(self):
        self.state['player']['Direction']=1
        self.job.choose();self.resource.update(amount=0,depleted=True);self.job.work_step()
        self.assertFalse(any(c['op']=='collect' for c in self.sent))
        self.assertFalse(self.job.intent_path.exists())

    def test_uncertain_collection_quarantines_node_across_restart_without_replay(self):
        self.outcome='unconfirmed';self.job.choose()
        self.job.work_step()
        self.assertTrue(self.job.intent_path.exists())
        restarted=HandResourceJob(self.host,self.args,self.dashboard)
        self.assertIn(0,restarted.quarantined)
        self.assertEqual(sum(c['op']=='collect' for c in self.sent),1)

    def test_interrupted_collection_stays_quarantined_in_current_job(self):
        original=self.host.request
        def request(command):
            if command['op']=='collect':raise router.SafetyRetreat('Emergency escape')
            return original(command)
        self.host.request=request
        self.job.choose()
        with self.assertRaises(router.SafetyRetreat):self.job.work_step()
        self.assertIn(0,self.job.quarantined)
        self.assertEqual(len(self.job.uncertain),1)
        # The same old positive amount is not proof of a new refill.
        self.job.choose()
        self.assertIn(0,self.job.quarantined)

    def test_failed_approach_is_not_replayed_on_next_check(self):
        original=self.host.request
        self.state['player']['X']=4
        self.host.request=lambda c:dict(status='stopped',reasonCode='ground-danger') if c['op']=='walk' else original(c)
        self.job.choose();self.job.work_step()
        self.assertIn((0,5,5),self.job.blocked_approaches)
        self.job.choose()
        self.assertNotEqual(self.job.work.kind,'hand')
        self.job.clock=lambda:61
        self.job.choose()
        self.assertEqual(self.job.work.kind,'hand')

    def test_partial_refill_releases_held_node_but_constant_stock_does_not(self):
        self.outcome='unconfirmed';self.job.choose();self.job.work_step()
        self.job.choose()
        self.assertIn(0,self.job.quarantined)
        self.resource['amount']=2
        self.job.choose()
        self.assertNotIn(0,self.job.quarantined)
        self.assertEqual(self.job.work.kind,'hand')
        self.assertEqual(sum(c['op']=='collect' for c in self.sent),1)

    def test_known_pre_dispatch_rejection_does_not_leave_uncertain_intent(self):
        self.outcome='rejected';self.job.choose();self.job.work_step()
        self.assertFalse(self.job.intent_path.exists())

    def test_waits_for_respawn_without_tool_or_collection_mutations(self):
        self.resource['amount']=0;self.job.choose()
        self.assertEqual(self.job.state,GatherState.ACT)
        self.assertFalse(any(c['op']!='observe' for c in self.sent))

    def test_previous_session_no_gain_reconciles_from_fresh_settled_inventory(self):
        import json
        self.job.intent_path.write_text(json.dumps([dict(map=15,node=0,item=99,before=0,session='old')]))
        self.state['pending']['harvestPending']=False
        restarted=HandResourceJob(self.host,self.args,self.dashboard,clock=lambda:0,sleep=lambda _:None)
        restarted.choose()
        self.assertEqual(restarted.quarantined,set())
        self.assertEqual(restarted.work.kind,'hand')
        self.assertTrue(restarted.intent_path.with_suffix('.reconciled.jsonl').exists())

    def test_changed_fresh_inventory_reconciles_without_crediting_an_old_harvest(self):
        import json
        self.job.intent_path.write_text(json.dumps([dict(map=15,node=0,item=99,before=0,session='old')]))
        self.state['pending']['harvestPending']=False
        self.state['inventory']['items'][0]['Amount']=2
        self.resource['amount']=None
        restarted=HandResourceJob(self.host,self.args,self.dashboard,clock=lambda:0,sleep=lambda _:None)
        restarted.choose()
        self.assertNotIn(0,restarted.quarantined)
        self.assertEqual(restarted.work.kind,'hand')
        self.assertEqual(restarted.initial,2)
        self.assertEqual(restarted.runtime.collected_count,0)
        audit=json.loads(restarted.intent_path.with_suffix('.reconciled.jsonl').read_text())
        self.assertEqual(audit['outcome'],'fresh-session-inventory-reconciled-unattributed')
        self.assertEqual(audit['before'],0);self.assertEqual(audit['observed'],2)

    def test_reconciliation_waits_for_a_settled_new_session_and_preserves_current_attempts(self):
        import json
        records=[dict(map=15,node=0,item=99,before=0,session='old'),
                 dict(map=15,node=1,item=99,before=0,session=self.job.session)]
        self.job.intent_path.write_text(json.dumps(records))
        self.state['pending']['harvestPending']=True
        restarted=HandResourceJob(self.host,self.args,self.dashboard,clock=lambda:0,sleep=lambda _:None)
        restarted.choose()
        self.assertTrue(restarted.reconcile_session)
        self.assertEqual(restarted.quarantined,{0,1})
        self.state['pending']['harvestPending']=False
        restarted.choose()
        self.assertFalse(restarted.reconcile_session)
        self.assertEqual(restarted.quarantined,{1})

    def test_unknown_quantity_is_attemptable_like_shared_client(self):
        self.resource['amount']=None
        self.job.choose()
        self.assertEqual(self.job.work.kind,'hand')
        self.job.work_step()
        self.assertEqual(self.state['inventory']['items'][0]['Amount'],1)

    def test_each_map_reconciles_older_sessions_once_without_releasing_current_attempts(self):
        self.state['pending']['harvestPending']=False
        self.job.uncertain=[dict(map=69,node=0,item=99,before=4,session='old')]
        self.job.reconcile_collection_session(self.state)
        self.assertEqual(self.job.reconciled_maps,{15})
        self.assertEqual(len(self.job.uncertain),1)
        self.job.map_id=69
        self.job.reconcile_collection_session(self.state)
        self.assertEqual(len(self.job.uncertain),1)
        self.state['map']=69
        self.job.reconcile_collection_session(self.state)
        self.assertEqual(self.job.reconciled_maps,{15,69})
        self.assertFalse(self.job.uncertain)

    def test_initial_display_zero_is_attemptable_when_not_confirmed_depleted(self):
        self.resource.update(amount=0,depleted=False)
        self.job.choose()
        self.assertEqual(self.job.work.kind,'hand')
        self.job.work_step()
        self.assertEqual(self.state['inventory']['items'][0]['Amount'],1)

    def test_confirmed_depletion_wins_over_unknown_quantity(self):
        self.resource.update(amount=None,depleted=True)
        self.job.choose()
        self.assertEqual(self.job.state,GatherState.ACT)
        self.assertFalse(any(c['op']!='observe' for c in self.sent))

    def test_guarded_hand_node_delegates_to_existing_lure(self):
        self.profile['baiting']=True
        self.resource.update(amount=None,depleted=False)
        self.approach.update(valid=False,guardianDistance=2,guardianAttackSteps=2)
        with patch('playthrough.automation.gathering.hand_resources.mining_lure.observe_lure',
                   return_value=dict(available=True,point=dict(X=8,Y=8))):
            self.job.choose()
        self.assertEqual(self.job.work.kind,'lure')
        self.assertFalse(any(c['op'] in ('attack','fight','mine','collect') for c in self.sent))

    def test_known_empty_node_is_positioned_for_before_predicted_refill(self):
        tracker=self.job.respawns;tracker.clock=lambda:120
        for at,amount,action in ((0,1,13),(10,0,22),(110,1,22),(120,0,22)):
            tracker.observe(dict(mapId=15,action=action,amounts=[dict(node=0,amount=amount)]),at)
        self.resource.update(amount=0,depleted=True)
        self.state['player'].update(X=1,Y=5)
        self.approach['steps']=4
        self.job.choose()
        self.assertEqual(self.job.work.kind,'position')
        self.assertEqual(self.job.work.node,0)
        self.assertFalse(any(c['op']=='collect' for c in self.sent))

    def test_stocked_budgeted_approach_is_not_blocked_by_old_eight_tile_radius(self):
        self.approach.update(guardianDistance=3,budgetedHand=True)
        self.job.choose()
        self.assertEqual(self.job.work.kind,'hand')

    def test_low_health_waits_before_any_node_action(self):
        self.state['player']['Hp']=90;self.job.choose()
        self.assertEqual(self.job.state,GatherState.ACT)
        self.assertFalse(any(c['op']!='observe' for c in self.sent))


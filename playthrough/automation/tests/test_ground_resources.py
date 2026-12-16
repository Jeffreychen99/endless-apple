"""Offline ground-collection identity, recovery and no-mutation boundaries."""
import copy
import json
from pathlib import Path
import unittest
from types import SimpleNamespace
import threading
from unittest.mock import patch
import tempfile


from playthrough.automation.gathering import resource_profiles
from playthrough.automation.gathering import runner
from playthrough.automation.gathering.ground_resources import GroundResourceJob, identity
from playthrough.automation.gathering.dashboard import GatherStatus
from playthrough.automation.gathering.activities import GatherState


class GroundTests(unittest.TestCase):
    def setUp(self):
        self.tmp=tempfile.TemporaryDirectory();self.addCleanup(self.tmp.cleanup)
        self.root=Path(self.tmp.name);(self.root/'playthrough/runs').mkdir(parents=True)
        p=patch.object(runner,'ROOT',self.root);p.start();self.addCleanup(p.stop)
        self.profile=dict(resource_profiles.select(resource_profiles.catalog(resource_profiles.DEFAULT_CATALOG),'rare-shell'),validationStatus='offline-only')
        self.now=0
        self.state=dict(ready=True,map=392,player=dict(X=3,Y=3,Hp=430,MaxHp=430,Sitting=False),equipment=[],pending={},inventory=dict(Weight=10,Capacity=100,items=[dict(id=865,Amount=2)]))
        self.item=dict(Id=77,ItemId=865,X=4,Y=3,Amount=1,approachX=3,approachY=3,key='fresh')
        self.sent=[];self.outcome='confirmed';self.reason=None;self.candidates=[self.item];self.points=[]
        def request(c):
            self.sent.append(c)
            if c['op']=='observe':
                if c['section']=='ground-resource-check':return dict(changes=dict(state=copy.deepcopy(self.state),candidates=self.candidates,exploration=self.points))
                if c['section']=='rest-site':return dict(changes=dict(safe=True))
            if c['op']=='gather-ground' and self.outcome=='confirmed':self.state['inventory']['items'][0]['Amount']+=1
            return dict(status='arrived' if c['op']=='walk' else self.outcome,reasonCode=self.reason)
        host=SimpleNamespace(request=request,farm_state=lambda:copy.deepcopy(self.state))
        args=SimpleNamespace(resource_profile=self.profile,deadline=300,last_progress=0,goal=10,stop_event=threading.Event())
        self.job=GroundResourceJob(host,args,GatherStatus(10,clock=lambda:self.now,profile=self.profile),clock=lambda:self.now,sleep=lambda _:None)

    def test_startup_low_health_uses_shared_recovery_before_travel(self):
        from unittest.mock import Mock
        self.state.update(map=53)
        self.state['player'].update(Hp=69,MaxHp=590)
        self.job.host.travel_to=Mock(side_effect=AssertionError('unsafe startup travel'))
        self.job.prepare()
        self.job.host.travel_to.assert_not_called()
        original=self.job.host.request
        def request(command):
            if command.get('section')=='rest-site':return dict(changes=dict(safe=False))
            if command['op']=='recover':
                self.sent.append(command)
                return dict(status='recovering')
            return original(command)
        self.job.host.request=request
        self.job.schedule('return')
        self.job.work_step()
        self.assertTrue(self.job.retreating)
        self.assertEqual(self.job.recovery_kind,'return-site')
        self.assertEqual(self.sent[-1],dict(op='recover',mapId=53))
        self.job.host.travel_to.assert_not_called()

    def test_collection_timer_starts_after_arrival_not_during_prepare(self):
        self.job.args.minutes=5
        self.job.runtime.started_at=None
        self.job.prepare()
        self.assertIsNone(self.job.runtime.started_at)
        self.now=120
        self.job.check()
        self.assertEqual(self.job.runtime.started_at,120)
        self.assertEqual(self.job.end,420)

    def test_shell_profile_has_no_tool_no_bait_and_requires_explicit_validation(self):
        resource_profiles.validate(self.profile)
        with self.assertRaises(resource_profiles.router.RouteError):resource_profiles.ensure_runnable(self.profile)
        resource_profiles.ensure_runnable(self.profile,True)
        with self.assertRaises(resource_profiles.router.RouteError):resource_profiles.validate(dict(self.profile,baiting=True))

    def test_confirmed_pickup_counts_inventory_and_never_mines_or_equips(self):
        self.job.check();self.assertEqual(self.job.work['kind'],'ground')
        self.job.work_step()
        self.assertEqual(self.job.dashboard.snapshot()['mined'],1)
        pickup=next(c for c in self.sent if c['op']=='gather-ground')
        self.assertEqual((pickup['target'],pickup['index'],pickup['key'],pickup['threatRadius']),(77,865,'fresh',8))
        self.assertFalse(any(c['op'] in ('mine','equip','attack') for c in self.sent))

    def test_collection_accounting_does_not_read_the_dashboard(self):
        with patch.object(self.job.dashboard, 'snapshot', side_effect=AssertionError('Display read by worker')):
            self.job.check()
            self.job.work_step()
        self.assertEqual(self.job.runtime.collected_count, 1)
        resumed=GroundResourceJob(self.job.host,self.job.args,self.job.dashboard,
                                 clock=lambda:self.now,sleep=lambda _:None)
        self.assertEqual(resumed.runtime.collected_count, 1)
        resumed.check()
        resumed.work_step()
        self.assertEqual(resumed.runtime.collected_count, 2)

    def test_uncertain_drop_identity_is_scoped_to_its_map(self):
        token=identity(self.item,self.job.map_id)
        self.job.quarantine.add(token)
        self.assertNotIn(identity(self.item,self.job.map_id+1),self.job.quarantine)

    def test_low_health_does_not_dispatch_pickup(self):
        self.state['player']['Hp']=400
        self.job.check();self.assertEqual(self.job.state,GatherState.ACT)
        self.assertFalse(any(c['op']!='observe' for c in self.sent))

    def test_uncertain_pickup_is_not_replayed_after_recheck(self):
        self.outcome='unconfirmed'
        self.job.check();self.job.work_step();self.job.check()
        self.assertEqual(sum(c['op']=='gather-ground' for c in self.sent),1)
        self.assertEqual(self.job.state,GatherState.ACT)
        self.assertIn(identity(self.item,self.job.map_id),self.job.runtime.uncertain_ground)

    def test_uncertain_identity_is_persisted_before_dispatch(self):
        self.outcome='unconfirmed';self.job.check();self.job.work_step()
        saved=json.loads(self.job.quarantine_path.read_text())
        self.assertIn(list(identity(self.item,self.job.map_id)),saved)

    def test_confirmed_identity_does_not_block_a_later_respawn(self):
        self.job.check();self.job.work_step()
        self.assertNotIn(identity(self.item,self.job.map_id),self.job.quarantine)

    def test_pre_dispatch_rejection_does_not_quarantine_shell(self):
        self.outcome='rejected';self.reason='pickup-unavailable'
        self.job.check();self.job.work_step();self.job.check()
        self.assertNotIn(identity(self.item,self.job.map_id),self.job.quarantine)
        self.assertEqual(self.job.work['kind'],'ground')

    def test_no_safe_ground_or_exploration_waits_without_baiting(self):
        self.candidates=[];self.job.check()
        self.assertEqual(self.job.state,GatherState.ACT)
        self.assertFalse(any(c['op']!='observe' for c in self.sent))

    def test_exploration_uses_guarded_walk_and_no_pickup(self):
        self.candidates=[];self.points=[dict(id=11,x=11,y=3)]
        self.job.check();self.job.work_step()
        walk=next(c for c in self.sent if c['op']=='walk')
        self.assertTrue(walk['groundCollection']);self.assertEqual(walk['threatRadius'],8)

    def test_busy_exploration_waits_and_replans_without_skipping_point(self):
        self.candidates=[];self.points=[dict(id=11,x=11,y=3)]
        self.job.check()
        original=self.job.host.request
        def busy_walk(command):
            if command['op']=='walk':
                self.sent.append(command)
                return dict(status='busy',reasonCode='engine-busy')
            return original(command)
        self.job.host.request=busy_walk
        self.job.work_step()
        self.assertEqual(self.job.state,GatherState.CHECK)
        self.assertNotIn(11,self.job.visited)
        self.assertIsNone(self.job.cycle)
        self.job.check()
        self.assertEqual(self.job.work['node'],11)

    def test_busy_pickup_was_not_dispatched_and_is_not_quarantined(self):
        self.outcome='busy';self.reason='engine-busy'
        self.job.check();self.job.work_step()
        self.assertEqual(self.job.state,GatherState.CHECK)
        self.assertNotIn(identity(self.item,self.job.map_id),self.job.quarantine)
        self.assertEqual(self.job.runtime.collected_count,0)
        self.job.check()
        self.assertEqual(self.job.work['kind'],'ground')

    def test_unrecognized_exploration_outcome_still_requires_reconciliation(self):
        self.candidates=[];self.points=[dict(id=11,x=11,y=3)]
        self.job.check()
        original=self.job.host.request
        self.job.host.request=lambda c: dict(status='unconfirmed') if c['op']=='walk' else original(c)
        with self.assertRaisesRegex(runner.router.RouteError,'movement uncertain'):
            self.job.work_step()

    def test_exploration_keeps_old_locations_until_the_sweep_finishes(self):
        self.candidates=[];self.points=[dict(id=22,x=19,y=6)]
        self.job.visited={11:0};self.now=200
        self.job.check()
        self.assertIn(11,self.job.visited)
        self.assertIn(11,self.sent[0]['excludeTargets'])
        self.assertEqual(self.job.work['node'],22)

    def test_completed_sweep_restarts_without_sleeping_or_delaying_visible_items(self):
        self.candidates=[];self.job.visited={11:0};self.now=200
        self.job.check()
        self.assertEqual(self.job.visited,{})
        self.assertEqual(self.job.state,GatherState.CHECK)
        self.candidates=[self.item];self.job.check()
        self.assertEqual(self.job.work['kind'],'ground')

    def test_collection_timer_starts_on_arrival_and_is_not_renewed(self):
        self.job.args.minutes=5;self.now=20
        with patch.object(runner.GatherJob,'_run',side_effect=lambda:(self.job.check(),'done')[1]):
            self.assertEqual(self.job.run(),'done')
            self.assertEqual((self.job.runtime.deadline,self.job.end),(320,320))
            self.now=60;self.job.run()
            self.assertEqual(self.job.runtime.deadline,320)

    def test_known_route_finishes_before_collection_timer_starts(self):
        from unittest.mock import Mock
        self.state['map']=391;self.job.args.minutes=5
        def arrive(source,destination):
            self.assertEqual((source,destination),(391,392))
            self.state['map']=392;self.now=40
        self.job.host.travel_to=Mock(side_effect=arrive)
        def work():
            self.job.schedule('return');self.job.work_step();self.job.check()
            return 'done'
        with patch.object(runner.GatherJob,'_run',side_effect=work):
            self.assertEqual(self.job.run(),'done')
        self.job.host.travel_to.assert_called_once_with(391,392)
        self.assertEqual(self.job.runtime.deadline,340)

    def test_wrong_arrival_cannot_start_collection(self):
        from unittest.mock import Mock
        self.state['map']=368
        self.job.host.travel_to=Mock()
        self.job.prepare();self.job.schedule('return');self.job.work_step()
        with self.assertRaises(runner.MineReturnRequired):self.job.check()
        self.job.host.travel_to.assert_called_once_with(368,392)
        self.assertIsNone(self.job.runtime.started_at)
        self.assertFalse(any(c['op']=='gather-ground' for c in self.sent))

    def test_missing_route_keeps_owner_and_retries_startup_without_collecting(self):
        from unittest.mock import Mock
        from playthrough.automation.routing.errors import NoKnownRoute
        self.job.sleep=lambda seconds:setattr(self,'now',self.now+seconds)
        self.job.prepare=Mock(side_effect=[NoKnownRoute('Missing return transport'),None])
        with patch.object(runner.GatherJob,'_run',return_value='done'):
            self.assertEqual(self.job.run(),'done')
        self.assertEqual(self.job.prepare.call_count,2)
        self.assertEqual(self.now,15)
        self.assertEqual(self.sent,[])

    def test_missing_route_wait_obeys_stop_without_starting_collection(self):
        from unittest.mock import Mock
        from playthrough.automation.routing.errors import NoKnownRoute
        self.job.sleep=lambda seconds:self.job.args.stop_event.set()
        self.job.prepare=Mock(side_effect=NoKnownRoute('Missing return transport'))
        with patch.object(runner.GatherJob,'_run') as work:
            self.assertEqual(self.job.run(),'user')
        work.assert_not_called()
        self.assertEqual(self.sent,[])

    def test_unvalidated_launch_does_not_build_replace_or_log_in(self):
        from playthrough.automation.gathering import launch_mining
        with patch.object(launch_mining.sys,'argv',['launch_mining.py','--resource','rare-shell']),patch.object(launch_mining.resource_profiles,'select',return_value=self.profile),patch.object(launch_mining,'run') as run,patch.object(launch_mining,'replacement_session') as replace,patch('sys.stderr'):
            self.assertEqual(launch_mining.main(),1)
        run.assert_not_called();replace.assert_not_called()

    def test_goal_is_bag_count_and_does_not_hand_in_or_attack(self):
        self.state['inventory']['items'][0]['Amount']=10
        self.assertEqual(self.job.check(),'goal')
        self.assertFalse(any(c['op']!='observe' for c in self.sent))

    def test_experimental_resource_is_labeled_before_selection(self):
        self.assertIn('unavailable for normal runs',resource_profiles.selection_label(self.profile))
        self.assertNotIn('experimental',resource_profiles.selection_label(resource_profiles.DEFAULT_RESOURCE))

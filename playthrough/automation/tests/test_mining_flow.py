"""Synthetic mining FSM and exclusive timing regressions; never a game login."""
from playthrough.automation.gathering.mining_lure import guardian_followed
from playthrough.automation.gathering import session as gather_session
from playthrough.automation.gathering.tool_resources import ToolResourceJob
import copy
import json
import tempfile
import unittest
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import patch
import threading


from playthrough.automation.gathering import runner
from playthrough.automation.gathering.dashboard import GatherStatus
from playthrough.automation.gathering.mining_history import approach_key, MiningCycle
from playthrough.automation.gathering.mining_policy import entry_hp


class Host:
    def __init__(self):
        self.snapshot = dict(ready=True, map=368, player=dict(X=50,Y=8,Hp=430,MaxHp=430,Sitting=False),
                             equipment=[dict(id=1071)], pending={},
                             inventory=dict(Weight=60,Capacity=124,items=[dict(id=563,Amount=20)]))
        self.sent = []
        self.outcome = 'confirmed'
        self.diagnostic_sink = None

    def farm_state(self):
        return copy.deepcopy(self.snapshot)

    def request(self, command):
        self.sent.append(command)
        op = command['op']
        if op == 'observe':
            if command['section'].startswith('mining-lure-'):
                return dict(status='observed',changes=dict(available=True,point=dict(X=50,Y=7)))
            if command['section']=='mining-check':
                return dict(status='observed',changes=dict(state=self.farm_state(),
                    resources=self.request(dict(op='observe',section='resources'))['changes'],
                    safety=self.request(dict(op='observe',section='mining-status'))['changes'],
                    approaches=self.request(dict(op='observe',section='mining-approaches'))['changes'],planningMs=0))
            changes = {'mining-memory': dict(accepted=True), 'resources': [dict(Id=2,X=49,Y=8,Type=3,amount=1)],
                       'mining-approaches': [dict(node=2,x=50,y=8,direction=1,valid=True,routeRisk=0)],
                       'diagnostics': dict(resourceSnapshot=dict(Applied=True,Records=0)),
                       'rest-site': dict(safe=True),
                       'mining-status': dict(map=368,player=dict(self.snapshot['player'],Hp=430))}
            return dict(status='observed',changes=changes[command['section']])
        if op == 'mine':
            self.diagnostic_sink('event', dict(status='mining-phase'))
            if self.outcome == 'confirmed':
                self.snapshot['inventory']['items'][0]['Amount'] += 1
        if op in ('sit','stand'):
            self.snapshot['player']['Sitting'] = op == 'sit'
        return dict(status=self.outcome)


class MiningFlowTests(unittest.TestCase):
    def setUp(self):
        self.directory = tempfile.TemporaryDirectory()
        self.addCleanup(self.directory.cleanup)
        root = Path(self.directory.name)
        (root/'playthrough/runs').mkdir(parents=True)
        self.patch = patch.object(runner, 'ROOT', root)
        self.patch.start()
        self.addCleanup(self.patch.stop)
        self.now = 0
        self.clock = lambda: self.now
        self.status = GatherStatus(128, clock=self.clock)
        self.host = Host()
        args = SimpleNamespace(deadline=300,last_progress=0,goal=128,stop_event=threading.Event())
        self.job = ToolResourceJob(self.host,args,self.status,clock=self.clock,sleep=self.sleep)
        self.host.diagnostic_sink = self.job.diagnostic

    def remember_route(self, **metric):
        key=approach_key(self.host.snapshot['player'],50,8,1)
        self.job.metrics.setdefault('2',{}).setdefault('approaches',{})[key]=metric

    def test_missing_tool_waits_before_any_destination_travel(self):
        self.host.snapshot['equipment']=[]
        with patch.object(self.job,'_run') as work:
            def stop_after_wait(seconds):
                self.assertEqual(self.status.snapshot()['status'],'Waiting for gathering tool')
                self.job.args.stop_event.set()
            self.job.sleep=stop_after_wait
            self.assertEqual(self.job.run(),'user')
            work.assert_not_called()
        self.assertFalse(any(c['op'] in ('walk','recover','mine','equip','locker-withdraw') for c in self.host.sent))

    def test_owned_tool_in_bag_passes_startup_without_equipping_or_travel(self):
        self.host.snapshot['equipment']=[]
        self.host.snapshot['inventory']['items'].append(dict(id=1071,Amount=1,key='tool'))
        self.job.prepare()
        self.assertEqual(self.job.require_tool(self.host.snapshot)['key'],'tool')
        self.assertEqual(self.host.sent,[])

    def test_empty_or_ambiguous_tool_stacks_do_not_authorize_work(self):
        from playthrough.automation.gathering.outcomes import RequiredToolUnavailable
        self.host.snapshot['equipment']=[]
        for stacks in ([dict(id=1071,Amount=0)], [dict(id=1071,Amount=1),dict(id=1071,Amount=1)]):
            self.host.snapshot['inventory']['items']=stacks
            with self.assertRaises(RequiredToolUnavailable):self.job.prepare()

    def test_lost_tool_during_gathering_is_not_reported_as_health_recovery(self):
        self.host.snapshot['equipment']=[]
        self.job.tick()
        self.assertEqual(self.status.snapshot()['status'],'Waiting for gathering tool')
        self.assertFalse(any(c['op']=='recover' for c in self.host.sent))

    def sleep(self, seconds):
        self.now += seconds

    def bait_fixture(self, blocked=True, second_node=False):
        self.job.focus=dict(node=2,began=0,mode='bait')
        original=self.host.request
        def request(command):
            section=command.get('section','')
            if section=='resources':
                rows=[dict(Id=2,X=49,Y=8,Type=3,amount=1)]
                if second_node:rows.append(dict(Id=1,X=24,Y=35,Type=3,amount=1))
                return dict(status='observed',changes=rows)
            if section=='mining-approaches':
                rows=[dict(node=2,x=50,y=8,direction=1,valid=True,steps=19,guardianDistance=3,
                           guardianAttackSteps=1 if blocked else 3,routeRisk=0)]
                if second_node:rows.append(dict(node=1,x=24,y=34,direction=0,valid=True,steps=35,
                                                guardianDistance=30,guardianAttackSteps=30,routeRisk=0))
                return dict(status='observed',changes=rows)
            if section.startswith('mining-lure-'):
                self.host.sent.append(command)
                return dict(status='observed',changes=dict(available=False,point=None,
                    guardianAttackSteps=1 if blocked else 3,nodeDistance=19,playerGuardianAttackSteps=15))
            return original(command)
        self.host.request=request

    def test_unavailable_retained_bait_allows_normal_safe_approach(self):
        self.bait_fixture(blocked=False)
        self.job.check()
        self.assertIsNone(self.job.focus)
        self.assertEqual((self.job.work['kind'],self.job.work['node']),('mine',2))
        self.assertEqual(sum(c.get('section')=='mining-lure-approach' for c in self.host.sent),1)

    def test_unavailable_remembered_bait_yields_to_distant_ready_node(self):
        self.bait_fixture(second_node=True)
        self.job.history.set_guarded(2,True)
        self.job.check()
        self.assertIsNone(self.job.focus)
        self.assertEqual((self.job.work['kind'],self.job.work['node']),('mine',1))
        self.assertFalse(any(c['op'] in ('mine','walk') for c in self.host.sent))

    def test_unavailable_bait_is_bounded_and_rechecked_without_cooldown(self):
        self.bait_fixture()
        self.job.check()
        self.assertIsNone(self.job.focus)
        self.assertEqual(sum(c.get('section')=='mining-lure-approach' for c in self.host.sent),1)
        original=self.host.request
        def request(command):
            if command.get('section')=='mining-lure-approach':
                return dict(status='observed',changes=dict(available=True,point=dict(X=50,Y=7)))
            return original(command)
        self.host.request=request
        self.job.check()
        self.assertEqual(self.job.work['kind'],'lure')
        self.assertEqual(self.now,0)

    def test_immediate_bait_escape_requests_work_recovery_with_entry_reserve(self):
        self.bait_fixture()
        original=self.host.request
        def request(command):
            if command.get('section')=='mining-lure-approach':
                return dict(status='observed',changes=dict(evade=True,available=False))
            if command['op']=='recover':
                self.host.sent.append(command)
                return dict(status='recovering')
            return original(command)
        self.host.request=request
        self.job.schedule('lure',node=2,x=50,y=8,direction=1,stage='approach',began=0)
        self.job.lure_step(self.host.snapshot)
        recovery=next(c for c in self.host.sent if c['op']=='recover')
        self.assertEqual(recovery['recoveryIntent'],'work')
        self.assertEqual(recovery['miningResumeHp'],entry_hp(self.host.snapshot['player'],self.job.largest_hit))
        self.assertTrue(self.job.retreating)

    def test_execution_releases_focus_when_bait_geometry_becomes_unavailable(self):
        self.bait_fixture(blocked=False)
        self.job.schedule('lure',node=2,x=50,y=8,direction=1,stage='approach',began=0)
        self.job.lure_step(self.host.snapshot)
        self.assertIsNone(self.job.focus)
        self.assertFalse(any(c['op']=='walk' for c in self.host.sent))

    def test_planning_uses_one_consistent_host_observation(self):
        original=self.host.request
        bundle=dict(state=self.host.farm_state(),resources=[dict(Id=2,X=49,Y=8,Type=3,amount=1)],
                    safety=dict(map=368,player=self.host.snapshot['player']),
                    approaches=[dict(node=2,x=50,y=8,direction=1,valid=True,routeRisk=0)],planningMs=2)
        commands=[]
        def request(command):
            commands.append(command)
            if command.get('section')=='mining-check':
                return dict(status='observed',changes=bundle)
            return original(command)
        self.host.request=request
        self.job.check()
        self.assertEqual(sum(c.get('section')=='mining-check' for c in commands),1)
        self.assertFalse(any(c.get('section') in ('resources','mining-status','mining-approaches') for c in commands))
        self.assertEqual(self.job.work['kind'],'mine')

    def test_seated_recovery_records_actual_hp_rate_for_route_scoring(self):
        self.host.snapshot['player'].update(Hp=300,Sitting=True)
        original=self.host.request
        def request(command):
            result=original(command)
            if command.get('section')=='mining-status':
                result['changes']['player'].update(Hp=305,Sitting=True)
            return result
        self.host.request=request
        self.job.rest(409)
        self.job.recovery.step()
        self.assertEqual(self.job.history.healing_hp,5)
        self.assertEqual(self.job.history.recovery_seconds_per_hp,1)
        self.job.save()
        loaded=runner.MiningHistory(self.job.memory_path,self.clock)
        self.assertEqual(loaded.recovery_seconds_per_hp,1)

    def test_world_ready_before_actor_vitals_waits_without_harvesting(self):
        original=self.host.farm_state
        reads=[dict(ready=True,map=368,player=None),dict(ready=False,map=368,player=None),original()]
        self.host.farm_state=lambda: reads.pop(0)
        self.job.check()
        self.assertEqual(self.now,1)
        self.assertEqual(self.job.work['kind'],'mine')
        self.assertFalse(any(c['op']=='mine' for c in self.host.sent))

    def test_missing_player_recovery_is_bounded_without_game_mutations(self):
        self.host.snapshot['player']=None
        with self.assertRaisesRegex(runner.RetryableDisconnect,'readiness stalled'):
            self.job.observe()
        self.assertEqual(self.now,60)
        self.assertEqual(self.host.sent,[])

    def test_portal_between_checks_uses_return_handoff(self):
        self.host.snapshot['map']=367
        with self.assertRaises(runner.MineReturnRequired):self.job.check()
        self.assertFalse(any(c['op']=='mine' for c in self.host.sent))

    def test_unknown_map_has_specific_location_failure(self):
        self.host.snapshot['map']=999
        with self.assertRaisesRegex(runner.router.RouteError,'map 999'):self.job.observe()

    def test_ticket_shop_is_a_supported_return_start(self):
        self.host.snapshot['map']=59
        self.assertEqual(self.job.scene()['map'],59)
        self.assertEqual(self.job.return_steps(59),[dict(op='walk',mapId=59,x=5,y=12,arrivalMap=19)])

    def test_insufficient_ticket_funds_stop_instead_of_pausing_and_retrying(self):
        self.host.snapshot['map']=19
        actual=Path(runner.__file__).resolve().parents[3]
        def route(_):raise runner.router.InsufficientTravelFunds('Need120Eons, have119.')
        self.host.route=route
        with patch.object(runner,'ROOT',actual),self.assertRaises(runner.router.InsufficientTravelFunds):self.job.run()

    def test_ticket_failure_is_not_converted_to_retryable_disconnect(self):
        from unittest.mock import Mock
        self.job.args.login_file=Path('/synthetic')
        self.host.terminal_event=dict(sessionRetryable=True)
        self.host.server_notice_seen=False
        self.host.process=SimpleNamespace(poll=lambda:1)
        job=SimpleNamespace(snapshot=None,save=Mock(),diagnostic=Mock(),run=Mock(side_effect=runner.router.TravelSupplyError('Unconfirmed ticket purchase')))
        with patch.object(runner.router,'Host',return_value=self.host),patch.object(gather_session,'create_job',return_value=job),patch.object(gather_session,'await_ready',return_value=True):
            with self.assertRaises(runner.router.TravelSupplyError):gather_session.run_attempt(self.job.args,self.status)

    def test_respawn_in_aeven_heals_before_any_return_route(self):
        self.host.snapshot.update(map=15)
        self.host.snapshot['player'].update(Hp=50,Sitting=True)
        original=self.host.request
        def request(command):
            if command.get('section')=='rest-site':return dict(status='observed',changes=dict(safe=True))
            return original(command)
        self.host.request=request
        self.host.route=lambda steps:self.fail('must heal before return travel')
        self.job.schedule('return')
        self.job.work_step()
        self.assertEqual(self.job.work['kind'],'return')
        self.assertEqual(self.status.snapshot()['activity'],'healing')
        self.assertEqual(self.now,5)

    def test_return_uses_existing_router_and_ticketed_ferry_itinerary(self):
        actual=Path(runner.__file__).resolve().parents[3]
        with patch.object(runner,'ROOT',actual):
            for source in (14,15,19,59,104,360,361):
                steps=self.job.return_steps(source)
                runner.router.validate(steps)
                self.assertEqual(steps[0]['mapId'],source)
                self.assertNotEqual(steps[-1]['arrivalMap'],source)
                for step in steps:
                    if step['op']=='ferry':self.assertNotIn('requireFree',step)
        self.host.snapshot['map']=15
        self.host.route=lambda steps:self.host.sent.append(dict(op='route',steps=steps))
        self.job.schedule('return')
        with patch.object(runner,'ROOT',actual):self.job.work_step()
        self.assertEqual(self.host.sent[-1]['steps'][0]['arrivalMap'],19)

    def test_continuous_goal_does_not_finish_at_a_fixed_ore_count(self):
        self.job.args.goal=0
        self.host.snapshot['inventory']['items'][0]['Amount']=200
        self.assertIsNone(self.job.check())
        self.assertEqual(self.job.state,runner.GatherState.ACT)

    def test_full_bag_waits_then_resumes_when_space_is_available(self):
        self.host.snapshot['inventory']['Weight']=124
        self.assertIsNone(self.job.check())
        self.assertEqual(self.job.state,runner.GatherState.ACT)
        self.assertIn('Bag full',self.status.snapshot()['note'])
        self.host.snapshot['inventory']['Weight']=60
        self.job.check()
        self.assertEqual(self.job.state,runner.GatherState.ACT)

    def test_same_session_uncertain_harvest_requests_refresh_without_replay(self):
        self.job.runtime.uncertain_harvest=20
        with self.assertRaises(runner.InventoryRefreshRequired):
            self.job.check()
        self.assertFalse(any(c['op']=='mine' for c in self.host.sent))
        self.host.snapshot['inventory']['items'][0]['Amount']=21
        self.job.check()
        self.assertIsNone(self.job.runtime.uncertain_harvest)
        self.assertEqual(self.job.state,runner.GatherState.ACT)

    def test_fresh_session_reconciles_unchanged_inventory_and_resumes(self):
        self.job.runtime.uncertain_harvest=20
        job=ToolResourceJob(self.host,self.job.args,self.status,clock=self.clock,sleep=self.sleep)
        job.check()
        self.assertIsNone(job.runtime.uncertain_harvest)
        self.assertEqual(job.state,runner.GatherState.ACT)
        self.assertFalse(any(c['op']=='mine' for c in self.host.sent))

    def test_failed_approach_retries_without_penalty_from_another_origin(self):
        self.job.check()
        self.host.outcome='blocked'
        self.job.work_step()
        self.job.save()
        saved=json.loads(self.job.memory_path.read_text())
        for field in ('cooldown','endpointCooldown','lureCooldown','endpointFailures'):
            self.assertNotIn(field,saved)
        self.host.snapshot['player']['X']=10
        self.job.check()
        self.assertEqual(self.job.state,runner.GatherState.ACT)

    def test_following_requires_same_guardian_and_progress_toward_player(self):
        previous=dict(Id=7,X=10,Y=10)
        anchor=dict(X=10,Y=8)
        self.assertTrue(guardian_followed(previous,dict(Id=7,X=10,Y=9),anchor))
        self.assertFalse(guardian_followed(previous,dict(Id=8,X=10,Y=9),anchor))
        self.assertFalse(guardian_followed(previous,dict(Id=7,X=10,Y=10),anchor))
        self.assertFalse(guardian_followed(previous,dict(Id=7,X=10,Y=11),anchor))

    def test_draw_does_not_mine_before_creating_separation_and_returning(self):
        self.job.schedule('lure',node=2,x=50,y=8,direction=1,stage='draw',began=0,guardian=7)
        original=self.host.request
        def request(command):
            if command.get('section')=='mining-lure-draw':
                return dict(status='observed',changes=dict(available=False,guardians=[dict(Id=7,X=50,Y=12)],
                    guardianAttackSteps=3,nodeDistance=4))
            return original(command)
        self.host.request=request
        self.job.work_step()
        self.assertFalse(any(c['op']=='mine' for c in self.host.sent))
        self.assertEqual(self.job.work['kind'],'lure')

    def test_bait_paces_instead_of_waiting_for_a_timer(self):
        self.job.schedule('lure',node=2,x=50,y=8,direction=1,stage='draw',began=0,
                          guardian=7,awaiting_follow=0,last_guardian=dict(Id=7,X=50,Y=10),last_player=dict(X=50,Y=8))
        original=self.host.request
        def request(command):
            if command.get('section','').startswith('mining-lure-'):
                return dict(status='observed',changes=dict(available=True,point=dict(X=50,Y=6),
                    guardians=[dict(Id=7,X=50,Y=10)],guardianAttackSteps=1,nodeDistance=4))
            return original(command)
        self.host.request=request
        self.host.outcome='arrived'
        self.job.work_step()
        self.assertEqual(self.now,0)
        self.assertTrue(any(c['op']=='walk' for c in self.host.sent))
        self.assertEqual(self.job.work['stage'],'draw')

    def test_unconfirmed_pursuit_paces_without_false_boundary_evidence(self):
        self.job.schedule('lure',node=2,x=50,y=8,direction=1,stage='draw',began=0,
                          guardian=7,followed=True,awaiting_follow=0,
                          last_guardian=dict(Id=7,X=50,Y=10),last_player=dict(X=50,Y=8),
                          last_destination=dict(X=50,Y=6))
        self.host.snapshot['player']['Y']=6
        original=self.host.request
        def request(command):
            if command.get('section','').startswith('mining-lure-'):
                self.host.sent.append(command)
                return dict(status='observed',changes=dict(available=True,point=dict(X=51,Y=6),
                    width=100,height=100,guardians=[dict(Id=7,DefinitionId=510,X=50,Y=10)],guardianAttackSteps=1,nodeDistance=4))
            if command['op']=='walk':
                self.host.sent.append(command)
                return dict(status='arrived')
            return original(command)
        self.host.request=request
        self.now=5
        self.job.work_step()
        self.assertEqual(self.job.work['failed_draws'],[])
        self.assertEqual(self.job.history.pursuit_avoid(368,510),[])
        walk=next(c for c in self.host.sent if c['op']=='walk')
        self.assertEqual((walk['x'],walk['y']),(51,6))
        observation=[c for c in self.host.sent if c['op']=='observe' and c.get('section','').startswith('mining-lure-')][-1]
        self.assertIn([50,8],observation['lureAvoidTiles'])

    def test_imminent_pursuer_focus_is_adopted_before_defensive_draw(self):
        self.host.outcome='arrived'
        self.job.schedule('lure',node=2,x=50,y=8,direction=1,stage='approach',began=0,guardian=9,followed=True)
        original=self.host.request
        def request(command):
            if command.get('section')=='mining-lure-approach':
                return dict(status='observed',changes=dict(focusGuardianId=10,evade=True,available=True,
                    guardians=[dict(Id=9,DefinitionId=510,X=50,Y=14),dict(Id=10,DefinitionId=510,X=50,Y=9)],
                    guardianAttackSteps=0,focusNodeAttackSteps=1,nodeDistance=10,point=dict(X=50,Y=7)))
            return original(command)
        self.host.request=request
        self.job.lure_step(self.host.snapshot)
        self.assertEqual(self.job.work['guardian'],10)
        self.assertEqual(self.job.work['stage'],'draw')
        self.assertEqual(self.job.work['last_guardian']['Id'],10)
        self.assertTrue(any(c['op']=='walk' for c in self.host.sent))

    def test_356_hp_retains_bait_focus_without_blanket_healing(self):
        self.host.snapshot['player']['Hp']=356
        self.job.focus=dict(node=2,began=0,mode='bait')
        key=approach_key(self.host.snapshot['player'],24,34,0)
        self.job.metrics['1']=dict(approaches={key:dict(ore=1,damage=0,approachDamage=0)})
        original=self.host.request
        def request(command):
            if command.get('section')=='resources':return dict(status='observed',changes=[dict(Id=2,X=49,Y=8,Type=3,amount=1),dict(Id=1,X=24,Y=35,Type=3,amount=1)])
            if command.get('section')=='mining-approaches':return dict(status='observed',changes=[
                dict(node=2,x=50,y=8,direction=1,valid=True,terrainValid=True,steps=10,guardianDistance=4,guardianAttackSteps=4,routeRisk=0),
                dict(node=1,x=24,y=34,direction=0,valid=True,terrainValid=True,steps=35,guardianAttackSteps=20,routeRisk=0)])
            return original(command)
        self.host.request=request
        self.job.check()
        self.assertEqual(self.job.focus['node'],2)
        self.assertEqual(self.job.work['node'],2)
        self.assertEqual(self.job.work['kind'],'lure')

    def test_telemetry_retains_lowest_cycle_hp_even_after_healing(self):
        self.job.cycle=MiningCycle(2,0,20,430,'3,0:50,8,1')
        for tick,hp in enumerate((400,320,350),1):
            self.job.telemetry.put(dict(map=368,scene=1,observedMs=tick*500,width=78,height=74,settled=True,player=dict(Hp=hp,X=50,Y=8),guardians=[]))
        self.job.consume_telemetry()
        self.assertEqual(self.job.metrics['2']['damage'],110)

    def test_mining_phase_separates_approach_loss_from_harvest_damage(self):
        self.job.cycle=MiningCycle(2,0,20,430,'3,0:50,8,1')
        self.job.approach_active=True
        self.job.diagnostic('event',dict(status='mining-phase',hp=400))
        self.assertFalse(self.job.approach_active)
        self.job.diagnostic('event',dict(status='retreating',mapId=368,hp=300))
        self.assertEqual(self.job.metrics['2']['approachDamage'],30)

    def test_fresh_focus_clears_follow_evidence_for_the_previous_guardian(self):
        from playthrough.automation.gathering.mining_lure import adopt_focus
        work=dict(guardian=9,followed=True,awaiting_follow=1,last_guardian=dict(Id=9),reacquire=dict(X=1,Y=2))
        info=dict(focusGuardianId=10,evade=True,guardians=[dict(Id=10,DefinitionId=511,X=50,Y=9)])
        guard=adopt_focus(work,info)
        self.assertEqual(guard['Id'],10)
        self.assertEqual(work['guardian_definition'],511)
        self.assertEqual(work['stage'],'draw')
        self.assertFalse(work['followed'])
        self.assertNotIn('awaiting_follow',work)
        self.assertNotIn('reacquire',work)

    def test_imminent_pursuer_without_safe_draw_requests_escape_instead_of_waiting(self):
        self.job.schedule('lure',node=2,x=50,y=8,direction=1,stage='approach',began=0,guardian=9)
        original=self.host.request
        def request(command):
            if command.get('section')=='mining-lure-approach':
                return dict(status='observed',changes=dict(focusGuardianId=10,evade=True,available=False,
                    guardians=[dict(Id=10,DefinitionId=511,X=50,Y=9)]))
            if command['op']=='recover':self.host.sent.append(command);return dict(status='recovering')
            return original(command)
        self.host.request=request
        self.job.lure_step(self.host.snapshot)
        self.assertTrue(self.job.retreating)
        self.assertTrue(any(c['op']=='recover' for c in self.host.sent))

    def test_draw_circles_the_following_guardian_while_another_stays_at_node(self):
        self.job.schedule('lure',node=2,x=50,y=8,direction=1,stage='draw',began=0,guardian=7,followed=True)
        original=self.host.request
        def request(command):
            if command.get('section')=='mining-lure-draw':
                return dict(status='observed',changes=dict(guardians=[dict(Id=7,DefinitionId=510,X=50,Y=16)],
                    guardianAttackSteps=0,focusNodeAttackSteps=8,nodeDistance=10,available=False))
            return original(command)
        self.host.request=request
        self.job.lure_step(self.host.snapshot)
        self.assertEqual(self.job.work['stage'],'circle')
        self.assertFalse(any(c['op']=='mine' for c in self.host.sent))

    def test_following_approach_switches_to_draw_before_melee(self):
        self.job.schedule('lure',node=2,x=50,y=8,direction=1,stage='approach',began=0,guardian=7)
        original=self.host.request
        positions=iter((55,54,53))
        def request(command):
            if command.get('section')=='mining-lure-approach':
                guard=dict(Id=7,DefinitionId=510,X=next(positions),Y=8)
                return dict(status='observed',changes=dict(guardians=[guard],guardianAttackSteps=1,
                    playerGuardianAttackSteps=3,nodeDistance=10,available=True,point=dict(X=50,Y=7)))
            return original(command)
        self.host.request=request
        self.job.lure_step(self.host.snapshot)
        self.now=1;self.job.lure_step(self.host.snapshot)
        self.now=2;self.job.lure_step(self.host.snapshot)
        self.assertEqual(self.job.work['stage'],'draw')
        self.assertTrue(self.job.work['followed'])
        self.assertEqual(sum(c['op']=='walk' for c in self.host.sent),2)

    def test_approach_acquires_two_observed_closing_moves_before_melee(self):
        from playthrough.automation.gathering.mining_lure import approaching_guard
        work=dict(guardian=7);player=dict(X=10,Y=10)
        def guards(x):return [dict(Id=7,DefinitionId=510,X=x,Y=10)]
        self.assertIsNone(approaching_guard(work,guards(16),player,0))
        self.assertIsNone(approaching_guard(work,guards(15),player,1))
        self.assertIsNone(approaching_guard(work,guards(15),player,1.5))
        self.assertEqual(approaching_guard(work,guards(14),player,2)['Id'],7)

    def test_moving_player_alone_is_not_pursuit_and_lost_identity_resets(self):
        from playthrough.automation.gathering.mining_lure import approaching_guard
        work={};guard=dict(Id=7,DefinitionId=510,X=16,Y=10)
        for x in (10,11,12):self.assertIsNone(approaching_guard(work,[guard],dict(X=x,Y=10),x-10))
        self.assertIsNone(approaching_guard(work,[],dict(X=12,Y=10),3))
        self.assertIsNone(approaching_guard(work,[dict(guard,X=14)],dict(X=12,Y=10),4))

    def test_closing_imp_can_replace_a_nonfollowing_node_guardian(self):
        from playthrough.automation.gathering.mining_lure import approaching_guard
        work=dict(guardian=7);player=dict(X=10,Y=10)
        def guards(x):return [dict(Id=7,DefinitionId=510,X=16,Y=10),dict(Id=9,DefinitionId=511,X=x,Y=10)]
        self.assertIsNone(approaching_guard(work,guards(16),player,0))
        self.assertIsNone(approaching_guard(work,guards(15),player,1))
        self.assertEqual(approaching_guard(work,guards(14),player,2)['Id'],9)

    def test_pursuit_confirmation_expires_without_fresh_closing_motion(self):
        from playthrough.automation.gathering.mining_lure import approaching_guard
        work={};player=dict(X=10,Y=10)
        approaching_guard(work,[dict(Id=7,X=16,Y=10)],player,0)
        approaching_guard(work,[dict(Id=7,X=15,Y=10)],player,1)
        self.assertIsNone(approaching_guard(work,[dict(Id=7,X=14,Y=10)],player,6))

    def test_following_is_measured_toward_current_draw_destination(self):
        # Moving toward the old player tile can be moving away from the new one.
        self.assertTrue(guardian_followed(dict(Id=7,X=10,Y=10),dict(Id=7,X=10,Y=9),dict(X=10,Y=8)))
        self.assertFalse(guardian_followed(dict(Id=7,X=10,Y=10),dict(Id=7,X=10,Y=9),dict(X=10,Y=12)))

    def test_lure_requires_observed_clearance_before_dispatching_mining(self):
        self.job.schedule('lure',node=2,x=50,y=8,direction=1,stage='verify',began=0)
        original=self.host.request
        def request(command):
            if command.get('section')=='mining-lure-verify':return dict(status='observed',changes=dict(guardianDistance=12,guardianAttackSteps=8,nodeDistance=6))
            return original(command)
        self.host.request=request
        self.job.work_step()
        self.assertEqual(self.job.work['kind'],'mine')
        self.assertFalse(any(c['op']=='mine' for c in self.host.sent))

    def test_lure_does_not_assume_completed_waypoint_means_clear_ore(self):
        self.job.schedule('lure',node=2,x=50,y=8,direction=1,stage='verify',began=0)
        original=self.host.request
        def request(command):
            if command.get('section')=='mining-lure-verify':return dict(status='observed',changes=dict(guardianDistance=3,nodeDistance=6))
            return original(command)
        self.host.request=request
        self.job.work_step()
        self.assertEqual(self.job.state,runner.GatherState.CHECK)
        self.assertFalse(any(c['op']=='mine' for c in self.host.sent))

    def test_check_work_confirmed_gain_and_native_phase(self):
        self.job.check()
        self.assertEqual(self.job.state, runner.GatherState.ACT)
        self.assertEqual(self.job.work['kind'], 'mine')
        self.job.work_step()
        self.assertEqual(self.job.state, runner.GatherState.CHECK)
        self.assertEqual(self.status.snapshot()['mined'], 1)
        self.assertEqual(self.status.snapshot()['have'], 21)
        self.assertEqual(sum(c['op']=='mine' for c in self.host.sent),1)

    def test_entry_budget_is_rechecked_when_health_changes_after_selection(self):
        self.job.check()
        self.host.snapshot['player']['Hp']=100
        self.job.work_step()
        self.assertEqual(self.job.state,runner.GatherState.CHECK)
        self.assertFalse(any(c['op']=='mine' for c in self.host.sent))
        self.assertIsNone(self.job.cycle)

    def test_retreat_after_confirmed_ore_does_not_penalize_productive_node(self):
        self.job.check()
        self.job.work_step()
        self.job.recovery.begin()
        self.assertFalse(self.job.cycle.deferred)

    def test_failed_approach_and_retreat_do_not_prevent_healthy_retry(self):
        self.host.outcome='blocked'
        self.job.check()
        self.job.work_step()
        self.job.recovery.begin()
        self.job.recovery.begin()
        self.assertTrue(self.job.cycle.deferred)
        self.job.retreating=False
        self.job.check()
        self.assertEqual(self.job.state,runner.GatherState.ACT)

    def test_repeated_failed_trips_have_no_backoff(self):
        self.host.outcome='blocked'
        for _ in range(5):
            self.job.check()
            self.assertEqual(self.job.state,runner.GatherState.ACT)
            self.job.work_step()
        self.assertEqual(self.now,0)
        self.assertEqual(sum(c['op']=='mine' for c in self.host.sent),5)

    def test_late_inventory_gain_reconciles_an_interrupted_attempt_penalty(self):
        self.host.outcome='blocked'
        self.job.check()
        self.job.work_step()
        self.host.snapshot['inventory']['items'][0]['Amount']+=1
        self.now=10
        self.job.observe()
        self.assertFalse(self.job.cycle.deferred)
        self.assertEqual(self.job.last_progress,10)

    def test_low_health_enters_rest_without_harvest(self):
        self.host.snapshot['player']['Hp'] = 100
        self.job.check()
        self.assertEqual(self.job.state, runner.GatherState.ACT)
        self.job.recovery.step()
        self.assertEqual(self.job.state, runner.GatherState.CHECK)
        self.assertFalse(any(c['op']=='mine' for c in self.host.sent))
        self.assertEqual(self.status.snapshot()['activitySeconds']['healing'], 5)

    def test_healthy_resource_wait_recovery_can_resume_on_respawn(self):
        original=self.host.request
        def request(command):
            if command['op']=='recover':
                self.host.sent.append(command)
                return dict(status='recovering')
            result=original(command)
            if command.get('section')=='rest-site':result['changes']['safe']=False
            return result
        self.host.request=request
        self.job.rest(222,waiting=True)
        self.job.recovery.step()
        command=next(c for c in self.host.sent if c['op']=='recover')
        self.assertEqual(command['recoveryIntent'],'resources')
        self.assertGreater(command['miningResumeHp'],self.host.snapshot['player']['MaxHp']*.25)
        self.assertTrue(self.job.retreating)
        self.assertEqual(self.now,0)

    def test_unsafe_standing_recovery_requests_escape_instead_of_waiting_for_regen(self):
        original=self.host.request
        def request(command):
            if command['op']=='recover':
                self.host.sent.append(command)
                return dict(status='recovering')
            result=original(command)
            if command.get('section')=='rest-site':result['changes']['safe']=False
            return result
        self.host.request=request
        self.job.rest(400)
        self.job.recovery.step()
        self.assertTrue(self.job.retreating)
        self.assertEqual(self.now,0)
        self.assertEqual(sum(c['op']=='recover' for c in self.host.sent),1)
        self.assertFalse(any(c['op']=='sit' for c in self.host.sent))

    def test_healing_replans_after_five_seconds_even_below_original_target(self):
        self.host.snapshot['player']['Hp']=300
        original=self.host.request
        def request(command):
            result=original(command)
            if command.get('section')=='mining-status':
                result['changes']['player']['Hp']=300
            return result
        self.host.request=request
        self.job.rest(400)
        self.job.recovery.step()
        self.assertEqual(self.now,5)
        self.assertEqual(self.job.state,runner.GatherState.CHECK)

    def test_uncertain_harvest_never_becomes_a_gain_or_automatic_replay(self):
        self.host.outcome = 'unconfirmed'
        self.job.check()
        self.job.work_step()
        self.assertEqual(self.status.snapshot()['mined'], 0)
        self.assertEqual(sum(c['op']=='mine' for c in self.host.sent),1)
        self.assertIn(2,self.job.quarantined)
        self.assertIsNone(self.job.runtime.uncertain_harvest)
        self.assertEqual(json.loads(self.job.intent_path.read_text())[0]['node'],2)
        self.job.check()
        self.assertEqual(sum(c['op']=='mine' for c in self.host.sent),1)
        self.assertIn(2,self.job.quarantined)

    def test_late_inventory_gain_does_not_confirm_another_nodes_attempt(self):
        original=self.host.request
        def request(command):
            result=original(command)
            if command['op']=='mine':
                self.host.snapshot['inventory']['items'][0]['Amount']+=1
            return result
        self.host.request=request
        self.host.outcome='unconfirmed'
        self.job.check()
        self.job.work_step()
        self.assertIn(2,self.job.quarantined)
        self.assertEqual(len(self.job.uncertain),1)
        self.assertIsNone(self.job.runtime.uncertain_harvest)

    def test_tool_node_refill_releases_quarantine(self):
        self.host.outcome='unconfirmed'
        self.job.check()
        self.job.work_step()
        state=self.host.farm_state()
        self.job.planning_snapshot['resources']=[dict(Id=2,amount=0,depleted=True)]
        self.job.refresh_availability(state)
        self.assertIn(2,self.job.quarantined)
        self.job.planning_snapshot['resources']=[dict(Id=2,amount=1,depleted=False)]
        self.job.refresh_availability(state)
        self.assertNotIn(2,self.job.quarantined)

    def test_uncertain_tool_node_does_not_block_an_independent_node(self):
        self.host.outcome='unconfirmed'
        self.job.check()
        self.job.work_step()
        original=self.host.request
        def request(command):
            result=original(command)
            if command.get('section')=='resources':
                result['changes'].append(dict(Id=3,X=54,Y=29,Type=3,amount=1))
            if command.get('section')=='mining-approaches':
                result['changes'].append(dict(node=3,x=54,y=28,direction=0,valid=True,routeRisk=0))
            return result
        self.host.request=request
        self.host.outcome='confirmed'
        self.job.check()
        self.assertEqual(self.job.work.node,3)
        self.job.work_step()
        self.assertIn(2,self.job.quarantined)
        self.assertNotIn(3,self.job.quarantined)
        self.assertEqual(self.host.snapshot['inventory']['items'][0]['Amount'],21)

    def test_goal_does_not_send_another_harvest(self):
        self.job.args.goal = 20
        self.assertEqual(self.job.check(), 'goal')
        self.assertTrue(all(c['op']=='observe' for c in self.host.sent))

    def test_inventory_baseline_survives_reconnect(self):
        self.host.snapshot['inventory']['items'][0]['Amount'] = 20
        self.job.scene()
        self.status.activity('connecting', reconnects=1, session=2)
        self.status.observe(self.host.farm_state(), 23)
        self.assertEqual(self.status.snapshot()['mined'], 3)
        self.host.snapshot['inventory']['items'][0]['Amount'] = 23
        self.job.check()
        self.assertEqual(self.job.initial, 20)

    def test_retreat_outside_mine_schedules_supported_return(self):
        self.job.retreating = True
        self.host.wait_until_safe = lambda timeout: True
        self.host.snapshot['map'] = 367
        self.job.recovery.step()
        self.assertEqual(self.job.state, runner.GatherState.ACT)
        self.assertEqual(self.job.work['kind'], 'return')

    def test_missing_retreat_completion_reconciles_live_safe_site(self):
        self.job.retreating=True
        self.job.recovery_started=0
        self.job.recovery_kind='automatic'
        self.job.end=1000
        def waiting(timeout):
            self.now+=timeout
            return False
        self.host.wait_until_safe=waiting
        self.job.recovery.step()
        self.assertFalse(self.job.retreating)
        self.assertEqual(self.job.state,runner.GatherState.CHECK)
        self.assertFalse(any(c['op']=='mine' for c in self.host.sent))

    def test_stalled_unsafe_retreat_renews_recovery_instead_of_mining(self):
        self.job.retreating=True
        self.job.end=1000
        self.job.recovery_started=0
        def waiting(timeout):
            self.now+=timeout
            return False
        self.host.wait_until_safe=waiting
        original=self.host.request
        def request(command):
            if command.get('section')=='rest-site':return dict(status='observed',changes=dict(safe=False))
            if command['op']=='recover':
                self.host.sent.append(command)
                return dict(status='recovering')
            return original(command)
        self.host.request=request
        self.job.recovery.step()
        self.assertTrue(self.job.retreating)
        self.assertEqual([c for c in self.host.sent if c['op']=='recover'],[dict(op='recover',mapId=368)])
        self.assertFalse(any(c['op']=='mine' for c in self.host.sent))

    def test_unsettled_harvest_refreshes_instead_of_waiting_forever(self):
        self.host.snapshot['pending']['harvestPending']=True
        with self.assertRaises(runner.InventoryRefreshRequired):self.job.check()
        self.assertFalse(any(c['op']=='mine' for c in self.host.sent))

    def test_rest_reconciles_portal_retreat_and_schedules_supported_return(self):
        self.job.rest(430)
        original=self.host.request
        def request(command):
            result=original(command)
            if command.get('section')=='mining-status':
                self.host.snapshot['map']=367
                result['changes']['map']=367
            return result
        self.host.request=request
        self.job.recovery.step()
        self.assertEqual(self.job.state,runner.GatherState.ACT)
        self.assertEqual(self.job.work['kind'],'return')
        self.assertFalse(any(c['op']=='mine' for c in self.host.sent))

    def test_unknown_snapshot_allows_supported_ordinary_tool_mining(self):
        original = self.host.request
        def request(command):
            result=original(command)
            if command.get('section')=='resources':
                result['changes'][0]['amount']=None
            return result
        self.host.request=request
        self.job.check()
        self.assertEqual(self.job.state,runner.GatherState.ACT)
        self.assertEqual(self.job.work['kind'],'mine')
        self.assertEqual(self.job.work['node'],2)
        self.assertFalse(any(c['op'] in ('walk','sit','mine') for c in self.host.sent))

    def test_bad_route_history_ranks_below_productive_alternative(self):
        self.job.metrics['2']=dict(damage=350,approachDamage=350,ore=1,attempts=1,seconds=1)
        self.remember_route(damage=350,approachDamage=350,ore=1)
        original=self.host.request
        def request(command):
            result=original(command)
            if command.get('section')=='resources':
                result['changes'].append(dict(Id=3,X=54,Y=29,Type=3,amount=1))
            if command.get('section')=='mining-approaches':
                result['changes'][0]['valid']=False
                result['changes'].append(dict(node=3,x=54,y=28,direction=0,valid=True))
            return result
        self.host.request=request
        self.job.check()
        self.assertEqual(self.job.work['node'],3)

    def test_old_trip_damage_cannot_prevent_a_safe_retry(self):
        self.job.metrics['2']=dict(damage=350,approachDamage=350,ore=1,attempts=1,seconds=1)
        self.remember_route(damage=350,approachDamage=350,ore=1)
        self.job.check()
        self.assertEqual(self.job.state,runner.GatherState.ACT)
        self.assertEqual(self.job.work['node'],2)

    def test_retry_depends_on_hp_instead_of_elapsed_time(self):
        self.host.outcome='blocked'
        self.job.check()
        self.job.work_step()
        self.job.close_cycle(self.host.farm_state())
        self.host.snapshot['player']['Hp']=100
        self.job.check()
        self.assertEqual(self.job.state,runner.GatherState.ACT)
        self.host.snapshot['player']['Hp']=430
        self.job.check()
        self.assertEqual(self.job.state,runner.GatherState.ACT)
        self.assertEqual(self.now,0)

    def test_unreported_node_can_replace_an_unusable_known_node(self):
        self.job.metrics['2']=dict(damage=350,approachDamage=350,ore=1,attempts=1,seconds=1)
        self.remember_route(damage=350,approachDamage=350,ore=1)
        original=self.host.request
        def request(command):
            result=original(command)
            if command.get('section')=='resources':
                result['changes'].append(dict(Id=3,X=54,Y=29,Type=3,amount=None))
            if command.get('section')=='mining-approaches':
                result['changes'][0]['valid']=False
                result['changes'].append(dict(node=3,x=54,y=28,direction=0,valid=True))
            return result
        self.host.request=request
        self.job.check()
        self.assertEqual(self.job.work['node'],3)

    def test_known_guarded_node_waits_then_resumes_when_clear(self):
        original=self.host.request
        guarded=True
        def request(command):
            result=original(command)
            if command.get('section')=='mining-approaches':result['changes'][0]['exposure']=6 if guarded else 0
            return result
        self.host.request=request
        self.job.check()
        self.assertEqual(self.job.state,runner.GatherState.ACT)
        self.assertEqual(self.job.work.kind,'rest')
        guarded=False
        self.now=5
        self.job.check()
        self.assertEqual(self.job.state,runner.GatherState.ACT)

    def test_temporarily_unavailable_feasible_node_prevents_false_global_health_stop(self):
        for reason in ('guarded','depleted','unreachable'):
            with self.subTest(reason=reason):
                self.setUp()
                self.job.metrics['2']=dict(damage=350,approachDamage=350,ore=1)
                self.remember_route(damage=350,approachDamage=350,ore=1)
                original=self.host.request
                available=False
                def request(command):
                    result=original(command)
                    if command.get('section')=='resources':
                        result['changes'].append(dict(Id=3,X=54,Y=29,Type=3,amount=0 if reason=='depleted' and not available else 1))
                    if command.get('section')=='mining-approaches':
                        result['changes'][0]['valid']=False
                        result['changes'].append(dict(node=3,x=54,y=28,direction=0,
                            valid=reason!='unreachable' or available,exposure=6 if reason=='guarded' and not available else 0))
                    return result
                self.host.request=request
                self.job.work=None
                self.job.check()
                self.assertEqual(self.job.state,runner.GatherState.ACT)
                self.assertEqual(self.job.work.kind,'rest')
                available=True
                self.now+=5
                self.job.check()
                self.assertEqual(self.job.state,runner.GatherState.ACT)
                self.assertEqual(self.job.work['node'],3)
                self.host.request=original

    def test_real_failed_run_memory_can_resume_without_full_heal(self):
        self.job.metrics['2']=dict(damage=120,ore=5,attempts=6,seconds=413)
        self.remember_route(damage=120,approachDamage=0,ore=5)
        self.job.largest_hit=54
        self.host.snapshot['player']['Hp']=330
        self.job.check()
        self.assertEqual(self.job.state,runner.GatherState.ACT)
        self.assertEqual(self.job.work['node'],2)

    def test_interrupted_approach_retains_damage_before_safety_handoff(self):
        original=self.host.request
        def request(command):
            if command['op']=='mine':
                self.job.diagnostic('event',dict(status='retreating',hp=257,largestHit=54))
                raise runner.router.SafetyRetreat('controller owns escape')
            return original(command)
        self.host.request=request
        self.job.check()
        with self.assertRaises(runner.router.SafetyRetreat):self.job.work_step()
        self.assertEqual(self.job.metrics['2']['approachDamage'],173)
        self.assertFalse(self.job.approach_active)
        self.job.diagnostic('event',dict(status='retreating',hp=200,largestHit=54))
        self.assertEqual(self.job.metrics['2']['approachDamage'],173)

    def test_retreat_damage_stays_separate_from_mining_entry_damage(self):
        original=self.host.request
        def request(command):
            result=original(command)
            if command['op']=='mine':self.host.snapshot['player']['Hp']=420
            return result
        self.host.request=request
        self.job.check()
        self.job.work_step()
        self.host.snapshot['player']['Hp']=310
        self.job.close_cycle(self.host.farm_state())
        self.assertEqual(self.job.metrics['2']['approachDamage'],10)
        self.assertEqual(self.job.metrics['2']['damage'],120)

    def test_known_productive_node_resumes_at_its_budget(self):
        self.job.metrics['2']=dict(damage=86,ore=2,attempts=2,seconds=144)
        self.remember_route(damage=86,approachDamage=86,ore=2)
        self.host.snapshot['player']['Hp']=375
        self.job.check()
        self.assertEqual(self.job.state,runner.GatherState.ACT)
        self.assertEqual(self.job.work['node'],2)

    def test_legacy_saved_penalties_are_ignored_and_removed(self):
        saved=dict(cooldown={'2':99999999999},endpointCooldown={'2:50,8,1':99999999999},
                   lureCooldown={'2':99999999999},endpointFailures={'2:50,8,1':100})
        self.job.memory_path.write_text(json.dumps(saved))
        self.job=ToolResourceJob(self.host,self.job.args,self.status,clock=self.clock,sleep=self.sleep)
        self.job.check()
        self.assertEqual(self.job.state,runner.GatherState.ACT)
        self.job.save()
        self.assertTrue(set(saved).isdisjoint(json.loads(self.job.memory_path.read_text())))

    def test_legitimate_healing_does_not_exhaust_the_active_work_watchdog(self):
        self.host.snapshot['player']['Hp']=100
        self.job.args.deadline=2000
        self.job.end=2000
        original=self.host.request
        def request(command):
            result=original(command)
            if command.get('section')=='mining-status':
                result['changes']['player']=dict(self.host.snapshot['player'])
            return result
        self.host.request=request
        def heal(seconds):
            self.sleep(seconds)
            self.host.snapshot['player']['Hp']+=seconds
        self.job.sleep=heal
        for _ in range(62):
            self.job.check()
            self.job.recovery.step()
        self.assertGreater(self.now,300)
        self.job.check()
        self.assertEqual(self.job.state,runner.GatherState.ACT)
        self.assertLess(self.now-self.job.last_progress,5)

    def test_seated_healing_without_hp_progress_has_its_own_bound(self):
        self.host.snapshot['player'].update(Hp=300,Sitting=True)
        original=self.host.request
        def request(command):
            result=original(command)
            if command.get('section')=='mining-status':result['changes']['player']['Hp']=300
            return result
        self.host.request=request
        self.job.rest(409)
        with self.assertRaisesRegex(runner.router.RouteError,'no HP progress'):
            for _ in range(14):self.job.recovery.step()

    def test_long_no_ore_interval_does_not_end_a_continuous_run(self):
        self.now=30100
        self.job.check()
        self.assertEqual(self.job.state,runner.GatherState.ACT)

    def test_continuous_guard_wait_has_a_real_twenty_minute_bound(self):
        original=self.host.request
        def request(command):
            result=original(command)
            if command.get('section')=='mining-approaches':result['changes'][0]['exposure']=6
            return result
        self.host.request=request
        self.job.args.deadline=2000
        self.job.check()
        self.now=600
        self.job.check()
        self.assertEqual(self.job.state,runner.GatherState.ACT)
        self.now=120100
        self.job.check()
        self.assertEqual(self.job.state,runner.GatherState.ACT)

    def test_wait_diagnostics_are_available_without_additional_server_requests(self):
        original=self.host.request
        def request(command):
            result=original(command)
            if command.get('section')=='resources':result['changes'][0]['amount']=0
            return result
        self.host.request=request
        self.job.check()
        data=self.status.snapshot()
        self.assertEqual(data['decisionReason'],'depleted')
        self.assertEqual(data['nodePlans'][0]['reason'],'depleted')
        self.assertIn('depleted',data['note'])
        self.assertEqual(sum(c.get('section')=='mining-approaches' for c in self.host.sent),1)

    def test_resource_respawn_wait_does_not_consume_active_work_budget(self):
        original=self.host.request
        def unavailable(command):
            result=original(command)
            if command.get('section')=='resources':result['changes'][0]['amount']=0
            return result
        self.host.request=unavailable
        self.job.check()
        self.now=600
        self.job.check()
        self.assertEqual(self.job.state,runner.GatherState.ACT)
        self.host.request=original
        self.job.check()
        self.assertEqual(self.job.state,runner.GatherState.ACT)
        self.assertEqual(self.job.last_progress,600)

    def test_safe_shutdown_keeps_live_host_after_queued_action_error(self):
        self.job.args.safe_stop_confirmed=threading.Event()
        self.host.process=SimpleNamespace(poll=lambda:None)
        calls=[]
        def wait(_):
            calls.append(1)
            if len(calls)==1:raise runner.router.RouteError('Interrupted action')
            self.job.diagnostic('event',dict(status='safe-stop-confirmed',mapId=15,hp=50))
        self.host.wait_until_safe=wait
        self.assertEqual(self.job.await_safe_shutdown(),'user')
        self.assertEqual(len(calls),2)
        self.assertFalse(any(c['op']=='stop' for c in self.host.sent))

    def test_dead_host_without_proof_cannot_confirm_safe_shutdown(self):
        self.job.args.safe_stop_confirmed=threading.Event()
        self.host.process=SimpleNamespace(poll=lambda:1)
        def wait(_):raise runner.router.RouteError('Host exited')
        self.host.wait_until_safe=wait
        with self.assertRaisesRegex(runner.router.RouteError,'without safe-stop confirmation'):
            self.job.await_safe_shutdown()
        self.assertFalse(self.job.args.safe_stop_confirmed.is_set())

    def test_dead_host_with_consumed_terminal_event_does_not_wait_forever(self):
        from unittest.mock import Mock
        self.job.args.safe_stop_confirmed=threading.Event()
        self.host.process=SimpleNamespace(poll=lambda:1)
        self.host.wait_until_safe=Mock(return_value=False)
        with self.assertRaisesRegex(runner.router.RouteError,'without safe-stop confirmation'):
            self.job.await_safe_shutdown()
        self.host.wait_until_safe.assert_called_once()
        self.assertFalse(self.job.args.safe_stop_confirmed.is_set())

    def test_safe_shutdown_waits_through_death_until_server_confirms_after_respawn(self):
        self.job.args.safe_stop_confirmed=threading.Event()
        self.host.process=SimpleNamespace(poll=lambda:None)
        calls=[]
        def wait(_):
            calls.append(1)
            if len(calls)==1:raise runner.router.PlayerDied('fixture')
            self.job.diagnostic('event',dict(status='safe-stop-confirmed',mapId=15,hp=50))
            raise runner.router.RouteError('Host ended after safe logout')
        self.host.wait_until_safe=wait
        self.assertEqual(self.job.await_safe_shutdown(),'user')
        self.assertEqual(len(calls),2)
        self.assertFalse(any(c['op']=='stop' for c in self.host.sent))

    def test_clear_neighbor_evidence_is_used_by_both_plan_and_execution(self):
        self.host.snapshot['player']['Hp']=330
        self.job.metrics['2']=dict(approaches={'3,1:50,8,1':dict(ore=1,damage=20,approachDamage=10)})
        self.job.check()
        self.assertEqual(self.job.state,runner.GatherState.ACT)
        self.job.work_step()
        self.assertTrue(any(c['op']=='mine' for c in self.host.sent))

    def test_rest_memory_is_sent_once_and_refreshed_after_a_new_mark(self):
        self.job.check()
        sent=lambda:[c for c in self.host.sent if c.get('section')=='mining-memory']
        self.assertEqual(len(sent()),1)
        self.job.check()
        self.assertEqual(len(sent()),1)
        self.job.history.pursuit_tile(368,510,64,64,10,5,True)
        self.job.check()
        self.assertEqual(len(sent()),2)
        self.assertIn(510,sent()[-1]['miningPursuitBits'])

    def test_passive_vitals_refresh_during_blocking_actions_without_resetting_bag(self):
        self.status.observe(self.host.snapshot,20)
        self.job.diagnostic('event',dict(status='mining-observation',player=dict(Hp=250,MaxHp=430),experience=dict(Total=1000)))
        result=self.status.snapshot()
        self.assertEqual(result['hp'],250)
        self.assertEqual(result['have'],20)
        self.assertEqual(result['weight'],60)

    def test_health_abort_requires_bait_even_after_an_ordinary_route_retry(self):
        self.job.check()
        self.job.focus=dict(node=2,began=0,mode='retry')
        original=self.host.request
        def request(command):
            if command['op']=='mine':return dict(status='stopped',reasonCode='health-low')
            return original(command)
        self.host.request=request
        self.job.work_step()
        self.assertEqual(self.job.focus['mode'],'bait')
        self.assertEqual(self.job.focus['node'],2)

    def test_node_focus_has_no_elapsed_time_expiry(self):
        self.job.focus=dict(node=2,began=0,mode='retry')
        self.now=1000
        self.job.check()
        self.assertEqual(self.job.focus['node'],2)
        self.assertEqual(self.job.work['node'],2)

    def test_transient_route_failure_retains_actual_interrupted_node(self):
        self.job.check()
        self.job.focus=dict(node=9,began=0,mode='bait')
        original=self.host.request
        def request(command):
            if command['op']=='mine':return dict(status='blocked',reasonCode='route-unreachable')
            return original(command)
        self.host.request=request
        self.job.work_step()
        self.assertEqual(self.job.focus['node'],2)
        self.job.check()
        self.assertEqual(self.job.work['node'],2)

    def test_guarded_result_retains_node_and_mines_only_after_an_observed_opening(self):
        self.job.check()
        original=self.host.request
        def request(command):
            if command['op']=='mine':
                return dict(status='blocked',reasonCode='mining-node-guarded')
            return original(command)
        self.host.request=request
        self.job.work_step()
        self.assertEqual(self.job.focus['node'],2)
        self.job.check()
        self.assertEqual(self.job.work.kind,'rest')
        self.assertEqual(self.job.focus['node'],2)
        def opening(command):
            result=original(command)
            if command.get('section')=='mining-approaches':
                result['changes'][0]['guardianAttackSteps']=2
            return result
        self.host.request=opening
        self.job.check()
        self.assertEqual(self.job.work['node'],2)
        self.job.work_step()
        self.assertEqual(self.host.snapshot['inventory']['items'][0]['Amount'],21)

    def test_xp_tracks_confirmed_total_across_missing_snapshots_and_reconnects(self):
        self.assertIsNone(self.status.snapshot()['xpGained'])
        self.status.observe(dict(ready=True,experience=dict(Total=1000)))
        self.status.observe(dict(ready=True,experience=dict(Total=1250)))
        self.status.observe(dict(ready=False))
        self.assertEqual(self.status.snapshot()['xpGained'],250)
        self.status.observe(dict(ready=True,experience=dict(Total=1200)))
        self.assertEqual(self.status.snapshot()['xpGained'],200)

    def test_baiting_time_is_separate_from_mining_movement_and_healing(self):
        self.job.schedule('lure',node=2,stage='approach',began=0)
        self.now+=4
        self.status.activity('moving')
        self.now+=3
        self.status.activity('healing')
        self.now+=2
        result=self.status.snapshot()['activitySeconds']
        self.assertEqual(result['baiting'],4)
        self.assertEqual(result['moving'],3)
        self.assertEqual(result['healing'],2)
        self.assertEqual(sum(result.values()),9)

    def test_pursuit_bitmap_persists_and_separates_species_maps_and_dimensions(self):
        history=self.job.history
        history.pursuit_tile(368,510,100,100,50,6,True)
        history.save(0)
        restored=runner.MiningHistory(history.path,self.clock)
        self.assertEqual(restored.pursuit_avoid(368,510),[[50,6]])
        self.assertEqual(restored.pursuit_avoid(368,511),[])
        self.assertEqual(restored.pursuit_avoid(15,510),[])
        restored.pursuit_tile(368,510,100,100,50,6,False)
        self.assertEqual(restored.pursuit_avoid(368,510),[])
        restored.pursuit_tile(368,510,100,100,50,6,True)
        restored.pursuit_grid(368,510,80,80)
        self.assertEqual(restored.pursuit_avoid(368,510),[])

    def test_timing_is_exclusive_and_final_totals_stop_advancing(self):
        self.status.activity('moving')
        self.now += 3
        self.status.activity('mining')
        self.now += 7
        self.status.activity('healing')
        self.now += 5
        self.status.finish('time-limit')
        self.now += 100
        snapshot = self.status.snapshot()
        self.assertEqual(snapshot['seconds'],15)
        self.assertEqual(sum(snapshot['activitySeconds'].values()),15)
        self.assertEqual(snapshot['activitySeconds']['mining'],7)
        self.assertAlmostEqual(sum(snapshot['activityPercent'].values()),100)
        json.dumps(snapshot, allow_nan=False)


class MiningDashboardServerTests(unittest.TestCase):
    def test_custom_dashboard_and_stats_are_served(self):
        from playthrough.automation.gathering.dashboard import Display, PAGE
        import urllib.request
        status = GatherStatus(128)
        display = Display(8765, lambda: None, status.snapshot, page=PAGE)
        try:
            with urllib.request.urlopen(display.url, timeout=2) as response:
                html = response.read().decode()
            self.assertIn('/ MINING', html)
            self.assertIn('gathered this run', html)
            self.assertIn(' in bag', html)
            self.assertIn('Time spent', html)
            self.assertNotIn('/TOKEN/', html)
            with urllib.request.urlopen(display.url + '/stats', timeout=2) as response:
                data = json.load(response)
            self.assertIsNone(data['mined'])
            self.assertEqual(data['goal'], 128)
        finally:
            display.shutdown()

"""Offline fault and routing regressions from the October25 audit."""
import io
import json
import queue
import subprocess
import tempfile
import threading
import unittest
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import Mock,patch
from playthrough.automation.routing.session import SessionHost
from playthrough.automation.routing import topology,cache
from playthrough.automation.routing.costs import CostModel
from playthrough.automation.routing.planning import destination_route
from playthrough.automation.gathering.mining_metrics import DamageLedger
from playthrough.automation.common import session_control as ownership
from playthrough.automation.farming.session import SessionRunner
from playthrough.automation.tests.test_topology import fixture

class AuditRepairTests(unittest.TestCase):
    def reader(self,stream):
        h=SessionHost.__new__(SessionHost)
        h.process=SimpleNamespace(stdout=stream);h.events=queue.Queue();h.terminal_event=None
        h.world_ready=True;h.server_notice_seen=False;h.cancelled=threading.Event()
        h.safe_stop_confirmed=threading.Event();h.diagnostic_sink=None
        return h

    def test_logging_exception_does_not_lose_response_or_safety_ack(self):
        h=self.reader(io.StringIO('{"id":1,"status":"observed"}\n{"status":"safe-stop-confirmed"}\n'))
        h.diagnostic_sink=Mock(side_effect=OSError('synthetic disk error'))
        h.read()
        self.assertEqual(h.events.get()['id'],1)
        self.assertTrue(h.safe_stop_confirmed.is_set())
        self.assertEqual(h.diagnostic_error,'OSError')

    def test_io_failure_wakes_waiters_without_claiming_safe_or_retryable(self):
        class Broken:
            def __iter__(self):raise OSError('synthetic pipe failure')
        h=self.reader(Broken());h.read()
        event=h.events.get_nowait()
        self.assertEqual(event['failure'],'HostReaderFailed')
        self.assertFalse(event['sessionRetryable']);self.assertFalse(h.safe_stop_confirmed.is_set())
        self.assertEqual(h.events.get_nowait()['status'],'host-exited')

    def test_passive_progress_never_fills_command_reply_queue(self):
        h=self.reader(io.StringIO(''.join(json.dumps(dict(status='combat-progress'))+'\n' for _ in range(5000))))
        h.read();self.assertEqual(h.events.qsize(),1)
        self.assertEqual(h.events.get()['status'],'host-exited')

    def test_damage_dedup_keeps_history_across_old_reset_boundary(self):
        ledger=DamageLedger()
        for i in range(2050):self.assertTrue(ledger.record(dict(scene=1,sequence=i,amount=1)))
        self.assertFalse(ledger.record(dict(scene=1,sequence=0,amount=100)))
        self.assertTrue(ledger.record(dict(scene=2,sequence=0,amount=1)))
        self.assertFalse(ledger.record(dict(scene=1,sequence=3000,amount=100)))
        self.assertEqual(ledger.snapshot()['total'],2051)

    def test_farmer_waits_for_safe_release_instead_of_force_killing(self):
        runner=SessionRunner.__new__(SessionRunner);runner.report={};runner.request_safe_shutdown=Mock()
        process=Mock();process.wait.side_effect=[subprocess.TimeoutExpired('synthetic',60),0]
        runner.host=SimpleNamespace(process=process,cancelled=threading.Event(),terminal_event=None,reader=Mock())
        self.assertFalse(runner.shutdown_host())
        process.terminate.assert_not_called();process.kill.assert_not_called()
        runner.request_safe_shutdown.assert_called_once()

    def test_preparing_launcher_is_owned_but_own_ancestors_are_not(self):
        parent=ownership.Process(100,1,f'python3 {ownership.ROOT}/playthrough/automation/farming/launch.py')
        current=ownership.Process(101,100,f'python3 {ownership.ROOT}/playthrough/automation/farming/farm.py run')
        other=ownership.Process(200,1,parent.command)
        with patch.object(ownership.os,'getpid',return_value=101):
            self.assertEqual(set(ownership.previous_sessions({100:parent,101:current,200:other})),{200})

    def test_unreleased_host_never_receives_force_signals(self):
        p=ownership.Process(200,1,f'dotnet {ownership.ROOT}/tools/playtest/host/bin/Debug/net8.0/Endless.Probe.dll --play')
        now=[0]
        with patch.object(ownership,'processes',return_value={200:p}),patch.object(ownership,'signal_existing') as signal:
            with self.assertRaisesRegex(ownership.Error,'left in control'):
                ownership.stop_previous_sessions(clock=lambda:now[0],sleep=lambda _:now.__setitem__(0,now[0]+10))
        self.assertEqual(signal.call_count,1)
        self.assertEqual(signal.call_args.args[1],ownership.signal.SIGINT)

    def test_stale_published_branch_does_not_hide_valid_alternative(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d);maps=root/'.local/official-0459/data/maps';maps.mkdir(parents=True)
            import hashlib
            hashes={}
            for mid in (1,2,3,4):
                p=maps/f'{mid:05}.emf';p.write_bytes(fixture());hashes[str(p.relative_to(root))]=hashlib.sha256(p.read_bytes()).hexdigest()
            (maps/'00002.emf').write_bytes(fixture(tiles=[(1,1,8)]))
            links=[dict(op='walk',mapId=a,arrivalMap=b,x=5,y=5) for a,b in [(1,2),(2,4),(1,3),(3,4)]]
            catalog=root/'routes.json';catalog.write_text(json.dumps(dict(version=1,mapFiles=hashes,links=links,itineraries=[])))
            steps=destination_route(1,4,catalog,root=root,report=None)
            self.assertEqual([s['arrivalMap'] for s in steps],[3,4])

    def test_cache_reuses_snapshot_and_invalidates_on_map_change(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d);maps=root/'.local/official-0459/data/maps';maps.mkdir(parents=True)
            p=maps/'00001.emf';p.write_bytes(fixture())
            network=dict(version=1,mapFiles={},links=[],itineraries=[])
            with patch.object(topology,'expand_network',wraps=topology.expand_network) as expand:
                a=cache.expanded_network(root,network);a['links'].append('caller mutation')
                self.assertEqual(cache.expanded_network(root,network)['links'],[])
                self.assertEqual(expand.call_count,1)
                p.write_bytes(fixture(tiles=[(1,1,8)]));cache.expanded_network(root,network)
                self.assertEqual(expand.call_count,2)

    def test_cost_uses_owned_tickets_and_rejects_known_unmet_quest(self):
        with tempfile.TemporaryDirectory() as d:
            model=CostModel(d,context=dict(tickets={747:1},completedQuests=[]))
            step=dict(op='ferry',mapId=19,arrivalMap=101,fare=dict(ticketItemId=747,tickets=1,unitEons=120,supplyMaps=[19]))
            self.assertEqual(model.journey([step,step])['estimatedFeesEons'],120)
            quest=dict(op='quest-travel',mapId=307,arrivalMap=391,requiredQuest=188)
            self.assertEqual(model.step(quest,None)[0],float('inf'))

if __name__=='__main__':unittest.main()

class AdditionalAuditTests(unittest.TestCase):
    def test_long_walk_chunk_continues_only_after_settled_progress(self):
        from playthrough.automation.routing.router import Host
        h=Host.__new__(Host);h.report=Mock()
        initial=dict(map=1,player=dict(X=1,Y=1,Hp=500))
        progress=dict(map=1,player=dict(X=10,Y=10,Hp=500),pending=dict(MovePending=False,TransitionPending=False,controllerAction=None))
        final=dict(map=2,player=dict(X=3,Y=3,Hp=500))
        h.state=Mock(side_effect=[initial,progress,final])
        h.request=Mock(side_effect=[dict(status='stopped',detail='256-step action limit reached.'),dict(status='stopped',detail='Map changed; observe before continuing.')])
        with patch('playthrough.automation.routing.topology.effective_file',return_value=None):
            h.route([dict(op='walk',mapId=1,x=15,y=15,arrivalMap=2)])
        self.assertEqual(h.request.call_count,2)

    def test_slow_log_writer_does_not_block_response_reader_or_drop_safety(self):
        from playthrough.automation.farming.run_log import RunLog
        with tempfile.TemporaryDirectory() as d:
            log=RunLog(d);entered=threading.Event();release=threading.Event();written=[]
            def blocked(kind,value):entered.set();release.wait(2);written.append(value['status'])
            log.record=blocked
            log.enqueue('event',dict(status='combat-progress'))
            self.assertTrue(entered.wait(1))
            for i in range(1000):log.enqueue('event',dict(status='combat-progress',id=None))
            log.enqueue('event',dict(status='safe-stop-confirmed'))
            self.assertGreater(log.coalesced,0)
            release.set();log.close()
            self.assertIn('safe-stop-confirmed',written)

    def test_signal_stop_does_not_reenter_host_stdin_lock(self):
        runner=SessionRunner.__new__(SessionRunner)
        runner.finished=False;runner.stop_reason=None;runner.dashboard=None
        runner.stop_event=threading.Event();runner.host=SimpleNamespace(cancelled=threading.Event())
        runner.request_safe_shutdown=Mock()
        runner.request_stop(dispatch=False)
        self.assertTrue(runner.stop_event.is_set());runner.request_safe_shutdown.assert_not_called()

    def test_cancelled_preparing_launcher_does_not_replace_anyone(self):
        with tempfile.TemporaryDirectory() as d,patch.object(ownership,'ROOT',Path(d)),patch.object(ownership,'stop_previous_sessions') as stop:
            self.assertFalse(ownership.prepare_launch(lambda:True))
            stop.assert_not_called()

class CoverageAuditTests(unittest.TestCase):
    def test_health_aggregates_do_not_silently_drop_the_129th_definition(self):
        from playthrough.automation.farming.health import record_fight_measurement
        samples={}
        for definition in range(1,151):
            self.assertTrue(record_fight_measurement(samples,dict(status='confirmed',changes=dict(combat=dict(definitionId=definition,fightDamage=1,fightLargestHit=1,elapsedMs=1)))))
        self.assertEqual(len(samples),150)

    def test_round_trip_checks_actual_arrival_and_origin_component(self):
        from playthrough.automation.routing.audit import audit_round_trips
        calls=[]
        def planner(start,target,**kwargs):
            calls.append(kwargs['origin'])
            return [dict(op='walk',mapId=start,arrivalMap=target,x=1,y=1)]
        class Model:
            def journey(self,steps,point):
                if steps[0]['mapId']==steps[0]['arrivalMap']:return dict(scoreSeconds=float('inf'),arrival=None)
                return dict(scoreSeconds=1,arrival=(7,8))
        report=audit_round_trips([(1,(2,3))],[2],planner=planner,model=Model())[0]
        self.assertEqual(calls,[(2,3),(7,8)])
        self.assertTrue(report['outbound']['supported']);self.assertFalse(report['return']['supported'])

class TelemetryBackpressureTests(unittest.TestCase):
    def test_overflow_keeps_newest_vitals_without_changing_activity(self):
        from playthrough.automation.gathering.tool_resources import ToolResourceJob as MiningJob
        from playthrough.automation.gathering.dashboard import GatherStatus
        job=MiningJob.__new__(MiningJob);job.clock=lambda:1
        job.telemetry=queue.Queue(maxsize=1);job.dashboard=GatherStatus(0)
        job.dashboard.activity('moving')
        job.diagnostic('event',dict(status='mining-observation',player=dict(Hp=100)))
        job.diagnostic('event',dict(status='mining-observation',player=dict(Hp=90)))
        self.assertEqual(job.telemetry.get()['player']['Hp'],90)
        self.assertEqual(job.dashboard.data['activity'],'moving')
        self.assertEqual(job.dashboard.data['telemetryCoalesced'],1)

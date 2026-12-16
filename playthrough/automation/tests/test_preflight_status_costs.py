"""Offline contracts for preflight, private status and time-based routing."""
import json
from pathlib import Path
import tempfile
import time
import unittest
from unittest.mock import patch
from playthrough.automation.common.preflight import inspect_target
from playthrough.automation.common.status import CompactStatus,read_status
from playthrough.automation.routing.costs import TravelTimes,fastest_journey,CostModel
from playthrough.automation.routing.errors import RouteError

class PreflightTests(unittest.TestCase):
    def test_retreat_telemetry_updates_health_while_owner_awaits_shutdown(self):
        with tempfile.TemporaryDirectory() as folder:
            status = CompactStatus('farm', path=Path(folder)/'farm.json', interval=0)
            status.consume('event', dict(status='retreat-blocked',mapId=1178,hp=430,maxHp=920))
            self.assertEqual((status.data['hp'],status.data['maxHp']), (430,920))
            self.assertEqual(status.data['progress'], {})
            self.assertIsNone(status.data['lastConfirmed'])

    def test_all_independent_blockers_reported_before_work(self):
        state=dict(authority='live',settled=True,observedAt=time.time(),map=1,equipment=[],player={'MaxHp':100},attributes={})
        report,_=inspect_target('farm',lambda:dict(mapId=2,combatMode='kite'),
            lambda p:(_ for _ in ()).throw(ValueError('changed map')),snapshot=state,
            route=lambda a,b:(_ for _ in ()).throw(RouteError('missing route')))
        self.assertEqual([c['check'] for c in report.checks if c['status']=='blocked'],['map compatibility','route availability','equipment/build'])

    def test_unknown_build_and_origin_are_deferred_not_passed_or_invented(self):
        report,_=inspect_target('gathering',lambda:{'mapId':2},lambda p:None)
        self.assertFalse(report.blocked)
        self.assertEqual(report.as_dict()['status'],'needs-live-check')
        self.assertEqual(sum(c['status']=='deferred' for c in report.checks),2)

    def test_missing_collection_tool_is_a_blocker(self):
        state=dict(authority='live',settled=True,observedAt=time.time(),map=1,equipment=[],inventory={'items':[]})
        report,_=inspect_target('gathering',lambda:dict(mapId=1,toolItemId=99),lambda p:None,snapshot=state,route=lambda a,b:[])
        self.assertTrue(report.blocked)

class StatusTests(unittest.TestCase):
    def test_run_target_cannot_overwrite_last_observed_position(self):
        with tempfile.TemporaryDirectory() as directory:
            status = CompactStatus("farm", target={"mapId": 666}, path=Path(directory) / "status.json")
            status.consume("event", {"changes": {"map": 665}})
            status.consume("run-end", {"status": "blocked", "mapId": 666})
            status.finish("blocked")
            self.assertEqual(status.data["mapId"], 665)
            self.assertEqual(status.data["target"]["mapId"], 666)

    def test_status_exception_cannot_terminate_command_reader(self):
        import io,queue,threading
        from types import SimpleNamespace
        from playthrough.automation.routing.session import SessionHost
        class BadStatus:
            def consume(self,*args):raise AttributeError('broken telemetry')
        h=SessionHost.__new__(SessionHost)
        h.process=SimpleNamespace(stdout=io.StringIO('\n'.join(json.dumps(v) for v in [
            dict(id=1,status='observed',changes=[dict(Id=9)]),
            dict(status='safe-stop-confirmed',mapId=392,hp=500)])))
        h.compact_status=BadStatus();h.diagnostic_sink=None
        h.events=queue.Queue();h.world_ready=True;h.server_notice_seen=False
        h.terminal_event=None;h.cancelled=threading.Event()
        h.read()
        self.assertEqual(h.events.get()['id'],1)
        self.assertEqual(h.events.get()['status'],'safe-stop-confirmed')
        self.assertEqual(h.diagnostic_error,'AttributeError')

    def test_list_observations_do_not_crash_status_or_invent_player_fields(self):
        with tempfile.TemporaryDirectory() as d:
            s=CompactStatus('gathering',path=Path(d)/'status.json')
            for changes in [[dict(Id=9,name='Ancient Collector')],['page'],42,'text',dict(player=[],combat=[])]:
                s.consume('event',dict(status='observed',changes=changes))
            self.assertIsNone(s.data['hp'])
            s.finish()

    def test_status_is_atomic_scoped_stale_aware_and_finishes(self):
        with tempfile.TemporaryDirectory() as d:
            now=[100.0];p=Path(d)/'status.json';s=CompactStatus('farm',path=p,clock=lambda:now[0])
            s.consume('event',dict(status='observed',key='secret',changes=dict(map=48,player={'Hp':80,'MaxHp':100},inventory={'key':'private'})))
            now[0]+=3;s.consume('decision',dict(decisionCode='fighting',decisionNote='Routine'))
            value=read_status(p,clock=lambda:now[0]);self.assertEqual(value['mapId'],48)
            self.assertFalse(value['stale']);self.assertNotIn('secret',p.read_text());self.assertNotIn('private',p.read_text())
            self.assertTrue(read_status(p,clock=lambda:200)['stale'])
            s.finish();self.assertFalse(json.loads(p.read_text())['ownerActive'])
            self.assertEqual(list(Path(d).iterdir()),[p])

    def test_status_failure_cannot_replay_or_fail_gameplay(self):
        with tempfile.TemporaryDirectory() as d,patch('playthrough.automation.common.status.atomic',side_effect=OSError('disk full')):
            s=CompactStatus('farm',path=Path(d)/'status.json');s.finish();self.assertEqual(s.error,'OSError')

    def test_confirmed_actions_are_counted_once_and_unknown_replies_are_not(self):
        with tempfile.TemporaryDirectory() as d:
            s=CompactStatus('farm',path=Path(d)/'status.json')
            s.consume('command',dict(id=1,op='pickup'))
            s.consume('event',dict(id=1,status='confirmed'))
            s.consume('event',dict(id=1,status='confirmed'))
            self.assertEqual(s.data['progress']['pickups'],1)
            s.consume('event',dict(id=2,status='unconfirmed',changes=dict(combat={'targetDead':True})))
            self.assertNotIn('kills',s.data['progress'])
            s.finish()

    def test_reader_never_probes_invalid_process_group(self):
        with tempfile.TemporaryDirectory() as d:
            p=Path(d)/'status.json';p.write_text(json.dumps(dict(updatedAt=time.time(),ownerPid=-1)))
            with patch('playthrough.automation.common.status.os.kill') as probe:
                self.assertTrue(read_status(p)['stale'])
            probe.assert_not_called()

class TimeRouteTests(unittest.TestCase):
    def test_metadata_lookup_skips_travel_history_until_route_costs_need_it(self):
        with tempfile.TemporaryDirectory() as root, patch('playthrough.automation.routing.costs.TravelTimes') as reader:
            model=CostModel(root)
            self.assertIsNone(model.metadata(1178))
            reader.assert_not_called()
            self.assertIs(model.history,reader.return_value)
            self.assertIs(model.history,reader.return_value)
            reader.assert_called_once_with(Path(root)/'playthrough/state/automation/travel-times.json')

    def test_longer_graph_path_can_win_on_time(self):
        link=lambda a,b,x:dict(op='walk',mapId=a,arrivalMap=b,x=x,y=0)
        class Model:
            def journey(self,steps,origin):
                seconds=sum(s['x'] for s in steps)
                return dict(scoreSeconds=seconds,estimatedFeesEons=0,arrival=(0,0))
        path=fastest_journey(1,3,[link(1,3,100),link(1,2,2),link(2,3,2)],[],model=Model())
        self.assertEqual([s['arrivalMap'] for s in path],[2,3])

    def test_expensive_optimization_returns_verified_incumbent(self):
        direct=dict(op='walk',mapId=1,arrivalMap=3,x=100,y=0)
        detour=dict(op='walk',mapId=1,arrivalMap=2,x=1,y=0)
        class Model:
            def journey(self,steps,origin):
                return dict(scoreSeconds=sum(s['x'] for s in steps),estimatedFeesEons=0,arrival=(0,0))
        model=Model()
        with patch('playthrough.automation.routing.costs.time.monotonic',side_effect=[0,3]):
            self.assertEqual(fastest_journey(1,3,[direct,detour],[],model=model),[direct])
        self.assertTrue(model.search_limited)

    def test_transport_sequence_remains_indivisible(self):
        steps=[dict(op='walk',mapId=1,arrivalMap=1,x=0,y=0),dict(op='ferry',mapId=1,arrivalMap=2,npc=1,name='A'),dict(op='walk',mapId=2,arrivalMap=3,x=0,y=0)]
        class Model:
            def journey(self,steps,origin):return dict(scoreSeconds=1,estimatedFeesEons=0,arrival=None)
        result=fastest_journey(1,3,[],[dict(startMap=1,destinationMap=3,steps=steps)],model=Model())
        self.assertEqual(result,steps)

    def test_confirmed_timing_is_version_origin_and_expiry_scoped(self):
        with tempfile.TemporaryDirectory() as d:
            now=[100.0];h=TravelTimes(Path(d)/'times.json',clock=lambda:now[0]);step=dict(op='walk',mapId=1,arrivalMap=2,x=5,y=5)
            h.record(step,(0,0),10,['a','b']);h.record(step,(0,0),12,['a','b'])
            self.assertEqual(h.estimate(step,(0,0),['a','b']),11)
            self.assertIsNone(h.estimate(step,(1,0),['a','b']));self.assertIsNone(h.estimate(step,(0,0),['changed','b']))
            now[0]+=8*86400;self.assertIsNone(h.estimate(step,(0,0),['a','b']))

    def test_invalid_or_unconfirmed_timing_is_not_recorded(self):
        with tempfile.TemporaryDirectory() as d:
            p=Path(d)/'times.json';h=TravelTimes(p);step=dict(op='walk',mapId=1,arrivalMap=2)
            h.record(step,None,10,['a','b']);h.record(step,(0,0),float('nan'),['a','b']);self.assertFalse(p.exists())

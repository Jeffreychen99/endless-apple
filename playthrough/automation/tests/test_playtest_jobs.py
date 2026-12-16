import json
from pathlib import Path
import tempfile
import threading
import unittest


from playthrough.automation.routing import router as r
from playthrough.automation.planning import planner as p


def walk(start=1, end=1):
    return {'op':'route','steps':[{'op':'walk','mapId':start,'arrivalMap':end,'x':1,'y':1}]}


def job():
    return {'op':'job','jobId':'test-run','steps':[walk(), {'op':'bank','mapId':1,'x':2,'y':2,'items':[10]},walk()]}


class Fake:
    def __init__(self, fail=False):
        self.cancelled = threading.Event()
        self.calls = []
        self.fail = fail
    def route(self, steps):
        self.calls.append('route')
    def bank(self, step):
        self.calls.append('bank')
        if self.fail:
            raise r.RouteError('unconfirmed transfer')
    def farm(self, step):
        self.calls.append('farm')


class JobTests(unittest.TestCase):
    def test_complete_without_agent_input_and_replay_blocked(self):
        with tempfile.TemporaryDirectory() as root:
            host=Fake();r.run_job(host,job(),root)
            saved=json.loads((Path(root)/'test-run.json').read_text())
            self.assertEqual(host.calls,['route','bank','route'])
            self.assertEqual(saved['status'],'complete')
            self.assertEqual(saved['completedSteps'],3)
            with self.assertRaises(r.RouteError):r.run_job(host,job(),root)
            self.assertEqual(len(host.calls),3)

    def test_failure_stops_and_preserves_uncertain_step(self):
        with tempfile.TemporaryDirectory() as root:
            host=Fake(True)
            with self.assertRaises(r.RouteError):r.run_job(host,job(),root)
            saved=json.loads((Path(root)/'test-run.json').read_text())
            self.assertEqual(host.calls,['route','bank'])
            self.assertEqual((saved['status'],saved['completedSteps'],saved['inFlightStep']),('blocked',1,1))
            with self.assertRaises(r.RouteError):r.run_job(host,job(),root)
            self.assertEqual(len(host.calls),2)

    def test_preflight_rejects_later_bad_step_before_any_action(self):
        cases=[]
        c=job();c['steps'].append({'op':'sell'});cases.append(c)
        c=job();c['steps'].append(walk(99));cases.append(c)
        c=job();c['jobId']='../../escape';cases.append(c)
        c=job();c['steps'][1]['items']=[10,10];cases.append(c)
        c=job();c['steps'].append({'op':'farm','mapId':1,'item':1,'tool':2,'target':3,'seconds':721,'nodes':[]});cases.append(c)
        with tempfile.TemporaryDirectory() as root:
            for c in cases:
                host=Fake()
                with self.assertRaises(r.RouteError):r.run_job(host,c,root)
                self.assertEqual(host.calls,[])
            self.assertEqual(list(Path(root).iterdir()),[])

    def test_cancel_before_dispatch(self):
        with tempfile.TemporaryDirectory() as root:
            host=Fake();host.cancelled.set()
            with self.assertRaises(r.RouteError):r.run_job(host,job(),root)
            self.assertEqual(host.calls,[])

    def test_crash_marker_never_replayed(self):
        with tempfile.TemporaryDirectory() as root:
            (Path(root)/'test-run.json').write_text('{"status":"running","inFlightStep":0}')
            host=Fake()
            with self.assertRaises(r.RouteError):r.run_job(host,job(),root)
            self.assertEqual(host.calls,[])

    def test_farm_chain(self):
        c=job();c['steps']=[{'op':'farm','mapId':1,'item':498,'tool':1065,'target':10,'seconds':30,'nodes':[{'id':1,'x':1,'y':1,'direction':0}]},walk()]
        with tempfile.TemporaryDirectory() as root:
            host=Fake();r.run_job(host,c,root)
            self.assertEqual(host.calls,['farm','route'])


def candidate(ident,xp,minutes,**extra):
    return dict(id=ident,xp=xp,minutes=minutes,eligible=True,runner_validated=True,endpoint='bank',funding_minutes=0,**extra)


class PlannerTests(unittest.TestCase):
    def rank(self,*c,remaining=40000):
        return p.rank({'remaining_xp':remaining,'baseline_xp_per_min':1000,'endpoint':'bank','candidates':list(c)})
    def test_two_local_quests_beat_long_trip(self):
        result=self.rank(candidate('local-bundle',40000,{'shared_travel':4,'objectives':16}),candidate('far',30000,{'travel':14,'objectives':16}))
        self.assertEqual(result['selected'],'local-bundle')
        self.assertEqual([r['estimated_minutes'] for r in result['candidates']],[20,40])
    def test_funding_can_reverse_winner(self):
        a=candidate('costly',40000,{'trip':10});a['funding_minutes']=20
        self.assertEqual(self.rank(a,candidate('free',40000,{'trip':20}))['selected'],'free')
    def test_unlock_benefit_and_final_stretch(self):
        unlock=candidate('unlock',0,{'setup':10},subsequent_xp_per_min=4000)
        baseline=candidate('stay',0,{'setup':0})
        self.assertEqual(self.rank(unlock,baseline,remaining=40000)['selected'],'unlock')
        self.assertEqual(self.rank(unlock,baseline,remaining=1000)['selected'],'stay')
    def test_unavailable_runner_filtered(self):
        c=candidate('unsupported',1000000,{'trip':0});c['runner_validated']=False
        self.assertEqual(self.rank(c)['status'],'no-feasible-plan')
    def test_invalid_numbers_and_endpoints_rejected(self):
        for value in [-1,float('nan'),float('inf'),True]:
            with self.assertRaises(ValueError):self.rank(candidate('bad',40000,{'trip':value}))
        c=candidate('wrong-end',40000,{'trip':1});c['endpoint']='other'
        with self.assertRaises(ValueError):self.rank(c)
    def test_duplicate_ids_rejected(self):
        with self.assertRaises(ValueError):self.rank(candidate('same',1,{'trip':1}),candidate('same',2,{'trip':2}))

if __name__ == '__main__':unittest.main()

"""Refill forecasts use observed transitions, respect gaps, and survive restart."""
import json
from pathlib import Path
import tempfile
import unittest
from playthrough.automation.gathering.respawns import RespawnTracker

class RespawnTests(unittest.TestCase):
    def setUp(self):
        self.tmp=tempfile.TemporaryDirectory();self.addCleanup(self.tmp.cleanup)
        self.path=Path(self.tmp.name)/'respawns.json';self.now=0
        self.profiles=[dict(mapId=1,mapSha256='a'*64,nodes=[dict(id=0,x=1,y=1,type=0),dict(id=1,x=3,y=3,type=0)]),
                       dict(mapId=2,mapSha256='b'*64,nodes=[dict(id=0,x=1,y=1,type=3)])]
        self.tracker=RespawnTracker(self.path,self.profiles,lambda:self.now)
    def observe(self,at,amount,action=22,mid=1,node=0):
        self.now=at
        self.tracker.observe(dict(mapId=mid,action=action,kind='snapshot' if action==13 else 'update',amounts=[dict(node=node,amount=amount)]))
    def cycle(self):
        self.observe(0,1,13);self.observe(10,0);self.observe(110,1);self.observe(120,0)
    def test_entry_zero_is_unknown_and_does_not_invent_a_respawn_interval(self):
        self.observe(0,0,13);self.observe(50,1)
        self.assertEqual(self.tracker.forecast(1,0)['samples'],0)
    def test_observed_refill_predicts_next_window_without_reset_on_repeated_empty(self):
        self.cycle();self.observe(170,0,14)
        estimate=self.tracker.forecast(1,0)
        self.assertEqual((estimate['samples'],estimate['expectedAt'],estimate['earliestAt'],estimate['latestAt']),(1,220,220,220))
    def test_batch_refill_has_bounds_instead_of_false_precision(self):
        self.observe(0,1,13);self.observe(10,0);self.observe(60,0,14);self.observe(110,1,14);self.observe(120,0)
        p=self.tracker.forecast(1,0)
        self.assertEqual((p['earliestAt'],p['expectedAt'],p['latestAt']),(170,195,220))
    def test_map_gap_does_not_teach_an_unobserved_cycle(self):
        self.observe(0,1,13);self.observe(10,0);self.observe(20,1,13,mid=2);self.observe(110,1,13)
        self.assertEqual(self.tracker.forecast(1,0)['samples'],0)
    def test_old_packets_do_not_overwrite_new_state(self):
        self.observe(0,1,13);self.observe(20,0);self.observe(10,1)
        self.assertEqual(self.tracker.forecast(1,0)['availability'],'empty')
    def test_overdue_empty_node_requires_remeasurement(self):
        self.cycle();self.observe(250,0,14)
        self.assertNotIn('expectedAt',self.tracker.forecast(1,0))
    def test_restart_preserves_estimates_but_never_asserts_stock(self):
        self.cycle();self.tracker.save()
        restarted=RespawnTracker(self.path,self.profiles,lambda:130)
        p=restarted.forecast(1,0)
        self.assertEqual((p['samples'],p['expectedAt'],p['availability']),(1,220,'unknown'))
    def test_map_revision_invalidates_old_evidence(self):
        self.cycle();self.tracker.save();self.profiles[0]['mapSha256']='c'*64
        self.assertIsNone(RespawnTracker(self.path,self.profiles).forecast(1,0))
    def test_node_choice_includes_travel_and_waiting(self):
        self.cycle();self.observe(125,1,node=1)
        best=self.tracker.best(1,self.profiles[0]['nodes'],lambda n:5 if n['id']==0 else 20)
        self.assertEqual(best['node'],1)
    def test_one_missed_long_interval_does_not_dominate_the_estimate(self):
        self.observe(0,1,13)
        for at,amount in ((10,0),(110,1),(120,0),(220,1),(230,0),(10230,1),(10240,0)):
            self.observe(at,amount)
        self.assertEqual(self.tracker.forecast(1,0)['expectedAt'],10340)

    def test_simultaneous_receipts_preserve_availability_without_a_zero_interval(self):
        self.observe(0,1,13);self.observe(10,0);self.observe(10,1)
        self.assertEqual(self.tracker.forecast(1,0)['availability'],'available')
        self.assertEqual(self.tracker.forecast(1,0)['samples'],0)

    def test_different_maps_and_resource_ids_have_independent_timings(self):
        self.cycle();self.observe(130,1,13,mid=2);self.observe(140,0,mid=2);self.observe(340,1,mid=2);self.observe(350,0,mid=2)
        self.assertEqual(self.tracker.forecast(2,0)['expectedAt'],550)
        self.assertEqual(self.tracker.forecast(1,0)['samples'],1)

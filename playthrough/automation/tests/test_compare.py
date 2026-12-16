import unittest
from pathlib import Path
from playthrough.automation.planning import compare as m
class CompareTests(unittest.TestCase):
 def scenario(self):return dict(remaining_xp=600000,starting_eons=1000,reserve_eons=1000,hunt_xp_per_min=2000,common_endpoint='hunt',candidates=[])
 def row(self,**kw):return dict(id='upgrade',eligible=True,runner_validated=True,endpoint='hunt',minutes_low=30,minutes_high=30,xp=0,net_eons=0,subsequent_xp_per_min=2500,**kw)
 def test_upgrade_payback(self):
  s=self.scenario();s['candidates']=[self.row()];self.assertEqual(m.compare(s)['ranked'][0]['minutes_high'],270)
 def test_missing_funding_is_not_free(self):
  s=self.scenario();r=self.row();r['net_eons']=-100;s['candidates']=[r];self.assertEqual(m.compare(s)['unranked'][0]['status'],'unmeasured')
 def test_cash_cost(self):
  s=self.scenario();s['net_funding_eons_per_min']=10;r=self.row();r['net_eons']=-100;s['candidates']=[r];self.assertEqual(m.compare(s)['ranked'][0]['minutes_high'],280)
 def test_overflow_no_negative_tail(self):
  s=self.scenario();r=self.row();r['xp']=900000;s['candidates']=[r];self.assertEqual(m.compare(s)['ranked'][0]['minutes_high'],30)
 def test_unknown_and_endpoint_not_ranked(self):
  s=self.scenario();r=self.row();r['runner_validated']=False;s['candidates']=[r];self.assertFalse(m.compare(s)['ranked']);r['runner_validated']=True;r['endpoint']='other';self.assertFalse(m.compare(s)['ranked'])
 def test_invalid_rate_or_interval(self):
  s=self.scenario();r=self.row();s['candidates']=[r];r['subsequent_xp_per_min']=0
  with self.assertRaises(ValueError):m.compare(s)
  r['subsequent_xp_per_min']=2500;r['minutes_high']=20
  with self.assertRaises(ValueError):m.compare(s)
if __name__=='__main__':unittest.main()

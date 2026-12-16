import copy
import importlib.util
import json
from pathlib import Path
import unittest
ROOT=Path(__file__).resolve().parents[3]
SPEC=importlib.util.spec_from_file_location('performance_budgets',ROOT/'client/scripts/check-performance.py');checker=importlib.util.module_from_spec(SPEC);SPEC.loader.exec_module(checker)
class PerformanceBudgetTests(unittest.TestCase):
    def setUp(self):
        self.budgets=json.loads((ROOT/'client/tests/performance/budgets.json').read_text())
        self.report={'schema':1,'counters':{'idleFramesFor1000UnchangedTicks':0},'reports':[dict(scenario=name,samples=120,warmup=30,width=390,height=700,render={'medianMs':999999},**{key:limit['baseline'] for key,limit in limits.items()}) for name,limits in self.budgets['scenarios'].items()]}
    def test_baseline_passes_without_timing_gate(self):self.assertTrue(checker.verify(self.report,self.budgets))
    def test_catches_one_extra_idle_enumerator(self):
        self.report["reports"][0]["renderBytesPerFrame"]+=32
        with self.assertRaises(ValueError):checker.verify(self.report,self.budgets)
    def test_rejects_allocations_and_unnecessary_frames(self):
        for key in ['captureBytesPerFrame','renderBytesPerFrame']:
            changed=copy.deepcopy(self.report);changed['reports'][0][key]=10**9
            with self.assertRaises(ValueError):checker.verify(changed,self.budgets)
        self.report['counters']['idleFramesFor1000UnchangedTicks']=1
        with self.assertRaises(ValueError):checker.verify(self.report,self.budgets)
    def test_rejects_missing_duplicate_wrong_size_and_invalid_values(self):
        for change in [lambda r:r['reports'].pop(),lambda r:r['reports'].append(r['reports'][0]),lambda r:r['reports'][0].update(width=10),lambda r:r['reports'][0].update(samples=1),lambda r:r['reports'][0].update(renderBytesPerFrame=float('nan')),lambda r:r['reports'][0].update(captureBytesPerFrame=-1)]:
            changed=copy.deepcopy(self.report);change(changed)
            with self.assertRaises(ValueError):checker.verify(changed,self.budgets)
if __name__=='__main__':unittest.main()

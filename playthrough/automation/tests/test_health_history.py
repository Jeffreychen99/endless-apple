import copy
import json
from pathlib import Path
import tempfile
import unittest
from playthrough.automation.farming.health_history import previous_damage, inherit_damage
from playthrough.automation.farming.health import health_limits

class Tests(unittest.TestCase):
    def test_observed_loss_includes_largest_hit_and_keeps_reserve(self):
        limits=health_limits(dict(status='selected',build=dict(maxHp=750)),316,largest_hit=158)
        self.assertEqual(limits,dict(start=632,resume=707,reserve=316))
        # A lethal observed loss remains impossible; this is not a blanket cap.
        fatal=health_limits(dict(status='selected',build=dict(maxHp=720)),513,largest_hit=403)
        self.assertGreater(fatal['start'],720)

    def test_relaunch_inherits_only_matching_build_damage_not_kills(self):
        with tempfile.TemporaryDirectory() as directory:
            root=Path(directory);report=root/'last.json';evidence=root/'health.json'
            row=dict(mapId=680,build=dict(maxHp=750),liveMaxDamageHp=316,liveLargestHitHp=158,kills=70)
            evidence.write_text(json.dumps(dict(trials=[row])))
            report.write_text(json.dumps(dict(healthEvidence=str(evidence))))
            history=previous_damage(report)
            trial=dict(mapId=680,build=dict(maxHp=750),kills=0,fightMeasurements={})
            inherit_damage(trial,history)
            self.assertEqual((trial['liveMaxDamageHp'],trial['liveLargestHitHp']),(316,158))
            self.assertEqual(trial['kills'],0)
            other=dict(mapId=680,build=dict(maxHp=740),kills=0)
            original=copy.deepcopy(other);inherit_damage(other,history);self.assertEqual(other,original)

    def test_missing_corrupt_or_outside_receipt_is_not_loaded(self):
        with tempfile.TemporaryDirectory() as directory:
            path=Path(directory)/'last.json'
            self.assertEqual(previous_damage(path),[])
            path.write_text('{');self.assertEqual(previous_damage(path),[])
            path.write_text(json.dumps(dict(healthEvidence='/outside/health.json')))
            self.assertEqual(previous_damage(path),[])

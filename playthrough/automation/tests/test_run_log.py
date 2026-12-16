import json
from pathlib import Path
import tempfile
import unittest
from playthrough.automation.farming import run_log as m

class LoggingTests(unittest.TestCase):
    def test_loot_reasons_and_counts_survive_private_log_filter(self):
        data={'lootDecision':{'reasonCode':'goal-met','decisionNote':'Material total met.',
                             'skips':[{'reasonCode':'goal-met','count':2}],'opaque':'secret'}}
        result=m.filtered(data)
        self.assertEqual(result['lootDecision']['skips'][0]['count'],2)
        self.assertNotIn('secret',str(result))

    def test_numeric_ground_item_diagnostics_survive_without_private_fields(self):
        result=m.filtered({'nearby':{'items':[{'Id':7,'ItemId':618,'Amount':1,'X':10,'Y':11,
            'AppearedMilliseconds':1234,'Name':'secret-name','Descriptor':'secret-key'}]}})
        self.assertEqual(result['nearby']['items'][0],{'Id':7,'ItemId':618,'Amount':1,'X':10,'Y':11,'AppearedMilliseconds':1234})
        self.assertNotIn('secret',str(result))

    def test_sensitive_fields_are_excluded_and_combat_survives(self):
        with tempfile.TemporaryDirectory() as folder:
            log=m.RunLog(folder)
            log.record('event',{'id':4,'status':'blocked','detail':'Attack/progress budget exhausted',
                'password':'secret-password','argv':['secret-argv'],'raw':'secret-packet',
                'changes':{'combat':{'attacks':2,'hp':340,'cause':'health-progress-timeout','targetX':4,
                    'pendingMs':2100,'movementRecoveryPending':True,'nextX':5,'nextY':6},
                    'player':{'Name':'secret-name','X':2},'chat':'secret-chat'}})
            log.close();text=log.path.read_text();row=json.loads(text)
            self.assertNotIn('secret-',text)
            self.assertEqual(row['data']['changes']['combat']['attacks'],2)
            self.assertEqual(row['data']['changes']['combat']['pendingMs'],2100)
            self.assertTrue(row['data']['changes']['combat']['movementRecoveryPending'])
            self.assertEqual(row['data']['changes']['combat']['nextX'],5)
            self.assertEqual(row['data']['detail'],'Attack/progress budget exhausted')
            self.assertEqual(log.path.stat().st_mode & 0o777,0o600)

    def test_issue_diagnostics_survive_filter_without_unrelated_private_data(self):
        value = m.filtered({"issues": {"GroundItemIssue": "13/100 length 8: unsupported layout",
                                       "NpcCombatIssue": "Invalid NPC attack length",
                                       "CutsceneInputLocked": False,
                                       "password": "secret"}})
        self.assertEqual(set(value["issues"]), {"GroundItemIssue", "NpcCombatIssue", "CutsceneInputLocked"})
        self.assertNotIn("secret", str(value))

    def test_rotation_keeps_recent_events_and_private_permissions(self):
        with tempfile.TemporaryDirectory() as folder:
            log=m.RunLog(folder,max_bytes=350)
            for i in range(30):log.record('event',{'status':'combat-progress','commandId':i})
            log.close();files=list(Path(folder).iterdir())
            self.assertLessEqual(len(files),3)
            self.assertEqual(json.loads(log.path.read_text().splitlines()[-1])['data']['commandId'],29)
            for file in files:self.assertEqual(file.stat().st_mode & 0o777,0o600)

    def test_incidents_and_preceding_context_survive_routine_rotation(self):
        with tempfile.TemporaryDirectory() as folder:
            log=m.RunLog(folder,max_bytes=350)
            log.record('command',dict(op='fight',target=7,password='secret'))
            log.record('event',dict(status='retreating',hp=80,threats=[dict(Id=7,targetId=42,targetKind=1)]))
            log.record('event',dict(status='player-dead',hp=0,mapId=166))
            for i in range(100):log.record('event',dict(status='observed',commandId=i))
            log.close()
            text=log.incident_path.read_text();rows=[json.loads(line) for line in text.splitlines()]
            self.assertEqual([row['data']['status'] for row in rows],['retreating','player-dead'])
            self.assertEqual(rows[0]['context'][0]['data']['target'],7)
            self.assertEqual(rows[0]['data']['threats'][0]['targetId'],42)
            self.assertNotIn('secret',text)
            self.assertNotIn('player-dead',log.path.read_text())
            self.assertEqual(log.incident_path.stat().st_mode & 0o777,0o600)
            self.assertLessEqual(len(log.context),120)

    def test_log_failure_does_not_abort_game_action(self):
        with tempfile.TemporaryDirectory() as folder:
            log=m.RunLog(folder);log.stream.close()
            log.record('event',{'status':'confirmed'})
            self.assertEqual(log.error,'ValueError')

if __name__=='__main__':unittest.main()

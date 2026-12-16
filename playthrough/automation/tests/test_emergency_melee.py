import unittest
from playthrough.automation.tests.test_farm import Host,profile
from playthrough.automation.farming.farmer import Farmer
from playthrough.automation.farming.emergency import reconcile_kills

class EmergencyMelee(unittest.TestCase):
    def test_homehub_compact_counter_counts_recovery_kills_once_per_connection(self):
        import tempfile
        from pathlib import Path
        from playthrough.automation.common.status import CompactStatus
        with tempfile.TemporaryDirectory() as d:
            status=CompactStatus('farm',path=Path(d)/'status.json')
            event=dict(status='emergency-kill',killRevision=1,definitionId=12)
            status.consume('event',event);status.consume('event',event)
            self.assertEqual(status.data['progress']['kills'],1)
            status.consume('session-start',{})
            status.consume('event',event)
            self.assertEqual(status.data['progress']['kills'],2)

    def test_confirmed_recovery_kill_and_drop_are_counted_once(self):
        f=Farmer(Host(),profile(),60)
        snapshot=dict(map=50,nearby=dict(items=[dict(Id=9,ItemId=20,X=2,Y=3,Amount=1)]),**{'recovery-combat':[dict(id=1,mapId=50,definitionId=12,x=2,y=3,
            drops=[dict(Id=9,ItemId=20,X=2,Y=3,Amount=1)])]})
        reconcile_kills(f,snapshot);reconcile_kills(f,snapshot)
        self.assertEqual((f.kills,f.life_kills),(1,1))
        self.assertEqual(f.kills_by_enemy[12]['kills'],1)
        self.assertEqual(f.deferred_loot,{(50,(9,2,3))})

    def test_unrelated_definitions_or_attempts_do_not_credit_a_kill(self):
        f=Farmer(Host(),profile(),60)
        reconcile_kills(f,{'recovery-combat':[dict(id=1,definitionId=99)]})
        self.assertEqual(f.kills,0)

    def test_melee_policy_is_sent_only_when_explicitly_enabled(self):
        f=Farmer(Host(),profile(),60);c=dict(op='walk')
        f.apply_action_health(c);self.assertNotIn('emergencyMeleeDefinitions',c)
        f.profile.update(emergencyMelee=True,meleeLoadout=dict(Weapon=1004,Shield=1158))
        f.apply_action_health(c)
        self.assertEqual(c['emergencyMeleeDefinitions'],[12])
        self.assertEqual(c['recoveryMeleeLoadout'],[1004,1158])

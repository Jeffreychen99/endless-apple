import copy
import unittest
from unittest.mock import Mock
from playthrough.automation.farming.farmer import Farmer
from playthrough.automation.tests.test_farm import Host, profile, state


class HuntRecoveryHandoffTests(unittest.TestCase):
    def setUp(self):
        self.snapshot=state()
        self.snapshot.update(ready=True,safety=dict(immediateDanger=False),pending=dict(
            controllerActivity='Recovery',controllerAction=None,MovePending=False,
            TransitionPending=False,PosturePending=False,EquipmentPending=False,
            PendingPickup=None,ItemUsePending=False,harvestPending=False))
        self.host=Host(self.snapshot)
        self.farmer=Farmer(self.host,profile(),60)
        self.farmer.health_limits=Mock(return_value=dict(start=50,resume=80,reserve=25))
        self.farmer.clock=lambda:0
        self.host.request=Mock(return_value=dict(status='confirmed'))

    def test_healthy_recovery_requests_native_handoff_without_an_attack(self):
        self.assertTrue(self.farmer.reconciliation.resume_hunt(self.snapshot))
        self.host.request.assert_called_once_with(dict(op='recover',mapId=50,
            recoveryIntent='hunt',huntContinuation=True,minFightHp=80,combatReserveHp=25))

    def test_low_health_danger_pending_or_other_scene_never_request_handoff(self):
        for change in ('health','danger','move','item','scene','not-ready','idle','pickup'):
            with self.subTest(change=change):
                s=copy.deepcopy(self.snapshot)
                if change=='health':s['player']['Hp']=79
                elif change=='danger':s['safety']['immediateDanger']=True
                elif change=='move':s['pending']['MovePending']=True
                elif change=='item':s['pending']['ItemUsePending']=True
                elif change=='scene':s['map']=51
                elif change=='not-ready':s['ready']=False
                elif change=='idle':s['pending']['controllerActivity']='Idle'
                else:s['pending']['PendingPickup']=9
                self.assertFalse(self.farmer.reconciliation.resume_hunt(s))
        self.host.request.assert_not_called()

    def test_injured_fixed_pull_finishes_recovery_before_selecting_again(self):
        self.farmer.profile.update(fixedCornerPull=True,roomRecovery={'localOnly':True})
        self.snapshot['player']['Hp']=65
        self.assertFalse(self.farmer.reconciliation.resume_hunt(self.snapshot))
        self.host.request.assert_not_called()
        self.farmer.flow.force_recovery=True
        self.farmer.recover=Mock(return_value=self.snapshot)
        self.farmer.flow.prepare_health(self.snapshot)
        self.farmer.recover.assert_called_once_with(self.snapshot,resume=True)

    def test_tactical_separation_uses_pull_floor_but_emergency_still_requires_full_recovery(self):
        self.farmer.profile.update(fixedCornerPull=True,minPullHealthPercent=85,roomRecovery={'localFallback':True})
        self.farmer.health_limits=Mock(return_value=dict(start=461,resume=920,reserve=460))
        self.snapshot['player'].update(Hp=870,MaxHp=920)
        self.assertTrue(self.farmer.reconciliation.resume_hunt(self.snapshot))
        self.assertEqual(self.host.request.call_args.args[0]['minFightHp'],782)
        self.farmer.flow.force_recovery=True
        self.farmer.recover=Mock(return_value=self.snapshot)
        self.farmer.flow.prepare_health(self.snapshot)
        self.farmer.recover.assert_called_once_with(self.snapshot)
        self.farmer.flow.healing_to_resume=True
        self.farmer.reconciliation.next_hunt_handoff=0
        self.assertFalse(self.farmer.reconciliation.resume_hunt(self.snapshot))

    def test_native_refusal_keeps_recovery_and_is_rate_limited(self):
        self.host.request.return_value=dict(status='recovering')
        self.assertFalse(self.farmer.reconciliation.resume_hunt(self.snapshot))
        self.assertFalse(self.farmer.reconciliation.resume_hunt(self.snapshot))
        self.host.request.assert_called_once()

    def test_reconciliation_reobserves_after_handoff_before_next_action(self):
        self.assertFalse(self.farmer.reconciliation.settle(self.snapshot))
        self.host.request.assert_called_once()
        self.assertIsNone(self.farmer.reconciliation.failed_target)

    def test_explicit_stop_prevents_handoff(self):
        from playthrough.automation.farming.outcomes import RunStopped
        self.farmer.ensure_running=Mock(side_effect=RunStopped('user'))
        with self.assertRaises(RunStopped):self.farmer.reconciliation.resume_hunt(self.snapshot)
        self.host.request.assert_not_called()

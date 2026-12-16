import copy
import unittest
from unittest.mock import Mock
from playthrough.automation.tests.test_farm import Host,profile,state
from playthrough.automation.farming.farmer import Farmer
from playthrough.automation.farming.health import health_limits
from playthrough.automation.farming.profiles import validate

class RoomRecovery(unittest.TestCase):
    def test_completed_recovery_unlocks_normal_hunting_after_new_damage(self):
        f,h=self.setup_farmer()
        healed=copy.deepcopy(h.s);healed['player']['Hp']=100
        f.recover=Mock(return_value=healed)
        f.flow.prepare_health(h.s)
        self.assertFalse(f.flow.healing_to_resume)
        h.s['player']['Hp']=85;f.recover=Mock(return_value=h.s)
        f.flow.prepare_health(h.s)
        f.recover.assert_called_once_with(h.s)

    def test_low_hp_heal_remains_latched_above_entry_until_resume(self):
        f,h=self.setup_farmer();f.recover=Mock(return_value=h.s)
        f.flow.prepare_health(h.s)
        self.assertTrue(f.flow.healing_to_resume)
        h.s['player']['Hp']=85;f.recover.reset_mock()
        f.flow.prepare_health(h.s)
        f.recover.assert_called_once_with(h.s,resume=True)
        self.assertTrue(f.flow.healing_to_resume)
        h.s['player']['Hp']=100;f.flow.prepare_health(h.s)
        self.assertFalse(f.flow.healing_to_resume)

    def setup_farmer(self):
        p=profile();p['status']='selected'
        p['roomRecovery']=dict(mapId=51,retreatPercent=75,resumePercent=95)
        h=Host();h.s['player']['Hp']=70
        f=Farmer(h,p,600);h.request=Mock(return_value={'status':'recovering'})
        return f,h

    def test_thresholds_raise_retreat_and_resume_without_losing_damage_reserve(self):
        f,h=self.setup_farmer()
        self.assertEqual(health_limits(f.profile,maximum=890),dict(start=669,reserve=668,resume=846))
        self.assertGreaterEqual(health_limits(f.profile,observed_loss=850,maximum=890)['reserve'],850)

    def test_low_health_starts_exit_once_then_waits_for_native_ownership(self):
        f,h=self.setup_farmer()
        s=copy.deepcopy(h.s)
        self.assertTrue(f.reconciliation.leave_room(s))
        h.request.assert_called_once_with(dict(op='recover',mapId=50,recoveryIntent='exit',target=51))
        s['pending']=dict(controllerActivity='Recovery')
        self.assertTrue(f.reconciliation.leave_room(s));h.request.assert_called_once()
        s['map']=51
        self.assertFalse(f.reconciliation.leave_room(s))
        self.assertFalse(f.reconciliation.room_exit_requested)

    def test_native_escape_above_threshold_does_not_leave_room(self):
        f,h=self.setup_farmer();h.s['player']['Hp']=100
        h.s['pending']=dict(controllerActivity='Recovery')
        self.assertFalse(f.reconciliation.leave_room(h.s))
        h.request.assert_not_called()

    def test_healthy_or_other_pending_action_does_not_send_exit(self):
        for pending,hp in (({},100),({'MovePending':True},70),({'PendingPickup':9},70)):
            f,h=self.setup_farmer();h.s['pending']=pending;h.s['player']['Hp']=hp
            self.assertFalse(f.reconciliation.leave_room(h.s));h.request.assert_not_called()

    def test_outside_heals_to_resume_before_return_travel(self):
        from playthrough.automation.farming.relocation import RelocationPlan
        f,h=self.setup_farmer();h.s['map']=51
        f.flow.relocator.schedule(RelocationPlan('return',f.profile,adopt_profile=False))
        f.recover=Mock(return_value=h.s)
        f.flow.prepare_health(h.s)
        f.recover.assert_called_once_with(h.s,resume=True)

    def test_consumed_safe_notice_releases_wait_then_heals_outside(self):
        # Live run: safe on1171 consumed by the room observation, then the
        # event-only waiter stalled at847/890HP despite native Idle state.
        from playthrough.automation.farming.flow import FarmState
        f,h=self.setup_farmer();h.s.update(map=51,safety=dict(immediateDanger=False),
            pending=dict(controllerActivity='Idle',MovePending=False,TransitionPending=False,
                         PosturePending=False,EquipmentPending=False,PendingPickup=None))
        f.flow.waiting_for_safety=True
        h.wait_until_safe=Mock(return_value=False)
        f.safe_rest_site=Mock(return_value=True)
        f.recover=Mock(return_value=h.s)
        self.assertEqual(f.flow.check(),FarmState.CHECK)
        self.assertFalse(f.flow.waiting_for_safety)
        self.assertEqual(f.flow.check(),FarmState.ACT)
        f.recover.assert_called_once_with(h.s,resume=True)
        self.assertEqual(f.flow.relocator.plan.profile['mapId'],50)
        self.assertTrue(all(c.args[0]['op']=='observe' for c in h.request.call_args_list)) # No action replay.

    def test_pending_unsafe_dead_or_unknown_state_does_not_release_wait(self):
        for change in ('pending','recovery','danger','dead','not-ready','unknown','unsafe-site'):
            f,h=self.setup_farmer()
            s=copy.deepcopy(h.s);s['safety']=dict(immediateDanger=False)
            s['pending']=dict(controllerActivity='Idle')
            f.safe_rest_site=Mock(return_value=True)
            if change=='pending':s['pending']['MovePending']=True
            elif change=='recovery':s['pending']['controllerActivity']='Recovery'
            elif change=='danger':s['safety']['immediateDanger']=True
            elif change=='dead':s['player']['Hp']=0
            elif change=='not-ready':s['ready']=False
            elif change=='unknown':s['pending'].pop('controllerActivity')
            else:f.safe_rest_site.return_value=False
            self.assertFalse(f.reconciliation.recovery_finished(s),change)
            h.request.assert_not_called()

    def test_tactical_retreat_can_resume_without_healing_to_outside_target(self):
        f,h=self.setup_farmer();h.s.update(safety=dict(immediateDanger=False),
            pending=dict(controllerActivity='Recovery'))
        h.s['player']['Hp']=90
        h.request.return_value=dict(status='confirmed')
        self.assertTrue(f.reconciliation.resume_hunt(h.s))
        command=h.request.call_args.args[0]
        self.assertEqual(command['minFightHp'],77)
        self.assertEqual(command['combatReserveHp'],75)
        f.flow.force_recovery=True
        f.recover=Mock(return_value=h.s)
        f.flow.prepare_health(h.s)
        f.recover.assert_called_once_with(h.s)

    def test_invalid_policy_is_rejected(self):
        for change in (dict(mapId=50),dict(retreatPercent=96),dict(resumePercent=101)):
            p=profile();p['status']='selected';p['roomRecovery']=dict(mapId=51,retreatPercent=75,resumePercent=95)|change
            with self.assertRaises(Exception):validate(p)

    def test_local_only_recovery_never_requests_an_unverified_exit(self):
        from playthrough.automation.farming.areas import local_recovery
        f,h=self.setup_farmer()
        f.profile['roomRecovery']=dict(localOnly=True,retreatPercent=50,resumePercent=100)
        h.s['player']['Hp']=40
        self.assertTrue(local_recovery(f,h.s))
        self.assertFalse(f.reconciliation.leave_room(h.s))
        h.request.assert_not_called()
        h.s['map']=51
        self.assertFalse(local_recovery(f,h.s))

    def test_local_only_heals_to_full_after_crossing_departure_floor(self):
        f,h=self.setup_farmer()
        f.profile['roomRecovery']=dict(localOnly=True,retreatPercent=50,resumePercent=100)
        h.s['player']['Hp']=40;f.recover=Mock(return_value=h.s)
        f.flow.prepare_health(h.s)
        self.assertTrue(f.flow.healing_to_resume)
        h.s['player']['Hp']=80;f.recover.reset_mock()
        f.flow.prepare_health(h.s)
        f.recover.assert_called_once_with(h.s,resume=True)
        self.assertTrue(f.flow.healing_to_resume)
        h.s['player']['Hp']=100;f.flow.prepare_health(h.s)
        self.assertFalse(f.flow.healing_to_resume)

    def test_local_only_keeps_measured_damage_limits(self):
        f,h=self.setup_farmer()
        f.profile['roomRecovery']=dict(localOnly=True,retreatPercent=50,resumePercent=100)
        self.assertEqual(health_limits(f.profile,maximum=890),dict(start=446,reserve=445,resume=890))
        self.assertGreaterEqual(health_limits(f.profile,observed_loss=700,maximum=890)['reserve'],700)

    def test_local_only_schema_rejects_ambiguous_or_implicit_exit(self):
        base=dict(localOnly=True,retreatPercent=50,resumePercent=100)
        for room in [base,dict(base,localOnly=False,mapId=51)]:
            p=profile();p['status']='selected';p['roomRecovery']=room;validate(p)
        for change in [dict(mapId=51),dict(localFallback=True),dict(localOnly=1),dict(localOnly=False),dict(retreatPercent=49)]:
            p=profile();p['status']='selected';p['roomRecovery']=base|change
            with self.assertRaises(Exception):validate(p)

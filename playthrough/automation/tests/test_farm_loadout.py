"""Kiting startup uses owned gear and confirmed state, never a saved build."""
import copy
import time
import unittest
from types import SimpleNamespace
from unittest.mock import Mock, patch

from playthrough.automation.common.preflight import inspect_target
from playthrough.automation.farming.loadout import equip_owned, equipped_bow_range, owned_kite_weapon, prepare_kite_weapon
from playthrough.automation.farming.outcomes import SessionRefreshNeeded
from playthrough.automation.farming.retry_policy import SessionFailure, plan_session_retry
from playthrough.automation.farming.runtime_support import Error
from playthrough.automation.farming import session


def snapshot(weapon=1004):
    return dict(map=680, ready=True, equipment=[dict(slot="Weapon", id=weapon)],
                inventory=dict(items=[dict(id=1117, Amount=1, key="owned-bow")]),
                player=dict(Hp=580, MaxHp=580),
                attributes=dict(MinDamage=100, MaxDamage=120, Accuracy=140, Evade=140, Armor=99))


class KiteLoadoutTests(unittest.TestCase):
    def test_explicit_second_ring_slot_is_preserved(self):
        before = snapshot(1124)
        item = dict(id=50,Amount=1,key='ring')
        after = copy.deepcopy(before)
        after['equipment'].append(dict(slot='Ring2',id=50))
        host = Mock(); host.request.return_value = dict(status='confirmed'); host.state.return_value = after
        self.assertIs(equip_owned(host,before,item,'Ring2'),after)
        host.request.assert_called_once_with(dict(op='equip',mapId=680,key='ring',index=10))

    def test_unsupported_slot_does_not_send_equipment_change(self):
        host = Mock()
        with self.assertRaisesRegex(Error,'Unsupported hunting equipment slot'):
            equip_owned(host,snapshot(),dict(id=50,key='ring'),'Unknown')
        host.request.assert_not_called()

    def test_frost_bow_replaces_lotus_and_uses_two_tile_range(self):
        before, after = snapshot(1123), snapshot(1124)
        before['inventory']['items'] += [dict(id=1124, Amount=1, key='frost')]
        host = Mock()
        host.request.return_value = dict(status='confirmed')
        host.state.return_value = after
        self.assertIs(prepare_kite_weapon(host, before), after)
        self.assertEqual(equipped_bow_range(after), 2)
        host.request.assert_called_once_with(dict(op="equip", mapId=680, key='frost', index=0))

    def test_equipped_frost_bow_is_retained_over_bag_lotus(self):
        state = snapshot(1124)
        state['inventory']['items'].append(dict(id=1123, Amount=1, key='lotus'))
        host = Mock()
        self.assertIs(prepare_kite_weapon(host, state), state)
        host.request.assert_not_called()

    def test_owned_frost_preference_requires_confirmed_ownership(self):
        state = snapshot()
        state['inventory']['items'] += [dict(id=1123, Amount=1, key='lotus'),
                                        dict(id=1124, Amount=0, key='empty')]
        self.assertEqual(owned_kite_weapon(state)['id'], 1123)
        state['inventory']['items'][-1]['Amount'] = 1
        self.assertEqual(owned_kite_weapon(state)['id'], 1124)

    def test_owned_bow_equipped_once_and_fresh_build_used_for_admission(self):
        before, after = snapshot(), snapshot(1117)
        after["player"]["MaxHp"] = 520
        host = Mock()
        host.state.side_effect = [before, after]
        host.request.return_value = dict(status="confirmed")
        runner = session.SessionRunner(SimpleNamespace(minutes=0, profile=None, monster="Warchief",
                                             dashboard=None, run_log=None, release_session_lock=None, port=8765),
                                       dict(status="selected", mapId=680, monsterDefinitionId=694, combatMode="kite", build={}))
        runner.host = host
        runner.manager = Mock()
        runner.manager.select_start.return_value = copy.deepcopy(runner.profile)
        with patch.object(session, "maps_match"), patch.object(session, "create_job") as create, \
                patch.object(session, "restore_evidence"), patch.object(session.route, "emit"):
            runner.prepare_farmer(680)
        host.request.assert_called_once_with(dict(op="equip", mapId=680, key="owned-bow", index=0))
        self.assertEqual(runner.profile["build"]["maxHp"], 520)
        self.assertEqual(runner.profile["build"]["equipment"][0]["id"], 1117)
        create.assert_called_once()

    def test_already_equipped_bow_needs_no_swap_or_bag_copy(self):
        state = snapshot(1117)
        state["inventory"]["items"] = []
        host = Mock()
        self.assertIs(prepare_kite_weapon(host, state), state)
        host.request.assert_not_called()

    def test_missing_or_unverified_ownership_sends_nothing(self):
        for change in (dict(items=[]), dict(unsupported=True),
                       dict(items=[dict(id=1117, Amount=0, key="empty")])):
            with self.subTest(change=change):
                state = snapshot()
                state["inventory"].update(change)
                host = Mock()
                with self.assertRaises(Error):
                    prepare_kite_weapon(host, state)
                host.request.assert_not_called()

    def test_unconfirmed_or_mismatched_swap_is_not_replayed(self):
        for status in ("timeout", "refused", "confirmed"):
            host = Mock()
            host.request.return_value = dict(status=status)
            host.state.return_value = snapshot()
            with self.subTest(status=status), self.assertRaises(Error):
                prepare_kite_weapon(host, snapshot())
            self.assertEqual(host.request.call_count, 1)

    def test_equipped_bow_without_arrows_stops_before_combat(self):
        state = snapshot(1117)
        state["attackRestriction"] = "Equip arrows to use this bow."
        host = Mock()
        with self.assertRaisesRegex(Error, "Equip arrows"):
            prepare_kite_weapon(host, state)
        host.request.assert_not_called()

    def test_equips_owned_arrows_over_shield_and_verifies_attack_ready(self):
        before = snapshot(1117)
        before["attackRestriction"] = "Equip arrows to use this bow."
        before["equipment"].append(dict(slot="Shield", id=1160))
        before["inventory"]["items"].append(dict(id=1190, Amount=1, key="quiver", bowAmmo=True))
        after = snapshot(1117)
        after["equipment"].append(dict(slot="Shield", id=1190))
        host = Mock()
        host.request.return_value = dict(status="confirmed")
        host.state.return_value = after
        self.assertIs(prepare_kite_weapon(host, before), after)
        host.request.assert_called_once_with(dict(op="equip", mapId=680, key="quiver", index=1))
        after["attackRestriction"] = before["attackRestriction"]
        with self.assertRaisesRegex(Error, "Equip arrows"):
            prepare_kite_weapon(host, before)

    def test_ice_quiver_is_preferred_over_poison_when_arrows_missing(self):
        before = snapshot(1124)
        before['attackRestriction'] = 'Equip arrows to use this bow.'
        before['inventory']['items'] += [dict(id=i,Amount=1,key=str(i),bowAmmo=True) for i in (1192,1191)]
        after = snapshot(1124)
        after['equipment'].append(dict(slot='Shield',id=1191))
        host = Mock(); host.request.return_value = dict(status='confirmed'); host.state.return_value = after
        self.assertIs(prepare_kite_weapon(host,before),after)
        host.request.assert_called_once_with(dict(op="equip",mapId=680,key='1191',index=1))

    def test_owned_ice_upgrades_equipped_poison(self):
        before = snapshot(1124); before['equipment'].append(dict(slot='Shield',id=1192))
        before['inventory']['items'].append(dict(id=1191,Amount=1,key='ice',bowAmmo=True))
        after = copy.deepcopy(before); after['equipment'][-1]['id'] = 1191
        host = Mock(); host.request.return_value = dict(status='confirmed'); host.state.return_value = after
        self.assertIs(prepare_kite_weapon(host,before),after)
        host.request.assert_called_once_with(dict(op="equip",mapId=680,key='ice',index=1))

    def test_equipped_ice_is_retained_over_bag_poison(self):
        state = snapshot(1124); state['equipment'].append(dict(slot='Shield',id=1191))
        state['inventory']['items'].append(dict(id=1192,Amount=1,key='poison',bowAmmo=True))
        host = Mock()
        self.assertIs(prepare_kite_weapon(host,state),state)
        host.request.assert_not_called()

    def test_unowned_or_unverified_ice_does_not_upgrade_working_quiver(self):
        for change in (dict(Amount=0),dict(key=None),dict(bowAmmo=False)):
            state = snapshot(1124); state['equipment'].append(dict(slot='Shield',id=1192))
            state['inventory']['items'].append(dict(id=1191,Amount=1,key='ice',bowAmmo=True) | change)
            host = Mock()
            self.assertIs(prepare_kite_weapon(host,state),state)
            host.request.assert_not_called()

    def test_newly_equipped_bow_rechecks_actual_attack_prerequisites(self):
        host = Mock()
        host.request.return_value = dict(status="confirmed")
        state = snapshot(1117)
        state["attackRestriction"] = "Equip arrows to use this bow."
        host.state.return_value = state
        with self.assertRaisesRegex(Error, "Equip arrows"):
            prepare_kite_weapon(host, snapshot())
        self.assertEqual(host.request.call_count, 1)

    def test_unconfirmed_swap_reconnects_then_uses_fresh_equipment(self):
        host = Mock()
        host.request.return_value = dict(status="unconfirmed")
        with self.assertRaises(SessionRefreshNeeded):
            prepare_kite_weapon(host, snapshot())
        host.request.assert_called_once()
        host.state.assert_not_called()
        plan = plan_session_retry(SessionFailure(terminal=dict(status="stopped"),
            pending_operation=None, refresh_needed=True),
            startup_attempts=0, reconnects=0, remaining=600)
        self.assertIsNotNone(plan.delay)
        # The replacement connection may reveal that the original equip succeeded.
        host.reset_mock()
        prepare_kite_weapon(host, snapshot(1117))
        host.request.assert_not_called()
        # Or only the removal succeeded; a fresh bag key is required to finish.
        fresh = snapshot(0)
        fresh["inventory"]["items"][0]["key"] = "fresh-bow-key"
        host.request.return_value = dict(status="confirmed")
        host.state.return_value = snapshot(1117)
        prepare_kite_weapon(host, fresh)
        host.request.assert_called_once_with(dict(op="equip", mapId=680, key="fresh-bow-key", index=0))

    def test_preflight_accepts_bag_bow_but_not_bow_in_wrong_slot(self):
        state = snapshot()
        state.update(authority="live", settled=True, observedAt=time.time())
        for owned in (True, False):
            current = copy.deepcopy(state)
            if not owned:
                current["inventory"]["items"] = []
                current["equipment"] = [dict(slot="Shield", id=1117)]
            report, _ = inspect_target("farm", lambda: dict(mapId=680, combatMode="kite"),
                                       lambda _: None, snapshot=current, route=lambda *_: [])
            self.assertEqual(report.blocked, not owned)

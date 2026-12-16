import copy,json,tempfile,unittest
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import Mock, patch
from playthrough.automation.farming.potions import restore
from playthrough.automation.farming.outcomes import SessionRefreshNeeded
from playthrough.automation.farming.loadout import prepare_melee_loadout

class PotionTests(unittest.TestCase):
    def setUp(self):
        self.temp=tempfile.TemporaryDirectory();self.addCleanup(self.temp.cleanup)
        self.state=dict(ready=True,map=1178,player=dict(Hp=300,MaxHp=820,Sitting=True),
            safety=dict(immediateDanger=False),inventory=dict(items=[dict(id=143,Amount=3,key='fresh')]),
            pending=dict(controllerActivity='Idle',controllerAction=None,MovePending=False,
                         TransitionPending=False,PosturePending=False,EquipmentPending=False))
        after=copy.deepcopy(self.state);after['player']['Hp']=500;after['inventory']['items'][0]['Amount']=2
        self.f=SimpleNamespace(profile=dict(healingPotion=dict(itemId=143,restoreHp=200)),
            host=Mock(),state=Mock(return_value=after),potion_intent_path=Path(self.temp.name)/'intent.json')
        self.f.host.request.return_value=dict(status='confirmed')

    def test_confirmed_consumption_and_fresh_health(self):
        result=restore(self.f,self.state,724)
        self.assertEqual(result['player']['Hp'],500)
        self.f.host.request.assert_called_once_with(dict(op='use-heal',mapId=1178,key='fresh'))
        self.assertEqual(json.loads(self.f.potion_intent_path.read_text())['status'],'confirmed')

    def test_danger_busy_dead_unknown_or_insufficient_missing_hp_never_drink(self):
        for change in ('danger','busy','dead','unknown','waste','target'):
            s=copy.deepcopy(self.state)
            if change=='danger':s['safety']['immediateDanger']=True
            if change=='busy':s['pending']['controllerActivity']='Recovery'
            if change=='dead':s['player']['Hp']=0
            if change=='unknown':s['inventory']['unsupported']=True
            if change=='waste':s['player']['Hp']=700
            self.assertIsNone(restore(self.f,s,250 if change=='target' else 724))
        self.f.host.request.assert_not_called()

    def test_dangerous_bed_requires_exact_seated_position(self):
        self.state['safety']['immediateDanger'] = True
        self.state['player'].update(X=39,Y=14)
        self.assertIsNone(restore(self.f,self.state,820,transit_seat=(1178,40,14)))
        self.state['player']['Sitting'] = False
        self.assertIsNone(restore(self.f,self.state,820,transit_seat=(1178,39,14)))
        self.f.host.request.assert_not_called()
        self.state['player']['Sitting'] = True
        self.assertIsNotNone(restore(self.f,self.state,820,transit_seat=(1178,39,14)))

    def test_partial_dose_only_during_full_safe_recovery(self):
        self.f.profile['restPotionMinHpGain']=160
        self.state['player']['Hp']=640  # 180 HP missing
        self.assertIsNone(restore(self.f,self.state,780))
        self.state['safety']['immediateDanger']=True
        self.assertIsNone(restore(self.f,self.state,820))
        self.state['safety']['immediateDanger']=False
        self.state['player']['Hp']=661
        self.assertIsNone(restore(self.f,self.state,820))
        self.state['player']['Hp']=640
        self.f.state.return_value['player']['Hp']=820
        self.assertIsNotNone(restore(self.f,self.state,820))

    def test_timed_doses_survive_restart_and_last_unit(self):
        self.f.profile.update(mapId=1178, restPotionCooldownSeconds=600)
        with patch('playthrough.automation.farming.potions.time.time', return_value=1000) as now:
            restored = restore(self.f, self.state, 724)
            restarted = copy.copy(self.f)
            now.return_value = 1599.9
            self.assertIsNone(restore(restarted, restored, 724))
            self.assertEqual(self.f.host.request.call_count, 1)
            now.return_value = 1600
            after = copy.deepcopy(restored)
            after['inventory']['items'][0]['Amount'] = 1
            restarted.state.return_value = after
            self.assertIs(restore(restarted, restored, 724), after)
            now.return_value = 2200
            empty = copy.deepcopy(after)
            empty['inventory']['items'] = []
            restarted.state.return_value = empty
            self.assertIs(restore(restarted, after, 724), empty)
            now.return_value = 3000
            self.assertIsNone(restore(restarted, empty, 724))
            self.assertEqual(self.f.host.request.call_count, 3)

    def test_timed_recovery_ceiling_includes_exact_half_without_rounding_up(self):
        self.f.profile.update(mapId=1178, restPotionCooldownSeconds=600, restPotionMaxHealthPercent=50)
        for maximum, hp in ((940, 471), (941, 471), (940, 740)):
            self.state['player'].update(Hp=hp, MaxHp=maximum)
            self.assertIsNone(restore(self.f, self.state, maximum))
        self.f.host.request.assert_not_called()
        self.state['player'].update(Hp=470, MaxHp=940)
        self.f.state.return_value['player'].update(Hp=670, MaxHp=940)
        self.assertIsNotNone(restore(self.f, self.state, 940))
        self.f.host.request.assert_called_once()

    def test_timed_reconciliation_starts_new_interval_without_replay(self):
        self.f.profile.update(mapId=1178, restPotionCooldownSeconds=600)
        self.f.potion_intent_path.write_text(json.dumps(dict(status='pending', itemId=143, before=4)))
        self.assertIsNone(restore(self.f, self.state, 724))
        self.assertEqual(json.loads(self.f.potion_intent_path.read_text())['status'], 'confirmed')
        self.f.host.request.assert_not_called()

    def test_timed_doses_are_only_for_hunt_recovery(self):
        self.f.profile.update(mapId=1178, restPotionCooldownSeconds=600)
        self.state['player'].update(X=27, Y=42)
        self.assertIsNone(restore(self.f, self.state, 724, transit_seat=(1178,27,42)))
        self.state['map'] = 15
        self.assertIsNone(restore(self.f, self.state, 724))
        self.f.host.request.assert_not_called()

    def test_stock_changes_distinguish_unknown_empty_and_refill(self):
        from playthrough.automation.farming.potions import observe_recovery_stock
        self.f.profile.update(mapId=1178, restPotionCooldownSeconds=600)
        for bag in (None, dict(items=[]), dict(items=[]), self.state['inventory']):
            observe_recovery_stock(self.f, dict(inventory=bag))
        self.assertEqual([(c.args[1]['status'], c.args[1]['count'])
                          for c in self.f.host.diagnostic.call_args_list],
                         [('unknown', None), ('empty', 0), ('available', 3)])

    def test_empty_potions_fall_back_to_rest(self):
        self.state['inventory']['items']=[]
        self.assertIsNone(restore(self.f,self.state,724))
        self.f.host.request.assert_not_called()

    def test_uncertain_use_is_journaled_and_not_replayed_on_reconnect(self):
        self.f.host.request.return_value=dict(status='unconfirmed')
        self.f.state.return_value=copy.deepcopy(self.state)
        with self.assertRaises(SessionRefreshNeeded):restore(self.f,self.state,724)
        self.assertEqual(json.loads(self.f.potion_intent_path.read_text())['status'],'pending')
        self.f.host.request.reset_mock()
        self.assertIsNone(restore(self.f,self.state,724))
        self.f.host.request.assert_not_called()

    def test_near_full_health_does_not_spend_even_with_prior_intent(self):
        self.f.potion_intent_path.write_text(json.dumps(dict(status='pending',itemId=143,before=3)))
        s=copy.deepcopy(self.state);s['inventory']['items'][0]['Amount']=2;s['player']['Hp']=650
        self.assertIsNone(restore(self.f,s,724)) # Too little missing HP: no use.
        self.f.host.request.assert_not_called()

    def test_melee_swap_uses_new_inventory_after_each_slot(self):
        before=dict(map=1170,equipment=[],inventory=dict(items=[dict(id=1004,Amount=1,key='blade'),dict(id=1158,Amount=1,key='old')]))
        middle=copy.deepcopy(before);middle['equipment']=[dict(slot='Weapon',id=1004)];middle['inventory']['items'][1]['key']='new'
        after=copy.deepcopy(middle);after['equipment'].append(dict(slot='Shield',id=1158))
        h=Mock();h.request.return_value=dict(status='confirmed');h.state.side_effect=[middle,after]
        prepare_melee_loadout(h,before,dict(Weapon=1004,Shield=1158))
        self.assertEqual([c.args[0]['key'] for c in h.request.call_args_list],['blade','new'])

    def test_missing_melee_item_does_not_substitute_a_bow(self):
        h=Mock()
        with self.assertRaisesRegex(Exception,'requires owned item'):
            prepare_melee_loadout(h,dict(equipment=[],inventory=dict(items=[])),dict(Weapon=1004))
        h.request.assert_not_called()

    def test_exact_prior_consumption_reconciles_before_a_new_needed_potion(self):
        self.f.potion_intent_path.write_text(json.dumps(dict(status='pending',itemId=143,before=3)))
        self.state['inventory']['items'][0]['Amount']=2
        self.f.state.return_value['inventory']['items'][0]['Amount']=1
        restore(self.f,self.state,724)
        self.f.host.request.assert_called_once()
        row=json.loads(self.f.potion_intent_path.read_text())
        self.assertEqual((row['before'],row['status']),(2,'confirmed'))

    def test_response_timeout_retains_durable_intent(self):
        from playthrough.automation.routing.errors import ResponseTimeout
        self.f.host.request.side_effect=ResponseTimeout('timeout')
        with self.assertRaises(SessionRefreshNeeded):restore(self.f,self.state,724)
        self.assertEqual(json.loads(self.f.potion_intent_path.read_text())['status'],'pending')

    def test_potion_reconnect_classification_requires_its_durable_receipt(self):
        from unittest.mock import patch
        from playthrough.automation.farming.session import SessionRunner
        from playthrough.automation.farming.retry_policy import SessionFailure
        failure=SessionFailure(terminal=dict(status='failed',sessionRetryable=True),pending_operation='use-heal')
        runner=SimpleNamespace(profile=self.f.profile)
        with patch('playthrough.automation.farming.potions.has_pending',return_value=False):
            self.assertIs(SessionRunner.retry_failure(runner,failure),failure)
        with patch('playthrough.automation.farming.potions.has_pending',return_value=True):
            self.assertEqual(SessionRunner.retry_failure(runner,failure).pending_operation,'observe')
        self.assertEqual(failure.pending_operation,'use-heal')

    def test_invalid_supply_configuration_is_rejected_before_launch(self):
        from playthrough.automation.tests.test_farm import profile
        from playthrough.automation.farming.profiles import validate
        from playthrough.automation.farming.runtime_support import Error
        policy = dict(itemId=143, restoreHp=200)
        for option in (dict(restPotionCooldownSeconds=600),
                       dict(healingPotion=policy, restPotionCooldownSeconds=True),
                       dict(healingPotion=policy, restPotionCooldownSeconds=0),
                       dict(healingPotion=policy, restPotionCooldownSeconds=600, useOwnedCombatPotions=True),
                       dict(healingPotion=policy, restPotionMaxHealthPercent=50),
                       *(dict(healingPotion=policy, restPotionCooldownSeconds=600, restPotionMaxHealthPercent=value)
                         for value in (0, 101, True, 50.5)),
                       dict(meleeLoadout={'Weapon':True},combatMode='melee'),
                       dict(meleeLoadout={'Hat':1004},combatMode='melee'),
                       dict(meleeLoadout={'Weapon':1004},combatMode='kite'),
                       dict(healingPotion={'itemId':143,'restoreHp':0}),
                       dict(healingPotion={'itemId':143,'restoreHp':200,'buy':True})):
            with self.subTest(option=option):
                with self.assertRaises(Error):validate(dict(profile(),**option))

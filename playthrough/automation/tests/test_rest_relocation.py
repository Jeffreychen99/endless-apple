"""Unsafe resting must leave the idle observation loop without unsafe posture."""
import unittest
from unittest.mock import Mock, patch
from playthrough.automation.tests.test_farm import Host, profile
from playthrough.automation.farming.farmer import Farmer
from playthrough.automation.farming.outcomes import RecoveryNeeded
from playthrough.automation.farming.runtime_support import route

class RestRelocation(unittest.TestCase):
    def farmer(self):
        host=Host(); host.s['player']['Hp']=80
        now=[0]
        host.cancelled.wait=lambda seconds: now.__setitem__(0,now[0]+seconds)
        farmer=Farmer(host,profile(),600,clock=lambda:now[0])
        farmer.safe_rest_site=lambda snapshot:False
        farmer.action=Mock(return_value=dict(status='recovering'))
        return farmer,host,now

    def test_only_nearby_eligible_primary_can_interrupt_optional_rest_at_one_entry_hold(self):
        from playthrough.automation.farming.corners import can_defend_hold, prepare
        from playthrough.automation.tests.test_corners import terrain
        farmer, host, _ = self.farmer()
        farmer.profile.update(minPullHealthPercent=85, fixedCornerPull=True, emergencyMelee=True,
                              combatPosition=dict(x=4, y=1))
        farmer.health_limits = Mock(return_value=dict(start=461, reserve=460, resume=920))
        definition = farmer.profile['monsterDefinitionId']
        target = dict(Id=27, DefinitionId=definition, steps=5)
        farmer.primary_target = Mock(return_value=target)
        host.s.update(safety={'immediateDanger':False}, nearby={'npcs':[dict(target, X=4, Y=7, aggressive=True)]})
        host.s['player'].update(X=4, Y=1, Hp=677, MaxHp=920, Sitting=True)
        with patch('playthrough.automation.farming.corners.CostModel') as model:
            model.return_value.metadata.return_value=(None,None,terrain({(4,y) for y in range(1,8)}))
            self.assertIs(farmer.recover(host.s,for_pull=True),host.s)
            farmer.action.assert_not_called()
            host.s['player']['Sitting']=False
            self.assertEqual(prepare(farmer,target,snapshot=host.s),dict(x=4,y=1,holdPosition=True))
            farmer.profile.update(healingPotion=dict(itemId=143,restoreHp=200),restPotionCooldownSeconds=600)
            self.assertTrue(can_defend_hold(farmer,host.s,target))
            self.assertFalse(can_defend_hold(farmer,host.s,dict(target,steps=9)))
            self.assertFalse(can_defend_hold(farmer,host.s,dict(target,Id=9)))
            farmer.observed_largest_hit=108  # 677 HP leaves exactly two hits above the floor.
            self.assertFalse(can_defend_hold(farmer,host.s,target))
            farmer.observed_largest_hit=60
            farmer.flow.healing_to_resume=True
            self.assertFalse(can_defend_hold(farmer,host.s,target))
            farmer.flow.healing_to_resume=False
            host.s['player']['Hp']=600
            self.assertFalse(can_defend_hold(farmer,host.s,target))
            host.s['player']['Hp']=677
            model.return_value.metadata.return_value=(None,None,terrain({(4,1),(4,2),(5,1)}))
            self.assertFalse(can_defend_hold(farmer,host.s,target))

    def test_single_approach_can_interrupt_seated_rest_with_measured_margin(self):
        from playthrough.automation.farming.corners import can_defend_hold
        from playthrough.automation.tests.test_corners import terrain
        farmer, host, now = self.farmer()
        farmer.profile.update(minPullHealthPercent=85, fixedCornerPull=True, emergencyMelee=True,
                              combatPosition=dict(x=4, y=1))
        farmer.health_limits = lambda: dict(start=471, reserve=470, resume=940)
        farmer.observed_largest_hit, farmer.observed_fight_loss = 152, 214
        target = dict(Id=3, DefinitionId=farmer.profile['monsterDefinitionId'], steps=5)
        enemy = dict(target, X=4, Y=7, aggressive=True)
        host.s.update(safety={'immediateDanger':False}, nearby={'npcs':[]})
        host.s['player'].update(X=4, Y=1, Hp=733, MaxHp=940, Sitting=True)
        farmer.primary_target = lambda: target
        farmer.safe_rest_site = lambda s: not s['nearby']['npcs']
        def spawn(seconds):
            now[0] += seconds
            self.assertLess(now[0], .5)
            host.s['nearby']['npcs'] = [enemy]
        host.cancelled.wait = spawn
        farmer.state = lambda **kw: host.s
        with patch('playthrough.automation.farming.corners.CostModel') as model:
            model.return_value.metadata.return_value = (None,None,terrain({(4,y) for y in range(1,8)}))
            self.assertIs(farmer.recover(host.s,for_pull=True),host.s)
            farmer.action.assert_not_called()
            self.assertEqual(now[0],.25)
            host.s['nearby']['npcs'].append(dict(enemy,Id=5))
            self.assertFalse(can_defend_hold(farmer,host.s,target))
            host.s['nearby']['npcs'].pop()
            # A distant idle spawn must not turn one confirmed pursuer into a pack.
            host.s['player']['Hp'] = 776
            farmer.health_limits = lambda: dict(start=498, reserve=470, resume=940)
            farmer.observed_fight_loss = 249
            distant = dict(enemy, Id=5, Y=13, followingPlayer=False, attackTargetIsPlayer=False)
            host.s['nearby']['npcs'] = [enemy, distant]
            self.assertFalse(can_defend_hold(farmer, host.s, target))
            pursuing = dict(enemy, followingPlayer=True)
            host.s['nearby']['npcs'] = [pursuing, distant]
            self.assertTrue(can_defend_hold(farmer, host.s, target, select=True))
            host.s['nearby']['npcs'].reverse()
            self.assertTrue(can_defend_hold(farmer, host.s, target))
            self.assertFalse(can_defend_hold(farmer, host.s, dict(target, Id=5)))
            for change in (dict(Y=12), dict(followingPlayer=True), dict(attackTargetIsPlayer=True),
                           dict(attackTargetIsPlayer=None), dict(DefinitionId=-1), dict(Y=None)):
                host.s['nearby']['npcs'] = [pursuing, dict(distant, **change)]
                self.assertFalse(can_defend_hold(farmer, host.s, target))
            # Live case: 725 HP, start 498, retreat 470, one closing Bogoman.
            host.s['player']['Hp'] = 725
            host.s['nearby']['npcs'] = [pursuing]
            self.assertTrue(can_defend_hold(farmer, host.s, target))
            host.s['nearby']['npcs'] = [pursuing, distant]
            self.assertFalse(can_defend_hold(farmer, host.s, target))
            host.s['nearby']['npcs'] = [enemy]
            self.assertFalse(can_defend_hold(farmer, host.s, target))
            host.s['nearby']['npcs'] = [pursuing]
            host.s['player']['Hp'] = 719
            self.assertFalse(can_defend_hold(farmer, host.s, target))
            host.s['nearby']['npcs'] = [enemy]
            farmer.health_limits = lambda: dict(start=471, reserve=470, resume=940)
            farmer.observed_fight_loss = 214
            host.s['player']['Hp'] = 704
            self.assertFalse(can_defend_hold(farmer,host.s,target))
            host.s['player']['Hp'] = 733
            farmer.observed_fight_loss = 262
            self.assertFalse(can_defend_hold(farmer,host.s,target))

    def test_optional_rest_keeps_seat_until_unsafe_then_stands_and_fights_without_pulling(self):
        from playthrough.automation.tests.test_corners import terrain
        farmer, host, now = self.farmer()
        farmer.profile.update(minPullHealthPercent=85, fixedCornerPull=True, emergencyMelee=True,
                              cornerMelee=True, combatPosition=dict(x=4, y=1))
        farmer.health_limits = Mock(return_value=dict(start=461, reserve=460, resume=920))
        farmer.observed_largest_hit = 60
        host.s['player'].update(X=4, Y=1, Hp=677, MaxHp=920, Sitting=True)
        host.s.update(safety={'immediateDanger':False})
        enemy = dict(Id=27, DefinitionId=farmer.profile['monsterDefinitionId'], name=farmer.profile['monsterName'],
                     X=4, Y=7, steps=5, aggressive=True, dead=False)
        def advance(seconds):
            now[0] += seconds
            self.assertLess(now[0], 3)
            host.s['nearby']['npcs'] = [enemy]
        def act(op, *args, **options):
            if op == 'stand':
                host.s['player']['Sitting'] = False
                return dict(status='confirmed')
            self.assertEqual(op, 'fight')
            self.assertTrue(options['holdPosition'])
            self.assertNotIn('healAtMissingHp', options)
            return dict(status='approached')
        host.cancelled.wait = advance
        farmer.safe_rest_site = lambda snapshot: not snapshot['nearby']['npcs']
        farmer.state = lambda **kw: host.state(None)
        farmer.action.side_effect = act
        farmer.reconciliation.settle = lambda snapshot: True
        with patch('playthrough.automation.farming.corners.CostModel') as model:
            model.return_value.metadata.return_value = (None, None, terrain({(4,y) for y in range(1,8)}))
            farmer.recover(host.state(None), for_pull=True)
            farmer.action.assert_not_called()
            farmer.flow.choose_hunt(farmer.primary_target())
            farmer.flow.hunt()
        self.assertEqual([c.args[0] for c in farmer.action.call_args_list], ['stand', 'fight'])

    def test_distant_spawn_waits_for_native_permission_at_fixed_hold_only(self):
        from playthrough.automation.farming.resting import safe_rest_site
        farmer, host, now = self.farmer()
        farmer.profile.update(minPullHealthPercent=85, fixedCornerPull=True, emergencyMelee=True,
                              combatPosition=dict(x=31,y=9), postKillRestSeconds=20)
        farmer.health_limits = lambda: dict(start=471, reserve=470, resume=940)
        farmer.observed_largest_hit = 152
        farmer.last_kill_at = (50,0)
        host.s.update(safety={'immediateDanger':False}, nearby={'npcs':[
            dict(Id=1, DefinitionId=farmer.profile['monsterDefinitionId'], X=40, Y=12, aggressive=True)]})
        player = host.s['player']
        player.update(X=31,Y=9,Hp=701,MaxHp=940,Sitting=False)
        farmer.state = lambda **kwargs: host.s
        farmer.safe_rest_site = lambda s: safe_rest_site(farmer,s)
        def observe(command):
            self.assertEqual(command,dict(op='observe',section='rest-site',holdPosition=True,mapId=50,x=31,y=9))
            return dict(status='observed',changes=dict(safe=now[0]>=15,mapId=50,x=31,y=9))
        host.request = observe
        def sit(*args,**kwargs):
            self.assertEqual(now[0],15)
            player.update(Hp=812,Sitting=True)
        farmer.action.side_effect = sit
        with patch('playthrough.automation.farming.areas.CostModel') as model:
            model.return_value.metadata.return_value = (None,None,Mock(trap_tiles=frozenset()))
            self.assertEqual(farmer.recover(host.s,for_pull=True)['player']['Hp'],812)
        farmer.action.assert_called_once_with('sit',mapId=50)
        for x,hp in ((30,701),(31,623)):
            player.update(X=x,Hp=hp)
            host.request = Mock(return_value=dict(status='observed',changes=dict(safe=False,mapId=50,x=x,y=9)))
            self.assertFalse(farmer.safe_rest_site(host.s))
            host.request.assert_called_once_with(dict(op='observe',section='rest-site'))

    def test_distant_idle_spawn_allows_only_one_tick_on_verified_seat(self):
        from playthrough.automation.farming.resting import can_finish_seated_tick
        farmer,host,now=self.farmer()
        farmer.profile.update(minPullHealthPercent=85, fixedCornerPull=True, emergencyMelee=True,
                              combatPosition=dict(x=31,y=9))
        farmer.health_limits=lambda:dict(start=498,reserve=470,resume=940)
        farmer.observed_largest_hit=152
        enemy=dict(DefinitionId=farmer.profile['monsterDefinitionId'], X=32,Y=22,aggressive=True,
                   followingPlayer=False,attackTargetIsPlayer=False)
        host.s.update(safety={'immediateDanger':False},nearby={'npcs':[enemy]})
        player=host.s['player']
        player.update(X=25,Y=17,Hp=763,MaxHp=940,Sitting=True)
        farmer.safe_rest_site=lambda s:now[0]==0
        def observe(**kwargs):
            if now[0]>=5:player['Hp']=800
            return host.s
        farmer.state=observe
        with patch('playthrough.automation.routing.costs.CostModel.metadata',return_value=(None,None,Mock(trap_tiles=frozenset()))):
            def eligible():
                return can_finish_seated_tick(farmer,host.s,(50,25,17,763),farmer.health_limits())
            self.assertTrue(eligible())
            for change in (dict(X=30),dict(followingPlayer=True),dict(attackTargetIsPlayer=True),
                           dict(DefinitionId=-1),dict(followingPlayer=None)):
                host.s['nearby']['npcs']=[dict(enemy,**change)]
                self.assertFalse(eligible())
            host.s['nearby']['npcs']=[enemy]
            farmer.recover(host.s,for_pull=True)
            self.assertFalse(eligible())
            farmer.action.assert_not_called()
            now[0]=0
            player['Hp']=763
            farmer.state=lambda **kwargs:host.s
            with self.assertRaises(route.SafetyRetreat):farmer.recover(host.s,for_pull=True)
            self.assertLessEqual(now[0],19)
            farmer.action.assert_called_once_with('recover',('recovering',),mapId=50,recoveryIntent='heal')

    def test_unsafe_rest_requests_native_heal_once_then_yields(self):
        farmer,host,now=self.farmer()
        with self.assertRaises(route.SafetyRetreat):farmer.recover(host.s)
        self.assertEqual(now[0],3)
        farmer.action.assert_called_once_with('recover',('recovering',),mapId=50,recoveryIntent='heal')
        self.assertIsNone(farmer.recovery_started)

    def test_emergency_loot_handoff_releases_dangerous_idle_player(self):
        for drops, hp, should_loot in ((False,650,False),(True,650,True),(True,440,False)):
            with self.subTest(drops=drops,hp=hp):
                farmer,host,_=self.farmer()
                host.s.update({"emergency-loot":True,"safety":{"immediateDanger":True},"pending":{"controllerActivity":"Idle"}})
                host.s["player"].update(Hp=hp,MaxHp=920)
                farmer.health_limits=lambda:dict(start=461,reserve=460,resume=920)
                farmer.loot=Mock(return_value=host.s)
                farmer.deferred_loot={(50,(5,1,2))} if drops else set()
                with self.assertRaises(route.SafetyRetreat):farmer.recover(host.s,full=True)
                self.assertEqual(farmer.loot.called,should_loot)
                farmer.action.assert_called_once_with("recover",("recovering",),mapId=50,recoveryIntent="heal")

    def test_pending_action_yields_without_dispatch(self):
        farmer,host,now=self.farmer()
        host.s['pending']=dict(MovePending=True)
        with self.assertRaises(RecoveryNeeded):farmer.recover(host.s)
        farmer.action.assert_not_called()

    def test_transient_unsafe_site_can_settle_without_relocation(self):
        farmer,host,now=self.farmer()
        farmer.safe_rest_site=lambda snapshot:now[0]>=2
        def action(op,*args,**kwargs):
            self.assertEqual(op,'sit')
            host.s['player'].update(Sitting=True,Hp=95)
        farmer.action.side_effect=action
        farmer.recover(host.s)
        farmer.action.assert_called_once_with('sit',mapId=50)

    def test_injured_hold_can_drink_without_sitting_near_idle_enemy(self):
        farmer, host, _ = self.farmer()
        host.s['player'].update(X=31,Y=9,Hp=741,MaxHp=920)
        host.s['safety'] = {'immediateDanger': False}
        farmer.profile.update(healingPotion=dict(itemId=143,restoreHp=200),minPullHealthPercent=85,combatPosition=dict(x=31,y=9))
        with patch('playthrough.automation.routing.costs.CostModel') as model, patch(
                'playthrough.automation.farming.potions.restore') as restore:
            model.return_value.metadata.return_value = (None,None,Mock(trap_tiles=frozenset()),None)
            restored = dict(host.s, player=dict(host.s['player'],Hp=920))
            restore.return_value = restored
            self.assertEqual(farmer.recover(host.s,for_pull=True), restored)
            restore.assert_called_once_with(farmer,host.s,920)
            farmer.action.assert_not_called()

    def test_safe_seated_recovery_gets_a_head_start_on_an_optional_potion(self):
        for natural_heal in (True, False):
            with self.subTest(natural_heal=natural_heal):
                farmer, host, now = self.farmer()
                host.s['player'].update(Hp=741, MaxHp=920, Sitting=False)
                farmer.profile.update(healingPotion=dict(itemId=143,restoreHp=200),restBeforePotionSeconds=20, minPullHealthPercent=85)
                farmer.health_limits=lambda:dict(start=461,reserve=460,resume=920)
                farmer.safe_rest_site=lambda snapshot:True
                farmer.action.side_effect=lambda *args,**kwargs:host.s['player'].update(Sitting=True)
                def wait(seconds):
                    now[0]+=seconds
                    if natural_heal and now[0]==10:
                        host.s['player']['Hp']=800
                host.cancelled.wait=wait
                with patch('playthrough.automation.farming.potions.restore') as restore:
                    restore.return_value=dict(host.s,player=dict(host.s['player'],Hp=920))
                    farmer.recover(host.s,for_pull=True)
                    self.assertEqual(restore.call_count,0 if natural_heal else 1)
                    self.assertEqual(now[0],10 if natural_heal else 21)

    def test_timed_empty_bag_recovers_by_sitting_without_waiting_for_stock(self):
        from tempfile import TemporaryDirectory
        from pathlib import Path
        farmer, host, now = self.farmer()
        host.s.update(safety={'immediateDanger': False}, inventory={'items': []},
                      pending=dict(controllerActivity='Idle', controllerAction=None, MovePending=False,
                                   TransitionPending=False, PosturePending=False, EquipmentPending=False))
        host.s['player'].update(Hp=469, MaxHp=940, Sitting=False)
        farmer.profile.update(healingPotion=dict(itemId=143,restoreHp=200), restPotionCooldownSeconds=600,
                              restPotionMaxHealthPercent=50, minPullHealthPercent=85)
        farmer.health_limits=lambda:dict(start=471,reserve=470,resume=940)
        farmer.safe_rest_site=lambda snapshot:True
        farmer.action.side_effect=lambda *args,**kwargs:host.s['player'].update(Sitting=True)
        def wait(seconds):
            now[0]+=seconds
            if host.s['player']['Sitting']:
                host.s['player']['Hp']+=37
        host.cancelled.wait=wait
        with TemporaryDirectory() as directory:
            farmer.potion_intent_path = Path(directory)/'receipt.json'
            farmer.state = lambda **kw:host.s
            self.assertEqual(farmer.recover(host.s,for_pull=True)['player']['Hp'],802)
            self.assertFalse(farmer.potion_intent_path.exists())
            farmer.action.assert_called_once_with('sit',mapId=50)
            self.assertEqual(now[0],9)

    def test_safe_full_recovery_only_uses_last_dose_at_or_below_half_then_sits(self):
        from pathlib import Path
        from tempfile import TemporaryDirectory
        for hp, doses in ((437, 1), (470, 1), (471, 0), (490, 0)):
            with self.subTest(hp=hp), TemporaryDirectory() as directory:
                farmer, host, now = self.farmer()
                farmer.potion_intent_path = Path(directory) / 'potion.json'
                farmer.profile.update(healingPotion=dict(itemId=143, restoreHp=200),
                                      restPotionCooldownSeconds=600, restPotionMaxHealthPercent=50)
                farmer.health_limits = lambda: dict(start=471, reserve=470, resume=940)
                host.s.update(safety={'immediateDanger': False},
                              inventory={'items': [dict(id=143, Amount=1, key='last')]},
                              pending=dict(controllerActivity='Idle', controllerAction=None, MovePending=False,
                                           TransitionPending=False, PosturePending=False, EquipmentPending=False))
                player = host.s['player']
                player.update(Hp=hp, MaxHp=940, Sitting=False)
                def use(command):
                    self.assertEqual(command, dict(op='use-heal', mapId=50, key='last'))
                    host.s['inventory']['items'].pop()
                    player['Hp'] += 200
                    return dict(status='confirmed')
                def tick(seconds):
                    self.assertTrue(player['Sitting'])
                    now[0] += seconds
                    player['Hp'] = min(940, player['Hp'] + 37)
                host.request = Mock(side_effect=use)
                host.diagnostic = Mock()
                host.cancelled.wait = tick
                farmer.safe_rest_site = lambda s: True
                farmer.state = lambda **kw: host.s
                farmer.action.side_effect = lambda *args, **kwargs: player.update(Sitting=True)
                self.assertEqual(farmer.recover(host.s, full=True)['player']['Hp'], 940)
                farmer.action.assert_called_once_with('sit', mapId=50)
                self.assertEqual(host.request.call_count, doses)
                self.assertEqual(len(host.s['inventory']['items']), 1 - doses)

    def test_no_potion_hunt_waits_for_a_safe_seat_with_potions_in_bag(self):
        farmer,host,now = self.farmer()
        host.s.update(map=1178,safety={'immediateDanger':False},nearby={'npcs':[]})
        host.s['player'].update(X=31,Y=9,Hp=741,MaxHp=920,Sitting=False)
        host.s['inventory']['items']=[dict(id=143,Amount=12,key='test')]
        farmer.profile.update(mapId=1178,minPullHealthPercent=85,postKillRestSeconds=20,
                              combatPosition=dict(x=31,y=9))
        farmer.last_kill_at=(1178,0)
        farmer.safe_rest_site=lambda snapshot:now[0]>=15
        farmer.action.side_effect=lambda *args,**kwargs:host.s['player'].update(Sitting=True)
        def wait(seconds):
            now[0]+=seconds
            if now[0]==24 and host.s['player']['Sitting']:
                host.s['player']['Hp']=813
        host.cancelled.wait=wait
        with patch('playthrough.automation.farming.potions.restore') as restore, patch(
                'playthrough.automation.routing.costs.CostModel') as model, patch(
                'playthrough.automation.farming.areas.CostModel',model):
            model.return_value.metadata.return_value=(None,None,Mock(trap_tiles=frozenset()),None)
            self.assertEqual(farmer.recover(host.s,for_pull=True)['player']['Hp'],813)
            farmer.action.assert_called_once_with('sit',mapId=1178)
            restore.assert_not_called()

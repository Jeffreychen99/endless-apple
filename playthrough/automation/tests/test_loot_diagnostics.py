"""Post-kill explanations preserve the existing pickup policy."""
import unittest
from playthrough.automation.tests.test_farm import f, Host, profile
from playthrough.automation.farming.loot import KillLoot, record_loot
from playthrough.automation.farming.outcomes import RecoveryNeeded

class LootDiagnosticsTests(unittest.TestCase):
    def farmer(self):
        host=Host(result='confirmed')
        host.s['inventory']['items']=[{'id':618,'Amount':92}]
        host.s['nearby']['items']=[dict(Id=7,ItemId=618,X=2,Y=3,Amount=1)]
        return f.Farmer(host,profile(),60),host

    def test_material_cap_is_visible_without_dispatching_a_pickup(self):
        farmer,host=self.farmer();farmer.profile['lootTargets']=[{'id':618,'totalInBag':92}]
        farmer.loot()
        self.assertEqual(farmer.summary()['lootDecision']['reasonCode'],'goal-met')
        self.assertEqual(farmer.loot_decision['skips'],[{'reasonCode':'goal-met','count':1}])
        self.assertFalse(any(c['op']=='pickup' for c in host.sent))

    def test_capacity_danger_and_unknown_ground_remain_distinct(self):
        for reason in ('bag-space','ground-unverified'):
            with self.subTest(reason=reason):
                farmer,host=self.farmer()
                if reason=='bag-space':host.s['inventory']['Weight']=99
                elif reason=='nearby-danger':
                    host.s['nearby']['npcs']=[dict(Id=2,aggressive=True,dead=False)]
                    host.s['nearby']['items'][0]['X']=4
                else:host.s['issues']={'GroundItemIssue':'Unsupported snapshot'}
                farmer.loot()
                self.assertEqual(farmer.loot_decision['reasonCode'],reason)
                self.assertFalse(any(c['op']=='pickup' for c in host.sent))

    def test_preexisting_drop_is_explained_without_claiming_ownership(self):
        farmer,host=self.farmer()
        farmer.loot(KillLoot.from_fight(host.s,(2,2)))
        self.assertEqual(farmer.loot_decision['reasonCode'],'outside-kill-scope')
        self.assertFalse(any(c['op']=='pickup' for c in host.sent))

    def test_repeated_explanation_does_not_publish_again(self):
        farmer,host=self.farmer();published=[]
        farmer.observer=lambda *a:published.append(a)
        record_loot(farmer,'goal-met');before=len(published)
        record_loot(farmer,'goal-met')
        self.assertEqual(len(published),before)

    def test_currency_is_collected_with_near_full_or_full_bag(self):
        for weight in (96, 100):
            with self.subTest(weight=weight):
                farmer,host=self.farmer()
                host.s['inventory']['Weight']=weight
                host.s['nearby']['items']=[dict(Id=8,ItemId=1,X=2,Y=3,Amount=120)]
                scope=KillLoot(host.s['map'],frozenset(),(2,3))
                farmer.loot(scope)
                self.assertEqual(farmer.pickups,1)
                self.assertEqual([c['target'] for c in host.sent if c['op']=='pickup'],[8])

    def test_near_full_bag_filters_ordinary_items_but_keeps_gold(self):
        farmer,host=self.farmer()
        host.s['inventory']['Weight']=99
        host.s['nearby']['items'] += [dict(Id=8,ItemId=1,X=2,Y=3,Amount=120)]
        farmer.loot(KillLoot(host.s['map'],frozenset(),(2,3)))
        self.assertEqual([c['target'] for c in host.sent if c['op']=='pickup'],[8])

    def test_currency_does_not_bypass_scope_danger_or_uncertainty(self):
        for guard in ('scope','uncertain'):
            with self.subTest(guard=guard):
                farmer,host=self.farmer()
                host.s['inventory']['Weight']=100
                gold=dict(Id=8,ItemId=1,X=2,Y=3,Amount=120)
                host.s['nearby']['items']=[gold]
                scope=KillLoot(host.s['map'],frozenset(),(2,3))
                if guard=='scope':scope=KillLoot.from_fight(host.s,(2,3))
                elif guard=='danger':host.s['nearby']['npcs']=[dict(Id=2,aggressive=True,dead=False)]
                else:farmer.uncertain_pickups.add(farmer.drop_identity(gold))
                farmer.loot(scope)
                self.assertFalse(any(c['op']=='pickup' for c in host.sent))

    def test_adjacent_drop_is_collected_despite_nearby_enemy(self):
        farmer,host=self.farmer()
        host.s['nearby']['npcs']=[dict(Id=2,aggressive=True,dead=False)]
        farmer.loot(KillLoot(host.s['map'],frozenset(),(2,3)))
        self.assertEqual(farmer.pickups,1)
        self.assertFalse(any(c['op']=='walk' for c in host.sent))

    def test_retreat_does_not_forget_own_drop_on_next_kill(self):
        farmer,host=self.farmer()
        host.s['nearby']['items'][0]['X']=4
        host.s['nearby']['npcs']=[dict(Id=2,aggressive=True,dead=False)]
        host.s['player']['Hp']=farmer.health_limits()['reserve']-1
        with self.assertRaises(RecoveryNeeded):
            farmer.loot(KillLoot(host.s['map'],frozenset(),(4,3)))
        self.assertEqual(farmer.pickups,0)
        next_scope=KillLoot.from_fight(host.s,(2,2))
        host.s['nearby']['npcs']=[]
        host.s['player']['Hp']=100
        host.s['player']['X']=4
        farmer.loot(next_scope)
        self.assertEqual(farmer.pickups,1)

    def test_farmer_approaches_own_drop_at_reserve_despite_nearby_enemy(self):
        farmer,host=self.farmer()
        host.s['nearby']['items'][0]['X']=4
        host.s['nearby']['npcs']=[dict(Id=2,aggressive=True,dead=False)]
        host.s['player']['Hp']=farmer.health_limits()['reserve']
        def arrive(point, **kwargs):
            host.s['player'].update(X=point['x'],Y=point['y'])
            return farmer.state()
        farmer.walk=arrive
        farmer.loot(KillLoot(host.s['map'],frozenset(),(4,3)))
        self.assertEqual(farmer.pickups,1)


    def test_adjacent_drop_waits_when_hp_is_below_reserve(self):
        farmer, host = self.farmer()
        host.s["player"]["Hp"] = farmer.health_limits()["reserve"] - 1
        scope = KillLoot(host.s["map"], frozenset(), (2, 3))
        with self.assertRaises(RecoveryNeeded) as recovery:
            farmer.loot(scope)
        self.assertEqual(recovery.exception.reason, "health-low")
        self.assertIn((host.s["map"], (7, 2, 3)), farmer.deferred_loot)
        self.assertFalse(any(command["op"] == "pickup" for command in host.sent))

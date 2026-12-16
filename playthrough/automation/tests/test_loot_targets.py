import copy
import unittest
from playthrough.automation.tests.test_farm import f, Host, profile
from playthrough.automation.farming.loot import wanted_drop

class LootTargetTests(unittest.TestCase):
    def make_farmer(self, count=59):
        host=Host(result='confirmed')
        host.s['inventory']['items']=[{'id':690,'Amount':count}]
        host.s['nearby']['items']=[dict(Id=10,ItemId=360,X=2,Y=3,Amount=1),dict(Id=11,ItemId=690,X=2,Y=3,Amount=1)]
        p=profile();p['lootTargets']=[{'id':690,'totalInBag':80}]
        return f.Farmer(host,p,60),host

    def test_only_requested_material_is_dispatched(self):
        farmer,host=self.make_farmer();farmer.loot()
        self.assertEqual([c['target'] for c in host.sent if c['op']=='pickup'],[11])

    def test_met_total_and_empty_policy_never_walk_or_pick_up(self):
        for count,targets in [(80,[{'id':690,'totalInBag':80}]),(90,[{'id':690,'totalInBag':80}]),(0,[])]:
            farmer,host=self.make_farmer(count);farmer.profile['lootTargets']=targets
            farmer.walk=lambda *a,**kw:self.fail('unwanted drop must not cause walking')
            farmer.loot();self.assertFalse(any(c['op']=='pickup' for c in host.sent))

    def test_unknown_inventory_and_item_identity_skip_pickups(self):
        farmer,host=self.make_farmer()
        for bag in [{'unsupported':True},{'items':[{'id':690,'Amount':None}]},{}]:
            self.assertFalse(wanted_drop(farmer.profile,{'inventory':bag},{'ItemId':690}))
        self.assertFalse(wanted_drop(farmer.profile,host.s,{'Id':690}))

    def test_split_stacks_sum_and_no_policy_preserves_behavior(self):
        farmer,host=self.make_farmer()
        host.s['inventory']['items']=[{'id':690,'Amount':40},{'id':690,'Amount':40}]
        self.assertFalse(wanted_drop(farmer.profile,host.s,{'ItemId':690}))
        self.assertTrue(wanted_drop({}, {}, {}))

    def test_arrival_inventory_is_rechecked_before_dispatch(self):
        farmer,host=self.make_farmer()
        host.s['nearby']['items']=[dict(Id=11,ItemId=690,X=4,Y=3,Amount=1)]
        def walk(*a,**kw):
            host.s['inventory']['items']=[{'id':690,'Amount':80}]
            return host.s
        farmer.walk=walk;farmer.loot()
        self.assertFalse(any(c['op']=='pickup' for c in host.sent))

    def test_confirmed_pickups_recheck_total_and_allow_whole_final_stack(self):
        farmer,host=self.make_farmer(79)
        drops=[dict(Id=11,ItemId=690,X=2,Y=3,Amount=3),dict(Id=12,ItemId=690,X=2,Y=3,Amount=1)]
        host.s['nearby']['items']=drops
        sent=[]
        def action(op,statuses,**kw):
            sent.append(kw['target'])
            host.s['inventory']['items']=[{'id':690,'Amount':82}]
            host.s['nearby']['items']=[drops[1]]
            return {'status':'confirmed'}
        farmer.action=action;farmer.loot();self.assertEqual(sent,[11])

    def test_invalid_policies_fail_preflight(self):
        for targets in [None,{},[{'id':True,'totalInBag':80}],[{'id':690,'totalInBag':0}], [{'id':690,'totalInBag':80}]*2,[{'id':690,'totalInBag':1.5}]]:
            p=profile();p['lootTargets']=targets
            with self.assertRaises(f.Error):f.validate(p)
        for targets in [[],[{'id':690,'totalInBag':80}]]:
            p=profile();p['lootTargets']=targets;f.validate(p)

if __name__=='__main__':unittest.main()

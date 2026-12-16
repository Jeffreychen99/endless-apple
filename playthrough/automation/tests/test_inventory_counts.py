import unittest
from playthrough.automation.common.inventory import inventory_counts

class InventoryCountsTests(unittest.TestCase):
    def test_complete_empty_inventory_is_known_and_split_stacks_are_summed(self):
        self.assertEqual(inventory_counts({'inventory':{'items':[]}}),{})
        self.assertEqual(inventory_counts({'inventory':{'items':[{'id':5,'Amount':2},{'id':5,'Amount':3}]}}),{5:5})

    def test_malformed_or_partial_inventory_is_unknown(self):
        for bag in (None,{}, {'items':[],'unsupported':True},{'items':[None]},
                    {'items':[{'id':True,'Amount':3}]},{'items':[{'id':1,'Amount':False}]},
                    {'items':[{'id':1,'Amount':-1}]},{'items':[{'id':0,'Amount':2}]}):
            self.assertIsNone(inventory_counts({'inventory':bag}))

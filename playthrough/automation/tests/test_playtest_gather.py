from pathlib import Path
import threading
import unittest

from playthrough.automation.routing import router as r


def state(amount):
    return {'map':56, 'player':{'X':4,'Y':3,'Hp':340,'Sitting':False},
            'equipment':[{'slot':'Weapon','id':1065}],
            'inventory':{'Weight':10,'Capacity':100,'items':[{'id':498,'Amount':amount}]}}


class Fake(r.Host):
    def __init__(self, amounts, gather='confirmed', resource=3):
        self.states = iter(map(state, amounts))
        self.cancelled = threading.Event()
        self.sent = []
        self.gather = gather
        self.resource = resource

    def state(self, expected):
        return next(self.states)

    def request(self, command, timeout=150):
        self.sent.append(command)
        if command['op'] == 'observe':
            return {'changes':[{'Id':4,'X':4,'Y':4,'amount':self.resource}]}
        return {'status':self.gather if command['op']=='gather' else 'sent'}


def config():
    return {'mapId':56,'item':498,'tool':1065,'target':6,
            'nodes':[{'id':4,'x':4,'y':3,'direction':0}]}


class Tests(unittest.TestCase):
    def test_foraging_uses_collect_without_tool_or_swing(self):
        class Hand(Fake):
            def request(self, command, timeout=150):
                self.sent.append(command)
                if command['op']=='observe':
                    return {'changes':[{'Id':4,'X':4,'Y':4,'Type':1,'amount':1}]}
                return {'status':self.gather if command['op']=='collect' else 'sent'}
        command=dict(config(),op='forage');del command['tool']
        host=Hand([4,5,6]);host.farm(command)
        self.assertEqual([c['target'] for c in host.sent if c['op']=='collect'],[4,4])
        self.assertFalse(any(c['op'] in ('equip','face','gather') for c in host.sent))
        host=Hand([4],gather='unconfirmed')
        with self.assertRaises(r.RouteError):host.farm(command)
        self.assertEqual(sum(c['op']=='collect' for c in host.sent),1)

    def test_foraging_rejects_non_hand_resource(self):
        host=Fake([4]);command=dict(config(),op='forage');del command['tool']
        with self.assertRaisesRegex(r.RouteError,'hand-collection'):host.farm(command)
        self.assertFalse(any(c['op']=='collect' for c in host.sent))

    def test_unreachable_tree_tries_another_confirmed_node(self):
        class TwoTrees(Fake):
            def __init__(self):
                at_east = state(4)
                at_east['player'] = dict(at_east['player'], X=24, Y=29)
                at_west = state(4)
                at_west['player'] = dict(at_west['player'], X=3, Y=11)
                with_one = state(5)
                with_one['player'] = dict(with_one['player'], X=3, Y=11)
                with_two = state(6)
                with_two['player'] = dict(with_two['player'], X=3, Y=11)
                self.states = iter([at_east, at_east, at_west, with_one, with_two])
                self.cancelled = threading.Event()
                self.sent = []
                self.walks = 0

            def request(self, command, timeout=150):
                self.sent.append(command)
                if command['op'] == 'observe':
                    return {'changes':[{'Id':6,'X':11,'Y':31,'amount':1},
                                       {'Id':5,'X':3,'Y':12,'amount':1}]}
                if command['op'] == 'walk':
                    self.walks += 1
                    return {'status':'blocked','detail':'No supported route.'} if self.walks == 1 else {'status':'arrived'}
                return {'status':'confirmed' if command['op'] == 'gather' else 'sent'}

        host = TwoTrees()
        recipe = config()
        recipe['nodes'] = [{'id':6,'x':11,'y':30,'direction':0},
                           {'id':5,'x':3,'y':11,'direction':0}]
        host.farm(recipe)
        self.assertEqual(host.walks, 2)
        self.assertEqual(sum(c['op'] == 'gather' for c in host.sent), 2)

    def test_stops_exactly_at_target(self):
        host = Fake([4,5,6])
        host.farm(config())
        self.assertEqual(sum(c['op']=='gather' for c in host.sent),2)

    def test_existing_target_performs_no_actions(self):
        host = Fake([6])
        host.farm(config())
        self.assertEqual(host.sent,[])

    def test_confirmation_without_inventory_gain_stops(self):
        host = Fake([4,4])
        with self.assertRaisesRegex(r.RouteError,'did not increase'):
            host.farm(config())
        self.assertEqual(sum(c['op']=='gather' for c in host.sent),1)

    def test_unconfirmed_action_never_replayed(self):
        host = Fake([4], gather='unconfirmed')
        with self.assertRaises(r.RouteError): host.farm(config())
        self.assertEqual(sum(c['op']=='gather' for c in host.sent),1)

    def test_unknown_availability_never_swings(self):
        host = Fake([4], resource=None)
        with self.assertRaisesRegex(r.RouteError,'unknown'): host.farm(config())
        self.assertFalse(any(c['op']=='gather' for c in host.sent))

    def test_cancelled_farm_never_swings(self):
        host = Fake([4])
        host.cancelled.set()
        with self.assertRaises(r.RouteError): host.farm(config())
        self.assertEqual(host.sent,[])

if __name__ == '__main__': unittest.main()

"""Terrain sharing preserves directed collision and portal endpoints."""
import unittest
from unittest.mock import patch
from playthrough.automation.routing import costs
from playthrough.automation.routing.topology import Metadata, Portal

class TerrainFieldTests(unittest.TestCase):
    def setUp(self):
        costs.distance.cache_clear()
        costs.distances_from.cache_clear()

    def test_multiple_exits_share_one_flood_and_portals_do_not_bridge(self):
        portal=Portal(1,0,0,0,0,2,0,0,0)
        terrain=Metadata(4,1,{},[portal],False)
        with patch.object(costs,'load_metadata',return_value=(terrain,'revision')) as load:
            self.assertEqual(costs.distance('map',1,1,(0,0),(1,0)),(1,True))
            self.assertIsNone(costs.distance('map',1,1,(0,0),(3,0)))
            self.assertEqual(load.call_count,1)
            self.assertEqual(costs.distance('map',1,1,(1,0),(3,0)),(2,True))

    def test_one_way_collision_and_map_revision_are_preserved(self):
        terrain=Metadata(1,3,{(0,1):2},[],False)
        with patch.object(costs,'load_metadata',return_value=(terrain,'revision')) as load:
            self.assertEqual(costs.distance('map',1,1,(0,0),(0,1)),(1,True))
            self.assertIsNone(costs.distance('map',1,1,(0,0),(0,2)))
            costs.distance('map',2,1,(0,0),(0,1))
            self.assertEqual(load.call_count,2)

    def test_unreachable_shortest_exit_finds_valid_alternative_before_optimization(self):
        import math
        link=lambda a,b,x:dict(op='walk',mapId=a,arrivalMap=b,x=x,y=0)
        direct=link(1,3,99);first=link(1,2,2);last=link(2,3,2)
        class Model:
            def journey(self,steps,origin):
                score=math.inf if direct in steps else sum(s['x'] for s in steps)
                return dict(scoreSeconds=score,estimatedFeesEons=0,arrival=(0,0))
        model=Model()
        with patch.object(costs.time,'monotonic',side_effect=[0,3]):
            self.assertEqual(costs.fastest_journey(1,3,[direct,first,last],[],model=model),[first,last])
        self.assertTrue(model.search_limited)

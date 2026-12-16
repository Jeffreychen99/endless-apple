"""Disconnected sections must not become plausible travel edges."""
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
from playthrough.automation.routing.costs import CostModel,fastest_journey
from playthrough.automation.routing.errors import NoKnownRoute
from playthrough.automation.tests.test_topology import fixture

class DisconnectedTravelTests(unittest.TestCase):
    def test_isolated_exit_has_infinite_cost_not_manhattan_estimate(self):
        with tempfile.TemporaryDirectory() as directory:
            root=Path(directory);maps=root/'.local/official-0459/data/maps';maps.mkdir(parents=True)
            (maps/'00001.emf').write_bytes(fixture(tiles=[(5,y,8) for y in range(20)]))
            (maps/'00002.emf').write_bytes(fixture())
            model=CostModel(root)
            op=dict(op='walk',mapId=1,arrivalMap=2,x=8,y=4)
            self.assertEqual(model.step(op,(2,4))[0],float('inf'))

    def test_published_self_warp_cost_uses_landing_side_of_barrier(self):
        with tempfile.TemporaryDirectory() as directory:
            root=Path(directory);maps=root/'.local/official-0459/data/maps';maps.mkdir(parents=True)
            (maps/'00001.emf').write_bytes(fixture(
                portals=[dict(x=4,y=5,destination=1,arrival_x=6,arrival_y=5)],
                tiles=[(5,y,8) for y in range(20)]))
            model=CostModel(root)
            crossing=dict(op='walk',mapId=1,arrivalMap=1,x=4,y=5,expectTransition=True)
            self.assertEqual(model.arrival(crossing),(6,5))
            after=dict(op='walk',mapId=1,arrivalMap=1,x=8,y=5)
            self.assertLess(model.journey([crossing,after],(3,5))['scoreSeconds'],float('inf'))
            self.assertEqual(model.arrival(dict(crossing,expectTransition=False)),(4,5))

    def test_cost_budget_cannot_hide_an_existing_route(self):
        # Deliberately disable the topological seed to exercise the cost search.
        links=[dict(op='walk',mapId=i,arrivalMap=i+1,x=1,y=1) for i in range(1,301)]
        class Model:
            def journey(self,steps,origin):return dict(scoreSeconds=1,estimatedFeesEons=0,arrival=None)
        with patch('playthrough.automation.routing.planning.plan_journey',side_effect=NoKnownRoute('No seed')):
            self.assertEqual(len(fastest_journey(1,301,links,[],model=Model())),300)

    def test_large_disconnected_region_cannot_become_a_bounded_estimate(self):
        from playthrough.automation.routing.costs import distance
        from playthrough.automation.routing.topology import Metadata
        metadata=Metadata(80,80,{(40,y):8 for y in range(80)},[],False)
        with patch('playthrough.automation.routing.costs.load_metadata',return_value=(metadata,'fixture')):
            self.assertIsNone(distance('large-disconnected-fixture',0,0,(5,40),(60,40)))

"""Whole validated itineraries compose with map links without guessing ship exits."""
from pathlib import Path
import unittest
import json


from playthrough.automation.routing import router


def walk(source,target):return dict(op='walk',mapId=source,x=1,y=2,arrivalMap=target)


class CompositionTests(unittest.TestCase):
    def test_chain_preserves_ferry_and_arrival_clearance(self):
        boarding=[walk(19,19),dict(op='ferry',mapId=19,npc=33,name='Josand Port',arrivalMap=101),walk(101,287),walk(287,391)]
        ocean=[walk(391,392),walk(392,392)]
        result=router.plan_journey(14,392,[walk(14,15),walk(15,19)],[dict(startMap=19,destinationMap=391,steps=boarding),dict(startMap=391,destinationMap=392,steps=ocean)])
        self.assertEqual(result,[walk(14,15),walk(15,19),*boarding,*ocean])
        router.validate(result)

    def test_cannot_enter_middle_of_destination_dependent_ferry(self):
        itinerary=dict(startMap=19,destinationMap=391,steps=[dict(op='ferry',mapId=19,npc=33,name='Josand Port',arrivalMap=101),walk(101,391)])
        with self.assertRaises(router.RouteError):router.plan_journey(101,391,[],[itinerary])

    def test_published_shadow_return_composes_with_atlantis_without_ship_shortcut(self):
        from playthrough.automation.routing.topology import transport_legs
        path=Path(__file__).resolve().parents[1]/'routing/routes/validated-map-links.json'
        catalog=json.loads(path.read_text())
        entries=catalog['itineraries']+transport_legs(catalog)
        result=router.plan_journey(360,391,catalog['links'],entries)
        returns=[s for s in result if s['op']=='ferry' and s['mapId']==360]
        self.assertEqual(len(returns),1)
        self.assertEqual(returns[0]['name'],'Aeven Port')
        self.assertTrue(returns[0]['requireFree'])
        ship_index=result.index(returns[0])
        self.assertEqual(result[ship_index+1]['mapId'],112)
        self.assertEqual(result[ship_index+1]['arrivalMap'],19)
        self.assertEqual(result[-1]['arrivalMap'],391)
        # A newly published service must not make a destination-dependent ship
        # an ordinary starting point or allow departure via an unrelated exit.
        with self.assertRaises(router.NoKnownRoute):
            router.plan_journey(112,391,catalog['links'],entries)

    def test_cycles_are_bounded_and_unknown_routes_stay_unknown(self):
        with self.assertRaises(router.RouteError):router.plan_journey(14,392,[walk(14,15),walk(15,14)],[])

    def test_long_journey_is_not_rejected_by_a_fixed_action_ceiling(self):
        entries=[dict(startMap=i,destinationMap=i+1,steps=[walk(i,i+1)]) for i in range(1,301)]
        result=router.plan_journey(1,301,[],entries)
        self.assertEqual(len(result),300)
        router.validate(result)

    def test_prefers_fewer_actions_when_two_compositions_exist(self):
        entries=[dict(startMap=1,destinationMap=3,steps=[walk(1,2),walk(2,3)])]
        self.assertEqual(router.plan_journey(1,4,[walk(1,3),walk(3,4)],entries),[walk(1,3),walk(3,4)])

    def test_long_composition_preserves_arrival_clearances_and_can_execute(self):
        entries=[dict(startMap=i,destinationMap=i+1,steps=[walk(i,i),walk(i,i+1)]) for i in range(1,14)]
        result=router.plan_journey(1,14,[],entries)
        self.assertEqual(len(result),26)
        router.validate(result)
        from playthrough.automation.routing.costs import fastest_journey
        class Model:
            def journey(self,steps,origin):
                return dict(scoreSeconds=len(steps),estimatedFeesEons=0,arrival=None)
        self.assertEqual(fastest_journey(1,14,[],entries,model=Model()),result)

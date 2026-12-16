"""Shared location policy: local work, costed exploration, no fake availability."""
import unittest
from types import SimpleNamespace
from playthrough.automation.farming.hunt_manager import HuntManager
from unittest.mock import patch
from playthrough.automation.common.locations import LocationSelector
from playthrough.automation.gathering import resource_profiles
from playthrough.automation.gathering.locations import GatherLocations
from playthrough.automation.farming import profiles
from playthrough.automation.tests import test_farm


class LocationTests(unittest.TestCase):
    def setUp(self):
        self.now=0
        self.selector=LocationSelector(lambda:self.now)

    def choose(self,current=1,candidates=(1,2),cost=20):
        return self.selector.choose(current,candidates,lambda a,b:cost)

    def test_wait_must_pay_for_round_trip_and_work_resets_wait(self):
        self.assertIsNone(self.choose())
        self.now=19;self.assertIsNone(self.choose())
        self.selector.working(1)
        self.now=20;self.assertIsNone(self.choose())
        self.now=40;self.assertEqual(self.choose(),2)

    def test_recent_empty_destination_needs_longer_wait(self):
        self.choose();self.now=20;self.assertEqual(self.choose(),2)
        self.assertIsNone(self.choose(2,(1,2)))
        self.now=40;self.assertIsNone(self.choose(2,(1,2)))
        self.now=60;self.assertEqual(self.choose(2,(1,2)),1)

    def test_failed_visit_cost_must_be_paid_before_revisiting(self):
        self.selector.arrived()
        self.choose()
        self.now=100
        self.assertEqual(self.choose(),2)
        self.selector.arrived()
        self.assertIsNone(self.choose(2))
        self.now=140
        self.assertIsNone(self.choose(2))  # Cheap travel alone is not enough.
        self.now=240
        self.assertEqual(self.choose(2),1)
        self.selector.working(1)
        self.assertNotIn(1,self.selector.unproductive_seconds)

    def test_nearest_eligible_destination_wins_and_unknown_route_never_wins(self):
        cost=lambda a,b:{2:None,3:40,4:20}[b]
        self.selector.choose(1,[2,3,4],cost)
        self.now=50
        self.assertEqual(self.selector.choose(1,[2,3,4],cost),4)

    def test_gather_start_ranks_travel_from_player_not_preferred_area(self):
        job=SimpleNamespace(profile=dict(mapId=56,returnStrategy='router'),runtime=SimpleNamespace(selector=None),
                            clock=lambda:0,args=SimpleNamespace(),map_id=56,report=lambda **kw:None)
        areas=GatherLocations(job)
        areas.profiles=[dict(mapId=m) for m in (56,55,57)]
        chosen=[];areas.adopt=lambda area:chosen.append(area['mapId'])
        def route(source,target,**kw):
            self.assertEqual(source,13)
            self.assertEqual(kw['origin'],(24,39))
            kw['report'](dict(expectedSeconds={56:80,55:35,57:20}[target],estimatedFeesEons=0))
        with patch.object(resource_profiles,'verify_map'),patch('playthrough.automation.gathering.locations.router.destination_route',side_effect=route):
            areas.start_nearest(dict(map=13,player=dict(X=24,Y=39)))
        self.assertEqual(chosen,[57])

    def test_gather_start_keeps_current_area_without_route_search(self):
        job=SimpleNamespace(profile=dict(mapId=56,returnStrategy='router'),runtime=SimpleNamespace(selector=None),
                            clock=lambda:0,args=SimpleNamespace(),map_id=56)
        areas=GatherLocations(job);areas.profiles=[dict(mapId=56),dict(mapId=55)]
        chosen=[];areas.adopt=lambda area:chosen.append(area['mapId'])
        with patch.object(resource_profiles,'verify_map'),patch('playthrough.automation.gathering.locations.router.destination_route') as route:
            areas.start_nearest(dict(map=55,player=dict(X=24,Y=39)))
        self.assertEqual(chosen,[55]);route.assert_not_called()

    def test_gather_start_excludes_paid_unavailable_and_experimental_areas(self):
        job=SimpleNamespace(profile=dict(mapId=56,returnStrategy='router'),runtime=SimpleNamespace(selector=None),
                            clock=lambda:0,args=SimpleNamespace(),map_id=56,report=lambda **kw:None)
        areas=GatherLocations(job)
        areas.profiles=[dict(mapId=56),dict(mapId=55),dict(mapId=57),dict(mapId=58,validationStatus='offline-only')]
        chosen=[];areas.adopt=lambda area:chosen.append(area['mapId'])
        def route(source,target,**kw):
            self.assertNotEqual(target,58)
            if target==55:raise resource_profiles.router.RouteError('unavailable')
            kw['report'](dict(expectedSeconds=20 if target==57 else 80,estimatedFeesEons=5 if target==57 else 0))
        with patch.object(resource_profiles,'verify_map'),patch('playthrough.automation.gathering.locations.router.destination_route',side_effect=route):
            areas.start_nearest(dict(map=13,player=dict(X=24,Y=39)))
        self.assertEqual(chosen,[])

    def test_single_location_keeps_waiting_without_ceiling(self):
        for now in (0,10,1000000000):
            self.now=now;self.assertIsNone(self.choose(1,[1]))

    def test_paid_or_unavailable_round_trip_is_not_an_idle_detour(self):
        def paid(a,b,**kw):kw['report'](dict(expectedSeconds=10,estimatedFeesEons=5))
        with patch('playthrough.automation.common.locations.router.destination_route',side_effect=paid):
            self.assertIsNone(self.selector.round_trip(1,2))

    def test_every_gather_has_map_verified_locations_and_shared_output(self):
        for profile in resource_profiles.catalog(resource_profiles.DEFAULT_CATALOG):
            if profile.get('validationStatus')=='blocked':
                with self.assertRaises(resource_profiles.router.RouteError):
                    resource_profiles.ensure_runnable(profile)
                continue
            self.assertTrue(resource_profiles.locations(profile))
            resource_profiles.verify_map(profile)
            for area in resource_profiles.locations(profile):
                self.assertEqual(area['itemId'],profile['itemId'])
                self.assertEqual(area['toolItemId'],profile['toolItemId'])
        pearl=resource_profiles.select(resource_profiles.catalog(resource_profiles.DEFAULT_CATALOG),'pearls')
        self.assertEqual({p['mapId'] for p in resource_profiles.locations(pearl)},{392,409})

    def test_location_cannot_change_output_or_tool(self):
        p=dict(resource_profiles.DEFAULT_RESOURCE,locations=[dict(mapId=368,itemId=676)])
        with self.assertRaises(resource_profiles.router.RouteError):resource_profiles.validate(p)

    def test_hunt_alternates_need_independent_validation_and_same_target(self):
        root=test_farm.profile();other=dict(root,mapId=51)
        with patch.object(profiles,'maps_match'):
            prepared=profiles.prepare_profile(dict(root,locations=[other]))
            self.assertEqual(prepared['locations'][0]['mapId'],51)
            with self.assertRaisesRegex(profiles.Error,'primary monsters'):
                profiles.prepare_profile(dict(root,locations=[dict(other,monsterDefinitionId=99)]))
            with self.assertRaises(profiles.Error):
                profiles.prepare_profile(dict(root,locations=[dict(other,status='invalid')]))

    def test_hunt_selector_preserves_target_and_uses_shared_travel_budget(self):
        home=test_farm.profile();other=dict(home,mapId=51)
        manager=object.__new__(HuntManager)
        manager.location_selector=self.selector
        manager.lock_to(dict(home,locations=[other]))
        self.assertEqual([p['mapId'] for p in manager.profiles],[50,51])
        manager.location_selector.round_trip=lambda a,b:20
        farmer=SimpleNamespace(profile=home,primary_monsters={12})
        with patch('playthrough.automation.farming.hunt_manager.maps_match'):
            self.assertIsNone(manager.consider_locations(farmer,test_farm.state()))
            self.now=21
            destination=manager.consider_locations(farmer,test_farm.state())
        self.assertEqual(destination['mapId'],51)
        self.assertEqual(destination['monsterDefinitionId'],12)

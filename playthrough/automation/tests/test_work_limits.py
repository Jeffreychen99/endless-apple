"""Valid long-running work must not hit legacy demonstration-size ceilings."""
import importlib
import threading
import unittest
from unittest.mock import Mock
from playthrough.automation.routing.jobs import validate_job
from playthrough.automation.common.limits import valid_duration
from playthrough.automation.routing.errors import DerivedRouteBlocked,RouteError
from playthrough.automation.routing.travel import TravelMixin

class WorkLimitTests(unittest.TestCase):
    def test_large_quantity_and_multi_day_collection_limits_are_accepted(self):
        profiles=importlib.import_module('playthrough.automation.gathering.resource_profiles')
        profiles.validate_run_limits(10000,10080)
        profiles.validate_run_limits(0,0)
        for goal,minutes in ((-1,0),(True,0),(0,-1),(2147483648,0),(0,int(threading.TIMEOUT_MAX))):
            with self.assertRaises(ValueError):profiles.validate_run_limits(goal,minutes)
        self.assertTrue(valid_duration(10080,scale=60))
        self.assertFalse(valid_duration(False))

    def test_long_mixed_job_and_large_node_list_keep_full_validation(self):
        nodes=[dict(id=i,x=i,y=0,direction=0) for i in range(40)]
        farm=dict(op='farm',mapId=1,item=2,tool=3,target=1000,seconds=86400,nodes=nodes)
        steps=[dict(farm) for _ in range(150)]
        self.assertEqual(len(validate_job(dict(jobId='long',steps=steps))),150)
        nodes[-1]['direction']=4
        with self.assertRaises(RouteError):validate_job(dict(jobId='invalid',steps=steps))

    def test_more_than_six_distinct_refused_portals_can_replan(self):
        host=TravelMixin();host.report=Mock()
        steps=[dict(op='walk',mapId=1,arrivalMap=2,x=i,y=0) for i in range(9)]
        host.plan_destination=Mock(side_effect=[[s] for s in steps])
        host.route=Mock(side_effect=[DerivedRouteBlocked(s) for s in steps[:-1]]+[None])
        host.travel_to(1,2)
        self.assertEqual(host.route.call_count,9)
        self.assertEqual(len(host.route_exclusions),8)

    def test_repeated_rejected_portal_is_not_replayed_indefinitely(self):
        host=TravelMixin();host.report=Mock()
        step=dict(op='walk',mapId=1,arrivalMap=2,x=1,y=0)
        host.plan_destination=Mock(return_value=[step])
        host.route=Mock(side_effect=DerivedRouteBlocked(step))
        with self.assertRaisesRegex(RouteError,'repeated a rejected portal'):host.travel_to(1,2)
        self.assertEqual(host.route.call_count,1)

    def test_many_loot_goals_are_valid_and_duplicates_still_rejected(self):
        from playthrough.automation.tests.test_farm import f,profile
        p=profile();p['lootTargets']=[dict(id=i,totalInBag=1000) for i in range(1,101)]
        f.validate(p)
        p['lootTargets'].append(dict(id=1,totalInBag=2000))
        with self.assertRaises(f.Error):f.validate(p)

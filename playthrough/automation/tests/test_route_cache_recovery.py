import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import Mock,patch

from playthrough.automation.routing import cache,planning,costs
from playthrough.automation.routing.errors import NoKnownRoute


class RouteCacheRecoveryTests(unittest.TestCase):
    def test_stale_negative_route_rebuilds_once_without_relaxing_constraints(self):
        with tempfile.TemporaryDirectory() as folder:
            catalog=Path(folder)/'network.json'
            catalog.write_text(json.dumps(dict(version=1,links=[])))
            route=[dict(op='walk',mapId=15,x=73,y=57,arrivalMap=53)]
            excluded={(15,1,2,99)}
            context=dict(completedQuests=[],tickets={},requireSupplyAccess=True)
            model=Mock()
            verify=Mock()
            with patch.object(cache,'expanded_network',return_value=dict(links=[],itineraries=[])) as expand, \
                 patch.object(cache,'invalidate_planning') as invalidate, \
                 patch.object(costs,'CostModel',return_value=model) as models, \
                 patch.object(costs,'fastest_journey',side_effect=[NoKnownRoute('stale'),route]) as find:
                result=planning.destination_route(15,53,catalog,root=Path(folder),origin=(31,41),
                    context=context,excluded_portals=iter(excluded),verify=verify)
            self.assertEqual(result,route)
            invalidate.assert_called_once_with()
            self.assertEqual(expand.call_count,2)
            for call in expand.call_args_list:
                self.assertEqual(set(call.args[2]),excluded)
            for call in find.call_args_list:
                self.assertEqual(call.kwargs['origin'],(31,41))
            for call in models.call_args_list:
                self.assertEqual(call.kwargs['context'],context)
            verify.assert_called_once()

    def test_genuine_no_route_remains_an_error_after_one_rebuild(self):
        with tempfile.TemporaryDirectory() as folder:
            catalog=Path(folder)/'network.json'
            catalog.write_text(json.dumps(dict(version=1,links=[])))
            with patch.object(cache,'expanded_network',return_value=dict(links=[])), \
                 patch.object(cache,'invalidate_planning') as invalidate, \
                 patch.object(costs,'fastest_journey',side_effect=NoKnownRoute('unavailable')) as find, \
                 self.assertRaises(NoKnownRoute):
                planning.destination_route(15,53,catalog,root=Path(folder))
            self.assertEqual(find.call_count,2)
            invalidate.assert_called_once_with()

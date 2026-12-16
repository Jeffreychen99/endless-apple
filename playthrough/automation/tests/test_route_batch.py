"""Batch route preparation shares work without trusting changed map files."""
import json
from pathlib import Path
import tempfile
from unittest.mock import patch
import unittest
from playthrough.automation.routing.planning import RouteBatch
from playthrough.automation.routing.errors import RouteError

class RouteBatchTests(unittest.TestCase):
    def test_topology_expands_once_but_each_journey_rechecks_effective_maps(self):
        with tempfile.TemporaryDirectory() as directory:
            root=Path(directory);path=root/'playthrough/automation/routing/routes/validated-map-links.json'
            path.parent.mkdir(parents=True);path.write_text(json.dumps({'version':1,'links':[],'itineraries':[]}))
            expanded={'links':[],'itineraries':[]}
            steps=[{'op':'walk','mapId':1,'arrivalMap':2,'x':0,'y':0}]
            with patch('playthrough.automation.routing.topology.expand_network',return_value=expanded) as expand, \
                 patch('playthrough.automation.routing.costs.fastest_journey',return_value=steps), \
                 patch('playthrough.automation.routing.planning.verify_travel_maps',side_effect=[None,RouteError('Map changed')]) as verify:
                batch=RouteBatch(root)
                self.assertEqual(batch(1,2),steps)
                with self.assertRaisesRegex(RouteError,'Map changed'):batch(2,1)
                self.assertEqual(expand.call_count,1)
                self.assertEqual(verify.call_count,2)

if __name__=='__main__':unittest.main()

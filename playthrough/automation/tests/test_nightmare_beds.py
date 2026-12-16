import json
import tempfile
import unittest
from pathlib import Path
from unittest.mock import Mock

from playthrough.automation.routing.local_travel import plan
from playthrough.automation.routing.transition_intent import arrival_confirmed, reconcile

class NightmareBedTests(unittest.TestCase):
    intent = dict(mapId=1178, arrivalMap=1178, x=39, y=14, arrivalX=50, arrivalY=14)

    def state(self, x, y, seated=False):
        return dict(map=1178, ready=True, player=dict(X=x, Y=y, Sitting=seated))

    def test_displaced_arrival_at_side_facing_bed(self):
        self.assertTrue(arrival_confirmed(self.state(56, 10), self.intent))
        self.assertFalse(arrival_confirmed(self.state(26, 17), self.intent))

    def test_floor_rest_after_failed_crossing_requires_confirmed_stand(self):
        with tempfile.TemporaryDirectory() as directory:
            host = Mock(seat_intent_path=Path(directory) / 'bed.json')
            host.seat_intent_path.write_text(json.dumps(dict(self.intent, status='pending')))
            host.request.return_value = dict(status='confirmed')
            host.farm_state.return_value = self.state(26,17)
            reconcile(host, self.state(26,17,True))
            host.request.assert_called_once_with(dict(op='stand',mapId=1178))
            self.assertEqual(json.loads(host.seat_intent_path.read_text())['status'],'interrupted')

    def test_retreat_to_source_floor_reconciles_before_reusing_bed(self):
        with tempfile.TemporaryDirectory() as directory:
            host = Mock(seat_intent_path=Path(directory) / 'bed.json')
            host.seat_intent_path.write_text(json.dumps(dict(self.intent, status='pending')))
            host.request.return_value = dict(status='confirmed')
            host.farm_state.return_value = self.state(26,18)
            reconcile(host, self.state(26,18))
            self.assertEqual(json.loads(host.seat_intent_path.read_text())['status'],'interrupted')

    def test_generator_approach_stays_in_entrance_component(self):
        from playthrough.automation.quests.nightmare import GENERATOR, GENERATOR_EXITS
        origin, _ = GENERATOR_EXITS[GENERATOR]
        self.assertEqual(plan(GENERATOR,origin,(38,5)), [])
        self.assertEqual(plan(GENERATOR,(38,5),(36,10)), [])

    def test_world_route_composes_seats_and_ordinary_portals_to_bird_fortress(self):
        from playthrough.automation.routing.planning import destination_route
        steps = destination_route(1180,680,origin=(55,53))
        self.assertEqual(steps[-1]['arrivalMap'],680)
        self.assertEqual([s['localSeatApproach'] for s in steps if 'localSeatApproach' in s],
                         [[11,18],[40,14]])
        self.assertTrue(any(s['op']=='seat-travel' and s['mapId']==1160
                            and s['arrivalMap']==64 for s in steps))

    def test_hub_selects_correct_beds_for_each_destination(self):
        self.assertEqual([row['seat'] for row in plan(1178,(26,29),(56,10))], [[39,14]])
        self.assertEqual([row['seat'] for row in plan(1178,(26,29),(4,19))], [[25,19]])
        self.assertEqual([row['seat'] for row in plan(1178,(56,10),(4,19))], [[50,14],[25,19]])
        self.assertEqual([row['seat'] for row in plan(1178,(4,19),(56,10))], [[10,18],[39,14]])

import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

from playthrough.automation.routing import router as r
def link(a,b):return dict(op='walk',mapId=a,x=1,y=2,arrivalMap=b)

class Tests(unittest.TestCase):
    def test_nostalgia_catalog_keeps_complete_ticketed_leg(self):
        root = Path(__file__).resolve().parents[3]
        network = json.loads((root / 'playthrough/automation/routing/routes/validated-map-links.json').read_text())
        entry = next(e for e in network['itineraries']
                     if (e['startMap'], e['destinationMap']) == (19, 270))
        steps = r.plan_journey(19, 270, [], [entry])
        self.assertEqual([(s['op'], s['mapId'], s['arrivalMap']) for s in steps],
                         [('walk',19,19), ('ferry',19,106), ('walk',106,270), ('walk',270,270)])
        self.assertEqual(steps[1]['npcDefinitionId'], 242)
        self.assertEqual(steps[1]['fare']['ticketItemId'], 747)
        self.assertEqual((steps[-1]['x'], steps[-1]['y']), (36, 7))
        with self.assertRaises(r.NoKnownRoute):
            r.plan_journey(106, 270, [], [entry])

    def test_directed_shortest_route_and_cycles(self):
        links=[link(1,2),link(2,1),link(2,3),link(1,3)]
        self.assertEqual(r.plan_travel(1,3,links),[link(1,3)])
        with self.assertRaises(r.RouteError):r.plan_travel(3,1,links)
        self.assertEqual(r.plan_travel(1,1,links),[])
    def test_no_guessed_ferry_or_same_map_connection(self):
        for links in ([link(1,1)],[dict(op='ferry',mapId=1,arrivalMap=2,npc=3,name='Paid')]):
            with self.assertRaises(r.RouteError):r.plan_travel(1,2,links)
    def test_host_delegates_to_existing_route_executor(self):
        h=r.Host.__new__(r.Host);calls=[];h.route=calls.append
        with patch.object(r,'destination_route',return_value=[link(1,2)]):h.travel_to(1,2)
        self.assertEqual(calls,[[link(1,2)]])
        with patch.object(r,'destination_route',return_value=[]):h.travel_to(2,2)
        self.assertEqual(len(calls),1)
    def test_exact_itinerary_keeps_transport_and_arrival_escape(self):
        steps=[link(1,2),dict(op='walk',mapId=2,x=3,y=4,arrivalMap=2),
               dict(op='ferry',mapId=2,npc=1,name='Free return',arrivalMap=3)]
        entry=dict(startMap=1,destinationMap=3,steps=steps)
        self.assertEqual(r.validated_itinerary(1,3,[entry]),steps)
        self.assertIsNone(r.validated_itinerary(3,1,[entry]))
        for entries in ([entry,entry],[dict(entry,steps=[link(2,3)])],
                        [dict(entry,steps=[link(1,2)])]):
            with self.assertRaises(r.RouteError):r.validated_itinerary(1,3,entries)

    def test_aeven_respawn_can_return_to_nightmare_with_owned_access(self):
        from playthrough.automation.common.paths import ROOT
        from playthrough.automation.routing.topology import effective_file
        if not all(effective_file(ROOT, mid) for mid in (15, 55, 62, 63, 64, 1160, 1170, 1171, 1178)):
            self.skipTest("Local Nightmare route maps unavailable")
        context = dict(completedQuests=[164], activeQuests=[165],
                       tickets={2082: 1}, requireSupplyAccess=True)
        steps = r.destination_route(15, 1178, origin=(28, 40), context=context, report=None)
        self.assertEqual((steps[0]["mapId"], steps[-1]["arrivalMap"]), (15, 1178))
        self.assertTrue(any(s.get("requiredItemId") == 2082 for s in steps))
        self.assertTrue(any(s["op"] == "seat-travel" and s["arrivalMap"] == 1160 for s in steps))
        self.assertFalse(any(s.get("fare") for s in steps))

    def test_changed_or_cache_overridden_map_is_rejected(self):
        from playthrough.automation.tests.test_topology import fixture
        import hashlib
        with tempfile.TemporaryDirectory() as tmp:
            root=Path(tmp);maps=root/'.local/official-0459/data/maps';maps.mkdir(parents=True)
            hashes={}
            for mid in (1,2):
                p=maps/f'{mid:05}.emf';p.write_bytes(fixture());hashes[str(p.relative_to(root))]=hashlib.sha256(p.read_bytes()).hexdigest()
            catalog=root/'links.json';catalog.write_text(json.dumps(dict(version=1,links=[],itineraries=[dict(startMap=1,destinationMap=2,steps=[link(1,2)])],mapFiles=hashes)))
            with patch.object(r,'__file__',str(root/'playthrough/automation/routing/router.py')):
                self.assertEqual(r.destination_route(1,2,catalog),[link(1,2)])
                cache=root/'.local/official-0459/cache/maps';cache.mkdir(parents=True);(cache/'00001.emf').write_bytes(b'new')
                with self.assertRaises(r.RouteError):r.destination_route(1,2,catalog)

if __name__=='__main__':unittest.main()

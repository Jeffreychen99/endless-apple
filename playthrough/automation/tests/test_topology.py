"""Synthetic map discovery fixtures; no login, proprietary maps or network."""
import hashlib
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
from playthrough.automation.routing import topology as t
from playthrough.automation.routing import router as r


def number(value, width=1):
    out=[]
    for i in range(width):
        out.append(value%253+1 if value or i==0 else 254)
        value//=253
    return bytes(out)


def fixture(portals=(), tiles=(), pvp=False):
    data=bytearray(134)
    data[:3]=b'EMF';data[7:9]=bytes((1,5));data[11:13]=bytes((20,20));data[132]=1;data[104]=4 if pvp else 1
    groups={}
    for x,y,kind in tiles:groups.setdefault(y,[]).append((x,kind))
    data+=number(len(groups))
    for y,entries in groups.items():
        data+=number(y)+number(len(entries))
        for x,kind in entries:data+=number(x)+number(kind)
    data+=number(0)+number(0)
    groups={}
    for values in portals:
        p=dict(x=5,y=5,kind=0,key=0,level=0,destination=2,arrival_x=2,arrival_y=2,flags=0);p.update(values)
        groups.setdefault(p['y'],[]).append(p)
    data+=number(len(groups))
    for y,entries in groups.items():
        data+=number(y)+number(len(entries))
        for p in entries:
            row=bytearray([254]*18)
            for off,key in [(0,'x'),(1,'kind'),(6,'level'),(10,'arrival_x'),(11,'arrival_y'),(12,'flags')]:row[off:off+1]=number(p[key])
            row[3:5]=number(p['key'],2);row[8:10]=number(p['destination'],2)
            data+=row
    return bytes(data)


class TopologyTests(unittest.TestCase):
    def test_0461_header_and_spawn_stride(self):
        data = bytearray(fixture(portals=[{}], pvp=True))
        data[9] = 62
        data[76:76] = number(0)
        data[136:137] = number(2) + number(0) * 38
        metadata = t.parse(data)
        self.assertTrue(metadata.pvp)
        self.assertEqual(len(metadata.portals), 1)

    def test_sparse_traps_are_kept_separate_from_ordinary_collision(self):
        data=fixture()+number(0)+number(1)+number(4)+number(1)+number(3)+number(1)+number(2)+number(3)
        m=t.parse(data)
        self.assertEqual(m.tiles.get((3,4),0),0)
        self.assertEqual(m.trap_tiles,frozenset({(3,4)}))
        self.assertEqual(t.parse(fixture()+number(0)+number(0)).trap_tiles,frozenset())
        self.assertIsNone(t.parse(fixture()).trap_tiles)

    def test_truncated_or_out_of_bounds_trap_layer_is_not_empty(self):
        for suffix in [number(0),number(0)+number(1)+number(4)+number(1)+number(3),
                       number(0)+number(1)+number(30)+number(0)]:
            self.assertIsNone(t.parse(fixture()+suffix).trap_tiles)

    def setUp(self):
        self.tmp=tempfile.TemporaryDirectory();self.addCleanup(self.tmp.cleanup)
        self.root=Path(self.tmp.name);self.maps=self.root/'.local/official-0459/data/maps';self.maps.mkdir(parents=True)
        self.network=dict(version=1,links=[],itineraries=[],mapFiles={})

    def put(self,mid,data):
        p=self.maps/f'{mid:05}.emf';p.write_bytes(data);return p

    def expanded(self,a=1,b=3,excluded=()):return t.expand_network(self.root,self.network,a,b,excluded)

    def test_plain_self_warp_is_a_transition_with_authoritative_arrival(self):
        self.put(1,fixture([dict(destination=1,arrival_x=12,arrival_y=12)]))
        n=self.expanded(1,1)
        warp=next(e for e in n['itineraries'] if e['startMap']==e['destinationMap']==1)
        r.validate(warp['steps'])
        self.assertTrue(warp['steps'][0]['expectTransition'])
        from playthrough.automation.routing.costs import CostModel
        self.assertEqual(CostModel(self.root).arrival(warp['steps'][0]),(12,12))
        self.assertEqual(warp['steps'][1]['arrivalMap'],1)

    def test_never_derives_ship_deck_entry_or_exit_even_for_plain_portals(self):
        self.put(1,fixture([dict(destination=2)]));self.put(2,fixture([dict(destination=3)]));self.put(3,fixture())
        self.network['itineraries']=[dict(startMap=4,destinationMap=3,steps=[
            dict(op='ferry',mapId=4,npc=1,name='Verified',arrivalMap=2),
            dict(op='walk',mapId=2,x=5,y=5,arrivalMap=3)])]
        expanded=t.expand_network(self.root,self.network,1,3,all_portals=True)
        derived=[entry for entry in expanded['itineraries'] if str(entry.get('evidence','')).startswith('local-map-derived')]
        self.assertFalse(any(entry['startMap']==2 or entry['destinationMap']==2 for entry in derived))

    def test_discovers_unconfigured_intermediate_and_unlocked_door(self):
        self.put(1,fixture([dict(destination=2)]));self.put(2,fixture([dict(destination=3,kind=3)]));self.put(3,fixture())
        n=self.expanded();steps=r.plan_journey(1,3,n['links'],n['itineraries'])
        self.assertEqual([(s['mapId'],s['arrivalMap']) for s in steps],[(1,2),(2,2),(2,3),(3,3)])
        self.assertEqual(steps[0]['derivedArrival'],[2,2])
        self.assertNotEqual(n['mapFiles'],{})

    def test_never_infers_gate_flags_ship_exit_or_pvp(self):
        self.put(2,fixture())
        for change in [dict(kind=4),dict(kind=9),dict(key=1),dict(level=1),dict(flags=1)]:
            self.put(1,fixture([change]));n=self.expanded(1,2)
            self.assertFalse(any(e['startMap']==1 for e in n['itineraries']))
        self.put(1,fixture([dict(destination=2)]));self.put(2,fixture(pvp=True))
        self.assertEqual(self.expanded(1,2)['itineraries'],[])

    def test_clearance_moves_away_from_portal_and_respects_blocked_tiles(self):
        m=t.parse(fixture([dict(x=3,y=2,destination=9)],tiles=[(2,3,1),(1,2,1),(2,1,1)]))
        self.assertIsNone(m.clearance(2,2))
        m=t.parse(fixture([dict(x=3,y=2,destination=9)]))
        x,y=m.clearance(2,2)
        self.assertGreaterEqual(abs(x-3)+abs(y-2),2)
        self.assertTrue(t.occupiable(m.tiles.get((x,y),0)))

    def test_clearance_does_not_choose_diagonal_doorway_apron(self):
        m=t.Metadata(8,8,{},[t.Portal(2,2,0,0,0,9,3,2,0)],False)
        self.assertEqual(m.clearance(3,2),(4,2))
        x,y=m.clearance(3,3)
        self.assertGreaterEqual(max(abs(x-2),abs(y-2)),2)

    def test_cache_with_identical_navigation_retains_route(self):
        original = fixture([dict(destination=2)])
        p = self.put(1, original); self.put(2, fixture())
        self.network['mapFiles'][str(p.relative_to(self.root))] = hashlib.sha256(original).hexdigest()
        cache = self.root/'.local/official-0459/cache/maps'
        cache.mkdir(parents=True)
        replacement = cache/'00001.emf'
        replacement.write_bytes(original + b'changed graphical payload')
        expanded = self.expanded(1, 2)
        self.assertTrue(any(e['startMap'] == 1 for e in expanded['itineraries']))
        self.assertEqual(expanded['mapFiles'][str(replacement.relative_to(self.root))],
                         hashlib.sha256(replacement.read_bytes()).hexdigest())
        # An altered baseline cannot lend its old approval to the new cache.
        p.write_bytes(original + b'changed baseline')
        self.assertFalse(any(e['startMap'] == 1 for e in self.expanded(1, 2)['itineraries']))

    def test_changed_admitted_cache_is_not_silently_revalidated(self):
        p=self.put(1,fixture([dict(destination=2)]));self.put(2,fixture())
        self.network['mapFiles'][str(p.relative_to(self.root))]=hashlib.sha256(p.read_bytes()).hexdigest()
        cache=self.root/'.local/official-0459/cache/maps';cache.mkdir(parents=True)
        (cache/'00001.emf').write_bytes(fixture([dict(destination=2,x=6)]))
        self.assertFalse(any(e['startMap']==1 for e in self.expanded(1,2)['itineraries']))

    def test_pvp_origin_can_exit_but_cannot_be_reentered_or_used_as_transit(self):
        self.put(1,fixture([dict(destination=2)],pvp=True))
        self.put(2,fixture([dict(destination=1),dict(destination=3)]))
        self.put(3,fixture())
        n=self.expanded(1,3)
        route=r.plan_journey(1,3,n['links'],n['itineraries'])
        self.assertEqual(route[0]['mapId'],1)
        self.assertFalse(any(s['arrivalMap']==1 for s in route))
        self.assertFalse(any(e['destinationMap']==1 for e in n['itineraries']))
        with self.assertRaises(r.RouteError):
            r.plan_journey(2,1,*[self.expanded(2,1)[k] for k in ('links','itineraries')])

    def test_cached_topology_is_scoped_to_origin_pvp_exit_permission(self):
        from playthrough.automation.routing.cache import expanded_network
        self.put(1,fixture([dict(destination=2)],pvp=True))
        self.put(2,fixture([dict(destination=3)]));self.put(3,fixture())
        normal=expanded_network(self.root,self.network,start=2)
        escape=expanded_network(self.root,self.network,start=1)
        self.assertFalse(any(e['startMap']==1 for e in normal['itineraries']))
        self.assertTrue(any(e['startMap']==1 for e in escape['itineraries']))

    def test_truncated_malformed_and_unsupported_metadata_rejected(self):
        d=fixture([dict(destination=2)])
        for data in [d[:134],b'BAD'+d[3:],d[:-1]]:
            with self.assertRaises(t.TopologyError):t.parse(data)
        malformed=bytearray(d);malformed[134]=255
        with self.assertRaises(t.TopologyError):t.parse(bytes(malformed))

    def test_blocked_portal_exclusion_selects_another_entry(self):
        self.put(1,fixture([dict(destination=2,x=5),dict(destination=2,x=6)]));self.put(2,fixture())
        n=self.expanded(1,2,{(1,5,5,2)})
        self.assertEqual(n['itineraries'][0]['steps'][0]['x'],6)

    def test_missing_destination_does_not_create_a_route(self):
        self.put(1,fixture([dict(destination=2)]));n=self.expanded(1,2)
        with self.assertRaises(r.NoKnownRoute):r.plan_journey(1,2,[],n['itineraries'])

    def test_complete_transport_extraction_never_exposes_transit_start(self):
        steps=[dict(op='walk',mapId=10,x=4,y=5,arrivalMap=10),dict(op='ferry',mapId=10,npc=1,name='Exact destination',arrivalMap=100),
               dict(op='walk',mapId=100,x=1,y=1,arrivalMap=20),dict(op='walk',mapId=20,x=2,y=2,arrivalMap=20),
               dict(op='walk',mapId=20,x=3,y=3,arrivalMap=30)]
        n=dict(self.network,itineraries=[dict(startMap=10,destinationMap=30,steps=steps)])
        legs=t.transport_legs(n)
        self.assertEqual(len(legs),1);self.assertEqual((legs[0]['startMap'],legs[0]['destinationMap']),(10,20))
        self.assertEqual(legs[0]['steps'],steps[:4])
        with self.assertRaises(r.NoKnownRoute):r.plan_journey(100,20,[],legs)

    def test_destination_route_fallback_and_cache_invalidation(self):
        self.put(1,fixture([dict(destination=2)]));self.put(2,fixture())
        path=self.root/'network.json';path.write_text(json.dumps(self.network))
        with patch.object(r,'__file__',str(self.root/'playthrough/automation/routing/router.py')),patch.object(r,'emit'):
            self.assertEqual(len(r.destination_route(1,2,path)),2)
            self.put(1,fixture([dict(destination=2,x=7)]))
            self.assertEqual(r.destination_route(1,2,path)[0]['x'],7)

    def test_bad_derived_arrival_rejected_before_actions(self):
        for arrival in [None,[1],[1,True],[-1,2],[250,1]]:
            with self.assertRaises(r.RouteError):r.validate([dict(op='walk',mapId=1,x=5,y=5,arrivalMap=2,derivedArrival=arrival)])

    def test_unexpected_live_arrival_stops_before_clearance(self):
        h=r.Host.__new__(r.Host)
        h.request=lambda c:dict(status='stopped',detail='Map changed; observe before continuing.')
        states=iter([dict(map=1),dict(map=2,player=dict(X=8,Y=8))]);h.state=lambda _:next(states)
        with self.assertRaisesRegex(r.RouteError,'unexpected coordinates'):
            h.route([dict(op='walk',mapId=1,x=5,y=5,arrivalMap=2,derivedArrival=[2,2]),dict(op='walk',mapId=2,x=2,y=2,arrivalMap=2)])

    def test_only_settled_derived_block_replans(self):
        step=dict(op='walk',mapId=1,x=5,y=5,arrivalMap=2,derivedArrival=[2,2])
        h=r.Host.__new__(r.Host);h.route=lambda _:(_ for _ in ()).throw(r.DerivedRouteBlocked(step))
        with patch.object(r,'destination_route',side_effect=[[step],r.NoKnownRoute('no alternate')]) as plan,patch.object(r,'emit'):
            with self.assertRaises(r.NoKnownRoute):h.travel_to(1,2)
        self.assertEqual(plan.call_count,2)
        self.assertEqual(plan.call_args.kwargs['excluded_portals'],{(1,5,5,2)})


class LiveRouteGuardTests(unittest.TestCase):
    def test_unknown_or_pending_movement_does_not_authorize_replan(self):
        step=dict(op='walk',mapId=1,x=5,y=5,arrivalMap=2,derivedArrival=[2,2])
        for pending in [None,{},dict(MovePending=True,TransitionPending=False,controllerAction=None),
                        dict(MovePending=False,TransitionPending=False,controllerAction='walk')]:
            h=r.Host.__new__(r.Host)
            h.request=lambda c:dict(status='blocked',reasonCode='route-unreachable',detail='no route')
            state=dict(map=1,player=dict(X=2,Y=2),pending=pending);h.state=lambda _:state
            with self.subTest(pending=pending),self.assertRaises(r.RouteError) as caught:h.route([step])
            self.assertNotIsInstance(caught.exception,r.DerivedRouteBlocked)

    def test_settled_step_limit_can_skip_failed_derived_portal(self):
        step=dict(op='walk',mapId=1,x=5,y=5,arrivalMap=2,derivedArrival=[2,2])
        h=r.Host.__new__(r.Host)
        h.request=lambda c:dict(status='stopped',detail='256-step action limit reached.')
        h.state=lambda _:dict(map=1,player=dict(X=2,Y=2),pending=dict(MovePending=False,TransitionPending=False,controllerAction=None))
        with self.assertRaises(r.DerivedRouteBlocked):h.route([step])

    def test_uncertain_action_is_not_a_failed_portal_candidate(self):
        step=dict(op='walk',mapId=1,x=5,y=5,arrivalMap=2,derivedArrival=[2,2])
        h=r.Host.__new__(r.Host);sent=[]
        h.request=lambda c:sent.append(c) or dict(status='unconfirmed',detail='unknown')
        h.state=lambda _:dict(map=1)
        with self.assertRaises(r.RouteError) as caught:h.route([step])
        self.assertNotIsInstance(caught.exception,r.DerivedRouteBlocked)
        self.assertEqual(len(sent),1)

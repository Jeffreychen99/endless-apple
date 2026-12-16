import json
from pathlib import Path
from tempfile import TemporaryDirectory
from types import SimpleNamespace
import unittest
from unittest.mock import patch

from playthrough.automation.routing import local_travel as local
from playthrough.automation.routing.topology import Metadata,Portal
from playthrough.automation.routing.transition_intent import arrival_confirmed
from playthrough.automation.farming.areas import local_recovery
from playthrough.automation.routing.errors import RouteError,SessionRefreshRequired


class LocalHuntArea(unittest.TestCase):
    def setUp(self):
        floor={(1,6),(2,6),(6,3),(7,3)}
        tiles={(x,y):1 for x in range(9) for y in range(9) if (x,y) not in floor}
        tiles[2,5]=tiles[6,2]=40
        self.map=Metadata(9,9,tiles,[Portal(1,7,0,0,0,88,1,1,0)],False)
        self.link=dict(mapId=55,fingerprint='current',approach=[2,6],seat=[2,5],arrival=[6,2],clearance=[6,3])
        self.model=SimpleNamespace(metadata=lambda mid:(None,None,self.map,'current'))

    def test_local_plan_requires_matching_verified_transport(self):
        with TemporaryDirectory() as d:
            path=Path(d)/'links.json';path.write_text(json.dumps(dict(links=[self.link])))
            self.assertEqual(local.plan(55,(1,6),(7,3),model=self.model,catalog=path),[self.link])
            self.assertEqual(local.plan(55,(1,6),(2,6),model=self.model,catalog=path),[])
            with self.assertRaises(RouteError):local.plan(55,(7,3),(1,6),model=self.model,catalog=path)
            path.write_text(json.dumps(dict(links=[dict(self.link,fingerprint='old')])) )
            with self.assertRaises(RouteError):local.plan(55,(1,6),(7,3),model=self.model,catalog=path)

    def test_only_reviewed_versions_of_the_same_map_share_seats(self):
        with TemporaryDirectory() as d:
            path = Path(d) / 'links.json'
            link = dict(self.link, fingerprint='old')
            for mid in ('56', '55'):
                path.write_text(json.dumps(dict(links=[link], equivalentFingerprints={mid: {'old': ['current']}})))
                if mid == '56':
                    with self.assertRaises(RouteError):
                        local.plan(55, (1,6), (7,3), model=self.model, catalog=path)
                else:
                    self.assertEqual(local.plan(55, (1,6), (7,3), model=self.model, catalog=path), [self.link])

    def test_nightmare_hub_entry_to_north_hold_has_verified_bed(self):
        from playthrough.automation.routing.topology import effective_file
        if not effective_file(local.ROOT, 1178):
            self.skipTest("Local Nightmare Hub map unavailable")
        links = local.plan(1178, (35, 54), (31, 9))
        self.assertEqual([(link["seat"], link["arrival"]) for link in links], [([27, 42], [26, 32])])

    def test_same_map_source_never_confirms_arrival(self):
        row=dict(mapId=55,arrivalMap=55,x=2,y=5,arrivalX=6,arrivalY=2)
        def state(x,y,sitting):return dict(ready=True,map=55,player=dict(X=x,Y=y,Sitting=sitting))
        self.assertFalse(arrival_confirmed(state(2,5,True),row))
        self.assertTrue(arrival_confirmed(state(6,2,True),row))
        self.assertTrue(arrival_confirmed(state(6,3,False),row))
        self.assertFalse(arrival_confirmed(state(6,3,True),row))

    def test_local_fallback_only_when_exit_is_in_another_component(self):
        farmer=SimpleNamespace(profile=dict(roomRecovery=dict(mapId=88,localFallback=True)))
        with patch('playthrough.automation.farming.areas.CostModel',return_value=self.model):
            self.assertTrue(local_recovery(farmer,dict(map=55,player=dict(X=7,Y=3))))
            self.assertFalse(local_recovery(farmer,dict(map=55,player=dict(X=1,Y=6))))
        farmer.profile['roomRecovery']['localFallback']=False
        self.assertFalse(local_recovery(farmer,dict(map=55,player=dict(X=7,Y=3))))

    def test_pending_arrival_can_reconcile_after_safety_movement_in_destination_room(self):
        row=dict(mapId=55,arrivalMap=55,x=2,y=5,arrivalX=6,arrivalY=2)
        with patch('playthrough.automation.routing.costs.CostModel',return_value=self.model):
            self.assertTrue(arrival_confirmed(dict(ready=True,map=55,player=dict(X=7,Y=3,Sitting=False)),row))
            self.assertTrue(arrival_confirmed(dict(ready=True,map=55,player=dict(X=7,Y=3,Sitting=True)),row))
            self.assertFalse(arrival_confirmed(dict(ready=True,map=55,player=dict(X=1,Y=6,Sitting=False)),row))
            self.assertFalse(arrival_confirmed(dict(ready=True,map=55,player=dict(X=2,Y=5,Sitting=True)),row))

    def test_one_seat_request_exact_arrival_and_clearance(self):
        for refused in (False,True):
            with self.subTest(refused=refused),TemporaryDirectory() as d:
                state=dict(ready=True,map=55,player=dict(X=1,Y=6,Sitting=False,Hp=100,MaxHp=100))
                calls=[];seated=[False]
                def observe():
                    if seated[0]:state['player'].update(X=6,Y=2,Sitting=True);seated[0]=False
                    return state
                def request(command):
                    calls.append(command)
                    if command['op']=='walk':state['player'].update(X=command['x'],Y=command['y']);return dict(status='arrived')
                    if command['op']=='sit':seated[0]=not refused;return dict(status='unconfirmed' if refused else 'confirmed')
                    if command['op']=='stand':state['player'].update(X=6,Y=3,Sitting=False);return dict(status='confirmed')
                host=SimpleNamespace(state=lambda mid:state,farm_state=observe,request=request,
                    seat_intent_path=Path(d)/'seat.json',health_floor_fraction=.5,
                    cancelled=SimpleNamespace(wait=lambda seconds:False))
                with patch.object(local,'plan',return_value=[self.link]):
                    if refused:
                        with self.assertRaises(SessionRefreshRequired):local.travel(host,55,(7,3))
                    else:local.travel(host,55,(7,3))
                self.assertEqual(sum(c['op']=='sit' for c in calls),1)
                receipt=json.loads(host.seat_intent_path.read_text())
                self.assertEqual(receipt['status'],'pending' if refused else 'confirmed')
                self.assertTrue(all(c['travelOnly'] and c['combatReserveHp']==50 for c in calls if c['op']=='walk'))

    def test_displaced_arrival_does_not_wait_for_exact_seat_or_repeat_posture(self):
        self.run_displaced_seat(standing=True,stand_status='confirmed')

    def test_interrupted_stand_reconciles_authoritative_destination_pose(self):
        self.run_displaced_seat(standing=False,stand_status='stopped')

    def run_displaced_seat(self,standing,stand_status):
        with TemporaryDirectory() as d:
            state=dict(ready=True,map=55,player=dict(X=1,Y=6,Sitting=False,Hp=100,MaxHp=100))
            calls=[]
            def request(c):
                calls.append(c)
                if c['op']=='walk':
                    state['player'].update(X=c['x'],Y=c['y']);return dict(status='arrived')
                if c['op']=='sit':
                    state['player'].update(X=7,Y=3,Sitting=not standing);return dict(status='confirmed')
                if c['op']=='stand':
                    state['player']['Sitting']=False;return dict(status=stand_status)
                raise AssertionError(c)
            host=SimpleNamespace(state=lambda mid:state,farm_state=lambda:state,request=request,
                seat_intent_path=Path(d)/'seat.json',health_floor_fraction=.5,
                cancelled=SimpleNamespace(wait=lambda seconds:False))
            with patch.object(local,'plan',return_value=[self.link]),patch('playthrough.automation.routing.costs.CostModel',return_value=self.model):
                local.travel(host,55,(7,3))
            self.assertEqual(sum(c['op']=='sit' for c in calls),1)
            self.assertEqual(sum(c['op']=='stand' for c in calls),0 if standing else 1)
            self.assertEqual(json.loads(host.seat_intent_path.read_text())['status'],'confirmed')

    def test_healthy_displaced_start_uses_guarded_return(self):
        from unittest.mock import Mock
        from playthrough.automation.farming.areas import prepare
        terrain=Metadata(20,20,{},[],False,trap_tiles=frozenset())
        snap=dict(map=55,player=dict(X=12,Y=4,Hp=789,MaxHp=920),safety=dict(immediateDanger=False))
        farmer=SimpleNamespace(profile=dict(mapId=55,fixedCornerPull=True,minPullHealthPercent=85,
            combatPosition=dict(x=4,y=4),scoutPosition=dict(x=8,y=4)),host=Mock(),state=Mock(return_value=snap),
            flow=SimpleNamespace(healing_to_resume=False),recover=Mock(),corner_map=55,corner_anchor=None,
            health_limits=lambda:dict(resume=920,start=461))
        with patch('playthrough.automation.farming.areas.CostModel') as model, patch('playthrough.automation.farming.areas.travel') as travel:
            model.return_value.metadata.return_value=(None,None,terrain,None)
            prepare(farmer,snap)
            farmer.recover.assert_not_called()
            travel.assert_called_once_with(farmer.host,55,(4,4),defensive=True)

    def test_start_in_hunt_room_respects_pull_floor_and_full_recovery_latch(self):
        from unittest.mock import Mock
        from playthrough.automation.farming.areas import prepare
        terrain=Metadata(12,12,{},[],False,trap_tiles=frozenset())
        profile=dict(mapId=55,fixedCornerPull=True,minPullHealthPercent=85,
                     combatPosition=dict(x=4,y=4),scoutPosition=dict(x=8,y=4))
        for hp,latched,unsafe,needs_rest in ((788,False,False,False),(741,False,False,True),
                                              (788,True,False,True),(788,False,True,True)):
            with self.subTest(hp=hp,latched=latched,unsafe=unsafe):
                snap=dict(map=55,player=dict(X=5,Y=4,Hp=hp,MaxHp=920),safety=dict(immediateDanger=unsafe))
                farmer=SimpleNamespace(profile=profile,flow=SimpleNamespace(healing_to_resume=latched),
                    recover=Mock(return_value=snap),health_limits=lambda:dict(resume=920,start=461),
                    corner_map=55,corner_anchor=None)
                with patch('playthrough.automation.farming.areas.CostModel') as model:
                    model.return_value.metadata.return_value=(None,None,terrain,None)
                    if unsafe:
                        from playthrough.automation.farming.outcomes import RecoveryNeeded
                        with self.assertRaises(RecoveryNeeded):
                            prepare(farmer,snap)
                        self.assertFalse(farmer.flow.healing_to_resume)
                        farmer.recover.assert_not_called()
                        continue
                    prepare(farmer,snap)
                    if needs_rest:
                        farmer.recover.assert_called_once_with(snap, **({"full":True} if latched else {"for_pull":True}))
                self.assertEqual(farmer.recover.called, needs_rest)
                self.assertTrue(farmer.area_initialized)

    def test_distant_fixed_hold_uses_guarded_travel_only_on_surveyed_trap_free_maps(self):
        from unittest.mock import Mock
        from playthrough.automation.farming.areas import prepare
        terrain=Metadata(24,12,{},[],False)
        profile=dict(mapId=55,fixedCornerPull=True,combatPosition=dict(x=4,y=4),scoutPosition=dict(x=8,y=4))
        for traps,expected in ((frozenset(),True),(None,False),(frozenset({(10,4)}),False)):
            terrain.trap_tiles=traps
            snapshot=dict(map=55,player=dict(X=16,Y=4,Hp=781,MaxHp=920))
            farmer=SimpleNamespace(profile=profile,area_initialized=True,area_return_pending=True,
                                   flow=SimpleNamespace(healing_to_resume=False), health_limits=lambda:dict(start=461,resume=920),corner_map=55,corner_anchor=None,
                                   host=Mock(),state=Mock(return_value=snapshot))
            with patch('playthrough.automation.farming.areas.CostModel',return_value=SimpleNamespace(metadata=lambda mid:(None,None,terrain,None))), patch('playthrough.automation.farming.areas.travel') as travel:
                prepare(farmer,snapshot)
                self.assertEqual(travel.called,expected)
                if expected:travel.assert_called_once_with(farmer.host,55,(4,4),defensive=True)

    def test_displaced_held_hunt_rejoins_after_missing_route_inside_pull_radius(self):
        from unittest.mock import Mock
        from playthrough.automation.farming.areas import prepare
        terrain=Metadata(48,40,{},[],False,trap_tiles=frozenset())
        profile=dict(mapId=1178,fixedCornerPull=True,combatPosition=dict(x=31,y=9),
                     emergencyMelee=True,meleeLoadout=dict(Weapon=1,Shield=2),
                     scoutPosition=dict(x=32,y=19),pullRadius=25,minPullHealthPercent=85)
        for hp,danger,anchor,blocked,expected in ((940,False,None,{},True),(798,False,None,{},False),
                (940,True,None,{},False),(940,False,(31,9),{},False),(940,False,None,{(31,9):50},False)):
            snap=dict(map=1178,player=dict(X=25,Y=21,Hp=hp,MaxHp=940),safety=dict(immediateDanger=danger))
            farmer=SimpleNamespace(profile=profile,area_initialized=True,area_return_pending=True,
                flow=SimpleNamespace(healing_to_resume=False),health_limits=lambda:dict(start=498,resume=940),
                corner_map=1178,corner_anchor=anchor,primary_monsters=[838],blocked_corners=blocked,
                host=Mock(),state=Mock(return_value=snap))
            with patch('playthrough.automation.farming.areas.CostModel') as model, patch('playthrough.automation.farming.areas.travel') as travel:
                model.return_value.metadata.return_value=(None,None,terrain,None)
                prepare(farmer,snap)
                self.assertEqual(travel.called,expected)
                if expected:travel.assert_called_once_with(farmer.host,1178,(31,9),defensive=True)

    def test_disconnected_hostile_allows_scout_but_pursuit_and_reachable_threats_block(self):
        from unittest.mock import Mock
        from playthrough.automation.farming.areas import scout_destination
        from playthrough.automation.routing.topology import Metadata
        terrain = Metadata(12,5,{(5,y):1 for y in range(5)},[],False)
        farmer = SimpleNamespace(profile=dict(fixedCornerPull=True,scoutPosition=dict(x=4,y=2)),
                                 clock=lambda:10, health_limits=lambda:dict(resume=100),host=Mock(),explain=Mock())
        npc = dict(Id=1,X=9,Y=2,aggressive=True,dead=False)
        snap = dict(map=55,player=dict(X=1,Y=2,Hp=100,MaxHp=100),safety=dict(immediateDanger=False),nearby=dict(npcs=[npc]))
        with patch('playthrough.automation.farming.areas.CostModel') as model:
            model.return_value.metadata.return_value=(None,None,terrain,None)
            scout_destination(farmer,snap)
            farmer.host.request.assert_called_once_with(dict(op='refresh',mapId=55))
            npc['followingPlayer']=True
            self.assertIsNone(scout_destination(farmer,snap))
            npc.update(X=3,followingPlayer=False)
            self.assertIsNone(scout_destination(farmer,snap))

    def test_seated_extension_ends_on_hp_gain_timeout_or_threat(self):
        from unittest.mock import Mock
        from playthrough.automation.farming.areas import scout_destination
        terrain = Metadata(12, 12, {}, [], False, trap_tiles=frozenset())
        for end in ("tick", "deadline", "threat"):
            with self.subTest(end=end), patch('playthrough.automation.farming.areas.CostModel') as model:
                model.return_value.metadata.return_value = (None, None, terrain, None)
                farmer = SimpleNamespace(profile=dict(fixedCornerPull=True, minPullHealthPercent=85,
                    combatPosition=dict(x=4,y=4), scoutPosition=dict(x=8,y=4), restBeforePotionSeconds=20),
                    clock=lambda:136, last_kill_at=(55,100), health_limits=lambda:dict(start=461,resume=920),
                    host=Mock(), explain=Mock())
                snap = dict(map=55,player=dict(X=4,Y=4,Hp=800,MaxHp=920,Sitting=True),
                            nearby=dict(npcs=[]), safety=dict(immediateDanger=False))
                scout_destination(farmer,snap)
                farmer.host.request.assert_not_called()
                farmer.host.diagnostic.assert_called_once()
                if end=="tick":
                    snap["player"]["Hp"] += 36
                elif end=="deadline":
                    farmer.clock=lambda:151
                else:
                    snap["nearby"]["npcs"]=[dict(Id=1,X=4,Y=5,aggressive=True,dead=False)]
                scout_destination(farmer,snap)
                if end=="threat":
                    farmer.host.request.assert_not_called()
                else:
                    farmer.host.request.assert_called_once_with(dict(op="refresh",mapId=55))

    def test_empty_hold_waits_after_a_kill_before_refresh_and_scout(self):
        from unittest.mock import Mock
        from playthrough.automation.farming.areas import scout_destination
        farmer=SimpleNamespace(profile=dict(fixedCornerPull=True,emptyScoutDelaySeconds=40,
            combatPosition=dict(x=31,y=9),scoutPosition=dict(x=32,y=15)),health_limits=lambda:dict(resume=920),
            last_kill_at=(1178,100),clock=lambda:130,explain=Mock(),host=Mock())
        snap=dict(map=1178,player=dict(X=31,Y=9,Hp=920),nearby=dict(npcs=[]))
        self.assertIsNone(scout_destination(farmer,snap))
        farmer.host.request.assert_not_called()
        farmer.clock=lambda:141
        self.assertIsNone(scout_destination(farmer,snap))
        farmer.host.request.assert_called_once_with(dict(op='refresh',mapId=1178))

    def test_injured_pull_ready_hunter_can_scout_after_kill_when_hold_cannot_heal(self):
        from unittest.mock import Mock
        from playthrough.automation.farming.areas import scout_destination
        farmer = SimpleNamespace(profile=dict(fixedCornerPull=True,minPullHealthPercent=85,
            emptyScoutDelaySeconds=18,combatPosition=dict(x=31,y=9),scoutPosition=dict(x=32,y=15)),
            health_limits=lambda:dict(start=461,resume=920),last_kill_at=(1178,100),clock=lambda:106,
            safe_rest_site=Mock(return_value=False),host=Mock(),explain=Mock())
        snap=dict(map=1178,player=dict(X=31,Y=9,Hp=885,MaxHp=920,Sitting=False),
                  safety=dict(immediateDanger=False),nearby=dict(npcs=[]))
        scout_destination(farmer,snap)
        farmer.host.request.assert_called_once_with(dict(op='refresh',mapId=1178))
        farmer.host.reset_mock()
        farmer.safe_rest_site.return_value=True
        scout_destination(farmer,snap)
        farmer.host.request.assert_not_called()

    def test_scout_dispatch_uses_same_floor_as_selection(self):
        from unittest.mock import Mock
        from playthrough.automation.farming.movement import reposition
        snap=dict(player=dict(X=31,Y=9,Hp=829,MaxHp=920,Sitting=False))
        farmer=SimpleNamespace(profile=dict(minPullHealthPercent=85,fixedCornerPull=True),
            flow=SimpleNamespace(healing_to_resume=False),state=Mock(return_value=snap),walk=Mock(),
            reset_positioning=Mock(),health_limits=lambda:dict(start=461,resume=920),clock=lambda:100)
        destination=dict(x=32,y=15,nextX=31,nextY=10,steps=1)
        self.assertTrue(reposition(farmer,destination))
        farmer.walk.assert_called_once_with(dict(x=31,y=10,directStep=True,useDash=False),snapshot=snap)
        farmer.flow.healing_to_resume=True
        self.assertFalse(reposition(farmer,destination))
        self.assertEqual(farmer.walk.call_count,1)

    def test_rejected_fixed_scout_edge_backs_off_then_refreshes(self):
        from unittest.mock import Mock
        from playthrough.automation.farming.areas import scout_destination
        from playthrough.automation.farming.movement import reposition, no_route
        from playthrough.automation.farming.outcomes import ActionError
        snap=dict(map=1178, player=dict(X=31,Y=9,Hp=920,MaxHp=920,Sitting=False), nearby=dict(npcs=[]))
        farmer=SimpleNamespace(profile=dict(fixedCornerPull=True,scoutPosition=dict(x=32,y=19)),
            state=Mock(return_value=snap), health_limits=lambda:dict(resume=920), clock=lambda:100,
            walk=Mock(side_effect=ActionError("walk",dict(status="blocked",reasonCode="route-unreachable"))),
            explain=Mock(), no_route=no_route, reset_positioning=Mock(), host=Mock(), area_refresh_after=155)
        self.assertFalse(reposition(farmer,dict(nextX=31,nextY=10),snapshot=snap))
        self.assertIsNone(scout_destination(farmer,snap))
        farmer.host.request.assert_not_called()
        farmer.clock=lambda:120
        self.assertIsNone(scout_destination(farmer,snap))
        farmer.host.request.assert_called_once_with(dict(op="refresh",mapId=1178))

    def test_only_recent_confirmed_kill_with_no_live_actor_can_settle(self):
        from playthrough.automation.farming.resting import settling_kill
        farmer=SimpleNamespace(last_kill_at=(55,10),clock=lambda:11)
        snap=dict(map=55,player=dict(Hp=732),nearby=dict(npcs=[dict(dead=True)]))
        self.assertTrue(settling_kill(farmer,snap,461))
        self.assertFalse(settling_kill(farmer,snap,732))
        self.assertFalse(settling_kill(farmer,dict(snap,map=56),461))
        self.assertFalse(settling_kill(farmer,dict(snap,nearby={}),461))
        self.assertFalse(settling_kill(farmer,dict(snap,nearby=dict(npcs=[dict(dead=False)])),461))
        farmer.clock=lambda:13
        self.assertFalse(settling_kill(farmer,snap,461))

    def test_fixed_pull_return_uses_one_checked_tile_toward_hold(self):
        from playthrough.automation.farming.areas import scout_destination
        floor={(x,2) for x in range(1,9)}
        m=Metadata(10,6,{(x,y):1 for x in range(10) for y in range(6) if (x,y) not in floor},[],False)
        farmer=SimpleNamespace(profile=dict(fixedCornerPull=True,combatPosition=dict(x=1,y=2),
            scoutPosition=dict(x=6,y=2)), area_return_pending=True, health_limits=lambda:dict(resume=100))
        snap=dict(map=55,player=dict(X=5,Y=2,Hp=100),nearby=dict(npcs=[]))
        with patch('playthrough.automation.farming.areas.CostModel',return_value=SimpleNamespace(metadata=lambda mid:(None,None,m,None))):
            self.assertEqual(scout_destination(farmer,snap),dict(x=1,y=2,nextX=4,nextY=2,steps=1))
            snap['nearby']['npcs']=[dict(Id=7,X=3,Y=2,aggressive=True)]
            self.assertIsNone(scout_destination(farmer,snap))

    def test_lower_hall_return_reaches_west_aisle_before_turning_north(self):
        from playthrough.automation.farming.areas import scout_destination, outside_pull_area
        m=Metadata(50,105,{},[],False)
        p=dict(mapId=666,fixedCornerPull=True,combatPosition=dict(x=28,y=58),scoutPosition=dict(x=20,y=65))
        farmer=SimpleNamespace(profile=p,area_return_pending=True,health_limits=lambda:dict(resume=920))
        snapshot=dict(map=666,player=dict(X=24,Y=87,Hp=920),nearby=dict(npcs=[]))
        with patch('playthrough.automation.farming.areas.CostModel',return_value=SimpleNamespace(metadata=lambda mid:(None,None,m,None))):
            self.assertTrue(outside_pull_area(p,snapshot))
            point=scout_destination(farmer,snapshot)
            self.assertEqual((point['nextX'],point['nextY']),(23,87))
            snapshot['player'].update(X=9,Y=87)
            point=scout_destination(farmer,snapshot)
            self.assertEqual((point['nextX'],point['nextY']),(9,86))
            snapshot['player'].update(X=20,Y=65)
            self.assertFalse(outside_pull_area(p,snapshot))

    def test_escape_across_hall_passage_can_route_back_without_crossing_spikes(self):
        from playthrough.automation.farming.areas import scout_destination
        tiles={(x,y):1 for x in range(10) for y in range(6) if y!=2 or x not in range(1,9)}
        tiles[4,2]=14
        m=Metadata(10,6,tiles,[],False)
        farmer=SimpleNamespace(profile=dict(fixedCornerPull=True,combatPosition=dict(x=1,y=2),
            scoutPosition=dict(x=6,y=2)),area_return_pending=True,health_limits=lambda:dict(resume=100))
        snap=dict(map=666,player=dict(X=5,Y=2,Hp=100),nearby=dict(npcs=[]))
        with patch('playthrough.automation.farming.areas.CostModel',return_value=SimpleNamespace(metadata=lambda mid:(None,None,m,None))):
            self.assertEqual(scout_destination(farmer,snap)['nextX'],4)
            m.trap_tiles=frozenset({(4,2)})
            self.assertIsNone(scout_destination(farmer,snap))

    def test_pull_health_preserves_latched_recovery_and_measured_floor(self):
        from playthrough.automation.farming.areas import ready_to_pull
        farmer=SimpleNamespace(profile=dict(minPullHealthPercent=85),flow=SimpleNamespace(healing_to_resume=False),
                               health_limits=lambda:dict(start=461,resume=920))
        player=dict(Hp=817,MaxHp=920)
        self.assertTrue(ready_to_pull(farmer,player))
        self.assertFalse(ready_to_pull(farmer,dict(player,Hp=781)))
        farmer.flow.healing_to_resume=True
        self.assertFalse(ready_to_pull(farmer,player))
        farmer.flow.healing_to_resume=False
        farmer.health_limits=lambda:dict(start=825,resume=920)
        self.assertFalse(ready_to_pull(farmer,player))

    def test_scout_reaches_the_configured_waypoint_instead_of_stopping_short(self):
        from playthrough.automation.farming.areas import scout_destination
        from unittest.mock import Mock
        terrain=Metadata(40,40,{},[],False)
        farmer=SimpleNamespace(profile=dict(scoutPosition=dict(x=32,y=28)),
            health_limits=lambda:dict(resume=100),clock=lambda:10,area_refresh_after=100,
            host=SimpleNamespace(request=Mock()))
        snapshot=dict(map=55,player=dict(X=30,Y=28,Hp=100),nearby=dict(npcs=[]))
        model=SimpleNamespace(metadata=lambda mid:(None,None,terrain,'fixture'))
        with patch('playthrough.automation.farming.areas.CostModel',return_value=model):
            point=scout_destination(farmer,snapshot)
        self.assertEqual((point['nextX'],point['nextY']),(31,28))
        farmer.host.request.assert_not_called()

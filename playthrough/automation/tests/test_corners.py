import copy
import unittest
from unittest.mock import Mock, patch
from playthrough.automation.routing.topology import Metadata, Portal
from playthrough.automation.farming.corners import choose, prepare, bait_step
from playthrough.automation.farming import combat
from playthrough.automation.farming.farmer import Farmer
from playthrough.automation.farming.outcomes import FightKind
from playthrough.automation.farming.profiles import validate
from playthrough.automation.tests.test_farm import Host, state, profile


def terrain(floor):
    return Metadata(9,9,{(x,y):1 for x in range(9) for y in range(9) if (x,y) not in floor},[],False)


def scene(x=4,y=4):
    return dict(player=dict(X=x,Y=y),nearby=dict(npcs=[]))


class Corners(unittest.TestCase):
    def test_straight_pull_uses_two_tiles_only_when_facing_away_from_pressure(self):
        from playthrough.automation.farming.corners import corner_stride
        snapshot = scene(3,4)
        snapshot['player']['Direction'] = 3
        path = ((4,4),(5,4),(6,4))
        self.assertEqual(corner_stride(snapshot,path), (5,4))
        self.assertIsNone(corner_stride(snapshot,path[:2]))
        self.assertIsNone(corner_stride(snapshot,((4,4),(4,5),(5,5))))
        snapshot['nearby']['npcs'] = [dict(X=6,Y=4,aggressive=True)]
        self.assertIsNone(corner_stride(snapshot,path))
        snapshot['nearby']['npcs'][0]['X'] = 2
        self.assertEqual(corner_stride(snapshot,path), (5,4))

    def test_every_approach_step_rejects_fatal_pocket_with_pack(self):
        from playthrough.automation.farming.corners import navigation
        floor={(39,46),(40,46),(40,45),(39,45),(38,45),(39,47),(38,46),(38,47)}
        m=Metadata(43,49,{(x,y):1 for x in range(43) for y in range(49) if (x,y) not in floor},[],False)
        target=dict(Id=34,DefinitionId=838,X=39,Y=47,aggressive=True,walkBlocking=True)
        s=scene(39,46);s['nearby']['npcs']=[target,dict(Id=33,X=38,Y=45,aggressive=True,walkBlocking=True)]
        _,_,step,_=navigation(m,s,target)
        self.assertFalse(step((40,46)))

    def test_closing_pack_cannot_make_a_two_entry_corner_eligible(self):
        m=terrain({(4,4),(5,4),(5,5),(4,5)})
        s=scene(4,4)
        s['nearby']['npcs']=[dict(Id=2,X=4,Y=3,aggressive=True,walkBlocking=True)]
        self.assertIsNone(choose(m,s,dict(Id=1,X=4,Y=5)))

    def test_one_entry_hold_is_not_rejected_for_enemy_behind_corner_wall(self):
        m=terrain({(4,4),(5,4),(5,3),(6,3)})
        s=scene(4,4)
        s['nearby']['npcs']=[dict(Id=1,X=5,Y=4,aggressive=True,walkBlocking=True),
                             dict(Id=2,X=5,Y=3,aggressive=True,walkBlocking=True)]
        result=choose(m,s,dict(Id=1,X=5,Y=4),preferred=(4,4))
        self.assertEqual((result['x'],result['y'],result['openings']),(4,4,1))

    def test_overrun_is_remembered_even_when_no_damage_was_taken(self):
        farmer=Farmer(Host(),profile(),60,clock=lambda:10)
        farmer.corner_anchor=(4,4)
        combat.record_result(farmer,'fight',dict(holdPosition=True,x=4,y=4),
                             dict(status='blocked',reasonCode='corner-overrun'))
        self.assertIsNone(farmer.corner_anchor)
        self.assertEqual(farmer.blocked_corners[(4,4)],70)
        self.assertEqual(farmer.blocked_corners[(3,4)],70)
        m=terrain({(x,4) for x in range(1,8)})
        result=choose(m,scene(),dict(Id=1,X=4,Y=3),excluded=farmer.blocked_corners)
        self.assertNotIn((result['x'],result['y']),farmer.blocked_corners)

    def test_unrelated_refusal_does_not_blacklist_a_corner(self):
        farmer=Farmer(Host(),profile(),60)
        combat.record_result(farmer,'fight',dict(holdPosition=True,x=4,y=4),
                             dict(status='blocked',reasonCode='target-contested'))
        self.assertEqual(farmer.blocked_corners,{})

    def test_bait_routes_around_a_portal_instead_of_repeating_refused_shortcut(self):
        m=Metadata(9,9,{},[Portal(4,4,0,0,0,2,1,1,0)],False)
        s=scene(7,4);target=dict(Id=7,X=1,Y=4)
        for _ in range(12):
            if abs(s['player']['X']-1)+abs(s['player']['Y']-4)<=2:break
            step=bait_step(m,s,target)
            self.assertIsNotNone(step)
            self.assertGreater(abs(step[0]-4)+abs(step[1]-4),1)
            s['player'].update(X=step[0],Y=step[1])
        self.assertLessEqual(abs(s['player']['X']-1)+abs(s['player']['Y']-4),2)

    def test_dead_end_is_preferred_over_two_openings(self):
        m=terrain({(x,4) for x in range(1,8)})
        result=choose(m,scene(),dict(Id=1,X=4,Y=3))
        self.assertEqual(result['openings'],1)
        self.assertIn(result['x'],(1,7))
        self.assertEqual(abs(result['next'][0]-4)+abs(result['next'][1]-4),1)

    def test_stays_at_existing_corner(self):
        m=terrain({(x,4) for x in range(1,8)})
        result=choose(m,scene(1,4),dict(Id=1,X=4,Y=4),preferred=(1,4))
        self.assertIsNone(result['next'])

    def test_safe_anchor_is_retained_when_farther_area_has_lower_exposure(self):
        floor={(x,y) for x in range(1,11) for y in range(1,6) if x in (1,10) or y in (1,5)}
        m=Metadata(12,7,{(x,y):1 for x in range(12) for y in range(7) if (x,y) not in floor},[],False)
        s=scene(1,1);s['nearby']['npcs']=[dict(Id=2,X=8,Y=1,aggressive=True,walkBlocking=True)]
        result=choose(m,s,dict(Id=1,X=1,Y=2),preferred=(1,1))
        self.assertEqual((result['x'],result['y']),(1,1))
        self.assertEqual(result['nearbyThreats'],1)

    def test_searches_beyond_combat_range_for_single_approach(self):
        # Hub entry is over twelve steps from useful dead ends. A nearby
        # two-opening bend must not hide a reachable one-opening site.
        m=Metadata(60,9,{(x,y):1 for x in range(60) for y in range(9) if y!=4 or x<1 or x>55},[],False)
        result=choose(m,scene(20,4),dict(Id=1,X=21,Y=4))
        self.assertEqual((result['x'],result['y'],result['openings']),(1,4,1))

    def test_avoids_portals_and_hazard_shortcuts(self):
        m=terrain({(x,4) for x in range(1,8)})
        m.tiles[5,4]=20
        result=choose(m,scene(),dict(Id=1,X=4,Y=3))
        self.assertLess(result['next'][0],4)
        m.portals=[Portal(1,4,0,0,0,2,1,1,0)]
        self.assertIsNone(choose(m,scene(),dict(Id=1,X=4,Y=3),excluded={(3,4),(4,4)}))

    def test_stacked_monsters_are_counted_individually(self):
        m=terrain({(x,4) for x in range(1,8)})
        s=scene();s['nearby']['npcs']=[dict(Id=i,X=2,Y=4,aggressive=True,walkBlocking=True) for i in (2,3)]
        result=choose(m,s,dict(Id=1,X=4,Y=3))
        self.assertIsNone(result)  # A stacked pack makes either one-way corridor unsafe.

    def test_failed_corner_is_not_reselected(self):
        m=terrain({(x,4) for x in range(1,8)})
        result=choose(m,scene(),dict(Id=1,X=4,Y=3),excluded={(1,4),(7,4)})
        self.assertEqual(result['openings'],2)

    def test_no_corner_does_not_charge_open_space(self):
        self.assertIsNone(choose(Metadata(30,30,{},[],False),scene(15,15),dict(Id=1,X=16,Y=15),radius=4))

    def test_corner_fight_holds_instead_of_approaching(self):
        p=profile();p.update(combatMode='melee',cornerMelee=True)
        host=Host();farmer=Farmer(host,p,60)
        with patch('playthrough.automation.farming.corners.prepare',return_value=dict(x=2,y=2,holdPosition=True)):
            result=combat.fight(farmer,dict(Id=7,DefinitionId=12,steps=20))
        command=next(c for c in host.sent if c['op']=='fight')
        self.assertTrue(command['holdPosition'])
        self.assertNotIn('approachOnly',command)
        self.assertEqual(result.kind,FightKind.KILLED)

    def test_positioning_does_not_credit_a_kill(self):
        p=profile();p.update(combatMode='melee',cornerMelee=True)
        host=Host();farmer=Farmer(host,p,60)
        with patch('playthrough.automation.farming.corners.prepare',return_value=None):
            result=combat.fight(farmer,dict(Id=7,DefinitionId=12))
        self.assertEqual(result.kind,FightKind.APPROACHED)
        self.assertEqual(farmer.kills,0)
        self.assertFalse(any(c['op']=='fight' for c in host.sent))

    def test_selector_without_coordinates_binds_fresh_actor_and_steps_directly(self):
        s=state();s['nearby']['npcs']=[dict(Id=7,DefinitionId=12,X=5,Y=2,dead=False,aggressive=True,followingPlayer=True)]
        host=Host(s);farmer=Farmer(host,profile(),60)
        m=terrain({(x,2) for x in range(1,8)})
        with patch('playthrough.automation.farming.corners.CostModel') as model, patch.object(farmer,'walk') as walk:
            model.return_value.metadata.return_value=(None,None,m,None)
            self.assertIsNone(prepare(farmer,dict(Id=7,DefinitionId=12)))
        self.assertEqual(walk.call_args.args[0],dict(x=1,y=2,directStep=True,useDash=False))
        self.assertEqual(farmer.approach_target,7)

    def test_corner_policy_is_only_for_explicit_melee(self):
        p=profile();p.update(combatMode='melee',cornerMelee=True);validate(p)
        for value,mode in ((1,'melee'),(True,'ranged')):
            p.update(cornerMelee=value,combatMode=mode)
            with self.assertRaises(Exception):validate(p)

    def test_distant_idle_target_gets_committed_bait_before_return(self):
        s=state();s['player'].update(X=1,Y=2)
        s['nearby']['npcs']=[dict(Id=7,DefinitionId=12,X=18,Y=2,dead=False,aggressive=True)]
        farmer=Farmer(Host(s),profile(),60)
        m=Metadata(22,5,{(x,y):1 for x in range(22) for y in range(5) if y!=2 or x<1 or x>20},[],False)
        selector=dict(Id=7,DefinitionId=12,nextX=2,nextY=2)
        with patch('playthrough.automation.farming.corners.CostModel') as model,patch.object(farmer,'walk') as walk:
            model.return_value.metadata.return_value=(None,None,m,None)
            self.assertIsNone(prepare(farmer,selector))
            self.assertEqual(farmer.corner_bait,dict(target=7,steps=1))
            self.assertIsNone(prepare(farmer,selector))
            self.assertEqual(walk.call_count,2)
            self.assertEqual(walk.call_args.args[0],dict(x=2,y=2,directStep=True,useDash=False))
            self.assertEqual(farmer.corner_bait['steps'],2)

    def test_full_health_approaches_visible_idle_enemy_before_retreating_to_corner(self):
        # The live loop selected a distant actor, walked away to its corner,
        # lost visibility, and rested at full HP. Bind the population actor
        # first and move toward it even when the reviewed corner is behind us.
        s=state();s['player'].update(X=10,Y=2,Hp=s['player']['MaxHp'])
        s['nearby']['npcs']=[]
        live=dict(Id=7,DefinitionId=12,X=25,Y=2,dead=False,followingPlayer=False)
        farmer=Farmer(Host(s),profile(),60)
        m=Metadata(32,5,{(x,y):1 for x in range(32) for y in range(5) if y!=2 or x<1 or x>30},[],False)
        with patch.object(farmer,'state',return_value=s),patch.object(farmer.host,'request',return_value=dict(status='observed',changes=dict(npcs=[live]))),patch('playthrough.automation.farming.corners.CostModel') as model,patch.object(farmer,'walk') as walk:
            model.return_value.metadata.return_value=(None,None,m,None)
            self.assertIsNone(prepare(farmer,dict(Id=7,DefinitionId=12)))
        self.assertEqual(farmer.corner_anchor,(1,2))
        self.assertEqual(walk.call_args.args[0],dict(x=11,y=2,directStep=True,useDash=False))
        self.assertEqual(farmer.approach_target,7)

    def test_idle_enemy_is_not_baited_without_a_reachable_defensive_anchor(self):
        s=state();s['nearby']['npcs']=[dict(Id=7,DefinitionId=12,X=15,Y=2,dead=False)]
        farmer=Farmer(Host(s),profile(),60)
        with patch('playthrough.automation.farming.corners.CostModel') as model,patch('playthrough.automation.farming.corners.choose',return_value=None),patch.object(farmer,'walk') as walk:
            model.return_value.metadata.return_value=(None,None,terrain({(2,2)}),None)
            self.assertIsNone(prepare(farmer,dict(Id=7,DefinitionId=12)))
        walk.assert_not_called()
        self.assertIsNone(farmer.corner_bait)

    def test_single_pursuer_can_close_during_return_without_stalling_or_waiting_in_danger(self):
        s=state();s['player'].update(X=5,Y=2,Hp=920,MaxHp=920)
        s['safety']={'immediateDanger':False}
        target=dict(Id=7,DefinitionId=12,X=12,Y=2,aggressive=True,followingPlayer=True)
        s['nearby']['npcs']=[target]
        p=dict(profile(),fixedCornerPull=True,minPullHealthPercent=85,
               combatPosition=dict(x=1,y=2),scoutPosition=dict(x=12,y=2))
        now=[10.]
        farmer=Farmer(Host(s),p,60,clock=lambda:now[0])
        m=Metadata(16,5,{(x,y):1 for x in range(16) for y in range(5) if y!=2 or x<1 or x>14},[],False)
        with patch('playthrough.automation.farming.corners.CostModel') as model,patch.object(farmer,'walk') as walk:
            model.return_value.metadata.return_value=(None,None,m,None)
            prepare(farmer,target,snapshot=s)
            walk.assert_not_called()
            now[0]+=2
            prepare(farmer,target,snapshot=s)
            walk.assert_called_once()
            s['player']['X']=4
            s['safety']['immediateDanger']=True
            prepare(farmer,target,snapshot=s)
            self.assertEqual(walk.call_count,2)

    def test_distant_pursuing_target_is_waited_for_at_anchor(self):
        s=state();s['player'].update(X=1,Y=2)
        s['nearby']['npcs']=[dict(Id=7,DefinitionId=12,X=18,Y=2,dead=False,aggressive=True,followingPlayer=True)]
        farmer=Farmer(Host(s),profile(),60)
        m=Metadata(22,5,{(x,y):1 for x in range(22) for y in range(5) if y!=2 or x<1 or x>20},[],False)
        with patch('playthrough.automation.farming.corners.CostModel') as model:
            model.return_value.metadata.return_value=(None,None,m,None)
            self.assertEqual(prepare(farmer,dict(Id=7,DefinitionId=12)),dict(x=1,y=2,holdPosition=True))

    def test_bait_does_not_turn_back_at_eight_tiles_without_pursuit(self):
        s=state();s['player'].update(X=1,Y=2)
        s['nearby']['npcs']=[dict(Id=7,DefinitionId=12,X=9,Y=2,dead=False,aggressive=True)]
        farmer=Farmer(Host(s),profile(),60)
        farmer.corner_map=s['map'];farmer.corner_bait=dict(target=7,steps=3)
        m=terrain({(x,2) for x in range(1,8)})
        with patch('playthrough.automation.farming.corners.CostModel') as model,patch.object(farmer,'walk') as walk:
            model.return_value.metadata.return_value=(None,None,m,None)
            prepare(farmer,dict(Id=7,DefinitionId=12,nextX=2,nextY=2))
            walk.assert_called_once()
            self.assertEqual(farmer.corner_bait['steps'],4)

    def test_bait_pauses_to_observe_pursuit_before_approaching_closer(self):
        s=state();s['player'].update(X=1,Y=2)
        s['nearby']['npcs']=[dict(Id=7,DefinitionId=12,X=7,Y=2,dead=False,aggressive=True)]
        farmer=Farmer(Host(s),profile(),60)
        farmer.corner_map=s['map'];farmer.corner_bait=dict(target=7,steps=3)
        m=terrain({(x,2) for x in range(1,8)})
        with patch('playthrough.automation.farming.corners.CostModel') as model,patch.object(farmer,'walk') as walk:
            model.return_value.metadata.return_value=(None,None,m,None)
            prepare(farmer,dict(Id=7,DefinitionId=12,nextX=2,nextY=2))
            walk.assert_not_called()
            self.assertIn('watching',farmer.corner_bait)

    def test_adjacent_lane_after_a_kill_gets_a_held_fight_before_pursuit_is_reported(self):
        s=state();s['player'].update(X=1,Y=2)
        s['nearby']['npcs']=[dict(Id=7,DefinitionId=12,X=4,Y=2,dead=False,aggressive=True,followingPlayer=False)]
        p=dict(profile(),combatPosition=dict(x=1,y=2),fixedCornerPull=True,scoutPosition=dict(x=6,y=2))
        farmer=Farmer(Host(s),p,60)
        with patch('playthrough.automation.farming.corners.CostModel') as model, patch.object(farmer,'walk') as walk:
            model.return_value.metadata.return_value=(None,None,terrain({(x,2) for x in range(1,8)}),None)
            self.assertEqual(prepare(farmer,dict(Id=7,DefinitionId=12)),dict(x=1,y=2,holdPosition=True))
            walk.assert_not_called()

    def test_fixed_hold_baits_a_visible_enemy_that_is_not_following(self):
        s=state();s['player'].update(X=1,Y=2)
        s['nearby']['npcs']=[dict(Id=7,DefinitionId=12,X=9,Y=2,dead=False,aggressive=True,followingPlayer=False)]
        p=profile();p['combatPosition']=dict(x=1,y=2)
        farmer=Farmer(Host(s),p,60)
        m=terrain({(x,2) for x in range(1,11)})
        with patch('playthrough.automation.farming.corners.CostModel') as model,patch.object(farmer,'walk') as walk:
            model.return_value.metadata.return_value=(None,None,m,None)
            self.assertIsNone(prepare(farmer,dict(Id=7,DefinitionId=12)))
            walk.assert_called_once()
            self.assertEqual(walk.call_args.args[0],dict(x=2,y=2,directStep=True,useDash=False))

    def test_reachable_idle_enemy_below_pull_floor_triggers_recovery_at_hold(self):
        s = state()
        s['player'].update(X=1, Y=2, Hp=741, MaxHp=920)
        s['safety'] = {'immediateDanger': False}
        enemy = dict(Id=27, DefinitionId=838, X=9, Y=2, aggressive=True, dead=False)
        s['nearby']['npcs'] = [enemy]
        p = dict(profile(), fixedCornerPull=True, minPullHealthPercent=85,
                 combatPosition=dict(x=1,y=2), scoutPosition=dict(x=6,y=2))
        farmer = Farmer(Host(s), p, 60)
        with patch('playthrough.automation.farming.corners.CostModel') as model, patch.object(
                farmer,'recover') as recover, patch.object(farmer,'exclude_target') as exclude:
            model.return_value.metadata.return_value = (None,None,terrain({(x,2) for x in range(1,11)}),None)
            self.assertIsNone(prepare(farmer, enemy))
            recover.assert_called_once()
            self.assertEqual(recover.call_args.kwargs, {'for_pull': True})
            exclude.assert_not_called()

    def test_last_hit_does_not_defer_an_incoming_primary_at_the_hold(self):
        s = state()
        s['player'].update(X=1,Y=2,Hp=727,MaxHp=940)
        s['safety'] = dict(immediateDanger=True)
        p = dict(profile(),fixedCornerPull=True,minPullHealthPercent=85,emergencyMelee=True,
                 combatPosition=dict(x=1,y=2),scoutPosition=dict(x=6,y=2))
        enemy = dict(Id=27,DefinitionId=p['monsterDefinitionId'],X=8,Y=2,aggressive=True,dead=False)
        s['nearby']['npcs'] = [enemy]
        farmer = Farmer(Host(s),p,60,clock=lambda:10)
        farmer.last_kill_at = (s['map'],9)
        farmer.health_limits = lambda:dict(start=471,reserve=470,resume=940)
        farmer.host.cancelled.wait = Mock()
        with patch('playthrough.automation.farming.corners.CostModel') as model, patch.object(
                farmer,'walk') as walk, patch.object(farmer,'exclude_target') as exclude:
            model.return_value.metadata.return_value = (None,None,terrain({(x,2) for x in range(1,9)}),None)
            self.assertIsNone(prepare(farmer,enemy,snapshot=s))
            farmer.host.cancelled.wait.assert_called_once_with(.1)
            enemy['X']=4
            self.assertEqual(prepare(farmer,enemy,snapshot=s),dict(x=1,y=2,holdPosition=True))
            walk.assert_not_called()
            exclude.assert_not_called()
            enemy['X']=8
            farmer.last_kill_at = (s['map'],7)
            self.assertIsNone(prepare(farmer,enemy,snapshot=s))
            exclude.assert_called_once_with(27,5)

    def test_completed_batches_share_health_progress_budget_for_the_same_live_enemy(self):
        from types import SimpleNamespace
        farmer = SimpleNamespace(clock=lambda: 9)
        target = dict(Id=7, DefinitionId=838)
        s = dict(map=1178, scene=1)
        event = dict(targetId=7, definitionId=838, targetDead=False, targetHpPercent=10,
                     attacks=12, elapsedMs=8500, noHealthProgressMs=8500)
        self.assertFalse(combat.stalled_attack_batches(farmer,target,s,event))
        farmer.clock = lambda: 18
        self.assertTrue(combat.stalled_attack_batches(farmer,target,s,event))
        self.assertFalse(combat.stalled_attack_batches(farmer,target,s,event))
        farmer.clock = lambda: 27
        self.assertFalse(combat.stalled_attack_batches(farmer,target,s,dict(event,noHealthProgressMs=100)))

    def test_visible_pull_can_cross_scout_radius_then_returns_at_configured_limit(self):
        player = state()
        player['player'].update(X=4, Y=2)
        target = dict(Id=7, DefinitionId=12, X=12, Y=2, aggressive=True, dead=False)
        player['nearby']['npcs'] = [target]
        p = dict(profile(),fixedCornerPull=True,combatPosition=dict(x=1,y=2),
                 scoutPosition=dict(x=4,y=2),pullRadius=4)
        farmer = Farmer(Host(player),p,60)
        with patch('playthrough.automation.farming.corners.CostModel') as model, patch.object(
                farmer,'walk') as walk, patch.object(farmer,'exclude_target'):
            model.return_value.metadata.return_value = (None,None,terrain({(x,2) for x in range(1,9)}),None)
            prepare(farmer,target,snapshot=player)
            self.assertEqual(walk.call_args.args[0]['x'],5)
            player['player']['X']=5
            prepare(farmer,target,snapshot=player)
            self.assertTrue(farmer.area_return_pending)
            prepare(farmer,target,snapshot=player)
            self.assertEqual(walk.call_args.args[0]['x'],4)

    def test_fixed_pull_rejects_substitute_corner(self):
        m = terrain({(x,2) for x in range(1,8)})
        target = dict(Id=7,X=5,Y=2)
        self.assertIsNone(choose(m,scene(2,2),target,preferred=(1,2),excluded={(1,2)},fixed=True))
        self.assertEqual(choose(m,scene(2,2),target,preferred=(1,2),excluded={(1,2)})['x'],7)

    def test_fixed_pull_does_not_rebait_injured_or_with_an_add(self):
        for injured in (True,False):
            s=state();s['player'].update(X=1,Y=2)
            s['player']['Hp']=s['player']['MaxHp']-int(injured)
            s['nearby']['npcs']=[dict(Id=7,DefinitionId=12,X=8,Y=2,aggressive=True)]
            if not injured:
                s['nearby']['npcs'].append(dict(Id=8,DefinitionId=13,X=4,Y=2,aggressive=True,followingPlayer=True))
            p=profile();p.update(fixedCornerPull=True,combatPosition=dict(x=1,y=2),scoutPosition=dict(x=6,y=2))
            farmer=Farmer(Host(s),p,60)
            with patch('playthrough.automation.farming.corners.CostModel') as model,patch.object(farmer,'walk') as walk,patch.object(farmer,'health_limits',return_value={'resume':s['player']['MaxHp'],'reserve':1}):
                model.return_value.metadata.return_value=(None,None,terrain({(x,2) for x in range(1,9)}),None)
                self.assertIsNone(prepare(farmer,dict(Id=7,DefinitionId=12)))
                walk.assert_not_called()

    def test_fixed_hold_stays_for_nearby_or_following_enemy(self):
        for x,following in [(9,True),(2,False)]:
            with self.subTest(x=x,following=following):
                s=state();s['player'].update(X=1,Y=2)
                s['nearby']['npcs']=[dict(Id=7,DefinitionId=12,X=x,Y=2,dead=False,aggressive=True,followingPlayer=following)]
                p=profile();p['combatPosition']=dict(x=1,y=2)
                farmer=Farmer(Host(s),p,60);m=terrain({(x,2) for x in range(1,11)})
                with patch('playthrough.automation.farming.corners.CostModel') as model,patch.object(farmer,'walk') as walk:
                    model.return_value.metadata.return_value=(None,None,m,None)
                    self.assertEqual(prepare(farmer,dict(Id=7,DefinitionId=12)),dict(x=1,y=2,holdPosition=True))
                    walk.assert_not_called()

    def test_bait_detours_around_sparse_traps_on_ordinary_floor(self):
        m=Metadata(9,9,{},[],False,trap_tiles=frozenset({(4,4)}))
        s=scene(5,4);target=dict(Id=7,X=1,Y=4)
        self.assertNotEqual(bait_step(m,s,target),(4,4))
        from playthrough.automation.farming.corners import navigation
        _,ground,_,_=navigation(m,s,target)
        self.assertFalse(ground((4,4)))

    def test_unknown_trap_layer_does_not_authorize_corner_movement(self):
        m=terrain({(x,4) for x in range(1,8)});m.trap_tiles=None
        self.assertIsNone(choose(m,scene(),dict(Id=1,X=6,Y=4)))
        self.assertIsNone(bait_step(m,scene(),dict(Id=1,X=6,Y=4)))

    def test_scouting_reaches_exact_waypoint_while_bait_keeps_standoff(self):
        m=Metadata(9,9,{},[],False)
        s=scene(4,4);target=dict(Id=0,X=6,Y=4)
        self.assertIsNone(bait_step(m,s,target))
        self.assertEqual(bait_step(m,s,target,stop_distance=0),(5,4))
        s['player']['X']=5
        self.assertEqual(bait_step(m,s,target,stop_distance=0),(6,4))
        s['player']['X']=6
        self.assertIsNone(bait_step(m,s,target,stop_distance=0))

    def test_exact_scout_still_refuses_traps_and_occupied_goal(self):
        m=Metadata(9,9,{},[],False,trap_tiles=frozenset({(6,4)}))
        s=scene(5,4);target=dict(Id=0,X=6,Y=4)
        self.assertIsNone(bait_step(m,s,target,stop_distance=0))
        m.trap_tiles=frozenset();s['nearby']['npcs']=[dict(Id=9,X=6,Y=4,walkBlocking=True)]
        self.assertIsNone(bait_step(m,s,target,stop_distance=0))

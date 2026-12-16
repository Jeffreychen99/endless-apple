"""Destructible route blockers are distinct from XP-producing hunt kills."""
import copy
import unittest
from unittest.mock import Mock
from playthrough.automation.routing.obstacles import clear_obstacle, blocking_obstacle
from playthrough.automation.routing.topology import Metadata

STEP = dict(mapId=283, x=16, y=13)

class Tests(unittest.TestCase):
    def host(self, definition=751):
        before=dict(player=dict(X=8,Y=26,Hp=617,MaxHp=720,Sitting=False),
                    nearby=dict(npcs=[dict(Id=3,DefinitionId=definition,X=8,Y=19,dead=False)]),
                    safety=dict(immediateDanger=False),pending={})
        after=copy.deepcopy(before);after['nearby']['npcs']=[]
        host=Mock();host.state.side_effect=[before,after]
        def request(command):
            if command['op']=='observe':
                rows=before['nearby']['npcs'] if host.state.call_count==1 else after['nearby']['npcs']
                return dict(status='observed',changes=dict(npcs=rows))
            return dict(status='unconfirmed')
        host.request.side_effect=request
        return host,before,after

    def test_known_obstacle_replans_from_fresh_occupancy_without_kill_credit(self):
        host,_,_=self.host()
        self.assertTrue(clear_obstacle(host,STEP))
        fights=[call.args[0] for call in host.request.call_args_list if call.args[0]['op']=='fight']
        self.assertEqual(len(fights),1);self.assertEqual(fights[0]['target'],3)
        self.assertEqual(host.state.call_count,2)
        self.assertEqual(host.report.call_args.args[0]['status'],'route-obstacle-unblocked')

    def test_live_unchanged_obstacle_does_not_claim_progress(self):
        host,before,after=self.host();after['nearby']=copy.deepcopy(before['nearby'])
        self.assertFalse(clear_obstacle(host,STEP))

    def test_unknown_entity_or_immediate_danger_never_attacks(self):
        for definition,danger in ((754,False),(751,True)):
            host,before,_=self.host(definition);before['safety']['immediateDanger']=danger
            self.assertFalse(clear_obstacle(host,STEP))
            self.assertFalse(any(c.args[0]['op']=='fight' for c in host.request.call_args_list))

    def test_other_maps_do_not_gain_automatic_combat(self):
        host,_,_=self.host()
        self.assertFalse(clear_obstacle(host,dict(STEP,mapId=680)));host.state.assert_not_called()

    def test_selects_on_route_blocker_instead_of_nearer_off_route_one(self):
        # Two one-tile corridors; the nearby NPC is in a dead-end branch.
        tiles={(x,y):8 for x in range(7) for y in range(5)}
        for point in [(x,2) for x in range(7)]+[(1,1)]:tiles[point]=0
        m=Metadata(7,5,tiles,[],False)
        near=dict(Id=1,DefinitionId=751,X=1,Y=1,dead=False)
        far=dict(Id=2,DefinitionId=752,X=5,Y=2,dead=False)
        self.assertEqual(blocking_obstacle(m,(0,2),(6,2),[near,far],{751,752}),far)
        self.assertIsNone(blocking_obstacle(m,(0,2),(6,2),[dict(far,DefinitionId=754)],{751,752}))

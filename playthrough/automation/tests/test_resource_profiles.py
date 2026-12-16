"""Configured resource collection, exact target selection, and safe simple gathering."""
from playthrough.automation.gathering.tool_resources import ToolResourceJob
import copy
import hashlib
import json
from pathlib import Path
import tempfile
import threading
from types import SimpleNamespace
import unittest
from unittest.mock import patch


from playthrough.automation.gathering import resource_profiles as resources
from playthrough.automation.gathering import runner
from playthrough.automation.gathering import mining_planner
from playthrough.automation.tests import test_mining_flow as flow
from playthrough.automation.tests import test_farm as farming
from playthrough.automation.gathering.dashboard import GatherStatus
from playthrough.automation.common.selection import choose
from playthrough.automation.farming import profiles


def wood_profile():
    return dict({k:v for k,v in resources.DEFAULT_RESOURCE.items() if k!='locations'},id='wood',name='Wood Log',aliases=['lumber'],itemId=498,
                toolItemId=1066,toolName='Wood Axe',yieldWeight=1,mapId=49,mapName='Fixture Forest',
                resourceTypes=[5],baiting=False,returnStrategy='router',nodes=[dict(id=7,x=51,y=8,type=5)])


class ResourceProfileTests(unittest.TestCase):
    def test_explicit_aliases_and_ambiguity(self):
        wood=resources.validate(wood_profile())
        self.assertIs(resources.select([wood],'LUMBER'),wood)
        self.assertIs(resources.select([wood],'498'),wood)
        with self.assertRaises(resources.router.RouteError):resources.select([wood],'iron')
        other=dict(wood,id='wood-other')
        with self.assertRaises(resources.router.RouteError):resources.select([wood,other],'lumber')

    def test_unsafe_or_incomplete_profiles_are_rejected(self):
        for changes in (dict(baiting='false'),dict(mapSha256=''),dict(resourceTypes=[99]),dict(nodes=[]),dict(id='../escape'),dict(toolItemId=0)):
            with self.subTest(changes=changes),self.assertRaises(resources.router.RouteError):resources.validate(dict(wood_profile(),**changes))
        p=wood_profile();p['nodes']*=2
        with self.assertRaises(resources.router.RouteError):resources.validate(p)

    def test_selected_map_hash_is_checked_offline(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d);path=root/'.local/official-0459/data/maps/00049.emf'
            path.parent.mkdir(parents=True);path.write_bytes(b'synthetic forest')
            profile=dict(wood_profile(),mapSha256=hashlib.sha256(path.read_bytes()).hexdigest())
            resources.verify_map(profile,root)
            path.write_bytes(b'changed')
            with self.assertRaises(resources.router.RouteError):resources.verify_map(profile,root)

    def test_simple_resource_uses_selected_tool_nodes_counter_and_map(self):
        fixture=flow.MiningFlowTests();fixture.setUp();self.addCleanup(fixture.doCleanups)
        host=fixture.host;profile=wood_profile()
        host.snapshot['map']=49
        host.snapshot['equipment'][0]['id']=1066
        host.snapshot['inventory']['items'][0]['id']=498
        original=host.request
        def request(command):
            if command.get('section')=='resources':return dict(changes=[dict(Id=7,X=51,Y=8,Type=5,amount=1)])
            if command.get('section')=='mining-approaches':return dict(changes=[dict(node=7,x=50,y=8,direction=3,valid=True,terrainValid=True,steps=0,guardianAttackSteps=33,routeRisk=0)])
            return original(command)
        host.request=request
        args=SimpleNamespace(resource_profile=profile,deadline=300,last_progress=0,goal=0,stop_event=threading.Event())
        status=GatherStatus(0,clock=fixture.clock,profile=profile)
        job=ToolResourceJob(host,args,status,clock=fixture.clock,sleep=fixture.sleep)
        host.diagnostic_sink=job.diagnostic
        job.check();self.assertEqual((job.work['node'],job.work['kind']),(7,'mine'))
        job.work_step()
        self.assertEqual(status.snapshot()['mined'],1)
        self.assertEqual(status.snapshot()['resourceName'],'Wood Log')
        action=next(c for c in host.sent if c['op']=='mine')
        self.assertEqual((action['mapId'],action['resourceTypes']),(49,[5]))
        self.assertIn('resource-wood',job.memory_path.name)
        self.assertFalse(any(c.get('miningLure') for c in host.sent))

    def test_disabling_bait_never_disables_live_danger_checks(self):
        profile=wood_profile();state=dict(player=dict(X=50,Y=8,Hp=430,MaxHp=430))
        nodes=[dict(Id=7,X=51,Y=8,Type=5,amount=1)]
        approaches=[dict(node=7,x=50,y=8,direction=3,valid=True,guardianAttackSteps=0,guardianDistance=1)]
        result=mining_planner.plan_mining(nodes,state,approaches,{},0,resource_profile=profile)
        self.assertEqual((result.kind,result.reason),('wait','guardian'))
        approaches[0]['guardianAttackSteps']=8
        self.assertEqual(mining_planner.plan_mining(nodes,state,approaches,{},0,resource_profile=profile).kind,'work')

    def test_resource_nodes_are_not_assumed_to_match_grimite(self):
        profile=wood_profile()
        with self.assertRaises(resources.router.RouteError):
            mining_planner.plan_mining([dict(Id=7,X=52,Y=8,Type=5,amount=1)],dict(player=dict(X=50,Y=8,Hp=430,MaxHp=430)),
                [dict(node=7,x=50,y=8,direction=3,valid=True)],{},0,resource_profile=profile)


class ExplicitSelectionTests(unittest.TestCase):
    def test_menu_uses_readable_labels_and_keeps_routing_keys_internal(self):
        from playthrough.automation.common.selection import format_choices
        choices=[('43:309','Rooster / Aeven Farmlet'),('392:440','Kelp Fish / Atlantis Big Ocean')]
        text=format_choices(choices)
        self.assertEqual(text,'  1. Rooster / Aeven Farmlet\n  2. Kelp Fish / Atlantis Big Ocean')
        with patch('sys.stdin.isatty',return_value=True):
            self.assertEqual(choose(None,choices,'--monster',lambda _: 'Rooster'),'43:309')
            self.assertEqual(choose(None,choices,'--monster',lambda _: '2'),'392:440')
            self.assertEqual(choose(None,choices,'--monster',lambda _: 'Kelp Fish / Atlantis Big Ocean'),'392:440')

    def test_no_noninteractive_automatic_selection(self):
        with patch('sys.stdin.isatty',return_value=False):
            with self.assertRaisesRegex(ValueError,'--resource'):choose(None,[('wood','Wood')],'--resource')
            self.assertEqual(choose('wood',[('wood','Wood')],'--resource'),'wood')

    def test_double_click_menu_accepts_an_explicit_choice(self):
        with patch('sys.stdin.isatty',return_value=True),patch('builtins.print'):
            self.assertEqual(choose(None,[('wood','Wood'),('iron','Iron')],'--resource',lambda _: '2'),'iron')

    def test_monster_name_or_id_resolves_one_hunt_and_rejects_ambiguity(self):
        a=farming.profile();b=dict(a,mapId=51)
        self.assertIs(profiles.select_monster([a],'Fixture'),a)
        self.assertIs(profiles.select_monster([a],'12'),a)
        self.assertIs(profiles.select_monster([a,b],'51:12'),b)
        with self.assertRaises(profiles.Error):profiles.select_monster([a,b],'Fixture')

    def test_explicit_hunt_is_validated_and_locked_against_auto_switch(self):
        a=farming.profile();b=dict(a,mapId=51,monsterName='Other',monsterDefinitionId=13)
        with tempfile.TemporaryDirectory() as d:
            path=Path(d)/'hunts.json';path.write_text(json.dumps(dict(version=1,defaultHunt='51:13',hunts=[a,b])))
            with patch.object(profiles,'resolve_profile',side_effect=lambda p:p),patch.object(profiles,'maps_match'):
                chosen=profiles.load_profile(path,'Fixture')
        manager=farming.f.HuntManager.__new__(farming.f.HuntManager)
        manager.lock_to(chosen)
        self.assertEqual(manager.select_start(chosen,51)['monsterDefinitionId'],12)
        self.assertEqual([p['monsterDefinitionId'] for p in manager.profiles],[12])
        self.assertEqual(manager.default_hunt,'50:12')

    def test_direct_farmer_run_requires_explicit_monster_before_login(self):
        with patch.object(farming.f.sys,'argv',['farm.py','run','--login-file','unused']),patch('sys.stderr'):
            with self.assertRaises(SystemExit) as stopped:farming.f.main()
        self.assertEqual(stopped.exception.code,2)

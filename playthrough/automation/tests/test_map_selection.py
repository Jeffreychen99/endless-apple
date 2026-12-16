"""Map menus and explicit-map binding never launch a game session."""
import copy
from contextlib import redirect_stdout
from io import StringIO
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch, Mock
from types import SimpleNamespace
from playthrough.automation.common.map_selection import select_map, spawn_sites, closest_area
from playthrough.automation.gathering import resource_profiles
from playthrough.automation.farming import profiles


class CornerReplacementTests(unittest.TestCase):
    def test_replacement_waits_for_recovery_not_between_attack_decisions(self):
        from playthrough.automation.farming import launch
        def snapshot(status):
            return dict(status=status, runId='active', ownerActive=True, stale=False)
        steps = [snapshot(s) for s in ('corner-fighting', 'looting', 'target-ready', 'corner-fighting', 'healing')]
        sleep = Mock()
        with patch.object(launch, 'read_status', side_effect=steps), redirect_stdout(StringIO()):
            self.assertTrue(launch.wait_for_corner_break(lambda: False, sleep=sleep))
        self.assertEqual(sleep.call_count, 4)

    def test_emergency_fight_during_healing_waits_for_confirmed_seat(self):
        from playthrough.automation.farming import launch
        from playthrough.automation.common.status import CompactStatus, read_status
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / 'farm.json'
            status = CompactStatus('farm', path=path, interval=999)
            status.consume('decision', dict(decisionCode='healing'))
            status.consume('event', dict(status='emergency-attack'))
            status.consume('event', dict(status='safe', cause='emergency-loot'))
            fighting = read_status(path)
            self.assertTrue(fighting['guardedCombat'])
            status.consume('command', dict(op='sit', id=21))
            status.consume('event', dict(status='confirmed', id=21))
            seated = read_status(path)
            self.assertFalse(seated['guardedCombat'])
            sleep = Mock()
            with patch.object(launch, 'read_status', side_effect=[fighting, seated]), redirect_stdout(StringIO()):
                self.assertTrue(launch.wait_for_corner_break(lambda: False, sleep=sleep))
            sleep.assert_called_once()

    def test_replacement_cancels_on_change_stop_or_timeout(self):
        from playthrough.automation.farming import launch
        active = dict(status='corner-fighting', runId='active', ownerActive=True, stale=False)
        for change in (dict(runId='new'), dict(ownerActive=False), dict(stale=True), {}):
            later = dict(active, **change)
            with self.subTest(change=change), patch.object(launch, 'read_status', side_effect=[active,later]), redirect_stdout(StringIO()):
                self.assertFalse(launch.wait_for_corner_break(lambda: False, clock=Mock(side_effect=[0,1,76]), sleep=Mock()))
        with patch.object(launch, 'read_status', return_value=active), redirect_stdout(StringIO()):
            self.assertFalse(launch.wait_for_corner_break(lambda: True))

    def test_replacement_ignores_inactive_and_non_corner_runs(self):
        from playthrough.automation.farming import launch
        for state in (dict(stale=True), dict(stale=False,ownerActive=False),
                      dict(stale=False,ownerActive=True,status='healing')):
            with patch.object(launch, 'read_status', return_value=state):
                self.assertTrue(launch.wait_for_corner_break(lambda: False))


class MapSelectionTests(unittest.TestCase):
    def setUp(self):
        self.areas=[dict(mapId=55,mapName='Outlet',nodes=[1,2]),dict(mapId=56,mapName='Woods',nodes=[1,2,3])]

    def select(self,answer):
        output=StringIO()
        with patch('sys.stdin.isatty',return_value=True),redirect_stdout(output):
            selected=select_map(None,self.areas,count=lambda a:len(a['nodes']),unit='nodes',input_fn=lambda _:answer)
        return selected,output.getvalue()

    def test_recommendation_uses_most_nodes_and_enter_selects_it(self):
        selected,text=self.select('')
        self.assertEqual(selected,56)
        self.assertIn('Woods / 3 nodes — recommended',text)
        self.assertNotIn('Outlet / 2 nodes — recommended',text)

    def test_number_and_name_can_override_recommendation(self):
        self.assertEqual(self.select('3')[0],55)
        self.assertEqual(self.select('Outlet')[0],55)

    def test_second_option_defers_closest_choice_until_login(self):
        selected,text=self.select('2')
        self.assertEqual(selected,'closest')
        self.assertIn('2. Closest to character',text)
        self.assertEqual(select_map('closest',self.areas,count=lambda a:1,unit='nodes'),'closest')

    def test_closest_uses_actual_origin_and_skips_paid_routes(self):
        def route(source,target,**kw):
            self.assertEqual(source,13);self.assertEqual(kw['origin'],(24,39))
            kw['report'](dict(expectedSeconds={55:5,56:20,57:1}[target],estimatedFeesEons=1 if target==57 else 0))
        with patch('playthrough.automation.common.map_selection.router.destination_route',side_effect=route):
            self.assertEqual(closest_area([*self.areas,dict(mapId=57)],dict(map=13,player=dict(X=24,Y=39)))['mapId'],55)

    def test_closest_keeps_current_configured_map(self):
        with patch('playthrough.automation.common.map_selection.router.destination_route') as route:
            self.assertEqual(closest_area(self.areas,dict(map=55,player={}))['mapId'],55)
        route.assert_not_called()

    def test_farmer_resolves_closest_once_and_retains_it_on_reconnect(self):
        from playthrough.automation.farming import session
        runner=object.__new__(session.SessionRunner)
        runner.options=SimpleNamespace(map='closest')
        runner.profile=dict(mapId=56,build={})
        runner.manager=Mock(profiles=[dict(mapId=56),dict(mapId=55)])
        runner.host=Mock()
        runner.host.state.return_value=dict(map=13,player=dict(X=24,Y=39))
        runner.report=dict(reconnects=0)
        runner.clock=lambda:0;runner.deadline=100
        selected=dict(mapId=55,build={},locations=[dict(mapId=56)])
        with patch('playthrough.automation.common.map_selection.closest_area',return_value=selected) as closest, \
             patch.object(session,'maps_match'),patch.object(session.route,'emit'), \
             patch.object(session,'create_job',side_effect=RuntimeError('selection completed')):
            for reconnects in (0,1):
                runner.report['reconnects']=reconnects
                with self.assertRaisesRegex(RuntimeError,'selection completed'):runner.prepare_farmer(13)
        closest.assert_called_once()
        self.assertEqual(runner.profile['mapId'],55)
        self.assertNotIn('locations',runner.profile)
        self.assertEqual(runner.manager.lock_to.call_args.args[0]['mapId'],55)

    def test_explicit_map_name_and_id_work_without_prompt(self):
        for query in ('Outlet','55',55):
            self.assertEqual(select_map(query,self.areas,count=lambda a:1,unit='nodes',input_fn=lambda _:self.fail('prompt')),55)

    def test_bad_map_is_rejected_before_execution(self):
        with self.assertRaises(ValueError):select_map('missing',self.areas,count=lambda a:1,unit='nodes')

    def test_noninteractive_omission_preserves_existing_automatic_selection(self):
        with patch('sys.stdin.isatty',return_value=False):
            self.assertIsNone(select_map(None,self.areas,count=lambda a:1,unit='nodes'))

    def test_unknown_spawn_count_is_not_fabricated_as_zero(self):
        output=StringIO()
        with patch('sys.stdin.isatty',return_value=True),redirect_stdout(output):
            selected=select_map(None,self.areas,count=lambda a:None,unit='spawn sites',input_fn=lambda _:'')
        self.assertEqual(selected,55)
        self.assertIn('spawn sites unknown',output.getvalue())
        self.assertNotIn('most spawn sites',output.getvalue())

    def test_gather_selected_map_excludes_alternatives_without_changing_catalog(self):
        profile=dict(id='fixture',mapId=56,mapName='Woods',nodes=[1],locations=self.areas)
        original=copy.deepcopy(profile)
        selected=resource_profiles.at_map(profile,55)
        self.assertEqual(selected['mapId'],55)
        self.assertNotIn('locations',selected)
        self.assertEqual(profile,original)
        with self.assertRaises(resource_profiles.router.RouteError):resource_profiles.at_map(profile,99)

    def test_hunt_selected_map_excludes_automatic_switching(self):
        root=dict(mapId=56,locations=[dict(mapId=55)])
        with patch.object(profiles,'_load_profile',return_value=root):
            self.assertEqual(profiles.load_profile(Path('unused'),'target',55),dict(mapId=55))
            with self.assertRaises(profiles.Error):profiles.load_profile(Path('unused'),'target',99)
        self.assertIn('locations',root)

    def test_missing_map_has_unknown_spawn_count(self):
        with tempfile.TemporaryDirectory() as folder:
            self.assertIsNone(spawn_sites(dict(mapId=999,monsterDefinitionId=1),Path(folder)))

    def test_farmer_launcher_passes_map_to_preflight_and_run(self):
        from playthrough.automation.farming import launch
        profile=dict(mapId=56,mapName='Woods',monsterDefinitionId=1)
        process=type('Process',(),dict(terminate=lambda self:None,wait=lambda self:0))()
        with patch.object(launch.sys,'argv',['launch.py','--monster','Fixture','--map','Woods']), \
             patch.object(launch,'select_monster',return_value=profile),patch.object(launch,'spawn_sites',return_value=3), \
             patch.object(launch,'wait_for_corner_break',return_value=True), \
             patch.object(launch,'prepare_launch',return_value=True),patch.object(launch.Path,'is_file',return_value=True), \
             patch.object(launch,'run',return_value=0) as run,patch.object(launch.subprocess,'Popen',return_value=process):
            self.assertEqual(launch.main(),0)
        for call in (run.call_args_list[0],run.call_args_list[-1]):
            argv=call.args[0]
            self.assertEqual(argv[argv.index('--map')+1],'56')

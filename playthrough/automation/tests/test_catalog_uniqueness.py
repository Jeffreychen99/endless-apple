"""Catalog ambiguity must fail before gameplay or publication side effects."""
import copy
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch


from playthrough.automation.farming import profiles
from playthrough.automation.gathering import resource_profiles
from playthrough.automation.tests import test_farm

class UniqueTargetsTests(unittest.TestCase):
    def test_duplicate_enemy_location_and_partial_group_overlap_are_rejected(self):
        a=dict(test_farm.profile(),mapName='First',monsterName='A',primaryMonsters=[dict(id=12,name='A',aggressive=False),dict(id=13,name='B',aggressive=False)],secondaryMonsters=[])
        b=dict(a,mapId=51,monsterDefinitionId=13,monsterName='B',primaryMonsters=[dict(id=13,name='B',aggressive=False)])
        with self.assertRaisesRegex(profiles.Error,'Duplicate primary enemy'):
            profiles.validate_unique_targets([a,b])

    def test_secondary_overlap_is_allowed(self):
        a=dict(test_farm.profile(),mapName='First',monsterName='A',primaryMonsters=[dict(id=12,name='A',aggressive=False)],secondaryMonsters=[dict(id=13,name='B',aggressive=False)])
        b=dict(a,mapId=51,monsterDefinitionId=13,monsterName='B',primaryMonsters=[dict(id=13,name='B',aggressive=False)],secondaryMonsters=[])
        profiles.validate_unique_targets([a,b])

    def test_explicit_selection_does_not_bypass_duplicate_catalog_check(self):
        a=test_farm.profile();b=dict(a,mapId=51)
        with tempfile.TemporaryDirectory() as directory:
            path=Path(directory)/'hunts.json';path.write_text(json.dumps(dict(version=1,hunts=[a,b])))
            with patch.object(profiles,'prepare_profile') as prepare,self.assertRaisesRegex(profiles.Error,'Duplicate primary enemy'):
                profiles.load_profile(path,'50:12')
            prepare.assert_not_called()

    def test_publisher_rejects_duplicate_location_before_writing_any_evidence(self):
        with tempfile.TemporaryDirectory() as directory:
            root=Path(directory);here=root/'playthrough';here.mkdir()
            path=here/'hunts.json';path.write_text(json.dumps(dict(version=1,hunts=[test_farm.profile()])))
            before=path.read_bytes()
            with patch.object(profiles,'ROOT',root),patch.object(profiles,'HERE',here),patch.object(profiles,'HUNTS',here/'hunts.json'),patch.object(profiles,'maps_match'),self.assertRaisesRegex(profiles.Error,'Duplicate primary enemy'):
                profiles.publish_profile(dict(test_farm.profile(),mapId=51))
            self.assertEqual(path.read_bytes(),before)
            self.assertEqual(list(here.iterdir()),[path])

    def test_ranked_catalog_also_rejects_duplicate_targets(self):
        a=test_farm.profile()
        with tempfile.TemporaryDirectory() as directory:
            path=Path(directory)/'hunts.json';path.write_text(json.dumps(dict(version=1,hunts=[a,dict(a,mapId=51)])))
            with self.assertRaisesRegex(profiles.Error,'Duplicate primary enemy'):
                profiles.validated_catalog(path)

    def test_resource_output_cannot_have_two_locations_under_different_names(self):
        first=copy.deepcopy(resource_profiles.DEFAULT_RESOURCE)
        second=dict(first,id='other-location',mapId=367,returnStrategy='router');second.pop('locations',None)
        with tempfile.TemporaryDirectory() as directory:
            path=Path(directory)/'gathers.json';path.write_text(json.dumps(dict(version=1,resources=[first,second])))
            with self.assertRaisesRegex(resource_profiles.router.RouteError,'Duplicate resource output'):
                resource_profiles.catalog(path)

    def test_different_resource_outputs_remain_selectable(self):
        first=copy.deepcopy(resource_profiles.DEFAULT_RESOURCE)
        second=dict(first,id='iron',itemId=536)
        with tempfile.TemporaryDirectory() as directory:
            path=Path(directory)/'gathers.json';path.write_text(json.dumps(dict(version=1,resources=[first,second])))
            self.assertEqual(len(resource_profiles.catalog(path)),2)

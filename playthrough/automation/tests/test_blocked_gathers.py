"""Unresolved resource discoveries never authorize a collection session."""
import unittest
from playthrough.automation.gathering import resource_profiles as profiles

class BlockedGatherTests(unittest.TestCase):
    def setUp(self):
        self.profile=dict(id='baby-blue',name='Baby Blue',mapName='Unverified sewer',
            mapId=686,itemId=2052,yieldWeight=1,validationStatus='blocked',
            blocker='Chest identity and refill unverified.')

    def test_discovery_is_selectable_and_explicitly_blocked(self):
        profiles.validate(self.profile)
        self.assertIn('blocked',profiles.selection_label(self.profile))
        self.assertEqual(profiles.select([self.profile],'2052'),self.profile)

    def test_no_allow_unvalidated_bypass_or_map_io(self):
        for allow in (False,True):
            with self.assertRaisesRegex(profiles.router.RouteError,'Chest identity'):
                profiles.ensure_runnable(self.profile,allow)
        with self.assertRaisesRegex(profiles.router.RouteError,'Chest identity'):
            profiles.verify_map(self.profile)

    def test_missing_blocker_rejected(self):
        with self.assertRaises(profiles.router.RouteError):
            profiles.validate(dict(self.profile,blocker=''))

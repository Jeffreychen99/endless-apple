"""Shared quota evidence survives restart; local time never predicts a reset."""
from pathlib import Path
import tempfile
import unittest
from playthrough.automation.common.quest_usage import QuestUsage
from playthrough.automation.gathering.dashboard import GatherStatus
from playthrough.automation.gathering import resource_profiles


class QuestUsageTests(unittest.TestCase):
    def test_durable_dedup_and_separate_quests(self):
        with tempfile.TemporaryDirectory() as folder:
            path=Path(folder)/'usage.json'
            usage=QuestUsage(path,clock=lambda:100000)
            self.assertTrue(usage.confirmed('pearl-1',3208))
            self.assertFalse(usage.confirmed('pearl-1',3208))
            usage.confirmed('shell-1',235)
            resumed=QuestUsage(path,clock=lambda:100001)
            self.assertEqual(resumed.recent(3208),1)
            self.assertEqual(resumed.recent(235),1)
            self.assertFalse(resumed.confirmed('pearl-1',3208))

    def test_window_expires_evidence_without_resetting_server_allowance(self):
        now=[100000]
        usage=QuestUsage(clock=lambda:now[0]);usage.confirmed('first',3208)
        now[0]+=86400
        self.assertEqual(usage.recent(3208),0)
        self.assertFalse(usage.confirmed('first',3208))

    def test_dashboard_uses_same_counter_for_pearls_and_shells(self):
        profiles=resource_profiles.catalog(resource_profiles.DEFAULT_CATALOG)
        for name,quest,limit in [('pearls',3208,2),('rare-shell',235,None)]:
            with self.subTest(name=name):
                status=GatherStatus(0,profile=resource_profiles.select(profiles,name))
                status.exchange.confirmed('batch',quest,status.profile)
                status.exchange.confirmed('batch',quest,status.profile)
                snap=status.snapshot()
                self.assertEqual(snap['questUses24h'],1)
                self.assertEqual(snap['questDailyLimit'],limit)
                self.assertIn('unknown',snap['quotaBasis'])

    def test_refusal_is_shown_but_does_not_count_as_completion(self):
        status=GatherStatus(0,profile=resource_profiles.select(resource_profiles.catalog(resource_profiles.DEFAULT_CATALOG),'pearls'))
        status.observe({'quest-limit':dict(QuestId=3208,kind='QuestDaily',message='Daily limit reached')})
        snap=status.snapshot()
        self.assertEqual(snap['questQuotaStatus'],'Daily limit reached')
        self.assertEqual(snap['questUses24h'],0)

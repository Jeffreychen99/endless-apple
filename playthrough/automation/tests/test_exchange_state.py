"""UI lifetime and simultaneous clicks cannot duplicate or lose exchange intent."""
from concurrent.futures import ThreadPoolExecutor
import unittest

from playthrough.automation.gathering.exchange_state import ExchangeState
from playthrough.automation.gathering.dashboard import GatherStatus
from playthrough.automation.gathering import resource_profiles


class ExchangeStateTests(unittest.TestCase):
    def test_concurrent_requests_queue_only_one_exchange(self):
        exchange=ExchangeState()
        with ThreadPoolExecutor(max_workers=8) as pool:
            accepted=list(pool.map(lambda _:exchange.request(),range(32)))
        self.assertEqual(sum(accepted),1)
        self.assertTrue(exchange.requested())
        exchange.update('active')
        self.assertFalse(exchange.request())
        exchange.update('idle')
        self.assertTrue(exchange.request())

    def test_view_replacement_preserves_request_and_confirmed_quota(self):
        profile=resource_profiles.select(resource_profiles.catalog(resource_profiles.DEFAULT_CATALOG),'pearls')
        exchange=ExchangeState()
        first=GatherStatus(0,profile=profile,exchange=exchange)
        first.observe({},10)
        self.assertTrue(first.request_redemption())
        second=GatherStatus(0,profile=profile,exchange=exchange)
        second.observe({},10)
        self.assertEqual(second.snapshot()['redemptionState'],'requested')
        self.assertFalse(second.request_redemption())
        exchange.confirmed('confirmed-batch',3208,profile)
        exchange.confirmed('confirmed-batch',3208,profile)
        self.assertEqual(second.snapshot()['questUses24h'],1)
        self.assertEqual(first.snapshot()['dailyQuestUses24h'],1)

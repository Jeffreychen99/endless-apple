import unittest
from pathlib import Path
from tempfile import TemporaryDirectory

from playthrough.automation.farming.auction import AuctionDesk


class Host:
    def __init__(self):
        self.commands = []
        self.intent = None
        self.status = "confirmed"
        self.observations = {}

    def market_write(self, command, timeout):
        return self.request(command, timeout)

    def request(self, command, timeout):
        self.commands.append(command)
        if command["op"] == "observe":
            return {"changes": self.observations[command["section"]]}
        if command["op"] in ("auction-browse", "auction-own", "giftbox-browse"):
            return {"status": "received"}
        if self.intent is not None:
            assert self.intent.exists()
        return {"status": self.status}


class AuctionDeskTests(unittest.TestCase):
    def setUp(self):
        directory = TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        self.desk = AuctionDesk(Path(directory.name) / "intent.json")
        self.host = Host()
        self.host.intent = self.desk.intent

    def test_buy_one_reviewed_lot_and_distinguish_delivery(self):
        self.host.observations["auction"] = {"key": "snapshot", "snapshot": {"Category": 0, "Listings": [
            {"Id": 12, "Item": {"ItemId": 37}, "Price": 350, "Amount": 20, "Seller": "Seller"}
        ]}}
        row, = self.desk.read(self.host, {"mode": "browse", "item": 37}, 9)["rows"]
        self.host.status = "purchased"
        self.assertEqual(self.desk.confirm(self.host, {"review": row["review"]}, 9)["status"], "purchased")
        self.assertEqual(self.host.commands[-1], {"op": "auction-buy", "target": 12, "index": 350, "mapId": 9, "key": "snapshot"})
        self.assertFalse(self.desk.intent.exists())
        self.assertEqual(self.desk.confirm(self.host, {"review": row["review"]}, 9)["status"], "rejected")

    def test_sell_uses_fixed_lot_and_unconfirmed_intent_blocks_replay(self):
        self.host.observations["auction-selling"] = {"items": [{"id": 37, "name": "Material", "Amount": 43, "lot": 20, "key": "seller"}]}
        row, = self.desk.read(self.host, {"mode": "sell"}, 9)["rows"]
        self.assertEqual(row["amount"], 20)
        self.assertEqual(row["stock"], 43)
        self.host.status = "unconfirmed"
        self.assertEqual(self.desk.confirm(self.host, {"review": row["review"], "price": 50}, 9)["status"], "unconfirmed")
        self.assertEqual(self.host.commands[-1]["index"], 50)
        self.assertTrue(self.desk.intent.exists())
        view = self.desk.read(self.host, {"mode": "sell"}, 9)
        self.assertTrue(view["unresolved"])
        before = len(self.host.commands)
        self.desk.confirm(self.host, {"review": view["rows"][0]["review"], "price": 50}, 9)
        self.assertEqual(len(self.host.commands), before)

    def test_sell_snapshot_reviews_remaining_stock_below_a_lot(self):
        self.host.market_session_id = "session"
        data = {"items": [{"id": 37, "name": "Material", "Amount": 7, "lot": 20,
                          "key": "seller", "stockId": "descriptor"}]}
        view = self.desk.market_snapshot("sell", data, self.host, 9)
        self.assertEqual(view["sessionId"], "session")
        row, = view["rows"]
        self.assertEqual((row["stock"], row["stockId"], row["amount"]), (7, "descriptor", 7))
        self.assertTrue(row["review"])

    def test_collect_only_auction_gift_and_requires_same_session(self):
        self.host.observations["giftbox"] = {"entries": [
            {"id": 37, "name": "Material", "Amount": 20, "Note": "AP", "key": "gift"},
            {"id": 38, "name": "Other gift", "Amount": 1, "Note": "Gift", "key": "other"}
        ]}
        row, = self.desk.read(self.host, {"mode": "gifts"}, 9)["rows"]
        self.assertEqual(self.desk.confirm(Host(), {"review": row["review"]}, 9)["status"], "rejected")
        row, = self.desk.read(self.host, {"mode": "gifts"}, 9)["rows"]
        self.assertEqual(self.desk.confirm(self.host, {"review": row["review"]}, 9)["status"], "confirmed")
        self.assertEqual(self.host.commands[-1]["op"], "giftbox-claim")
        self.assertEqual(self.host.commands[-1]["index"], 20)

    def test_sell_rows_include_ids_and_search_can_reach_beyond_old_sixty_row_limit(self):
        data={'items':[{'id':i,'name':f'Item {i}','Amount':20,'lot':20,'key':str(i)} for i in range(2,83)]}
        rows=self.desk.review_rows('sell',data,self.host,9)
        self.assertEqual(len(rows),81)
        self.assertEqual(rows[-1]['itemId'],82)
        self.assertEqual(rows[-1]['name'],'Item 82')
        self.assertTrue(rows[-1]['review'])

    def test_current_listings_are_read_only_and_include_original_item_identity(self):
        data={'delist':[{'Id':7,'itemId':268,'name':'Cotton','Amount':20,'Price':500,'key':'not-a-cancel-consent'}],
              'snapshot':{'Listings':[{'Id':7,'RemainingMinutes':65}]}}
        rows=self.desk.review_rows('listings',data,self.host,9)
        self.assertEqual(rows,[dict(itemId=268,name='Cotton',amount=20,price=500,review=None,remainingMinutes=65)])
        self.assertFalse(self.desk.rows)

    def test_slot_count_includes_active_and_sold_listings_from_fresh_snapshot(self):
        from types import SimpleNamespace
        data={'items':[], 'delist':[], 'collect':[], 'snapshot':{'Listings':[{'Id':i} for i in range(10)]}}
        self.desk.host=SimpleNamespace(market_read=lambda *args:{'status':'received','changes':{'mapId':9,'data':data}})
        result=self.desk.submit({'mode':'sell'})
        self.assertEqual(result['listingCount'],10)
        self.assertEqual(result['listingLimit'],10)
        self.assertEqual(result['listings'],[])

    def test_missing_snapshot_does_not_invent_free_slots(self):
        from types import SimpleNamespace
        self.desk.host=SimpleNamespace(market_read=lambda *args:{'status':'received','changes':{'mapId':9,'data':{'items':[]}}})
        self.assertIsNone(self.desk.submit({'mode':'sell'})['listingCount'])

    def test_submit_confirms_without_runner_tick_or_safe_rest_site(self):
        self.desk.host=self.host
        row,=self.desk.review_rows('sell',{'items':[{'id':37,'name':'Material','Amount':40,'lot':20,'key':'seller'}]},self.host,9)
        reply=self.desk.submit({'mode':'confirm','review':row['review'],'price':50})
        self.assertEqual(reply['status'],'confirmed')
        self.assertEqual([c['op'] for c in self.host.commands],['auction-sell'])
        self.assertFalse(self.desk.tick(self.host))

    def test_confirmed_sale_returns_updated_stock_and_fresh_review(self):
        from unittest.mock import Mock

        self.desk.host = self.host
        initial = {'items': [{'id': 37, 'Amount': 43, 'lot': 20, 'key': 'first', 'stockId': 'stack'}]}
        row, = self.desk.review_rows('sell', initial, self.host, 9)
        updated = {'items': [{'id': 37, 'Amount': 23, 'lot': 20, 'key': 'next', 'stockId': 'stack'}],
                   'snapshot': {'Listings': [{'Id': 1}]}}
        self.host.market_write = Mock(return_value={'status': 'confirmed', 'changes': {'mapId': 9, 'data': updated}})
        response = self.desk.submit({'mode': 'confirm', 'review': row['review'], 'price': 800})
        next_row, = response['snapshot']['rows']
        self.assertEqual((response['snapshot']['listingCount'], next_row['stock']), (1, 23))
        self.assertNotEqual(next_row['review'], row['review'])
        self.assertFalse(self.desk.intent.exists())

    def test_proceeds_batch_passes_one_snapshot_bound_command_and_reuses_final_list(self):
        from unittest.mock import Mock

        self.desk.host = self.host
        sold = [{'Id': 7, 'itemId': 268, 'name': 'Cotton', 'Amount': 20, 'Price': 500, 'key': 'row'}]
        view = self.desk.market_snapshot('sell', {
            'snapshot': {'Listings': sold}, 'collect': sold, 'proceedsBatchKey': 'native-key'
        }, self.host, 9)
        review = view['batchReview']
        self.host.market_write = Mock(return_value={'status': 'confirmed', 'changes': {
            'confirmed': 1, 'mapId': 9, 'data': {'snapshot': {'Listings': []}}
        }})
        self.assertEqual(self.desk.submit({'mode': 'confirm', 'review': review})['status'], 'rejected')
        collected = self.desk.submit({'mode': 'collect-proceeds', 'review': review})
        self.host.market_write.assert_called_once_with(
            {'op': 'auction-collect-all', 'mapId': 9, 'index': 1, 'key': 'native-key'}, timeout=39)
        self.assertEqual(collected['confirmed'], 1)
        self.assertEqual(collected['snapshot']['proceeds'], [])
        self.assertEqual(collected['snapshot']['listingCount'], 0)
        self.assertFalse(self.desk.intent.exists())
        self.assertEqual(self.desk.submit({'mode': 'collect-proceeds', 'review': review})['status'], 'rejected')

    def test_fresh_inventory_and_listings_unlock_sell_without_replaying(self):
        self.desk.intent.write_text('{"op":"auction-sell","session":"old"}')
        snapshot = {'inventoryUnsupported': True, 'items': [], 'snapshot': {'Listings': []}}
        self.host.market_session_id = 'new'
        self.desk.reconcile_market_intent(snapshot, self.host)
        self.assertTrue(self.desk.intent.exists())
        snapshot['inventoryUnsupported'] = False
        self.desk.reconcile_market_intent(snapshot, self.host)
        self.assertFalse(self.desk.intent.exists())
        self.assertEqual(self.host.commands, [])
        self.assertEqual(len(list(self.desk.intent.parent.glob('*-reconciled-*.json'))), 1)

    def test_fresh_wallet_and_listings_unlock_proceeds_without_replaying(self):
        from types import SimpleNamespace

        same = SimpleNamespace(market_session_id='old')
        new = SimpleNamespace(market_session_id='new')
        data = {'snapshot': {'Listings': []}, 'proceedsBalance': 1500}
        self.desk.intent.write_text('{"op":"auction-collect-all","session":"old"}')
        self.desk.reconcile_market_intent(data, same)
        self.assertTrue(self.desk.intent.exists())
        self.desk.reconcile_market_intent({**data, 'proceedsBalance': None}, new)
        self.assertTrue(self.desk.intent.exists())
        self.desk.reconcile_market_intent(data, new)
        self.assertFalse(self.desk.intent.exists())
        self.assertEqual(len(list(self.desk.intent.parent.glob('*-reconciled-*.json'))), 1)

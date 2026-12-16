"""Read and confirm markets through the owning session, without rest-site gating."""
import json
from threading import Lock
from time import monotonic
from uuid import uuid4

from playthrough.automation.common.persistence import atomic_json
from playthrough.automation.routing.errors import RouteError, SessionRefreshRequired

READS = {"browse": ("auction-browse", "auction"), "sell": ("auction-own", "auction-selling"),
         "proceeds": ("auction-own", "auction-selling"), "gifts": ("giftbox-browse", "giftbox")}


def result(status, message, **fields):
    return dict(status=status, message=message, **fields)


def integer(value, low, high):
    return type(value) is int and low <= value <= high


class AuctionDesk:
    def __init__(self, intent):
        self.intent = intent
        self.lock = Lock()
        self.rows = {}
        self.host = None

    def submit(self, request):
        if not isinstance(request, dict) or request.get("mode") not in (*READS, "confirm", "collect-proceeds"):
            return result("rejected", "Choose an auction action.")
        if not self.lock.acquire(blocking=False):
            return result("busy", "Another auction request is in progress.")
        try:
            if request['mode'] in READS:
                host = self.host
                if host is None:
                    return result('busy', 'The game session is not ready yet.')
                try:
                    self.rows.clear()
                    if request['mode'] == 'browse' and not integer(request.get('item'), 2, 64008):
                        return result('rejected', 'Enter a valid item ID.')
                    received = host.market_read(request['mode'], request.get('item'))
                    if received.get('status') != 'received':
                        return result(received.get('status') or 'unconfirmed', received.get('detail') or 'The market did not return a list.')
                    changes = received['changes']
                    if request['mode'] in ('sell', 'proceeds'):
                        self.reconcile_market_intent(changes['data'], host)
                    return self.market_snapshot(request['mode'], changes['data'], host, changes['mapId'],
                                                changes.get('controllerAction'))
                except (RouteError, OSError, KeyError, TypeError, ValueError):
                    return result('unconfirmed', 'Market read was not verified. No transaction was sent.')
            host = self.host
            if host is None:
                return result('busy', 'The game session is not ready yet.')
            key = request.get('review')
            review = self.rows.get(key) if isinstance(key, str) else None
            if review is None or ((request['mode']=='collect-proceeds') != (review[2]['op']=='auction-collect-all')):
                return result('rejected', 'This review has expired. Load the current market again.')
            try:
                return self.confirm(host, request, review[2]['mapId'])
            except (RouteError, OSError, KeyError, TypeError, ValueError):
                return result('unconfirmed', 'The game did not verify the result. Review current listings and inventory.')
        finally:
            self.lock.release()

    def reconcile_market_intent(self, data, host):
        if not self.intent.exists():
            return
        session = getattr(host, 'market_session_id', None)
        prior = json.loads(self.intent.read_text())
        operation = prior.get('op')
        if not session:
            return
        if operation == 'auction-sell':
            if data.get('inventoryUnsupported') is not False or not isinstance(data.get('items'), list):
                return
        elif (operation not in ('auction-collect', 'auction-collect-all')
              or not integer(data.get('proceedsBalance'), 0, 2147483647)):
            return
        previous_session = prior.get('session')
        # Older journals lack a session ID. Require proof they predate this
        # process before accepting the new connection's authoritative state.
        if previous_session == session or (not previous_session and
                self.intent.stat().st_mtime_ns >= getattr(host, 'market_started_ns', 0)):
            return
        snapshot = data.get('snapshot')
        listings = snapshot.get('Listings') if isinstance(snapshot, dict) else None
        if not isinstance(listings, list):
            return
        # Preserve the old intent. A fresh, verified snapshot enables a new
        # review, without replaying or inferring the outcome of the old write.
        self.intent.replace(self.intent.with_name(f'{self.intent.stem}-reconciled-{uuid4().hex}.json'))

    def market_snapshot(self, mode, data, host, map_id, controller_action=None):
        rows = self.review_rows(mode, data, host, map_id)
        fields = dict(rows=rows, unresolved=self.intent.exists(), controllerAction=controller_action)
        if mode == 'sell':
            fields['sessionId'] = getattr(host, 'market_session_id', None)
        if mode in ('sell', 'proceeds'):
            proceeds = rows if mode == 'proceeds' else self.review_rows('proceeds', data, host, map_id)
            snapshot = data.get('snapshot')
            fields.update(listings=self.review_rows('listings', data, host, map_id), proceeds=proceeds,
                          listingCount=len(snapshot['Listings']) if isinstance(snapshot, dict) else None,
                          listingLimit=10)
            key = data.get('proceedsBatchKey')
            if isinstance(key, str) and key and 1 <= len(proceeds) <= 10:
                token = uuid4().hex
                self.rows[token] = (host, monotonic() + 120,
                                    dict(op='auction-collect-all', mapId=map_id, index=len(proceeds), key=key))
                fields['batchReview'] = token
        return result('ready', '', **fields)

    def tick(self, host):
        # Compatibility with existing runner loops; confirmations have their own lane.
        return False

    def read(self, host, request, map_id):
        self.rows.clear()
        mode = request["mode"]
        op, section = READS[mode]
        command = dict(op=op, mapId=map_id)
        if mode == "browse":
            if not integer(request.get("item"), 2, 64008):
                return result("rejected", "Enter a valid item ID.")
            command["target"] = request["item"]
        received = host.request(command, timeout=18)
        if received.get("status") != "received":
            return result("rejected", received.get("detail") or "The market did not return a list.")
        data = host.request(dict(op="observe", section=section), timeout=4).get("changes") or {}
        return result("ready", "", rows=self.review_rows(mode, data, host, map_id),
                      unresolved=self.intent.exists())

    def review_rows(self, mode, data, host, map_id):
        if mode == "browse":
            snapshot = data.get("snapshot") or {}
            entries = snapshot.get("Listings") or []
        else:
            entries = data.get({"sell": "items", "proceeds": "collect", "gifts": "entries", "listings": "delist"}[mode]) or []
        rows = []
        for entry in entries:
            if len(rows) >= (512 if mode == "sell" else 60):
                break
            item = (entry.get("Item") or {}).get("ItemId") or entry.get("itemId") or entry.get("id")
            if mode == "gifts" and entry.get("Note") != "AP":
                continue
            name = entry.get("name") or data.get("itemName") or f"Item #{item}"
            key = data.get("key") if mode == "browse" else entry.get("key")
            count = entry.get("Amount")
            price = entry.get("Price")
            seller = entry.get("Seller") if mode == "browse" else None
            if mode == "sell":
                lot = entry.get("lot")
                if not integer(lot, 1, 65535) or not integer(count, 1, 2147483647) or not key:
                    continue
                stock = count
                count = min(stock, lot)
                op, target, index = "auction-sell", item, None
            elif mode == "browse":
                op, target, index = "auction-buy", entry.get("Id"), price
            elif mode == "listings":
                if not integer(item, 2, 64008) or not integer(count, 1, 2147483647):
                    continue
                listing = next((row for row in (data.get('snapshot') or {}).get('Listings', []) if row.get('Id') == entry.get('Id')), {})
                rows.append(dict(itemId=item, name=name, amount=count, price=price, review=None,
                                 remainingMinutes=listing.get('RemainingMinutes')))
                continue
            elif mode == "proceeds":
                op, target, index = "auction-collect", entry.get("Id"), item
            else:
                op, target, index = "giftbox-claim", item, count
            if not integer(target, 1, 2147483647) or not integer(count, 1, 2147483647):
                continue
            review = None
            if key and (mode != "browse" or (snapshot.get("Category") == 0 and integer(price, 1, 2147483647))):
                review = uuid4().hex
                self.rows[review] = (host, monotonic() + 120, dict(op=op, mapId=map_id, target=target, index=index, key=key))
            row = dict(itemId=item, listingId=entry.get("Id"), name=name, amount=count, price=price, seller=seller, review=review)
            if mode == "sell":
                row.update(stock=stock, stockId=entry.get("stockId"))
            rows.append(row)
        return rows

    def confirm(self, host, request, map_id):
        review = request.get("review")
        if not isinstance(review, str) or review not in self.rows:
            return result("rejected", "This review has expired. Load the current market again.")
        owner, expires, command = self.rows.pop(review)
        if owner is not host or command["mapId"] != map_id or monotonic() >= expires:
            return result("rejected", "The session changed. Review current listings before confirming.")
        if self.intent.exists():
            return result("unconfirmed", "An earlier auction action still needs reconciliation. Review listings and inventory.")
        if command["op"] == "auction-sell":
            price = request.get("price")
            if not integer(price, 10, 2147483647):
                return result("rejected", "Enter a valid total price of at least 10 Eons.")
            command["index"] = price
        self.rows.clear()
        atomic_json(self.intent, {"review": review, "session": getattr(host, 'market_session_id', None),
                                  **{k: v for k, v in command.items() if k != "key"}}, durable=True)
        batch = command['op'] == 'auction-collect-all'
        response = host.market_write(command, timeout=24 + 15 * command['index'] if batch else 28)
        state = response.get("status")
        if state in ("confirmed", "purchased", "rejected"):
            self.intent.unlink()
        if batch:
            changes = response.get('changes') or {}
            data = changes.get('data')
            snapshot = (self.market_snapshot('sell', data, host, changes['mapId'])
                        if state == 'confirmed' and isinstance(data, dict) else None)
            return result(state or 'unconfirmed', response.get('detail') or 'Collection could not be verified.',
                          confirmed=changes.get('confirmed', 0), receipts=changes.get('receipts', 0),
                          snapshot=snapshot)
        if command['op'] == 'auction-sell' and state == 'confirmed':
            changes = response.get('changes') or {}
            if isinstance(changes.get('data'), dict) and changes.get('mapId') == map_id:
                snapshot = self.market_snapshot('sell', changes['data'], host, map_id)
                return result(state, response.get('detail') or 'Listing confirmed.', snapshot=snapshot)
        return result(state or "unconfirmed", "Purchase confirmed. Claim delivery under Purchased items."
                      if state == "purchased" else response.get("detail") or "Review the result in the market.")

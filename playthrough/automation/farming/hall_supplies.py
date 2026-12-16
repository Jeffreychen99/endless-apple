"""Stock Small Health Potions at the Aeven merchant before a Hall hunt."""
import json

from playthrough.automation.common.inventory import inventory_counts
from playthrough.automation.common.paths import ROOT
from playthrough.automation.common.persistence import atomic_json
from playthrough.automation.routing.errors import TravelSupplyError

POTION = 143
HAT = 1757
RECEIPT = ROOT / 'playthrough/state/automation/hall-potion-purchase.json'


def quantity(state, goal, offer):
    bag = state['inventory']
    stock = inventory_counts(state)
    cash = (state.get('bank') or {}).get('cash')
    price, weight, limit = (offer.get(k) for k in ('BuyPrice', 'unitWeight', 'Limit'))
    if (stock is None or bag.get('WeightConfirmed') is not True or not offer.get('key') or offer.get('ItemId') != POTION
            or any(type(n) is not int or n < 0 for n in
                   (cash, price, weight, limit, bag.get('Capacity'), bag.get('Weight')))
            or not 0 < price <= 250):
        raise TravelSupplyError('Cannot verify potion price, weight, funds or bag capacity.')
    # Keep enough cash for missing entrance hats and one unit of space for loot.
    passage = max(0, 2 - stock.get(HAT, 0)) * 1800
    remaining = max(0, goal - stock.get(POTION, 0))
    free = max(0, bag['Capacity'] - bag['Weight'] - 1)
    return min(remaining, max(0, cash - passage) // price,
               free // weight if weight else remaining, limit or remaining)


def restock(host, goal, receipt_file=RECEIPT):
    state = host.farm_state()
    stock = inventory_counts(state)
    if stock is None:
        raise TravelSupplyError('Cannot verify current potion stock.')
    try:
        receipt = json.loads(receipt_file.read_text())
    except FileNotFoundError:
        receipt = {}
    if receipt.get('status') == 'pending':
        if (stock.get(POTION, 0) != receipt['after']
                or (state.get('bank') or {}).get('cash') != receipt['cashAfter']):
            raise TravelSupplyError('The previous potion purchase is still unconfirmed.')
        atomic_json(receipt_file, dict(receipt, status='confirmed'), durable=True)
    if stock.get(POTION, 0) >= goal:
        return
    if state['map'] != 15:
        host.travel_to(state['map'], 15)
    host.route([dict(op='walk', mapId=15, x=38, y=13, arrivalMap=15)])
    population = host.request(dict(op='observe', section='population')).get('changes') or {}
    vendor = next((n for n in population.get('npcs', []) if n.get('DefinitionId') == 21 and not n.get('dead')), None)
    if not vendor or host.request(dict(op='shop', mapId=15, target=vendor['Id'])).get('status') != 'received':
        raise TravelSupplyError('The Aeven potion merchant is unavailable.')
    try:
        while True:
            state = host.state(15)
            offers = [o for o in (state.get('shop') or {}).get('purchases', []) if o['ItemId'] == POTION]
            if len(offers) != 1:
                raise TravelSupplyError('Could not verify the Small Health Potion offer.')
            offer = offers[0]
            count = quantity(state, goal, offer)
            before = inventory_counts(state).get(POTION, 0)
            if not count:
                if not before:
                    raise TravelSupplyError('No room or available funds for the first combat potion.')
                host.report(dict(status='combat-potions-stocked', amount=before, goal=goal))
                return
            receipt = dict(status='pending', after=before + count,
                           cashAfter=state['bank']['cash'] - count * offer['BuyPrice'])
            atomic_json(receipt_file, receipt, durable=True)
            result = host.request(dict(op='buy', mapId=15, target=POTION, key=offer['key'], index=count))
            fresh = host.state(15)
            stock = inventory_counts(fresh)
            if (result.get('status') != 'confirmed' or stock is None or stock.get(POTION) != receipt['after']
                    or (fresh.get('bank') or {}).get('cash') != receipt['cashAfter']):
                raise TravelSupplyError('Potion purchase unconfirmed. Check the receipt before buying again.')
            atomic_json(receipt_file, dict(receipt, status='confirmed'), durable=True)
    finally:
        host.request(dict(op='close', mapId=15))

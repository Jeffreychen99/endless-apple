"""Physical locker transfers over an existing session; no route planning."""
from playthrough.automation.routing.errors import RouteError

def bank(host, command):
    """Deposit explicit full stacks, checking both inventories after every transfer."""
    item_ids = command.get('items')
    if not isinstance(item_ids, list) or not 1 <= len(item_ids) <= 23 or any(
            type(item_id) is not int or item_id <= 1 for item_id in item_ids) or len(set(item_ids)) != len(item_ids):
        raise RouteError('Bank requires 1–23 distinct item IDs.')
    map_id = command.get('mapId')
    x, y = command.get('x'), command.get('y')
    if any(type(value) is not int or value < 0 for value in (map_id, x, y)):
        raise RouteError('Bank requires explicit mapId and locker x/y.')
    state = host.state(map_id)
    result = host.request({'op':'locker-open', 'mapId':map_id, 'x':x, 'y':y})
    if result.get('status') != 'received':
        raise RouteError(f'Locker did not open: {result.get("detail")}')
    state = host.state(map_id)
    if (state.get('openedLocker') or {}) != {'X':x, 'Y':y} or state.get('lockerIssue'):
        raise RouteError('Physical locker did not open at the expected coordinates.')
    for item_id in item_ids:
        bag = state.get('inventory') or {}
        locker = state.get('locker') or {}
        if bag.get('unsupported') or not locker or state.get('lockerIssue'):
            raise RouteError('Inventory or locker cannot be verified.')
        matches = [item for item in bag.get('items', []) if item['id'] == item_id]
        if len(matches) != 1 or not matches[0].get('key'):
            raise RouteError(f'Item {item_id} is absent or has multiple identities; no transfer attempted.')
        item = matches[0]
        before = sum(row['Amount'] for row in locker['items'] if row['id'] == item_id)
        result = host.request({'op':'locker-deposit', 'mapId':map_id,
            'target':item_id, 'key':item['key'], 'index':item['Amount']})
        if result.get('status') != 'confirmed':
            raise RouteError(f'Deposit of {item["name"]} was not confirmed: {result.get("detail")}')
        state = host.state(map_id)
        after_bag = state['inventory']
        after_locker = state['locker']
        if after_bag['unsupported'] or any(row['id'] == item_id for row in after_bag['items']) or \
                sum(row['Amount'] for row in after_locker['items'] if row['id'] == item_id) != before + item['Amount']:
            raise RouteError(f'Deposit of {item["name"]} did not persist in both views.')
        host.report({'status':'bank-progress','item':item['name'],'amount':item['Amount'],
              'bagWeight':after_bag['Weight'],'capacity':after_bag['Capacity'],
              'lockerStacks':len(after_locker['items'])})
    host.report({'status':'bank-complete','stacks':len(item_ids),'bagWeight':state['inventory']['Weight'],
          'capacity':state['inventory']['Capacity']})


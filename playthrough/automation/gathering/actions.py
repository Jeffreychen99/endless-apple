"""Guarded bounded gathering actions over an existing session interface."""
import time
from playthrough.automation.common.limits import valid_duration
from playthrough.automation.routing.errors import RouteError, RequestCancelled

def gather(host, command):
    """Gather through normal host actions; inventory, never swings, counts success."""
    hand = command.get('op') == 'forage'
    for key in (('mapId', 'item', 'target') if hand else ('mapId', 'item', 'tool', 'target')):
        if type(command.get(key)) is not int or command[key] <= 0:
            raise RouteError('Farm requires positive mapId, item, tool and target.')
    duration = command.get('seconds', 600)
    if not valid_duration(duration):
        raise RouteError('Farm seconds must be positive and fit the platform timer.')
    nodes = command.get('nodes')
    if not isinstance(nodes, list) or not nodes:
        raise RouteError('Farm requires a nonempty list of explicit node approaches.')
    for n in nodes:
        if not isinstance(n, dict) or any(type(n.get(k)) is not int or n[k] < 0
                for k in ('id', 'x', 'y', 'direction')) or n['direction'] > 3:
            raise RouteError('Each node needs id, approach x/y and direction 0–3.')
    map_id, item = command['mapId'], command['item']
    deadline = time.monotonic() + duration
    def action(op, **fields):
        if time.monotonic() >= deadline:
            raise RouteError('Farm time limit reached.')
        result = host.request(dict(op=op, mapId=map_id, **fields),
                              timeout=min(150, max(1, deadline-time.monotonic())))
        if result.get('status') not in ('confirmed', 'arrived', 'sent'):
            raise RouteError(f'{op}: {result.get("status")}: {result.get("detail")}')
    def count(s):
        bag = s.get('inventory')
        if not bag or bag.get('unsupported'):
            raise RouteError('Inventory is unavailable or unsupported.')
        return sum(i['Amount'] for i in bag['items'] if i['id'] == item)
    state = host.state(map_id)
    initial = count(state)
    last_report, last_progress = time.monotonic(), time.monotonic()
    unreachable_until = {}
    hp = state['player']['Hp']
    host.report({'status':'farm-started', 'have':initial, 'target':command['target']})
    while count(state) < command['target']:
        if host.cancelled.is_set():
            raise RequestCancelled('Stopped by user.')
        if time.monotonic() >= deadline:
            raise RouteError('Farm time limit reached.')
        if state['player']['Hp'] < hp:
            raise RouteError('Health fell during farming.')
        bag = state['inventory']
        if bag['Weight'] >= bag['Capacity']:
            raise RouteError('Bag is full; no items discarded.')
        if state['player']['Sitting']:
            action('stand')
        if not hand and not any(e['id'] == command['tool'] and e['slot'] == 'Weapon' for e in state['equipment']):
            tool = [i for i in bag['items'] if i['id'] == command['tool'] and i.get('key')]
            if len(tool) != 1:
                raise RouteError('A unique owned tool is required.')
            action('equip', key=tool[0]['key'])
        resources = host.request({'op':'observe', 'section':'resources'}).get('changes')
        if not isinstance(resources, list):
            raise RouteError('Resource observation is unavailable.')
        candidates = []
        for n in nodes:
            resource = next((r for r in resources if r['Id'] == n['id']), None)
            dx, dy = ((0,1),(-1,0),(0,-1),(1,0))[n['direction']]
            if not resource or (resource['X'],resource['Y']) != (n['x']+dx,n['y']+dy):
                raise RouteError('Configured node no longer matches this map.')
            if hand and resource.get('Type') not in (0, 1, 2):
                raise RouteError('Forage requires verified hand-collection resource types0–2.')
            if resource['amount'] is None:
                raise RouteError('Resource availability is unknown; refresh the scene first.')
            if resource['amount'] > 0:
                candidates.append(n)
        candidates = [n for n in candidates if unreachable_until.get(n['id'], 0) <= time.monotonic()]
        if not candidates:
            if time.monotonic()-last_progress > 60:
                raise RouteError('No available resources for 60 seconds.')
            host.cancelled.wait(min(5, max(0,deadline-time.monotonic())))
            state = host.state(map_id)
            continue
        p = state['player']
        node = min(candidates, key=lambda n:abs(n['x']-p['X'])+abs(n['y']-p['Y']))
        if (p['X'],p['Y']) != (node['x'],node['y']):
            result = host.request({'op':'walk','mapId':map_id,'x':node['x'],'y':node['y']},
                                  timeout=min(150,max(1,deadline-time.monotonic())))
            if result.get('status') == 'blocked' and result.get('detail') == 'No supported route.':
                unreachable_until[node['id']] = time.monotonic() + 30
                host.report({'status':'farm-node-skipped','node':node['id'],'reason':'No supported route'})
                state = host.state(map_id)
                continue
            if result.get('status') != 'arrived':
                raise RouteError(f'walk: {result.get("status")}: {result.get("detail")}')
            unreachable_until.clear()
            state = host.state(map_id)
            if state['player']['Hp'] < hp:
                raise RouteError('Health fell while approaching the resource.')
        if not hand:
            action('face', direction=node['direction'])
        before = count(state)
        if hand:
            action('collect', target=node['id'])
        else:
            action('gather')
        state = host.state(map_id)
        if count(state) <= before:
            raise RouteError('Gather reply did not increase the requested item; no replay.')
        last_progress = time.monotonic()
        if count(state) >= command['target'] or last_progress-last_report >= 30:
            host.report({'status':'farm-progress', 'have':count(state), 'target':command['target'],
                  'gained':count(state)-initial, 'hp':state['player']['Hp']})
            last_report = last_progress
    host.report({'status':'farm-complete', 'have':count(state), 'gained':count(state)-initial})


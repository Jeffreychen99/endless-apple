"""Durable no-replay guard for delayed bed transitions across reconnects."""
import json
from pathlib import Path
from playthrough.automation.common.paths import ROOT
from playthrough.automation.common.persistence import atomic_json
from .errors import RouteError

def path(host):
    return Path(getattr(host,'seat_intent_path',ROOT/'playthrough/state/automation/seat-travel.json'))

def arrival_confirmed(state,row):
    if not state.get('ready') or state.get('map')!=row['arrivalMap']:return False
    if row['mapId']!=row['arrivalMap']:return True
    player=state.get('player') or {}
    if any(type(row.get(k)) is not int for k in ('arrivalX','arrivalY')):return False
    x,y=player.get('X'),player.get('Y')
    if type(x) is not int or type(y) is not int:return False
    if (x,y)==(row['arrivalX'],row['arrivalY']) or (player.get('Sitting') is False
        and abs(x-row['arrivalX'])+abs(y-row['arrivalY'])==1):return True
    if type(player.get('Sitting')) is not bool:return False
    # A delayed same-map arrival may have been followed by safety movement
    # before its receipt was recorded. A different, sealed destination room
    # is still authoritative position proof; never confirm from map ID alone.
    from .costs import CostModel
    from .local_travel import reachable
    entry=CostModel().metadata(row['mapId'])
    if entry is None:return False
    metadata=entry[2]
    if not metadata.inside(x,y) or player['Sitting'] and 40<=metadata.tiles.get((x,y),0)<=46:return False
    if not all(40 <= metadata.tiles.get(point, 0) <= 46 for point in
               ((row['x'], row['y']), (row['arrivalX'], row['arrivalY']))):return False
    area=reachable(metadata,(x,y))
    return beside(area, row['arrivalX'], row['arrivalY']) and not beside(area, row['x'], row['y'])

def beside(area, x, y):
    return any((x + dx, y + dy) in area for dx, dy in ((0,1),(1,0),(0,-1),(-1,0)))

def on_source_floor(state, row):
    """Safety retreated to a floor rest site in the original, sealed bed room."""
    if row['mapId'] != row['arrivalMap'] or state.get('map') != row['mapId']:
        return False
    player = state.get('player') or {}
    if type(player.get('Sitting')) is not bool or not state.get('ready'):
        return False
    from .costs import CostModel
    from .local_travel import reachable
    entry = CostModel().metadata(row['mapId'])
    point = player.get('X'), player.get('Y')
    if entry is None or not all(type(n) is int for n in point):
        return False
    terrain = entry[2]
    if not terrain.inside(*point) or 40 <= terrain.tiles.get(point, 0) <= 46:
        return False
    area = reachable(terrain, point)
    return (type(row.get('arrivalX')) is int and type(row.get('arrivalY')) is int
            and beside(area, row['x'], row['y']) and not beside(area, row['arrivalX'], row['arrivalY']))

def reconcile(host,state):
    file=path(host)
    try:row=json.loads(file.read_text())
    except FileNotFoundError:return
    if row.get('status')!='pending':return
    if arrival_confirmed(state,row):
        atomic_json(file,dict(row,status='confirmed'),durable=True)
        return
    # Recovery may explicitly stand up after a reconnect. Cancel the old bed
    # timer with a confirmed posture write before allowing a new journey; a
    # source-map observation alone is never evidence of arrival or cancellation.
    player=state.get('player') or {}
    if on_source_floor(state,row) or (state.get('ready') and state.get('map')==row['mapId']
            and player.get('Sitting') is False
            and type(player.get('X')) is int and type(player.get('Y')) is int
            and abs(player['X']-row['x'])+abs(player['Y']-row['y'])<=1):
        receipt=host.request(dict(op='stand',mapId=row['mapId']))
        fresh=host.farm_state()
        if arrival_confirmed(fresh,row):
            atomic_json(file,dict(row,status='confirmed'),durable=True)
            return
        if (receipt.get('status')=='confirmed' and fresh.get('ready')
                and fresh.get('map')==row['mapId']
                and (fresh.get('player') or {}).get('Sitting') is False):
            atomic_json(file,dict(row,status='interrupted',reason='confirmed-stand'),durable=True)
            return
    raise RouteError('A previous bed transition is unconfirmed; retained without another sit request.')

def record(host,step,status):
    atomic_json(path(host),dict(status=status,**{k:step[k] for k in ('mapId','arrivalMap','x','y','arrivalX','arrivalY') if k in step}),durable=True)

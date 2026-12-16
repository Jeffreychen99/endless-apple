"""Same-map areas linked by verified interactive transports, without action replay."""
from collections import deque
import json
import math
from pathlib import Path
import time

from playthrough.automation.common.paths import ROOT
from playthrough.automation.routing.costs import CostModel
from playthrough.automation.routing.topology import can_cross
from playthrough.automation.routing.errors import RouteError, SafetyRetreat, SessionRefreshRequired

CATALOG=Path(__file__).with_name('routes')/'verified-local-transports.json'
DIRECTIONS=((0,1),(-1,0),(0,-1),(1,0))

def verified_links(catalog=CATALOG):
    """Expand only explicitly reviewed, same-map versions of a verified seat."""
    document = json.loads(Path(catalog).read_text())
    aliases = document.get('equivalentFingerprints', {})
    for link in document['links']:
        yield link
        reviewed = aliases.get(str(link['mapId']), {})
        for digest in reviewed.get(link['fingerprint'], []):
            yield dict(link, fingerprint=digest)


def reachable(metadata, origin):
    """Ordinary directed terrain; interaction seats never become walk-through edges."""
    portals={(p.x,p.y) for p in metadata.portals}
    seen={origin};todo=deque([origin])
    while todo:
        x,y=todo.popleft()
        for direction,(dx,dy) in enumerate(DIRECTIONS):
            p=(x+dx,y+dy)
            if (p not in seen and metadata.inside(*p) and p not in portals
                    and can_cross(metadata.tiles.get((x,y),0),metadata.tiles.get(p,0),direction)):
                seen.add(p);todo.append(p)
    return seen

def plan(map_id,origin,destination,*,model=None,catalog=CATALOG):
    model=model or CostModel();entry=model.metadata(map_id)
    if entry is None:raise RouteError('Local travel requires current map terrain.')
    metadata=entry[2]
    if destination in reachable(metadata,origin):return []
    links=[r for r in verified_links(catalog) if r['mapId']==map_id and r['fingerprint']==entry[3]]
    todo=deque([(origin,[])]);seen={origin}
    while todo:
        point,steps=todo.popleft();area=reachable(metadata,point)
        if destination in area:return steps
        for link in links:
            arrival=tuple(link['clearance'])
            if tuple(link['approach']) in area and arrival not in seen:
                seen.add(arrival);todo.append((arrival,steps+[link]))
    raise RouteError('No verified local transport reaches the selected hunt area.')

def arrived(state,map_id,point):
    p=state.get('player') or {}
    return state.get('ready') and state.get('map')==map_id and (p.get('X'),p.get('Y'))==tuple(point)

def travel(host,map_id,destination, *, heal_on_seat=None, defensive=False):
    """One acknowledged seat use, exact arrival, immediate stand, then fresh routing."""
    from playthrough.automation.routing.transition_intent import reconcile,record,arrival_confirmed
    state=host.state(map_id);reconcile(host,state)
    origin=(state['player']['X'],state['player']['Y'])
    steps=plan(map_id,origin,destination)
    fraction=getattr(host,'health_floor_fraction',.5)
    reserve=math.ceil(state['player']['MaxHp']*fraction)
    policy=dict(minFightHp=reserve+1,combatReserveHp=reserve)
    def walk(point, *, bed_approach=False):
        fresh=host.state(map_id)
        if fresh['player']['Sitting']:
            if host.request(dict(op='stand',mapId=map_id)).get('status')!='confirmed':
                raise SessionRefreshRequired('Local travel stand was unconfirmed; reconcile before further input.')
        result=host.request(dict(op='walk',mapId=map_id,x=point[0],y=point[1],travelOnly=True,useDash=False,
            **({'section':'bed-approach'} if bed_approach else {}),
            **({'defensivePosition':True} if defensive and tuple(point)==tuple(destination) else {}),
            **policy,**getattr(host,'local_emergency_policy',{})))
        if result.get('status')!='arrived':raise SafetyRetreat('Local travel was interrupted; observe before replanning.')
        if not arrived(host.farm_state(),map_id,point):raise SessionRefreshRequired('Local arrival is unconfirmed.')
    for link in steps:
        if link.get('recoverBeforeApproach'):
            player=host.farm_state()['player']
            if player['Hp'] < player['MaxHp']:
                host.recover_travel_health(map_id,full=True)
        for point in link.get('approachWaypoints', []):
            walk(point)
        walk(link['approach'], bed_approach=True)
        intent=dict(mapId=map_id,arrivalMap=map_id,x=link['seat'][0],y=link['seat'][1],
                    arrivalX=link['arrival'][0],arrivalY=link['arrival'][1])
        record(host,intent,'pending')
        result=host.request(dict(op='sit',mapId=map_id,x=link['seat'][0],y=link['seat'][1],**policy))
        if result.get('status') == 'rejected' and result.get('detail') == 'Chair is not available from the current position.':
            record(host,intent,'rejected')
            raise SafetyRetreat('Bed approach was displaced before sitting; replan from current position.')
        if result.get('status')!='confirmed':raise SessionRefreshRequired('Travel seat unconfirmed; retained without replay.')
        until=time.monotonic()+120
        while time.monotonic()<until:
            state=host.farm_state()
            if arrival_confirmed(state,intent):break
            if state.get('ready') and state.get('map')!=map_id:
                raise SessionRefreshRequired('Local seat arrived on an unexpected map.')
            hp=(state.get('player') or {}).get('Hp')
            if state.get('ready') and type(hp) is int and hp<=reserve:
                raise SafetyRetreat('Travel seat reached its HP reserve; preserve pending transition.')
            if heal_on_seat and state.get('ready') and state['player'].get('Sitting') and arrived(state,map_id,link['seat']):
                heal_on_seat(state,(map_id,*link['seat']))
            if host.cancelled.wait(.1):raise RouteError('Stopped by user.')
        else:raise SessionRefreshRequired('Local seat arrival unconfirmed; retained without replay.')
        # The transport is proved even if native safety already moved away
        # from its seat. Never repeat a successful bed use for posture cleanup.
        record(host,intent,'confirmed')
        if state['player'].get('Sitting') is True:
            host.request(dict(op='stand',mapId=map_id))
        until=time.monotonic()+3
        while True:
            state=host.farm_state()
            pending=state.get('pending') or {}
            if (arrival_confirmed(state,intent) and state['player'].get('Sitting') is False
                    and not any(pending.get(k) for k in ('MovePending','TransitionPending','PosturePending'))):break
            if time.monotonic()>=until:
                raise SessionRefreshRequired('Arrival posture unconfirmed; do not repeat seat travel.')
            if host.cancelled.wait(.1):raise RouteError('Stopped by user.')
    walk(destination)

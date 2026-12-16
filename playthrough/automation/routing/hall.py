"""Access the Hall of Pain through ordinary, server-observed theatre interactions."""
import heapq
import json
from playthrough.automation.common.paths import ROOT
from playthrough.automation.common.inventory import inventory_counts
from playthrough.automation.common.persistence import atomic_json
from time import monotonic, time

from .costs import CostModel
from .errors import RouteError, RequestCancelled, TravelSupplyError, SafetyRetreat, LowTravelHealth
from .local_travel import reachable
from .topology import can_cross

DIRECTIONS = ((0,1),(-1,0),(0,-1),(1,0))
STORAGE_DOORS = ((14,2),(2,16),(2,14),(2,12),(2,10),(6,2),(2,6),(4,2),(2,4),(12,2),(2,8))
HALL_DOORS = ((12,68),(17,78),(17,68),(22,63),(12,78),(27,63))


def position(state):
    return state['player']['X'], state['player']['Y']


def safe_path(terrain, origin, goal, threats=(), *, spike_room=False, occupied=()):
    """Avoid spike landings outside the sealed spike room. Prefer dashes inside it."""
    portals = {(p.x,p.y) for p in terrain.portals}
    if terrain.trap_tiles is None:
        raise RouteError('Spike layout unavailable.')
    def permitted(a, b, direction):
        return (terrain.inside(*b) and b not in portals and b not in occupied and
                can_cross(terrain.tiles.get(a, 0), terrain.tiles.get(b, 0), direction))

    walk_cost, dash_cost = (4, 2) if spike_room else (1, 12)
    pending = [(0,origin)]
    costs = {origin:0}
    previous = {origin: None}
    while pending:
        cost,point = heapq.heappop(pending)
        if cost != costs[point]:
            continue
        if point == goal:
            path = []
            while previous[point]:
                parent, direction, dash = previous[point]
                path.append((point,direction,dash))
                point = parent
            return path[::-1]
        for direction,(dx,dy) in enumerate(DIRECTIONS):
            tile = point[0]+dx,point[1]+dy
            if not permitted(point, tile, direction):
                continue
            dash = tile in terrain.trap_tiles
            if dash:
                landing = tile[0]+dx,tile[1]+dy
                if spike_room and (not permitted(tile, landing, direction) or tile == goal):
                    dash = False
                elif not permitted(tile, landing, direction) or (landing in terrain.trap_tiles and not spike_room):
                    continue
                else:
                    tile = landing
            exposure=sum(max(0,5-abs(tile[0]-x)-abs(tile[1]-y)) for x,y in threats)
            candidate = cost + (dash_cost if dash else walk_cost) + 3*exposure
            if candidate < costs.get(tile,float("inf")):
                costs[tile] = candidate
                previous[tile] = point,direction,dash
                heapq.heappush(pending,(candidate,tile))
    raise RouteError(f'No spike-safe floor route from {origin} to {goal}.')


def wait(host, seconds):
    if host.cancelled.wait(seconds):
        raise RequestCancelled('Hall travel stopped.')


def floor(host, mid, goal, terrain, *, spike_room=False):
    state = host.state(mid)
    replans = 0
    while position(state)!=goal:
        threats=[(n["X"],n["Y"]) for n in state.get("nearby",{}).get("npcs",[])
                 if n.get("aggressive") and not n.get("dead")]
        occupied = {(n["X"], n["Y"]) for n in state.get("nearby", {}).get("npcs", [])
                    if n.get("walkBlocking") and not n.get("dead")}
        try:
            steps = safe_path(terrain, position(state), goal, threats,
                              spike_room=spike_room, occupied=occupied)
        except RouteError:
            if not occupied:
                raise
            # Distinguish a moving blocker from a permanently disconnected room.
            safe_path(terrain, position(state), goal, spike_room=spike_room)
            if replans >= 4:
                raise RouteError("Living creatures continue to block the Hall passage.")
            replans += 1
            wait(host, .5)
            state = host.state(mid)
            continue
        tile,direction,dash = steps[0]
        if (not spike_room and threats and len(steps)>1 and not dash
                and steps[1][1:]==(direction,False) and monotonic()>=getattr(host,"hall_dash_ready",0)):
            landing = steps[1][0]
            def clearance(point):
                return min(abs(point[0]-x)+abs(point[1]-y) for x,y in threats)
            if (clearance(position(state))<=5 and clearance(landing)>clearance(position(state))
                    and tile not in occupied and landing not in occupied):
                tile,dash = landing,True
        if dash:
            cooldown = getattr(host, "hall_dash_ready", 0) - monotonic()
            if cooldown > 0:
                wait(host, cooldown)
                fresh = host.state(mid)
                if position(fresh) != position(state):
                    raise SafetyRetreat("Movement changed while waiting for Dash.")
                state = fresh
                continue  # Creatures can occupy either dash tile during the cooldown.
            fresh = host.state(mid)
            if position(fresh) != position(state):
                raise SafetyRetreat("Movement changed while waiting for Dash.")
            facing = host.request(dict(op='face',mapId=mid,direction=direction))
            if facing.get('status') not in ('sent','confirmed'):
                raise RouteError('Dash heading was not confirmed.')
            if (facing.get('changes') or {}).get('player') and position(facing['changes']) != position(fresh):
                raise SafetyRetreat("Movement changed while turning for Dash.")
            result = host.request(dict(op='use-skill',mapId=mid,target=6))
            host.hall_dash_ready = monotonic() + 4
        else:
            result = host.request(dict(op='walk',mapId=mid,x=tile[0],y=tile[1],
                                       directStep=True,useDash=False,travelOnly=True))
        if not dash and result.get('reasonCode') == 'position-refused':
            fresh = ready_room(host)
            if fresh['map'] != mid or (fresh.get('pending') or {}).get('MovePending'):
                raise RouteError('Hall step is still unsettled after the position refusal.')
            if position(fresh) not in (position(state), tile):
                raise SafetyRetreat('Recovery displaced the player during a Hall step.')
            replans = 0 if position(fresh) == tile else replans + 1
            if replans >= 4:
                raise RouteError('Four Hall steps were refused at the observed position.')
            state = fresh
            continue
        if result.get('reasonCode') == 'route-unreachable':
            current = host.state(mid)
            if position(current) != position(state):
                raise SafetyRetreat('Recovery moved the player before the planned step.')
        if result.get('status') in ('retreating','recovering') or 'retreating' in (result.get('detail') or '').lower():
            raise SafetyRetreat('Guard interrupted the approach.')
        if result.get('status') not in ('arrived','attempted','confirmed'):
            raise RouteError(f'Hall floor movement interrupted: {result.get("detail")}')
        if spike_room:
            # A walk acknowledgement can precede the spike damage update.
            # Recheck health between exposures before stepping on another trap.
            wait(host, 1.5)
        state = host.state(mid)
        if spike_room and state['player']['Hp'] < .8 * state['player']['MaxHp']:
            host.recover_travel_health(mid, full=True)
            state = host.state(mid)
        if dash and position(state) != tile:
            deadline = monotonic() + 2
            while position(state) != tile and monotonic() < deadline:
                wait(host, .15)
                state = host.state(mid)
        if position(state) != tile:
            replans += 1
            if replans >= 4:
                raise RouteError('Four consecutive floor movements missed their destinations.')
            continue
        replans = 0


class DoorTransitionUnconfirmed(RouteError):
    """The ordinary door step finished without an observed transition."""


class ClosedHallGate(TravelSupplyError):
    """A settled gate with no currently permitted way through."""


class MissingSwitchHats(ClosedHallGate):
    """Verified bag stock cannot cover the unoccupied Hall switches."""

    def __init__(self, needed, owned):
        self.needed = needed
        self.owned = owned
        super().__init__(f'The Hall gate needs {needed} switch offering(s). Magician Hats in bag: {owned}.')


def cross(host, mid, door, terrain):
    origin = position(host.state(mid))
    spike_room = mid == 665 and door == (43,43) and origin in terrain.trap_tiles
    options = []
    for dx,dy in DIRECTIONS:
        point=door[0]+dx,door[1]+dy
        try:
            steps = safe_path(terrain,origin,point,spike_room=spike_room)
        except RouteError:
            continue
        options.append((len(steps),point))
    if not options:
        raise RouteError(f'No safe approach to {door}.')
    approach=min(options)[1]
    floor(host,mid,approach,terrain,spike_room=spike_room)
    response=host.request(dict(op='walk',mapId=mid,x=door[0],y=door[1],useDash=False,travelOnly=True))
    if response.get("status") in ("retreating", "recovering"):
        raise SafetyRetreat("Recovery interrupted the doorway crossing.")
    deadline=monotonic()+4
    while True:
        state=host.farm_state()
        if state.get('ready') and (state['map']!=mid or
                response.get('reasonCode') == 'map-changed' and
                sum(abs(a-b) for a,b in zip(position(state),door))>2):
            return state
        if monotonic()>=deadline:
            raise DoorTransitionUnconfirmed(f'Door {door} did not confirm a transition: {response.get("detail")}')
        wait(host,.15)


def leave_hall(host, destination):
    """Follow return doors from the observed room; Hall foyer doors can shuffle."""
    model = CostModel()
    doors = ((12,78), (27,63), (12,68), (17,78), (17,68), (22,63))
    tried = 0
    for _ in range(24):
        state = ready_room(host)
        mid = state['map']
        if mid == destination or mid not in (665, 666):
            return mid
        terrain = model.metadata(mid)[2]
        area = reachable(terrain, position(state))
        if mid == 666:
            if (24,101) in area:
                if tried >= len(doors):
                    raise RouteError('All six Hall doors returned within the Hall.')
                door = doors[tried]
                tried += 1
            elif (36,65) in area:
                door = (33,65)
            else:
                door = (42,57)
        elif (13,87) in area:
            door = (2,87)
        elif (46,4) in area:
            door = (42,12)
        elif (49,46) in area:
            door = (43,43)
        else:
            door = (3,47)
        cross(host, mid, door, terrain)
    raise RouteError('Unable to leave the Hall within the return-door search budget.')


DOOR_HISTORY = ROOT / 'playthrough/state/automation/hall-door-history.json'


def door_order(mid, choices, history, now):
    def rank(door):
        event = history.get(f'{mid}/{door[0]}/{door[1]}', {})
        if not 0 <= now - event.get('at', 0) < 1800:
            return 1
        return 0 if event.get('forward') else 2
    return sorted(choices, key=rank)


def ready_room(host):
    deadline = monotonic() + 65
    while True:
        state = host.farm_state()
        if state.get('ready') and state.get('player'):
            return state
        if monotonic() >= deadline:
            raise RouteError('Hall scene did not settle before the travel deadline.')
        wait(host, .2)


def reach(host,profile):
    try:
        history = json.loads(DOOR_HISTORY.read_text())
    except FileNotFoundError:
        history = {}
    turns = {665: 0, 666: 0, 'history': history,
             'order': {665: door_order(665, STORAGE_DOORS, history, time()),
                       666: door_order(666, HALL_DOORS, history, time())}}
    while True:
        try:
            return follow(host, profile, turns)
        except (SafetyRetreat, LowTravelHealth):
            state=host.farm_state()
            if state.get('ready'):
                host.recover_travel_health(state['map'],full=True)
            else:
                wait(host,1)


def follow(host, profile, turns=None):
    mid = ready_room(host)['map']
    stock_goal = profile.get('combatPotionStock')
    prepare_supplies = stock_goal and not getattr(host, 'route_only', False) and mid not in (665,666,667)
    if prepare_supplies or mid not in (28,662,663,665,666,667):
        initial = host.farm_state()['player']
        if initial['Hp'] < .8 * initial['MaxHp']:
            host.recover_travel_health(mid, full=True)
        if prepare_supplies:
            from playthrough.automation.farming.hall_supplies import restock
            restock(host, stock_goal)
            mid = ready_room(host)['map']
        if mid not in (28,662,663,665,666,667):
            host.travel_to(mid,28)
    state=host.farm_state()
    if state['map']==28 and state['player']['Hp'] < state['player']['MaxHp']:
        host.recover_travel_health(28,full=True)
    elif state['map'] in (665,666,667) and state['player']['Hp'] < .8*state['player']['MaxHp']:
        host.recover_travel_health(state['map'],full=True)
    check=host.request(dict(op='quest-history',mapId=host.farm_state()['map']))
    history=host.request(dict(op='observe',section='quest-history')).get('changes') or {}
    if check.get('status')!='received' or history.get('pending') or 44 not in history.get('questIds',[]):
        raise TravelSupplyError('Complete Behind The Curtains before entering Deep Storage.')
    target = profile['combatPosition']
    goal = target['x'],target['y']
    model=CostModel()
    if turns is None:
        turns = {665: 0, 666: 0}
    while True:
        state=ready_room(host)
        mid=state['map']
        if mid not in (28,662,663,665,666,667):
            raise RouteError(f'Hall route changed to map {mid}; replan from live position.')
        terrain=model.metadata(mid)[2]
        origin=position(state)
        area=reachable(terrain,origin)
        if mid in (28,662,663):
            gate,next_map={28:((7,31),662),662:((13,24),663),663:((1,17),665)}[mid]
            host.route([dict(op='walk',mapId=mid,x=gate[0],y=gate[1],arrivalMap=next_map)])
            continue
        if mid==666 and goal in area:
            floor(host,mid,goal,terrain)
            host.report(dict(status='hunt-area-arrived',mapId=mid,x=goal[0],y=goal[1],
                             monsterDefinitionId=profile['monsterDefinitionId']))
            return
        shuffled = False
        if mid==667:
            if (8,103) in area:
                door=(8,104)
            elif (10,18) in area:
                door=(10,19)
            elif (42,103) in area:
                door=(41,103)
            else:
                raise RouteError('No known return door from this Hall room.')
        elif mid==666 and (24,101) in reachable(terrain,goal) and (24,101) not in area:
            # The Banshee hold is downstairs. Follow the return side of each
            # staircase when resuming from the northern rooms.
            door=(33,65) if (36,65) in area else (42,57)
        elif mid==665 and (46,4) in area:
            door=(51,3)
            # A fresh login may omit an already-open portal. Try the ordinary
            # crossing before spending or moving any switch items.
            try:
                arrived = cross(host,mid,door,terrain)
            except DoorTransitionUnconfirmed:
                current = ready_room(host)
                if current['map'] != mid:
                    continue
                if (46,4) not in reachable(terrain,position(current)):
                    continue
                try:
                    open_gate(host,terrain)
                except ClosedHallGate as blocker:
                    if (isinstance(blocker, MissingSwitchHats) and getattr(host, 'buy_hall_hats', False)
                            and not turns.get('gate_restock')):
                        turns['gate_restock'] = True
                        outside = leave_hall(host, 28)
                        if outside != 28:
                            host.travel_to(outside, 28)
                        stock_hats(host, blocker.needed)
                    elif getattr(host, 'wait_for_hall_gate', False):
                        wait_for_gate(host, blocker)
                    else:
                        raise
                    continue
            else:
                host.diagnostic('hall-passage', dict(mapId=mid, door=door, arrivalMap=arrived['map'],
                                                     x=position(arrived)[0], y=position(arrived)[1]))
                continue
        elif mid==665 and (13,87) in area:
            door=(12,87)
        elif mid==665 and (49,46) in area:
            door=(43,43)
        elif mid==666 and (36,65) in area:
            door=(42,60)
        else:
            choices=STORAGE_DOORS if mid==665 else HALL_DOORS
            choices=turns.get('order',{}).get(mid,choices)
            index=turns[mid]
            if index>=len(choices)*3:
                raise RouteError('Shuffled doors have not led to the next room after three passes.')
            shuffled = True
            door=choices[index%len(choices)]
            history = turns.get('history', {})
            for known in door_order(mid, choices, history, time()):
                hint = history.get(f'{mid}/{known[0]}/{known[1]}', {})
                if hint.get('forward') and 0 <= time()-hint['at'] < 1800:
                    door = known
                    break
        arrived = cross(host,mid,door,terrain)
        if shuffled:
            turns[mid] += 1
        x, y = position(arrived)
        if shuffled and 'history' in turns:
            anchor = (46,4) if mid == 665 else (36,65)
            forward = arrived['map'] == mid and anchor in reachable(terrain,(x,y))
            turns['history'][f'{mid}/{door[0]}/{door[1]}'] = dict(at=time(),forward=forward)
            atomic_json(DOOR_HISTORY, turns['history'], durable=True)
        host.diagnostic('hall-passage', dict(mapId=mid, door=door, arrivalMap=arrived['map'], x=x, y=y))


HAT=1757
PLATES=((46,3),(53,3))
OFFERING_RECEIPT=ROOT/'playthrough/state/automation/hall-offering.json'


def stock_hats(host, needed=2):
    """Top up to two hats only at the known shop and observed unit price."""
    receipt_path=OFFERING_RECEIPT.with_name('hall-hat-purchase.json')
    state=host.state(28)
    stock=inventory_counts(state)
    if stock is None:
        raise TravelSupplyError('Cannot verify stock for theatre supplies.')
    receipt=json.loads(receipt_path.read_text()) if receipt_path.exists() else {}
    if receipt.get('status')=='pending':
        if stock.get(HAT,0)!=receipt['before']+1 or stock.get(1,0)!=receipt['eons']-1800:
            raise TravelSupplyError('Previous theatre purchase requires reconciliation.')
        atomic_json(receipt_path,dict(receipt,status='confirmed'),durable=True)
    if stock.get(HAT,0)>=needed:
        return
    host.route([dict(op='walk',mapId=28,x=7,y=34,arrivalMap=28)])
    state=host.state(28)
    vendor=next((n for n in state['nearby']['npcs'] if n.get('DefinitionId')==873),None)
    if not vendor:
        raise TravelSupplyError('The theatre hat seller is unavailable.')
    response=host.request(dict(op='shop',mapId=28,target=vendor['Id']))
    shop=(response.get('changes') or {}).get('shop') or {}
    if shop.get('Name')!='Clown&Chicken' or not any(
            i['ItemId']==HAT and i['BuyPrice']==1800 for i in shop.get('Items',[])):
        raise TravelSupplyError('Expected theatre hat listing at 1,800 Eons is unavailable.')
    try:
        for _ in range(needed-stock.get(HAT,0)):
            if stock.get(1,0)<1800:
                raise TravelSupplyError('Insufficient Eons for a Magician Hat.')
            offers=(host.state(28).get('shop') or {}).get('purchases',[])
            offer=next((o for o in offers if o.get('ItemId')==HAT and o.get('BuyPrice')==1800 and o.get('key')),None)
            if not offer:
                raise TravelSupplyError('Current theatre hat offer could not be verified.')
            receipt=dict(status='pending',before=stock.get(HAT,0),eons=stock[1])
            atomic_json(receipt_path,receipt,durable=True)
            result=host.request(dict(op='buy',mapId=28,target=HAT,index=1,key=offer['key']))
            stock=inventory_counts(host.state(28))
            if (result.get('status')!='confirmed' or stock is None or
                    stock.get(HAT,0)!=receipt['before']+1 or stock.get(1,0)!=receipt['eons']-1800):
                raise TravelSupplyError('Hat purchase was not confirmed; receipt retained.')
            atomic_json(receipt_path,dict(receipt,status='confirmed'),durable=True)
    finally:
        host.request(dict(op='close',mapId=28))


def floor_hat(state,point):
    return any(item.get('ItemId')==HAT and (item.get('X'),item.get('Y'))==point
               and item.get('Amount',0)>0 for item in state['nearby']['items'])


def rearm_switches(host, terrain, record, file):
    """Reclaim only exact, previously confirmed ground drops before reoffering."""
    for x,y in PLATES:
        key = f'{x},{y}'
        ident = record.get(key)
        if ident is None:
            continue
        floor(host,665,(x,y+1),terrain)
        state = host.state(665)
        item = next((i for i in state['nearby']['items'] if i.get('Id')==ident
                     and i.get('ItemId')==HAT and (i['X'],i['Y'],i['Amount'])==(x,y,1)),None)
        if not item:
            continue
        stock = inventory_counts(state)
        if stock is None:
            raise TravelSupplyError('Cannot verify hat stock before reclaiming the switch.')
        record['pending'] = dict(point=key,before=stock.get(HAT,0))
        atomic_json(file, record, durable=True)
        result = host.request(dict(op='pickup',mapId=665,target=ident))
        fresh = host.state(665)
        after = inventory_counts(fresh)
        if (result.get('status')!='confirmed' or after is None or after.get(HAT)!=stock.get(HAT,0)+1
                or floor_hat(fresh,(x,y))):
            raise TravelSupplyError('Switch pickup is unconfirmed. Do not repeat it.')
        del record[key], record['pending']
        atomic_json(file,record,durable=True)
        host.hall_hats_placed = max(0,getattr(host,'hall_hats_placed',0)-1)


def gate_open(host):
    response = host.request(dict(op='observe', section='map'))
    if response.get('status') != 'observed':
        raise RouteError('Gate state unavailable.')
    return any(p['Y'] == 3 and 48 <= p['X'] <= 51 for p in
               (response.get('changes') or {}).get('openPortals', []))


def wait_for_gate(host, blocker):
    """Wait in the switch room and replan only after a fresh change."""
    host.report(dict(status='hall-gate-waiting', reason=str(blocker)))
    try:
        while True:
            wait(host, 15)
            state = ready_room(host)
            if state['map'] != 665 or position(state) != (49, 4):
                return
            player = state['player']
            if player['Hp'] < .8 * player['MaxHp']:
                raise LowTravelHealth('Health fell while waiting for the Hall gate.')
            if gate_open(host):
                return
            if isinstance(blocker, MissingSwitchHats):
                stock = inventory_counts(state)
                needed = sum(not floor_hat(state, point) for point in PLATES)
                if stock is not None and stock.get(HAT, 0) >= needed:
                    return
    finally:
        host.report(dict(status='hall-gate-wait-ended'))


def open_gate(host,terrain):
    if gate_open(host):
        return
    receipt=json.loads(OFFERING_RECEIPT.read_text()) if OFFERING_RECEIPT.exists() else {}
    if receipt.get('status')=='pending':
        point=tuple(receipt['point'])
        if point not in PLATES:
            raise TravelSupplyError('Unrecognized pending hat placement.')
        floor(host,665,(point[0],point[1]+1),terrain)
        state=host.state(665)
        stock=inventory_counts(state)
        if stock is None or not floor_hat(state,point) or stock.get(HAT,0)!=receipt['before']-1:
            raise TravelSupplyError('Previous hat placement is unconfirmed. Reconcile before another offering.')
        atomic_json(OFFERING_RECEIPT,dict(receipt,status='confirmed'),durable=True)
    # From the midpoint both plates are visible in the same nearby observation.
    floor(host,665,(49,4),terrain)
    state = host.state(665)
    floor_file = OFFERING_RECEIPT.with_name('hall-switch-items.json')
    placements = json.loads(floor_file.read_text()) if floor_file.exists() else {}
    if placements.get('pending'):
        pending = placements['pending']
        stock = inventory_counts(state)
        point = tuple(map(int,pending['point'].split(',')))
        if stock is None or stock.get(HAT,0)!=pending['before']+1 or floor_hat(state,point):
            raise TravelSupplyError('An earlier switch pickup needs reconciliation.')
        placements.pop(pending['point'],None)
        del placements['pending']
        atomic_json(floor_file,placements,durable=True)
    if (placements and getattr(host,'use_hall_hats',False)
            and all(floor_hat(state,point) for point in PLATES)):
        rearm_switches(host,terrain,placements,floor_file)
        floor(host,665,(49,4),terrain)
        state = host.state(665)
    needed = sum(not floor_hat(state, point) for point in PLATES)
    if needed:
        if not getattr(host, 'use_hall_hats', False):
            raise ClosedHallGate('Gate closed. Two Magician Hats may be lost on the floor. Enable the owned-hats option to place them.')
        stock = inventory_counts(state)
        if stock is None:
            raise TravelSupplyError('Cannot verify Magician Hats in the bag.')
        if stock.get(HAT, 0) < needed:
            raise MissingSwitchHats(needed, stock.get(HAT, 0))
        if getattr(host, 'hall_hats_placed', 0) + needed > 2:
            raise TravelSupplyError('Both authorized hats were already placed during this trip.')
    for x,y in PLATES:
        floor(host,665,(x,y+1),terrain)
        state=host.state(665)
        stock=inventory_counts(state)
        if stock is None:
            raise TravelSupplyError('Hall gate inventory is unavailable.')
        if floor_hat(state,(x,y)):
            continue
        if not getattr(host,'use_hall_hats',False) or getattr(host,'hall_hats_placed',0)>=2:
            raise TravelSupplyError('A switch changed. Another offering is needed to enter the Hall.')
        item=next((i for i in state['inventory']['items'] if i.get('id')==HAT and i.get('key') and i.get('Amount',0)>0),None)
        if not item:
            raise TravelSupplyError('The Hall gate requires another owned Magician Hat.')
        receipt=dict(status='pending',point=[x,y],before=stock[HAT])
        atomic_json(OFFERING_RECEIPT,receipt,durable=True)
        result=host.request(dict(op='drop',mapId=665,target=HAT,key=item['key'],index=1,x=x,y=y))
        fresh=host.state(665)
        counts=inventory_counts(fresh)
        if (result.get('status')!='confirmed' or counts is None or counts.get(HAT,0)!=stock[HAT]-1
                or not floor_hat(fresh,(x,y))):
            raise TravelSupplyError('Hat placement unconfirmed; retained receipt before any further offering.')
        placed = next(i for i in fresh['nearby']['items'] if i.get('ItemId')==HAT and (i['X'],i['Y'])==(x,y))
        placements[f'{x},{y}'] = placed['Id']
        atomic_json(floor_file,placements,durable=True)
        host.hall_hats_placed = getattr(host, 'hall_hats_placed', 0) + 1
        atomic_json(OFFERING_RECEIPT,dict(receipt,status='confirmed'),durable=True)
    # The visible portal list can be empty on a fresh login even when both
    # offerings persist. The caller tries one ordinary crossing, and requires
    # the destination scene as proof of passage.

"""Local defensive melee positioning; native controls retain movement authority."""
from collections import deque
from playthrough.automation.routing.costs import CostModel
from playthrough.automation.routing.topology import occupiable
from playthrough.automation.farming.movement import no_route
from playthrough.automation.farming.outcomes import StateUnavailable, ActionError, ReconciledMovement

DIRECTIONS=((0,1),(-1,0),(0,-1),(1,0))

def navigation(metadata,snapshot,target,*,defensive=None):
    player=snapshot['player'];origin=(player['X'],player['Y'])
    portals={(p.x,p.y) for p in metadata.portals}
    def ground(point):
        return (metadata.trap_tiles is not None and point not in metadata.trap_tiles
                and metadata.inside(*point) and metadata.tiles.get(point,0) in (0,90)
                and all(abs(point[0]-x)+abs(point[1]-y)>1 for x,y in portals))
    living=[n for n in snapshot.get('nearby',{}).get('npcs',[]) if not n.get('dead')]
    occupied={(n['X'],n['Y']) for n in living if n.get('walkBlocking',True)}
    others=[n for n in living if n.get('aggressive') and n['Id']!=target['Id']]
    threats=[n for n in living if n.get('aggressive')]
    def safe_step(point):
        if (not ground(point) or point in occupied
                or any(abs(point[0]-n['X'])+abs(point[1]-n['Y'])<=1 for n in others)):
            return False
        if sum(abs(point[0]-n['X'])+abs(point[1]-n['Y'])<=8 for n in threats)>=2:
            # Check every approach tile, not just the eventual holding corner.
            exits=0
            for dx,dy in DIRECTIONS:
                nxt=(point[0]+dx,point[1]+dy)
                if (ground(nxt) and nxt not in occupied
                        and all(abs(nxt[0]-n['X'])+abs(nxt[1]-n['Y'])>1 for n in threats)):
                    exits+=1
            if exits<2:
                one_entry=sum(metadata.inside(point[0]+dx,point[1]+dy)
                    and occupiable(metadata.tiles.get((point[0]+dx,point[1]+dy),0)) for dx,dy in DIRECTIONS)==1
                if point!=defensive or not one_entry:return False
        return True
    return origin,ground,safe_step,others

def bait_step(metadata,snapshot,target,*,stop_distance=2):
    origin,_,safe_step,_=navigation(metadata,snapshot,target)
    # Breadth-first order breaks equal-distance ties in favor of the shortest approach.
    queue = deque([(origin, None, 0)])
    seen = {origin}
    best_distance = abs(origin[0]-target['X']) + abs(origin[1]-target['Y'])
    best_step = None
    while queue:
        point, first_step, steps = queue.popleft()
        distance = abs(point[0]-target['X']) + abs(point[1]-target['Y'])
        if distance <= stop_distance:
            return first_step
        if distance < best_distance:
            best_distance, best_step = distance, first_step
        if steps == 12:
            continue
        for dx,dy in DIRECTIONS:
            nxt = (point[0]+dx, point[1]+dy)
            if nxt not in seen and safe_step(nxt):
                seen.add(nxt)
                queue.append((nxt, nxt if first_step is None else first_step, steps+1))
    return best_step


def corner_stride(snapshot, path):
    """Use the native walk/dash controller for two reviewed tiles on a straight pull."""
    if len(path) < 3:
        return None  # Preserve the final guarded step into the hold.
    player = snapshot['player']
    direction = player.get('Direction')
    if direction not in range(4):
        return None
    dx, dy = DIRECTIONS[direction]
    x, y = player['X'], player['Y']
    if path[:2] != ((x+dx,y+dy), (x+2*dx,y+2*dy)):
        return None
    for npc in snapshot.get('nearby', {}).get('npcs', []):
        if npc.get('aggressive') and not npc.get('dead'):
            start = abs(x-npc['X']) + abs(y-npc['Y'])
            if start <= 4 and any(abs(tx-npc['X'])+abs(ty-npc['Y']) < start for tx,ty in path[:2]):
                return None
    return path[1]


def choose(metadata, snapshot, target, *, preferred=None, excluded=(), radius=48, stride=False, fixed=False):
    """Reject closing packs before preferring a narrow attack approach.

    Count open tiles rather than promising a cap on NPCs: monsters may stack.
    Keep the actual planned first step so live routing cannot choose a hazard detour.
    """
    origin,ground,safe_step,others=navigation(metadata,snapshot,target,defensive=preferred)
    if fixed and (preferred is None or preferred in excluded or not ground(preferred)
                  or abs(preferred[0]-target['X'])+abs(preferred[1]-target['Y']) > radius):
        return None
    paths={origin:()};queue=deque([origin]);candidates=[]
    while queue:
        point=queue.popleft();path=paths[point];x,y=point
        # Ordinary adjacent terrain still counts as an attack approach even if
        # it is too close to a portal to select as our own standing destination.
        openings = 0
        if not fixed or point == preferred:
            openings = sum(metadata.inside(x+dx,y+dy) and occupiable(metadata.tiles.get((x+dx,y+dy),0))
                           for dx,dy in DIRECTIONS)
        if 1<=openings<=2 and ground(point) and point not in excluded and abs(x-target['X'])+abs(y-target['Y'])<=radius:
            # A second creature can occupy either approach before the player
            # exits. Narrow geometry is useful only while the pull is isolated.
            # A one-entry hold cannot be overrun from another direction just
            # because a queued creature turns around the wall. Stacking may
            # still allow several attackers; the ordinary HP floor remains.
            closing = openings>1 and any(abs(x-n['X'])+abs(y-n['Y'])<=4 for n in others)
            exposure=sum(abs(x-n['X'])+abs(y-n['Y'])<=8 for n in others)
            if not closing:
                # Keep a still-safe anchor instead of walking across the room
                # whenever a pursuer crosses the eight-tile exposure boundary.
                if openings == 1 and point == preferred:
                    # No other point can beat a reachable preferred one-entry hold.
                    result = dict(x=x,y=y,next=path[0] if path else None,openings=1,nearbyThreats=exposure)
                    if stride:
                        result['stride'] = corner_stride(snapshot, path)
                    return result
                candidates.append(((openings,0 if point==preferred else 1,exposure,len(path),x,y),point,path))
        if len(path)>=radius:continue
        for dx,dy in DIRECTIONS:
            nxt=(x+dx,y+dy)
            if nxt not in paths and safe_step(nxt):paths[nxt]=path+(nxt,);queue.append(nxt)
    if not candidates:return None
    score,point,path=min(candidates)
    return dict(x=point[0],y=point[1],next=path[0] if path else None,openings=score[0],nearbyThreats=score[2])


def can_defend_hold(farmer, snapshot, target=None, *, select=False):
    """A nearby reachable primary can interrupt optional healing without a new pull."""
    hold = farmer.profile.get('combatPosition')
    player = snapshot['player']
    if (not farmer.profile.get('fixedCornerPull') or not farmer.profile.get('minPullHealthPercent')
            or not farmer.profile.get('emergencyMelee')
            or (farmer.profile.get('healingPotion') and not farmer.profile.get('restPotionCooldownSeconds'))
            or not hold or snapshot['map'] != farmer.profile['mapId']
            or (player['X'], player['Y']) != (hold['x'], hold['y'])
            or farmer.flow.healing_to_resume or player['Hp'] * 10 < player['MaxHp'] * 7
            or player['Hp'] * 100 >= player['MaxHp'] * farmer.profile['minPullHealthPercent']):
        return False
    limits = farmer.health_limits()
    margin = player['Hp'] - limits['start']
    hit = farmer.observed_largest_hit
    loss = farmer.observed_fight_loss
    pursuer = None
    if margin <= loss or margin <= 2 * hit:
        # A single incoming primary at a surveyed hold needs room for the
        # worst observed fight and at least 1.5 peak hits. Never use this
        # narrower margin to pull, leave the hold or face several enemies.
        if (loss < hit or hit <= 0 or margin <= hit or player['Hp'] * 4 < player['MaxHp'] * 3):
            return False
        living = [n for n in snapshot.get('nearby', {}).get('npcs', [])
                  if not n.get('dead') and n.get('aggressive')]
        if margin <= loss or margin * 2 <= 3 * hit:
            # For a lone confirmed pursuer, budget the fight against the
            # actual retreat reserve. The start floor already includes a
            # damage allowance. Still require a full hit above that floor.
            room = player['Hp'] - limits.get('reserve', limits['start'])
            if (room <= loss or room * 2 <= 3 * hit or len(living) != 1
                    or living[0].get('followingPlayer') is not True):
                return False
            pursuer = living[0]
        elif len(living) == 2:
            # One known idle spawn at the edge of view is not a second pursuer.
            # Require explicit observations and defend only against the follower.
            pursuer, other = living
            if other.get('followingPlayer') is True:
                pursuer, other = other, pursuer
            if (pursuer.get('followingPlayer') is not True or other.get('DefinitionId') not in farmer.primary_monsters
                    or other.get('followingPlayer') is not False or other.get('attackTargetIsPlayer') is not False
                    or type(other.get('X')) is not int or type(other.get('Y')) is not int
                    or abs(other['X'] - player['X']) + abs(other['Y'] - player['Y']) < 12):
                return False
        elif len(living) != 1:
            return False
    if select:
        target = farmer.primary_target()
    if (not target or (pursuer is not None and target.get('Id') != pursuer.get('Id'))
            or target.get('DefinitionId') not in farmer.primary_monsters
            or type(target.get('steps')) is not int or not 0 <= target['steps'] <= 6):
        return False
    # Never preempt rest for a blocked or distant target in a neighboring room.
    enemy = next((n for n in snapshot.get('nearby', {}).get('npcs', [])
                  if n.get('Id') == target['Id'] and n.get('DefinitionId') == target['DefinitionId']
                  and n.get('aggressive') and not n.get('dead')), None)
    if not enemy or abs(enemy['X'] - player['X']) + abs(enemy['Y'] - player['Y']) > 7:
        return False
    entry = CostModel().metadata(snapshot['map'])
    if entry is None or entry[2].trap_tiles != frozenset():
        return False
    point = player['X'], player['Y']
    candidate = choose(entry[2], snapshot, enemy, preferred=point, fixed=True)
    return bool(candidate and candidate['openings'] == 1 and candidate['next'] is None)


def prepare(farmer, target, *, snapshot=None):
    snapshot = farmer.state() if snapshot is None else snapshot
    if getattr(farmer,'corner_map',None)!=snapshot['map']:
        farmer.corner_map=snapshot['map']
        farmer.corner_anchor=None
        farmer.blocked_corners={}
        farmer.corner_bait=None
    entry=CostModel().metadata(snapshot['map'])
    if entry is None:raise StateUnavailable('Corner combat requires current map terrain.')
    observed=snapshot.get('nearby',{}).get('npcs',[])
    live=next((n for n in observed if n['Id']==target['Id'] and not n.get('dead')
               and n.get('DefinitionId')==target.get('DefinitionId')),None)
    if live is None:
        result=farmer.host.request(dict(op='observe',section='population'))
        if result.get('status')!='observed':raise StateUnavailable('Corner target observation unavailable.')
        live=next((n for n in (result.get('changes') or {}).get('npcs',[])
                   if n['Id']==target['Id'] and not n.get('dead')
                   and n.get('DefinitionId')==target.get('DefinitionId')),None)
    if live is None:
        farmer.exclude_target(target['Id'],10)
        return None
    defend = can_defend_hold(farmer, snapshot, target)
    target=live
    distance=abs(snapshot['player']['X']-live['X'])+abs(snapshot['player']['Y']-live['Y'])
    bait=getattr(farmer,'corner_bait',None)
    if bait and (bait['target']!=target['Id'] or target.get('followingPlayer') or distance<=2):
        farmer.corner_bait=None
        bait=None
    now=farmer.clock()
    blocked={point:until for point,until in getattr(farmer,'blocked_corners',{}).items() if until>now}
    farmer.blocked_corners=blocked
    fixed=farmer.profile.get('combatPosition')
    fixed_pull=farmer.profile.get('fixedCornerPull', False)
    preferred=(fixed['x'],fixed['y']) if fixed_pull else getattr(farmer,'corner_anchor',None)
    candidate=choose(entry[2],snapshot,target,preferred=preferred,excluded=blocked,
                     stride=farmer.profile.get('cornerStride',False),fixed=fixed_pull)
    if candidate is None:
        if fixed_pull:farmer.area_return_pending=True
        farmer.corner_anchor=None
        farmer.exclude_target(target['Id'],10)
        farmer.explain('corner-unavailable','No reachable defensive corner; repositioning before combat.')
        return None
    farmer.corner_anchor=(candidate['x'],candidate['y'])
    if (fixed and (snapshot['player']['X'],snapshot['player']['Y'])==(fixed['x'],fixed['y'])
            and farmer.corner_anchor==(fixed['x'],fixed['y']) and distance<=12
            and (distance<=2 or target.get('followingPlayer')
                 or fixed_pull and candidate['openings']==1 and (distance<=3 or defend))):
        farmer.corner_bait=None
        farmer.explain('corner-fighting','Holding the selected defensive position while enemies approach.')
        return dict(x=fixed['x'],y=fixed['y'],holdPosition=True)
    player = snapshot['player']
    isolated = not any(n.get('aggressive') and not n.get('dead') and n['Id'] != target['Id']
                       and (n.get('followingPlayer') or abs(n['X']-player['X'])+abs(n['Y']-player['Y']) <= 5)
                       for n in observed)
    from playthrough.automation.farming.areas import pull_radius, ready_to_pull
    can_bait = not fixed_pull or (isolated and ready_to_pull(farmer, player)
                                  and not getattr(farmer, 'area_return_pending', False))
    if not can_bait:
        if fixed_pull and candidate['next'] is not None:
            # Once a pack aborts a pull, finish the retreat even if the second
            # enemy briefly slips past the five-tile isolation boundary.
            farmer.area_return_pending = True
        farmer.corner_bait = bait = None
        if not candidate['next'] and not target.get('followingPlayer') and distance > 2:
            if (isolated and farmer.profile.get('minPullHealthPercent')
                    and (snapshot.get('safety') or {}).get('immediateDanger') is False):
                farmer.recover(snapshot, for_pull=True)
                return None  # Reobserve the enemy and its approach after healing.
            # A recent hit keeps immediateDanger set even after its attacker
            # dies. Do not blacklist the next primary while it closes on us.
            recent = getattr(farmer, 'last_kill_at', None)
            if (fixed_pull and farmer.profile.get('emergencyMelee') and candidate['openings']==1
                    and isolated and target.get('DefinitionId') in farmer.primary_monsters
                    and recent and recent[0]==snapshot['map'] and 0 <= now-recent[1] < 3
                    and player['Hp'] > farmer.health_limits()['start'] and not farmer.flow.healing_to_resume
                    and snapshot.get('safety', {}).get('immediateDanger') is True):
                farmer.explain('corner-watching', 'Rechecking the next enemy while the last hit settles.')
                farmer.host.cancelled.wait(.1)
                return None
            farmer.exclude_target(target['Id'], 5)
            return None
    if can_bait and bait is None and distance>2 and not target.get('followingPlayer'):
        bait=farmer.corner_bait=dict(target=target['Id'],steps=0)
    # A distant idle creature will not cross the room just because we hold a
    # corner. Commit a bounded bait approach, then return to the anchor, rather
    # than alternating one step toward the creature and one step back.
    if bait:
        if distance<=6:
            watching=bait.setdefault('watching',farmer.clock())
            grace = .5 if fixed_pull and candidate['next'] is not None else 3
            if farmer.clock()-watching<grace:
                farmer.explain('corner-baiting','Waiting briefly for the enemy to start following.')
                farmer.host.cancelled.wait(.2)
                return None
        step=bait_step(entry[2],snapshot,target)
        if step and fixed_pull:
            reach = pull_radius(farmer.profile)
            if abs(step[0]-preferred[0]) + abs(step[1]-preferred[1]) > reach:
                step = None
        if bait['steps'] >= max(12, farmer.profile.get('pullRadius', 0)) or step is None:
            if fixed_pull and candidate['next'] is not None:
                farmer.area_return_pending = True
            farmer.corner_bait=None
            farmer.exclude_target(target['Id'],10)
            return None
        farmer.explain('corner-baiting','Approaching a distant enemy before drawing it back to the corner.')
        farmer.walk(dict(x=step[0],y=step[1],directStep=True,useDash=False),snapshot=snapshot)
        bait['steps']+=1
        farmer.approach_target=target['Id']
        return None
    if candidate['next'] is not None:
        x,y=candidate['next']
        # The farmer can walk faster than a pursuing Bogoman. A pull that
        # outruns server visibility strands the enemy halfway back to the hold.
        if (fixed_pull and farmer.profile.get('minPullHealthPercent') and can_bait
                and candidate['openings']==1 and target.get('followingPlayer')
                and (snapshot.get('safety') or {}).get('immediateDanger') is False
                and 6<=distance<=12 and abs(x-target['X'])+abs(y-target['Y'])>distance):
            location = (snapshot['map'],snapshot.get('scene'),player['X'],player['Y'],target['Id'])
            previous, deadline = getattr(farmer,'corner_pace',(None,0))
            if previous!=location:
                deadline=now+1.5
                farmer.corner_pace=(location,deadline)
            if now<deadline:
                farmer.explain('corner-positioning','Letting the isolated pursuer close before the next return step.')
                farmer.host.cancelled.wait(min(.35,deadline-now))
                return None
        farmer.explain('corner-positioning','Drawing the enemy toward a defensive corner.')
        step=dict(x=x,y=y,directStep=True,useDash=False)
        if candidate.get('stride') is not None:
            x,y=candidate['stride']
            step=dict(x=x,y=y,useDash=True)
        if farmer.profile.get('emergencyMelee') and candidate['openings']==1 and (x,y)==farmer.corner_anchor:step['defensivePosition']=True
        try:farmer.walk(step,snapshot=snapshot)
        except (ActionError, ReconciledMovement) as error:
            if not no_route(error):raise
            farmer.blocked_corners[farmer.corner_anchor]=now+20
            farmer.corner_anchor=None
        farmer.approach_target=target['Id']
        return None
    farmer.explain('corner-fighting','Holding the defensive corner while the enemy approaches.')
    return dict(x=candidate['x'],y=candidate['y'],holdPosition=True)


def remember_overrun(farmer, fields, result):
    """Keep a failed hold and its adjacent fallback tiles out of the next pull."""
    if (result.get('reasonCode') != 'corner-overrun' or not fields.get('holdPosition')
            or any(type(fields.get(k)) is not int for k in ('x','y'))):
        return
    x,y=fields['x'],fields['y']
    until=farmer.clock()+60
    for dx,dy in ((0,0),*DIRECTIONS):
        point=(x+dx,y+dy)
        farmer.blocked_corners[point]=max(farmer.blocked_corners.get(point,0),until)
    farmer.corner_anchor=None
    farmer.corner_bait=None

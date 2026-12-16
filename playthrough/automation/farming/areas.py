"""Reach a configured combat position through the shared local transport planner."""
from playthrough.automation.farming.runtime_support import route
from playthrough.automation.farming.health import pull_health_floor
from playthrough.automation.farming.outcomes import RecoveryNeeded
from playthrough.automation.routing.costs import CostModel
from playthrough.automation.routing.local_travel import reachable, travel

def prepare(farmer,snapshot):
    position=farmer.profile.get('combatPosition')
    if not position or snapshot['map']!=farmer.profile['mapId']:return snapshot
    goal=(position['x'],position['y']);player=snapshot['player'];origin=(player['X'],player['Y'])
    entry=CostModel().metadata(snapshot['map'])
    if entry is None:raise route.RouteError('Combat area requires current map terrain.')
    connected = origin == goal or goal in reachable(entry[2],origin)
    if snapshot['map']==666 and not connected:
        from playthrough.automation.routing.hall import reach
        reach(farmer.host,farmer.profile)
        snapshot=farmer.state()
        player=snapshot['player']
        origin=player['X'],player['Y']
    if farmer.profile.get('emergencyMelee'):
        gear=farmer.profile['meleeLoadout']
        farmer.host.local_emergency_policy=dict(emergencyMeleeDefinitions=[*farmer.primary_monsters, *(m["id"] for m in farmer.profile.get("secondaryMonsters", []))],
            recoveryMeleeLoadout=[gear['Weapon'],gear['Shield']])
    if not connected:
        farmer.explain('hunt-area','Travelling to the selected defensive hunting area.')
        snapshot=farmer.recover(snapshot,full=True)
        staging=farmer.profile.get('stagingPosition',position)
        stage=(staging['x'],staging['y'])
        travel(farmer.host,snapshot['map'],stage)
        snapshot=farmer.state(at_hunt=False,allow_low_health=True)
        farmer.flow.healing_to_resume=snapshot['player']['Hp']<farmer.health_limits()['resume']
        snapshot=farmer.recover(snapshot,full=True)
        farmer.flow.healing_to_resume=False
        if stage!=goal:travel(farmer.host,snapshot['map'],goal,defensive=True)
        snapshot=farmer.state(at_hunt=False,allow_low_health=True)
        farmer.area_initialized=True
        farmer.area_return_pending=True
    elif not getattr(farmer,'area_initialized',False):
        local_pull = (farmer.profile.get('fixedCornerPull') and farmer.profile.get('minPullHealthPercent')
                      and entry[2].trap_tiles == frozenset()
                      and (not outside_pull_area(farmer.profile,snapshot) or ready_to_pull(farmer,player))
                      and not farmer.flow.healing_to_resume and player['Hp'] > farmer.health_limits()['start'])
        if local_pull:
            if (snapshot.get('safety') or {}).get('immediateDanger') is not False:
                # Native escape owns the next step. An interrupted arrival at
                # pull health must not latch full recovery without a low-HP event.
                raise RecoveryNeeded("danger", snapshot)
            if not ready_to_pull(farmer,player):
                snapshot=farmer.recover(snapshot,for_pull=True)
        else:
            farmer.flow.healing_to_resume=player['Hp']<farmer.health_limits()['resume']
            snapshot=farmer.recover(snapshot,full=True)
            farmer.flow.healing_to_resume=False
        farmer.area_initialized=True
        farmer.area_return_pending=True
    current=snapshot['player']
    pending_return = getattr(farmer,'area_return_pending',False)
    fixed_pull = farmer.profile.get('fixedCornerPull',False)
    # After being displaced beyond the scout, a failed route back to the
    # hold is a shared positioning issue. Don't rule out every target in turn.
    retry_return = (pending_return and fixed_pull and farmer.corner_anchor is None
                    and farmer.profile.get('emergencyMelee') and not getattr(farmer, 'blocked_corners', {})
                    and (snapshot.get('safety') or {}).get('immediateDanger') is False
                    and abs(current['X'] - goal[0]) + abs(current['Y'] - goal[1]) >= 12
                    and ready_to_pull(farmer, current))
    direct_return = (pending_return and fixed_pull and entry[2].trap_tiles == frozenset()
                     and (outside_pull_area(farmer.profile,snapshot) or retry_return)
                     and not farmer.flow.healing_to_resume and current['Hp'] > farmer.health_limits()['start'])
    if (pending_return and (current['X'],current['Y']) != goal
            and (direct_return or not fixed_pull and current['Hp'] >= farmer.health_limits()['resume'])):
        travel(farmer.host,snapshot['map'],goal,defensive=True)
        snapshot=farmer.state(at_hunt=False,allow_low_health=True)
    if (snapshot['player']['X'],snapshot['player']['Y'])==goal:farmer.area_return_pending=False
    if farmer.corner_map!=snapshot['map']:
        farmer.corner_map=snapshot['map'];farmer.blocked_corners={};farmer.corner_bait=None
    if farmer.corner_anchor is None:farmer.corner_anchor=goal
    return snapshot

def pull_radius(profile):
    hold, scout = profile['combatPosition'], profile['scoutPosition']
    return profile.get('pullRadius', abs(scout['x']-hold['x']) + abs(scout['y']-hold['y']))


def outside_pull_area(profile, snapshot):
    if not profile.get('fixedCornerPull') or snapshot['map'] != profile['mapId']:
        return False
    hold, player = profile['combatPosition'], snapshot['player']
    return (abs(player['X']-hold['x']) + abs(player['Y']-hold['y'])
            > pull_radius(profile))

def ready_to_pull(farmer, player):
    healing = getattr(getattr(farmer,'flow',None),'healing_to_resume',False)
    return player['Hp'] >= pull_health_floor(farmer.profile,farmer.health_limits(),player,healing)


def separated_hostiles(terrain, snapshot, hostiles):
    if not hostiles:
        return True
    if not all(type(n.get('X')) is int and type(n.get('Y')) is int for n in hostiles):
        return False
    area = reachable(terrain, (snapshot['player']['X'], snapshot['player']['Y']))
    return not any(n.get('followingPlayer') or n.get('attackTargetIsPlayer')
                   or any((n['X']+dx,n['Y']+dy) in area for dx,dy in ((0,0),(1,0),(-1,0),(0,1),(0,-1)))
                   for n in hostiles)


def post_kill_rest_window(farmer, snapshot, *, extra_seconds=0, allow_distant=False):
    """Reserve a short safe rest opportunity while the native recent-hit guard settles."""
    seconds = farmer.profile.get('postKillRestSeconds', farmer.profile.get('restBeforePotionSeconds', 0))
    hold = farmer.profile.get('combatPosition')
    recent = getattr(farmer,'last_kill_at',None)
    player = snapshot['player']
    if (not seconds or not hold or not recent or recent[0] != snapshot['map']
            or farmer.clock() - recent[1] >= 15 + seconds + extra_seconds
            or (player['X'],player['Y']) != (hold['x'],hold['y'])
            or (snapshot.get('safety') or {}).get('immediateDanger') is not False):
        return False
    npcs = (snapshot.get('nearby') or {}).get('npcs')
    entry = CostModel().metadata(snapshot['map'])
    if not isinstance(npcs,list) or entry is None or entry[2].trap_tiles != frozenset():
        return False
    hostiles = [n for n in npcs if n.get('aggressive') and not n.get('dead')]
    # Wait out recent damage without starting a lap for an idle distant spawn.
    # Only the native rest-site check can authorize sitting.
    if (allow_distant and farmer.profile.get('fixedCornerPull') and farmer.profile.get('emergencyMelee')
            and player['Hp'] > farmer.health_limits()['start'] + farmer.observed_largest_hit
            and all(n.get('DefinitionId') in farmer.primary_monsters and not n.get('followingPlayer')
                    and not n.get('attackTargetIsPlayer') and type(n.get('X')) is int and type(n.get('Y')) is int
                    and abs(n['X']-player['X']) + abs(n['Y']-player['Y']) >= 10 for n in hostiles)):
        return True
    return separated_hostiles(entry[2], snapshot, hostiles)


def scout_destination(farmer,snapshot):
    """Bounded full-health activation, then let normal target/bait selection own the pull."""
    point=farmer.profile.get('scoutPosition')
    if not point or not ready_to_pull(farmer,snapshot['player']):return None
    if farmer.profile.get('fixedCornerPull') and getattr(farmer,'area_return_pending',False):
        # With no selected enemy, return one checked tile at a time. A newly
        # visible primary can be handled on the next normal selection pass.
        from playthrough.automation.farming.corners import choose
        hold=farmer.profile['combatPosition']
        entry=CostModel().metadata(snapshot['map'])
        if entry is None:return None
        candidate=choose(entry[2],snapshot,dict(Id=0,X=hold['x'],Y=hold['y']),
                         preferred=(hold['x'],hold['y']),fixed=True)
        origin=(snapshot['player']['X'],snapshot['player']['Y'])
        goal=(hold['x'],hold['y'])
        if snapshot['map']==666 and goal==(28,58):
            # The lower Hall's dense non-target spawns are at (23,80) and
            # (37,79). Rejoin along the west aisle after a southern escape.
            if origin[1]>=85 and origin[0]>10:goal=(9,87)
            elif origin[1]>65 and origin[0]<=13:goal=(9,60)
            elif origin[1]>=74:goal=(9,87)
        if goal==(hold['x'],hold['y']) and candidate and candidate['next']:
            x,y=candidate['next']
            return dict(x=hold['x'],y=hold['y'],nextX=x,nextY=y,steps=1)
        # An escape can finish beyond a traversable passage that the melee
        # corner planner deliberately excludes. Use the Hall travel planner
        # there, keeping both spike tiles and portal aprons out of the route.
        if snapshot['map']==666:
            from playthrough.automation.routing.hall import safe_path
            terrain=entry[2]
            if terrain.trap_tiles is None:return None
            blocked=set(terrain.trap_tiles)
            for portal in terrain.portals:
                for dx,dy in ((0,0),(1,0),(-1,0),(0,1),(0,-1)):
                    blocked.add((portal.x+dx,portal.y+dy))
            threats=[]
            for npc in snapshot.get('nearby',{}).get('npcs',[]):
                if npc.get('dead'):continue
                xy=(npc['X'],npc['Y'])
                if npc.get('walkBlocking',True):blocked.add(xy)
                if npc.get('aggressive'):
                    threats.append(xy)
                    for dx,dy in ((0,1),(0,-1),(1,0),(-1,0)):
                        blocked.add((xy[0]+dx,xy[1]+dy))
            try:path=safe_path(terrain,origin,goal,threats,occupied=blocked)
            except route.RouteError:return None
            if path:
                (x,y),_,_=path[0]
                return dict(x=hold['x'],y=hold['y'],nextX=x,nextY=y,steps=1)
        return None
    now=farmer.clock()
    recent = getattr(farmer, 'last_kill_at', None)
    hold = farmer.profile.get('combatPosition')
    player = snapshot['player']
    if ((farmer.profile.get('postKillRestSeconds') or farmer.profile.get('restBeforePotionSeconds'))
            and player['MaxHp'] - player['Hp'] >= player['MaxHp'] * .05):
        if post_kill_rest_window(farmer, snapshot):
            return None  # Spawn checks still interrupt sitting for a newly reachable target.
        if player.get('Sitting') and post_kill_rest_window(farmer, snapshot, extra_seconds=15):
            # Remain seated for one more observed regen tick, bounded if healing stalls.
            if getattr(farmer, 'extra_rest_kill', None) != recent:
                farmer.extra_rest_kill = recent
                farmer.extra_rest_hp = player['Hp']
                farmer.host.diagnostic('extra-seated-tick', dict(hp=player['Hp']))
            if player['Hp'] == farmer.extra_rest_hp:
                return None
    if (recent and recent[0] == snapshot['map'] and hold
            and (snapshot['player']['X'],snapshot['player']['Y']) == (hold['x'],hold['y'])
            and now - recent[1] < farmer.profile.get('emptyScoutDelaySeconds',0)):
        player = snapshot['player']
        # Once the kill has settled, use the scout route if staying here can
        # neither heal the player nor engage a target. All path gates follow.
        if (not farmer.profile.get('minPullHealthPercent') or now - recent[1] < 3
                or player['Hp'] >= player['MaxHp'] or player.get('Sitting')
                or (snapshot.get('safety') or {}).get('immediateDanger') is not False
                or farmer.safe_rest_site(snapshot)):
            return None
    if now<getattr(farmer,'area_scout_after',0):return None
    hostiles = [npc for npc in snapshot.get('nearby', {}).get('npcs', [])
                if npc.get('aggressive') and not npc.get('dead')]
    if hostiles:
        if not farmer.profile.get('fixedCornerPull') or (snapshot.get('safety') or {}).get('immediateDanger') is not False:
            return None
        entry = CostModel().metadata(snapshot['map'])
        if entry is None or not separated_hostiles(entry[2], snapshot, hostiles):
            return None
    if now>=getattr(farmer,'area_refresh_after',0):
        farmer.area_refresh_after=now+60
        farmer.explain('checking-spawns','Refreshing the server view before scouting for enemies.')
        farmer.host.request(dict(op='refresh',mapId=snapshot['map']))
        return None  # Reobserve after the F12-style actor rebuild before any movement.
    entry=CostModel().metadata(snapshot['map'])
    if entry is None:return None
    from playthrough.automation.farming.corners import bait_step
    step=bait_step(entry[2],snapshot,dict(Id=0,X=point['x'],Y=point['y']),stop_distance=0)
    if step is None:
        started=getattr(farmer,'area_scout_wait',None)
        if started is None:farmer.area_scout_wait=now
        elif now-started>=5:
            farmer.area_return_pending=True;farmer.area_scout_after=now+15;farmer.area_scout_wait=None
        return None
    farmer.area_scout_wait=None
    return dict(x=point['x'],y=point['y'],nextX=step[0],nextY=step[1],steps=1)

def local_recovery(farmer,snapshot):
    """Do not wait forever for an ordinary exit in a disconnected map room."""
    room=farmer.profile.get('roomRecovery') or {}
    if room.get('localOnly'):return snapshot.get('map')==farmer.profile['mapId']
    if not room.get('localFallback'):return False
    entry=CostModel().metadata(snapshot['map'])
    if entry is None:return False
    player=snapshot['player'];area=reachable(entry[2],(player['X'],player['Y']))
    exits=[p for p in entry[2].portals if p.destination==room['mapId']]
    return bool(exits) and not any(any((p.x+dx,p.y+dy) in area
        for dx,dy in ((0,1),(-1,0),(0,-1),(1,0))) for p in exits)


def reach_hunt(host,profile):
    if profile['mapId']==666 and profile.get('combatPosition'):
        from playthrough.automation.routing.hall import reach
        return reach(host,profile)
    mid=host.farm_state()['map']
    if mid!=profile['mapId']:
        host.travel_to(mid,profile['mapId'])
    state=host.state(profile['mapId'])
    position=profile.get('combatPosition')
    if position:
        travel(host,state['map'],(position['x'],position['y']),defensive=True)

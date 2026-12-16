"""Clear catalog-verified destructible blockers only after a settled route failure."""
import json
import math
from collections import deque
from .topology import effective_file, load_metadata, can_cross


def blocking_obstacle(metadata, start, goal, npcs, allowed):
    """First verified destructible on a terrain path; other NPCs stay solid."""
    occupied = {(n['X'], n['Y']): n for n in npcs if not n.get('dead')}
    portals = {(p.x, p.y) for p in metadata.portals}
    pending = deque([start]); previous = {start: None}
    while pending:
        point = pending.popleft()
        if point == goal:
            path = []
            while previous[point] is not None:
                path.append(point); point = previous[point]
            return next((occupied[p] for p in reversed(path)
                         if p in occupied and occupied[p]['DefinitionId'] in allowed), None)
        for dx, dy, direction in ((0,1,0),(-1,0,1),(0,-1,2),(1,0,3)):
            target = point[0]+dx, point[1]+dy
            if target in previous or not metadata.inside(*target) or target in portals and target != goal:
                continue
            npc = occupied.get(target)
            if npc and npc['DefinitionId'] not in allowed:
                continue
            source_kind = 0 if point in portals else metadata.tiles.get(point, 0)
            target_kind = 0 if target in portals else metadata.tiles.get(target, 0)
            if can_cross(source_kind, target_kind, direction):
                previous[target] = point; pending.append(target)
    return None


def clear_obstacle(host, step):
    map_id = step['mapId']
    from .costs import ROOT
    from .errors import SessionRefreshRequired
    path = ROOT / 'playthrough/automation/routing/routes/validated-map-links.json'
    network = json.loads(path.read_text())
    allowed = next((set(row['definitions']) for row in network.get('destructibleObstacles', [])
                    if row['mapId'] == map_id), set())
    if not allowed:
        return False
    host.verify_maps({map_id}, network)
    before = host.state(map_id)
    player = before['player']
    pending = before.get('pending') or {}
    if (before.get('safety', {}).get('immediateDanger') is not False
            or before.get('attackRestriction')
            or any(pending.get(key) for key in ('MovePending', 'TransitionPending', 'PosturePending', 'EquipmentPending', 'controllerAction'))):
        return False
    population = host.request(dict(op='observe', section='population'))
    if population.get('status') != 'observed':
        return False
    npcs = (population.get('changes') or {}).get('npcs')
    if not isinstance(npcs, list):
        return False
    file = effective_file(ROOT, map_id)
    if file is None:
        return False
    stat = file.stat(); metadata, _ = load_metadata(str(file), stat.st_mtime_ns, stat.st_size)
    target = blocking_obstacle(metadata, (player['X'], player['Y']),
                               (step['x'], step['y']), npcs, allowed)
    if target is None:
        return False
    reserve = math.ceil(player['MaxHp'] * .4)
    if player['Hp'] <= reserve:
        return False
    if player['Sitting'] and host.request(dict(op='stand', mapId=map_id)).get('status') != 'confirmed':
        return False
    host.report(dict(status='route-obstacle-clearing', mapId=map_id,
                     definition=target['DefinitionId'], target=target['Id']))
    host.request(dict(op='fight', mapId=map_id, target=target['Id'],
                      minFightHp=reserve+1, combatReserveHp=reserve, huntContinuation=True,
                      approachOnly=abs(target['X']-player['X'])+abs(target['Y']-player['Y']) > 12))
    after = host.state(map_id)
    if any((after.get('pending') or {}).get(key) for key in ('MovePending', 'TransitionPending', 'PosturePending', 'controllerAction')):
        raise SessionRefreshRequired('Obstacle action is unsettled; refresh before further routing.')
    # Zero-EXP obstacles deliberately do not satisfy the hunt kill contract.
    # Replan only from fresh occupancy, without claiming a kill or any reward.
    fresh = host.request(dict(op='observe', section='population'))
    if fresh.get('status') != 'observed' or not isinstance((fresh.get('changes') or {}).get('npcs'), list):
        return False
    changed = not any(n.get('Id') == target['Id'] and not n.get('dead')
                      and (n['X'], n['Y']) == (target['X'], target['Y'])
                      for n in fresh['changes']['npcs'])
    if changed:
        host.report(dict(status='route-obstacle-unblocked', mapId=map_id, target=target['Id']))
    return changed or (after['player']['X'], after['player']['Y']) != (player['X'], player['Y'])

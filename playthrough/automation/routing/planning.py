"""Pure route validation/planning and effective-map verification."""
import json
from playthrough.automation.routing.errors import (
    RouteError, NoKnownRoute
)

def validate(steps):
    if not isinstance(steps, list) or not steps:
        raise RouteError('Specify a nonempty list of explicit route steps.')
    for s in steps:
        if not isinstance(s, dict) or s.get('op') not in ('walk', 'ferry', 'quest-travel', 'seat-travel'):
            raise RouteError('Routes support walk, ferry and verified quest/seat travel.')
        keys = ('mapId', 'arrivalMap', 'x', 'y') if s['op'] in ('walk','seat-travel') else ('mapId', 'arrivalMap', 'npc')
        if any(type(s.get(k)) is not int or s[k] < 0 for k in keys):
            raise RouteError('Every step requires explicit nonnegative coordinates/identities and arrivalMap.')
        if 'requiredItemId' in s and (type(s['requiredItemId']) is not int or s['requiredItemId']<=0):
            raise RouteError('Travel access requires a positive owned item identity.')
        if 'derivedArrival' in s and (s['op']!='walk' or s['mapId']==s['arrivalMap'] and not s.get('expectTransition',False)
                or not isinstance(s['derivedArrival'],list) or len(s['derivedArrival'])!=2
                or any(type(v) is not int or not 0<=v<250 for v in s['derivedArrival'])):
            raise RouteError('Derived arrival requires two bounded coordinates for an intermap walk.')
        if 'expectTransition' in s and (s['op'] != 'walk' or type(s['expectTransition']) is not bool):
            raise RouteError('expectTransition is a boolean for explicit walk transitions.')
        if 'fare' in s:
            fare=s['fare']
            if (s['op']!='ferry' or not isinstance(fare,dict)
                    or any(type(fare.get(k)) is not int or fare[k]<=0 for k in ('ticketItemId','tickets','unitEons'))
                    or not isinstance(fare.get('supplyMaps'),list) or not fare['supplyMaps']
                    or any(type(m) is not int or m<=0 for m in fare['supplyMaps'])):
                raise RouteError('Transport fare requires verified ticket, quantity, unit price and supply maps.')
        if s['op'] == 'ferry' and not isinstance(s.get('name'), str):
            raise RouteError('Ferry requires an exact destination name.')
        if 'npcDefinitionId' in s and (s['op'] not in ('ferry','quest-travel')
                or type(s['npcDefinitionId']) is not int or s['npcDefinitionId'] <= 0):
            raise RouteError('Transport NPC definition requires a positive service identity.')
        if s['op']=='seat-travel' and s['mapId']==s['arrivalMap']:
            raise RouteError('Seat travel requires a distinct verified arrival map.')
        if s['op']=='quest-travel':
            if (type(s.get('questId')) is not int or s['questId']<=0
                    or not isinstance(s.get('choiceText'),str) or not s['choiceText'].strip()
                    or ('requiredQuest' in s)==('requiredActiveQuest' in s)):
                raise RouteError('Quest travel requires one verified prerequisite and exact choice text.')
            prerequisite=s.get('requiredQuest',s.get('requiredActiveQuest'))
            if type(prerequisite) is not int or prerequisite<=0:
                raise RouteError('Quest travel prerequisite must be a positive quest ID.')
            if 'dialogueHeaderQuestId' in s and (type(s['dialogueHeaderQuestId']) is not int or s['dialogueHeaderQuestId']<=0):
                raise RouteError('Quest dialogue header alias must be a positive ID.')
            if 'acceptChoices' in s and (not isinstance(s['acceptChoices'],list) or not 1<=len(s['acceptChoices'])<=8
                    or any(not isinstance(choice,str) or not choice.strip() for choice in s['acceptChoices'])
                    or 'requiredQuest' not in s):
                raise RouteError('Quest travel acceptance requires bounded exact choices and a completed prerequisite.')
            if 'acknowledge' in s and type(s['acknowledge']) is not bool:
                raise RouteError('Quest travel acknowledgement must be a boolean.')
            if 'refreshAfterArrival' in s and type(s['refreshAfterArrival']) is not bool:
                raise RouteError('Arrival refresh must be a boolean for verified transport handoffs.')
    for a, b in zip(steps, steps[1:]):
        if a['arrivalMap'] != b['mapId']:
            raise RouteError('Route map sequence is discontinuous.')


def plan_travel(start_map, destination_map, links):
    """Fewest known directed transitions; does not claim fastest walking time."""
    if type(start_map) is not int or type(destination_map) is not int or start_map<=0 or destination_map<=0:
        raise RouteError('Positive current and destination map IDs are required.')
    for step in links:
        validate([step])
        if step['op'] != 'walk' or step['mapId']==step['arrivalMap']:
            raise RouteError('Map links must be verified directed walk transitions; gated/paid travel needs an explicit route.')
    if start_map==destination_map:return []
    pending=[(start_map,[])];seen={start_map}
    for current, path in pending:
        for step in links:
            if step['mapId']!=current or step['arrivalMap'] in seen:continue
            following=path+[dict(step)]
            if step['arrivalMap']==destination_map:return following
            seen.add(step['arrivalMap']);pending.append((step['arrivalMap'],following))
    raise NoKnownRoute(f'No known supported map route from {start_map} to {destination_map}.')


def validated_itinerary(start_map, destination_map, entries):
    """Exact published itineraries, including confirmed transport and arrival escape steps."""
    matches=[entry for entry in entries if entry.get('startMap')==start_map
             and entry.get('destinationMap')==destination_map]
    if not matches:return None
    if len(matches)!=1:raise RouteError('Ambiguous validated itinerary.')
    steps=matches[0].get('steps')
    validate(steps)
    current=start_map
    for step in steps:
        if step['mapId']!=current:raise RouteError('Itinerary map sequence is discontinuous.')
        current=step['arrivalMap']
    if current!=destination_map:raise RouteError('Itinerary does not reach its destination.')
    return [dict(step) for step in steps]


def plan_journey(start_map, destination_map, links, itineraries):
    """Compose published walks and complete itineraries, preserving gated legs.

    A ship's exit depends on its boarding destination, so ferry itineraries are
    indivisible edges. Minimize published action count, not inferred travel time.
    """
    import heapq
    edges={}
    for step in links:
        validate([step])
        if step['op']!='walk' or step['mapId']==step['arrivalMap']:
            raise RouteError('Map links must be directed walk transitions.')
        edges.setdefault(step['mapId'],[]).append((step['arrivalMap'],[dict(step)]))
    for entry in itineraries:
        source,target=entry.get('startMap'),entry.get('destinationMap')
        steps=validated_itinerary(source,target,[entry])
        if source==target:continue
        edges.setdefault(source,[]).append((target,steps))
    pending=[(0,start_map,[])];best={start_map:0}
    while pending:
        cost,current,path=heapq.heappop(pending)
        if cost!=best[current]:continue
        if current==destination_map:return path
        for target,steps in edges.get(current,[]):
            following=cost+len(steps)
            if following>=best.get(target,float("inf")):continue
            best[target]=following
            heapq.heappush(pending,(following,target,path+steps))
    raise NoKnownRoute(f'No known supported map route from {start_map} to {destination_map}.')


def destination_route(start_map, destination_map, network_path=None, *, excluded_portals=(), root=None, verify=None, report=None, origin=None, history=None,context=None):
    from pathlib import Path
    from .topology import expand_network, TopologyError
    from .costs import CostModel, fastest_journey
    if type(start_map) is not int or type(destination_map) is not int or min(start_map,destination_map)<=0:
        raise RouteError('Positive current/destination map IDs required.')
    if start_map==destination_map:return []
    excluded_portals=tuple(excluded_portals)
    root=Path(root) if root is not None else Path(__file__).resolve().parents[3]
    path=Path(network_path) if network_path else root/'playthrough/automation/routing/routes/validated-map-links.json'
    network=json.loads(path.read_text())
    if network.get('version')!=1:raise RouteError('Unsupported map-link catalog.')
    # Validate published service structure before considering any derived alternative.
    for step in network['links']:validate([step])
    for entry in network.get('itineraries',[]):validated_itinerary(entry['startMap'],entry['destinationMap'],[entry])
    from .cache import expanded_network, invalidate_planning
    def calculate():
        try:expanded=expanded_network(root,network,excluded_portals,start=start_map)
        except (TopologyError,OSError,ValueError) as error:raise RouteError(f'Local route discovery failed: {error}') from error
        model=CostModel(root,history=history,context=context)
        steps=fastest_journey(start_map,destination_map,expanded['links'],expanded.get('itineraries',[]),model=model,origin=origin)
        return expanded,model,steps
    try:
        expanded,model,steps=calculate()
    except NoKnownRoute:
        # A long-lived runner must not repeatedly wait on a stale derived
        # network or terrain flood. Rebuild once with the SAME origin, access
        # context and rejected portals; a genuinely unavailable route still fails.
        invalidate_planning()
        expanded,model,steps=calculate()
    needed={step[k] for step in steps for k in ('mapId','arrivalMap')}
    if verify is None:verify_travel_maps(needed,expanded,root=root)
    else:verify(needed,expanded)
    if report is not None:
        cost=model.journey(steps,origin)
        report(dict(status='route-planned',source=start_map,destination=destination_map,steps=len(steps),
                    expectedSeconds=cost['expectedSeconds'],estimatedFeesEons=cost['estimatedFeesEons'],
                    basis=cost['basis'],assumptions=cost['assumptions'],searchLimited=getattr(model,'search_limited',False),evidence='terrain estimates and matching confirmed timings; live confirmation required'))
    return steps


def verify_travel_maps(needed, network=None, *, root=None):
    """Validate effective map files for published routes and ticket detours."""
    from pathlib import Path
    import hashlib
    root=Path(root) if root is not None else Path(__file__).resolve().parents[3]
    if network is None:
        network=json.loads((root/'playthrough/automation/routing/routes/validated-map-links.json').read_text())
    if network.get('version')!=1:raise RouteError('Unsupported map-link catalog.')
    from .topology import effective_file
    hashes=network.get('mapFiles') or {}
    for mid in needed:
        file=effective_file(root,mid)
        expected=hashes.get(str(file.relative_to(root))) if file is not None else None
        if expected is None or file is None or hashlib.sha256(file.read_bytes()).hexdigest()!=expected:
            raise RouteError(f'Travel map {mid} changed or lacks validation; refresh the shared route catalog.')


class RouteBatch:
    """One offline audit shares a topology snapshot and travel cost model.

    Scoped to a single preparation pass, never a persistent live route cache.
    Effective map hashes are still rechecked before returning each journey.
    """
    def __init__(self,root,*,model=None):
        from pathlib import Path
        from .costs import CostModel
        self.root=Path(root)
        self.network=json.loads((self.root/'playthrough/automation/routing/routes/validated-map-links.json').read_text())
        if self.network.get('version')!=1:raise RouteError('Unsupported map-link catalog.')
        for step in self.network['links']:validate([step])
        for entry in self.network.get('itineraries',[]):
            validated_itinerary(entry['startMap'],entry['destinationMap'],[entry])
        self.model=model or CostModel(self.root)
        self.expanded=None

    def __call__(self,start,destination):
        from .topology import expand_network,TopologyError
        from .costs import fastest_journey
        if any(type(v) is not int or v<=0 for v in (start,destination)):
            raise RouteError('Positive current/destination map IDs required.')
        if start==destination:return []
        if self.expanded is None:
            try:self.expanded=expand_network(self.root,self.network,start,destination,all_portals=True)
            except (TopologyError,OSError,ValueError) as error:
                raise RouteError(f'Local route discovery failed: {error}') from error
        steps=fastest_journey(start,destination,self.expanded['links'],self.expanded.get('itineraries',[]),model=self.model)
        needed={step[k] for step in steps for k in ('mapId','arrivalMap')}
        verify_travel_maps(needed,self.expanded,root=self.root)
        return steps

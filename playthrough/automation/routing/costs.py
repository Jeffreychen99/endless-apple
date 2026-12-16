"""Expected journey cost from terrain distance and versioned confirmed timings.

Unknown positions/times use explicit estimates, never fabricated measurements.
Fees break equal-time ties by default; eon_seconds can price funding time.
"""
from collections import deque
from functools import cached_property, lru_cache
import hashlib
import heapq
import json
import math
from pathlib import Path
import statistics
import time
from playthrough.automation.common.status import atomic
from .topology import effective_file, load_metadata, can_cross
from .errors import NoKnownRoute

ROOT=Path(__file__).resolve().parents[3]
HISTORY=ROOT/'playthrough/state/automation/travel-times.json'

def fingerprint(root,mid):
    path=effective_file(root,mid)
    if path is None:return None
    try:
        stat=path.stat()
        return load_metadata(str(path),stat.st_mtime_ns,stat.st_size)[1]
    except (ValueError,OSError):return None


def timing_key(step,origin,versions):
    fields={k:step[k] for k in ('op','mapId','arrivalMap','x','y','name','npc','questId','requiredQuest','requiredActiveQuest','choiceText','npcDefinitionId','acknowledge','refreshAfterArrival','requiredItemId','localSeatApproach') if k in step}
    return hashlib.sha256(json.dumps([fields,origin,versions],sort_keys=True,separators=(',',':')).encode()).hexdigest()

class TravelTimes:
    def __init__(self,path=HISTORY,*,clock=time.time):
        self.path,self.clock=Path(path),clock
        try:self.data=json.loads(self.path.read_text())
        except (ValueError,OSError):self.data={'version':1,'samples':{}}
        if self.data.get('version')!=1 or not isinstance(self.data.get('samples'),dict):self.data={'version':1,'samples':{}}

    def estimate(self,step,origin,versions):
        row=self.data['samples'].get(timing_key(step,origin,versions))
        if not row or not 0<=self.clock()-row.get('updatedAt',0)<=7*86400:return None
        values=[v for v in row.get('seconds',[]) if type(v) in (int,float) and math.isfinite(v) and v>0]
        return statistics.median(values) if values else None

    def record(self,step,origin,seconds,versions):
        if origin is None or not all(versions) or not math.isfinite(seconds) or not 0<seconds<=900:return
        key=timing_key(step,origin,versions);rows=self.data['samples']
        row=rows.setdefault(key,{'seconds':[]});row['seconds']=(row['seconds']+[round(seconds,3)])[-8:];row['updatedAt']=self.clock()
        if len(rows)>512:
            del rows[min(rows,key=lambda k:rows[k].get('updatedAt',0))]
        try:atomic(self.path,self.data)
        except OSError:pass # Timing persistence never changes travel action ownership.

@lru_cache(maxsize=128)
def distances_from(path, modified, size, origin):
    """One directed terrain flood serves every exit considered from an arrival.

    Portals are reachable endpoints, never shortcuts through another map.
    The versioned file key invalidates results when local terrain changes.
    """
    metadata, _ = load_metadata(path, modified, size)
    if not metadata.inside(*origin):return {}
    doors={(p.x,p.y) for p in metadata.portals if p.kind==3 and not p.destination and not p.key and not p.level and not p.flags}
    portals={(p.x,p.y) for p in metadata.portals}-doors
    seen={origin:0};todo=deque([origin])
    while todo:
        x,y=todo.popleft()
        source=0 if (x,y) in portals else metadata.tiles.get((x,y),0)
        for dx,dy,d in ((0,1,0),(-1,0,1),(0,-1,2),(1,0,3)):
            point=(x+dx,y+dy)
            if point in seen or not metadata.inside(*point):continue
            kind=0 if point in doors or point in portals else metadata.tiles.get(point,0)
            if not can_cross(source,kind,d):continue
            seen[point]=seen[x,y]+1
            if point not in portals:todo.append(point)
    return seen


@lru_cache(maxsize=8192)
def distance(path,modified,size,origin,target):
    if origin==target:return (0,True)
    value=distances_from(path,modified,size,origin).get(target)
    return (value,True) if value is not None else None

class CostModel:
    def __init__(self,root=ROOT,*,history=None,eon_seconds=0,context=None):
        if not math.isfinite(eon_seconds) or eon_seconds<0:raise ValueError('Invalid funding-time price.')
        self.root=Path(root)
        if history is not None:
            self.history=history
        self.eon_seconds=eon_seconds
        self.maps={}
        self.context=context or {}

    @cached_property
    def history(self):
        return TravelTimes(self.root/'playthrough/state/automation/travel-times.json')

    def metadata(self,mid):
        if mid not in self.maps:
            path=effective_file(self.root,mid)
            try:
                stat=path.stat();meta,sha=load_metadata(str(path),stat.st_mtime_ns,stat.st_size)
                self.maps[mid]=(path,stat,meta,sha)
            except (AttributeError,ValueError,OSError):self.maps[mid]=None
        return self.maps[mid]

    def arrival(self,step):
        if step['op']=='walk':
            if 'derivedArrival' in step:return tuple(step['derivedArrival'])
            if step['mapId']==step['arrivalMap'] and not step.get('expectTransition',False):return (step['x'],step['y'])
            entry=self.metadata(step['mapId'])
            if entry:
                portals=[p for p in entry[2].portals if (p.x,p.y,p.destination)==(step['x'],step['y'],step['arrivalMap'])]
                if len(portals)==1:return (portals[0].arrival_x,portals[0].arrival_y)
        return None

    def step(self,step,origin,ticket_stock=None):
        entries=[self.metadata(step[k]) for k in ('mapId','arrivalMap')]
        versions=[e[3] if e else None for e in entries]
        measured=self.history.estimate(step,origin,versions) if all(versions) else None
        fee=0
        if step.get('requiredItemId') and 'tickets' in self.context and not self.context['tickets'].get(step['requiredItemId'],0):
            return math.inf,0,'required access item absent',self.arrival(step)
        if step['op']=='quest-travel' and (step['mapId'],step['npc'],step['questId']) in self.context.get('deferredTransports', ()):
            return math.inf,0,'transport temporarily refused',self.arrival(step)
        if step['op']=='quest-travel':
            for prerequisite,context in (('requiredQuest','completedQuests'),('requiredActiveQuest','activeQuests')):
                if prerequisite in step and context in self.context and step[prerequisite] not in self.context[context]:
                    return math.inf,0,'quest prerequisite unmet',self.arrival(step)
        if step['op']=='ferry' and not step.get('requireFree'):
            fare=step.get('fare')
            if not isinstance(fare,dict):return math.inf,0,'transport fare unavailable',self.arrival(step)
            stock=ticket_stock if ticket_stock is not None else dict(self.context.get('tickets',{}))
            item= fare['ticketItemId'];owned=stock.get(item,0);needed=fare['tickets']
            shortfall=max(0,needed-owned)
            stock[item]=max(0,owned-needed)
            if shortfall and self.context.get('requireSupplyAccess') and step['mapId'] not in fare['supplyMaps']:
                return math.inf,0,'ticket supply unavailable',self.arrival(step)
            fee=shortfall*fare['unitEons']
        if 'localSeatApproach' in step:
            if origin is None or not entries[0]:
                return math.inf,0,'seat approach unknown',self.arrival(step)
            path,stat,_,_=entries[0]
            tiles=distance(str(path),stat.st_mtime_ns,stat.st_size,tuple(origin),tuple(step['localSeatApproach']))
            if tiles is None:
                return math.inf,0,'disconnected seat approach',self.arrival(step)
            return (measured if measured is not None else 30+tiles[0]*.25),0,'verified local seat',self.arrival(step)
        if measured is not None:return measured,fee,'measured',self.arrival(step)
        seconds=20.0 if step['op']=='ferry' else 30.0 if step['op']=='seat-travel' else 8.0 if step['op']=='quest-travel' else None
        basis='estimated transport'
        if seconds is None:
            tiles=None
            if origin is not None and entries[0]:
                path,stat,_,_=entries[0]
                tiles=distance(str(path),stat.st_mtime_ns,stat.st_size,tuple(origin),(step['x'],step['y']))
            if origin is not None and entries[0] and tiles is None:
                # An exhausted geometry search is disconnection, not merely a
                # longer walk. Never turn a collapsed passage into a cheap edge.
                return math.inf,fee,'disconnected terrain',self.arrival(step)
            basis='terrain distance' if tiles is not None else 'unknown-origin estimate'
            if tiles is not None:tiles=tiles[0]
            seconds=(tiles if tiles is not None else 30)*.25+(.25 if step['mapId']==step['arrivalMap'] else 2)
        return seconds,fee,basis,self.arrival(step)

    def journey(self,steps,origin=None):
        seconds=fees=0;basis=[];tickets=dict(self.context.get('tickets',{}))
        for step in steps:
            duration,fee,method,origin=self.step(step,origin,tickets)
            seconds+=duration;fees+=fee;basis.append(method)
        assumptions=[]
        if origin is None:assumptions.append('Final position is unknown; some transport arrivals need live confirmation.')
        if any(s['op']=='quest-travel' for s in steps) and 'completedQuests' not in self.context:assumptions.append('Completed quest prerequisites were not supplied; eligibility remains unverified.')
        if any(s['op']=='ferry' and not s.get('requireFree') for s in steps) and 'tickets' not in self.context:assumptions.append('Owned tickets were not supplied; ticket costs are a shortfall budget estimate.')
        return dict(assumptions=assumptions,expectedSeconds=round(seconds,3),estimatedFeesEons=fees,
                    scoreSeconds=seconds+fees*self.eon_seconds,basis=basis,arrival=origin,remainingTickets=tuple(sorted((k,v) for k,v in tickets.items() if v>0)))


def fastest_journey(start,destination,links,itineraries,*,model,origin=None):
    deferred=set(getattr(model,'context',{}).get('deferredTransports',()))
    def eligible(step):
        return step['op']!='quest-travel' or (step['mapId'],step['npc'],step['questId']) not in deferred
    links=[s for s in links if eligible(s)]
    itineraries=[entry for entry in itineraries if all(eligible(s) for s in entry['steps'])]
    edges={}
    for step in links:edges.setdefault(step['mapId'],[]).append((step['arrivalMap'],[dict(step)]))
    for entry in itineraries:edges.setdefault(entry['startMap'],[]).append((entry['destinationMap'],entry['steps']))
    # Seed a supported complete journey, then improve it with bounded cost search.
    from .planning import plan_journey
    incumbent=None;incumbent_value=(math.inf,math.inf)
    try:
        candidate=plan_journey(start,destination,links,itineraries)
        estimate=model.journey(candidate,origin)
        if math.isfinite(estimate['scoreSeconds']):
            incumbent=candidate;incumbent_value=(estimate['scoreSeconds'],estimate['estimatedFeesEons'])
    except NoKnownRoute:
        # The position-aware search can still connect a missing seed.
        pass
    if incumbent is None:
        # A minimum-hop catalog path can contain an unreachable exit. Find a
        # terrain-valid incumbent toward the goal before optimizing travel time;
        # otherwise cheap dead-end branches can postpone the first usable route.
        reverse={}
        for source, outgoing in edges.items():
            for target, _ in outgoing:reverse.setdefault(target,set()).add(source)
        hops={destination:0};pending=deque([destination])
        while pending:
            target=pending.popleft()
            for source in reverse.get(target,()):
                if source not in hops:hops[source]=hops[target]+1;pending.append(source)
        if start not in hops:
            raise NoKnownRoute(f'No known supported map route from {start} to {destination}.')
        serial=0;pending=[(hops.get(start,math.inf),0,serial,start,[],origin)]
        visited=set()
        while pending:
            _,_,_,mid,path,position=heapq.heappop(pending)
            cost=model.journey(path,origin)
            identity=(mid,tuple(position) if position is not None else None,cost.get('remainingTickets',()))
            if identity in visited:continue
            visited.add(identity)
            if mid==destination:
                incumbent=path;incumbent_value=(cost['scoreSeconds'],cost['estimatedFeesEons']);break
            for target,steps in edges.get(mid,()):
                if target not in hops:continue
                following=path+[dict(s) for s in steps]
                value=model.journey(following,origin)
                if not math.isfinite(value['scoreSeconds']):continue
                serial+=1
                heapq.heappush(pending,(hops[target],value['scoreSeconds'],serial,target,following,value['arrival']))
    optimize_started=time.monotonic()
    expanded=0
    serial=0;initial_tickets=tuple(sorted((k,v) for k,v in getattr(model,'context',{}).get('tickets',{}).items() if v>0));initial=(start,tuple(origin) if origin is not None else None,0,initial_tickets)
    todo=[(0,0,serial,initial,[])];best={initial:(0,0)}
    labels={(start,initial[1]):[(0,0,0,initial_tickets)]}
    def enough(a,b):
        available=dict(a)
        return all(available.get(k,0)>=v for k,v in b)
    while todo:
        expanded+=1
        if expanded>256 and incumbent is not None:
            model.search_limited=True
            return incumbent # Budget limits optimization, never route existence.
        score,fees,_,state,path=heapq.heappop(todo);mid,position,count,tickets_left=state
        if (score,fees)>=incumbent_value and incumbent is not None:return incumbent
        if best.get(state)!=(score,fees):continue
        if mid==destination:return path
        for target,steps in edges.get(mid,[]):
            # Only bound optimization after a complete terrain-valid route exists.
            # Counting expanded labels alone permits minutes of expensive geometry.
            if incumbent is not None and time.monotonic()-optimize_started>=2.0:
                model.search_limited=True
                return incumbent
            cost=model.journey(path+steps,origin)
            if not math.isfinite(cost['scoreSeconds']):continue
            remaining=cost.get('remainingTickets',())
            following=(target,cost['arrival'],count+len(steps),remaining);value=(cost['scoreSeconds'],cost['estimatedFeesEons'])
            if target==destination and value<incumbent_value:
                incumbent=path+[dict(s) for s in steps];incumbent_value=value
            if value>=incumbent_value:continue
            key=(target,cost['arrival']);frontier=labels.setdefault(key,[])
            if any(n<=following[2] and (c,f)<=value and enough(t,remaining) for n,c,f,t in frontier):continue
            frontier[:]=[(n,c,f,t) for n,c,f,t in frontier if not (following[2]<=n and value<=(c,f) and enough(remaining,t))]
            frontier.append((following[2],*value,remaining))
            if following in best and best[following]<=value:continue
            best[following]=value;serial+=1
            heapq.heappush(todo,(*value,serial,following,path+[dict(s) for s in steps]))
    if incumbent is not None:return incumbent
    raise NoKnownRoute(f'No supported terrain/time route from {start} to {destination}.')

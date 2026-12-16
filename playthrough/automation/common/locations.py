"""Work here when possible; otherwise spend observed waiting on a worthwhile trip.

No off-map stock is assumed. Unknown destinations are exploratory visits whose
round-trip estimate must fit time already lost waiting. Recently fruitless visits
require progressively longer waits, so a circuit cannot bounce forever at full speed.
"""
import math
import time
from playthrough.automation.routing import router


class LocationSelector:
    def __init__(self, clock=time.monotonic):
        self.clock=clock
        self.idle_since=None
        self.failures={}
        self.last_left={}
        self.costs={}
        self.visit_started=None
        self.unproductive_seconds={}

    def working(self, current):
        self.idle_since=None
        self.failures.pop(current,None)
        self.unproductive_seconds.pop(current,None)
        self.visit_started=self.clock()

    def arrived(self):
        self.visit_started=self.clock()
        self.idle_since=None
        self.costs.clear()  # The completed trip may have supplied new timings.

    def blocked(self, destination):
        self.failures[destination]=self.failures.get(destination,0)+1
        self.last_left[destination]=self.clock()
        self.costs.clear()

    def choose(self, current, candidates, travel_seconds):
        now=self.clock()
        if self.idle_since is None:self.idle_since=now
        waited=now-self.idle_since
        ranked=[]
        for destination in candidates:
            if destination==current:continue
            cost=travel_seconds(current,destination)
            if cost is None or not math.isfinite(cost) or cost<=0:continue
            budget=cost*(1+self.failures.get(destination,0))+self.unproductive_seconds.get(destination,0)
            if waited<budget or now-self.last_left.get(destination,-math.inf)<budget:continue
            ranked.append((cost,destination))
        if not ranked:return None
        _,destination=min(ranked)
        if self.visit_started is not None:
            self.unproductive_seconds[current]=self.unproductive_seconds.get(current,0)+max(0,now-self.visit_started)
        self.visit_started=None
        self.failures[current]=self.failures.get(current,0)+1
        self.last_left[current]=now
        self.idle_since=None
        return destination

    def travel_seconds(self,source,destination,*,excluded_portals=()):
        key=('one-way',source,destination,tuple(sorted(excluded_portals)))
        if key not in self.costs:
            reports=[]
            try:
                router.destination_route(source,destination,excluded_portals=excluded_portals,report=reports.append)
                value=reports[0]['expectedSeconds'] if len(reports)==1 and not reports[0]['estimatedFeesEons'] else None
            except (router.RouteError,OSError,ValueError):value=None
            self.costs[key]=value
        return self.costs[key]

    def round_trip(self, source, destination, *, excluded_portals=()):
        key=(source,destination,tuple(sorted(excluded_portals)))
        if key not in self.costs:
            reports=[]
            try:
                for a,b in ((source,destination),(destination,source)):
                    router.destination_route(a,b,excluded_portals=excluded_portals,report=reports.append)
                # Waiting for spawns must never silently buy transport tickets.
                value=sum(r['expectedSeconds'] for r in reports)
                if len(reports)!=2 or any(r['estimatedFeesEons'] for r in reports):value=None
            except (router.RouteError,OSError,ValueError):value=None
            self.costs[key]=value
        return self.costs[key]

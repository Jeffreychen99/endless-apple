"""Gather location choice/adoption; the shared runner only schedules travel."""
from playthrough.automation.common.locations import LocationSelector
from playthrough.automation.gathering import resource_profiles
from playthrough.automation.gathering.mining_history import MiningHistory
from playthrough.automation.gathering.mining_pursuit import MiningPursuit
from playthrough.automation.gathering.activities import GatherState
from playthrough.automation.routing import router

RETURN_MAPS=(14,15,19,59,104,360,361,362,367,368)


class GatherLocations:
    def __init__(self, job):
        self.job=job
        self.profiles=resource_profiles.locations(job.profile)
        self.selector=job.runtime.selector or LocationSelector(job.clock)
        job.runtime.selector=self.selector
        self.blocked=False
        self.histories={}
        self.pending=None

    def history_path(self, map_id):
        return self.job.memory_path if map_id==self.job.runtime.home_map else self.job.memory_path.with_name(self.job.memory_path.stem+f'-map-{map_id}'+self.job.memory_path.suffix)


    def working(self):
        self.selector.working(self.job.map_id)
        self.blocked=False


    def use_current(self, state):
        for area in self.profiles:
            if area.get('validationStatus')=='offline-only' and not getattr(self.job.args,'allow_unvalidated',False):continue
            if area['mapId']==state.get('map') and area['mapId']!=self.job.map_id:
                self.adopt(area)
                return

    def start_nearest(self, state):
        """Start at the closest eligible area, independent of catalog order."""
        candidates=[]
        for area in self.profiles:
            if area.get('validationStatus')=='offline-only' and not getattr(self.job.args,'allow_unvalidated',False):continue
            try:resource_profiles.verify_map(area)
            except router.RouteError:continue
            if area['mapId']==state.get('map'):
                if area['mapId']!=self.job.map_id:self.adopt(area)
                return
            candidates.append(area)
        if len(self.profiles)==1:return
        from playthrough.automation.common.map_selection import closest_area
        area=closest_area(candidates,state,excluded_portals=[tuple(p) for p in self.job.profile.get('avoidPortals',[])])
        if area:
            if area['mapId']!=self.job.map_id:self.adopt(area)
            self.job.report(status='gather-start-location',source=state['map'],destination=area['mapId'],
                            reason='nearest eligible free route')
        elif getattr(self.job.args,'map',None)=='closest':
            raise router.NoKnownRoute('No supported free route to a configured gathering area.')


    def predicted_destination(self,state,local_work_at=None):
        tracker=getattr(self.job,'respawns',None)
        if tracker is None:return None
        choices=[]
        for area in self.profiles:
            if area['mapId']==self.job.map_id:continue
            if area.get('validationStatus')=='offline-only' and not getattr(self.job.args,'allow_unvalidated',False):continue
            try:resource_profiles.verify_map(area)
            except router.RouteError:continue
            seconds=self.selector.travel_seconds(self.job.map_id,area['mapId'],
                excluded_portals=[tuple(p) for p in self.job.profile.get('avoidPortals',[])])
            if seconds is None:continue
            seconds+=self.selector.unproductive_seconds.get(area['mapId'],0)
            forecast=tracker.best(area['mapId'],area['nodes'],lambda n:seconds)
            if forecast and (local_work_at is None or forecast['workAt']<local_work_at):choices.append(forecast)
        return min(choices,key=lambda f:f['workAt'])['mapId'] if choices else None

    def consider(self, state, reason):
        """Choose only while idle/blocked; the normal work loop owns travel."""
        if len(self.profiles)<2:return False
        pending=state.get('pending') or {}
        if pending.get('harvestPending') or pending.get('PendingPickup') is not None or pending.get('MovePending'):
            return False
        from playthrough.automation.gathering import resource_profiles
        candidates={p['mapId']:p for p in self.profiles if p.get('validationStatus')!='offline-only' or getattr(self.job.args,'allow_unvalidated',False)}
        def cost(a,b):
            try:resource_profiles.verify_map(candidates[b])
            except router.RouteError:return None
            return self.selector.round_trip(a,b,excluded_portals=[tuple(p) for p in self.job.profile.get('avoidPortals',[])])
        local=None
        if getattr(self.job,'respawns',None):
            allowed={a['node'] for a in (self.job.planning_snapshot or {}).get('approaches',[]) if a.get('valid')}
            nodes=[n for n in self.job.profile['nodes'] if n['id'] in allowed and n['id'] not in getattr(self.job,'quarantined',set())]
            local=self.job.respawns.best(self.job.map_id,nodes,lambda n:0)
        destination=self.predicted_destination(state,local['workAt'] if local else None)
        if destination is None:
            # A known local refill beats an unproven exploratory trip.
            if local is not None:
                import time
                trips=[cost(self.job.map_id,m) for m in candidates if m!=self.job.map_id]
                trips=[t for t in trips if t is not None]
                if not trips or local['workAt']<=time.time()+min(trips):return False
            destination=self.selector.choose(self.job.map_id,candidates,cost)
        if destination is None:return False
        self.job.close_cycle(state)
        self.job.focus=None
        self.pending=candidates[destination]
        self.job.schedule('relocate',destination=self.pending)
        self.job.return_maps=None
        self.job.dashboard.activity('moving',status='Changing gathering area',note=reason)
        self.job.report(status='gather-location-switch',source=self.job.map_id,destination=destination,reason=reason)
        return True


    def adopt(self, profile):
        """Called after confirmed arrival; never mix node IDs between maps."""
        from playthrough.automation.gathering import resource_profiles
        resource_profiles.verify_map(profile)
        self.job.save()
        self.job.profile=profile
        self.job.map_id=profile['mapId']
        self.job.runtime.profile=dict(profile,locations=[{k:p[k] for k in resource_profiles.LOCATION_FIELDS if k in p} for p in self.profiles])
        self.job.dashboard.profile=profile
        self.job.return_maps=RETURN_MAPS if profile['returnStrategy']=='grimite-corridor' else None
        if self.job.map_id not in self.histories:
            path=self.history_path(self.job.map_id)
            self.histories[self.job.map_id]=MiningHistory(path,self.job.clock)
        self.job.history=self.histories[self.job.map_id]
        self.job.metrics=self.job.history.nodes
        self.job.pursuit=MiningPursuit(self.job.history,self.job.map_id)
        self.job.focus=self.job.cycle=self.job.snapshot=self.job.planning_snapshot=None
        self.job.healing.reset()
        self.job.waiting_since=None
        self.job.last_plan_key=None
        self.blocked=False
        self.job.work=None
        self.pending=None
        self.selector.arrived()
        self.job.location_changed()
        self.job.transition(GatherState.CHECK)


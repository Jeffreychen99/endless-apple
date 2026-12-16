"""Travel execution and bounded ordinary-portal alternatives."""
import math
import time
from playthrough.automation.routing.errors import (
    RouteError, NoKnownRoute, TransportDeferred, DerivedRouteBlocked, RequestCancelled, SafetyRetreat
)
from playthrough.automation.routing.planning import validate

class TravelMixin:
    def travel_to(self, start_map, destination_map):
        rejected=set()
        while True:
            now=time.monotonic()
            excluded={k:v for k,v in getattr(self,'route_exclusions',{}).items() if v>now}
            self.route_exclusions=excluded
            if getattr(self,'process',None) is not None:
                current=self.state(start_map)
                from .transition_intent import reconcile
                reconcile(self,current)
                self.route_origin=(current['player']['X'],current['player']['Y'])
                from playthrough.automation.common.inventory import inventory_counts
                stock=inventory_counts(current)
                self.route_context=dict(tickets=stock or {},requireSupplyAccess=True)
                quests=(current.get('quests') or {}).get('Entries')
                if isinstance(quests,list):
                    self.route_context['activeQuests']=[q['QuestId'] for q in quests if type(q.get('QuestId')) is int]
                history=self.request(dict(op='quest-history',mapId=start_map))
                if history.get('status')=='received':
                    known=self.request(dict(op='observe',section='quest-history')).get('changes') or {}
                    if not known.get('pending') and isinstance(known.get('questIds'),list):
                        self.route_context['completedQuests']=known['questIds']
            refusals=self.active_travel_refusals()
            self.route_context=dict(getattr(self,'route_context',{}) or {},deferredTransports=tuple(refusals))
            deferred_key=(start_map,destination_map,tuple(sorted((k,v['retryAt']) for k,v in refusals.items())))
            if refusals and getattr(self,'deferred_route',None)==deferred_key:
                raise RouteError('Waiting for transport eligibility. '+next(iter(refusals.values()))['message'])
            try:
                steps=(self.plan_destination(start_map,destination_map,excluded_portals=set(excluded)|rejected)
                       if excluded or rejected else self.plan_destination(start_map,destination_map))
            except NoKnownRoute as error:
                if start_map == 666 and destination_map not in (666,667) and getattr(self,'process',None) is not None:
                    from .hall import leave_hall
                    start_map = leave_hall(self, destination_map)
                    if start_map == destination_map:
                        return
                    continue
                completed=self.route_context.get('completedQuests')
                if destination_map==666 and completed is not None and 44 not in completed:
                    raise NoKnownRoute(
                        'Hall of Pain access is locked. Complete Showtime, Theatre Pincode, '
                        'and Behind The Curtains at Aeven Theatre before starting this hunt.'
                    ) from error
                if refusals:
                    self.deferred_route=deferred_key
                    raise RouteError('Waiting for transport eligibility; no supported alternate route. '+
                                     next(iter(refusals.values()))['message'])
                raise
            if not steps:return
            if any((s['mapId'],s['x'],s['y'],s['arrivalMap']) in rejected
                   for s in steps if s['op']=='walk'):
                raise RouteError('Route planner repeated a rejected portal; no progress, no action replayed.')
            try:
                self.route(steps)
                if getattr(self,"process",None) is not None:
                    clear_destination_apron(self,destination_map)
                return
            except TransportDeferred as error:
                start_map=error.step['mapId']
                self.report(dict(status='transport-deferred',source=start_map,detail=str(error)))
                # Replan from the observed service map without its rejected edge.
                continue
            except DerivedRouteBlocked as error:
                step=error.step
                from .obstacles import clear_obstacle
                if clear_obstacle(self, step):
                    start_map=step['mapId']
                    continue
                key=(step['mapId'],step['x'],step['y'],step['arrivalMap'])
                if key in rejected:
                    raise RouteError('Route planner repeated a rejected portal; no progress, no action replayed.')
                rejected.add(key)
                self.route_exclusions[key]=time.monotonic()+60
                start_map=step['mapId']
                self.report(dict(status='route-portal-skipped',source=start_map,destination=step['arrivalMap'],
                          cause='settled unreachable; trying another ordinary portal'))


    def recover_travel_health(self, map_id, *, full=False):
        """Wait for native escape, then rest on a freshly verified safe tile."""
        deadline = time.monotonic() + 300
        absolute_deadline = deadline + 300
        best_hp = 0
        while time.monotonic() < deadline:
            snapshot = self.farm_state()
            player = snapshot.get("player") or {}
            if snapshot.get("map") != map_id or player.get("Hp", 0) <= 0:
                raise RouteError("Scene or life changed during travel recovery; reconcile before moving.")
            if player["Hp"] > best_hp:
                best_hp = player["Hp"]
                deadline = min(absolute_deadline, time.monotonic() + 300)
            departure_hp = player["MaxHp"] if full else math.ceil(player["MaxHp"] * .95)
            pending = snapshot.get("pending") or {}
            if (snapshot.get("ready") and pending.get("controllerActivity") == "Idle"
                    and pending.get("controllerAction") is None
                    and all(pending.get(key) is False for key in
                            ("MovePending", "TransitionPending", "PosturePending", "EquipmentPending"))):
                # Departure needs confirmed health and no immediate danger, not
                # the larger separation required to remain seated and heal.
                if (player["Hp"] >= departure_hp
                        and (snapshot.get("safety") or {}).get("immediateDanger") is False):
                    if player["Sitting"] and self.request(dict(op="stand", mapId=map_id)).get("status") != "confirmed":
                        raise RouteError("Standing after travel recovery was not confirmed.")
                    return
                site = self.request(dict(op="observe", section="rest-site")).get("changes") or {}
                if (site.get("safe") is True and site.get("mapId") == map_id
                        and (site.get("x"), site.get("y")) == (player["X"], player["Y"])):
                    if player["Hp"] >= departure_hp:
                        if player["Sitting"] and self.request(dict(op="stand", mapId=map_id)).get("status") != "confirmed":
                            raise RouteError("Standing after travel recovery was not confirmed.")
                        return
                    if not player["Sitting"]:
                        if self.request(dict(op="sit", mapId=map_id)).get("status") != "confirmed":
                            raise RouteError("Travel recovery posture was not confirmed.")
                else:
                    if self.request(dict(op="recover", mapId=map_id)).get("status") != "recovering":
                        raise RouteError("Native travel recovery did not start.")
            if self.cancelled.wait(2):
                raise RequestCancelled("Stopped by user.")
        raise RouteError("Travel recovery did not settle before its deadline.")

    def route(self, steps):
        validate(steps)
        route_started = time.monotonic()
        for number, step in enumerate(steps, 1):
            step_started = time.monotonic()
            initial=self.state(step['mapId'])
            if step.get('requiredItemId') and self.inventory_amount(initial,step['requiredItemId'])<1:
                from .errors import TravelSupplyError
                raise TravelSupplyError(f"Travel access requires owned item {step['requiredItemId']}; no gate interaction sent.")
            player=initial.get('player') or {}
            if step['op']=='walk' and player.get('Sitting') is True:
                # A completed gather may leave the character resting. Movement
                # cannot start seated; confirm posture before issuing a walk.
                posture=self.request(dict(op='stand',mapId=step['mapId']))
                if posture.get('status')!='confirmed':
                    raise RouteError('Standing before travel was not confirmed; no walk dispatched.')
                initial=self.state(step['mapId'])
                player=initial.get('player') or {}
                if player.get('Sitting') is not False:
                    raise RouteError('Standing before travel was not observed; no walk dispatched.')
            origin=(player['X'],player['Y']) if type(player.get('X')) is int and type(player.get('Y')) is int else None
            if (step['op']=='walk' and step['arrivalMap']!=step['mapId']
                    and origin==(step['x'],step['y'])):
                # A resumed route can start on its exit. An equal-position walk
                # does not send a movement packet, so clear it before crossing.
                from .costs import ROOT
                from .topology import effective_file, load_metadata
                path=effective_file(ROOT,step['mapId'])
                if path is None:raise RouteError('Occupied exit map metadata is unavailable.')
                stat=path.stat();metadata,_=load_metadata(str(path),stat.st_mtime_ns,stat.st_size)
                if not any((p.x,p.y)==origin for p in metadata.portals):
                    raise RouteError('Occupied exit is not a verified map portal.')
                clear=metadata.clearance(*origin)
                if clear is None:raise RouteError('Occupied exit has no supported clearance.')
                self.route([dict(op='walk',mapId=step['mapId'],x=clear[0],y=clear[1],arrivalMap=step['mapId'])])
                origin=clear
                step_started=time.monotonic()
            if 'localSeatApproach' in step:
                from .local_travel import travel
                travel(self,step['mapId'],(step['x'],step['y']))
                continue
            if step['op'] == 'walk':
                command = {k: step[k] for k in ('op', 'mapId', 'x', 'y')}
            elif step['op'] in ('quest-travel','seat-travel'):
                command=None
            else:
                command = self.ferry_command(step)
            result = ((self.quest_travel_command(step) if step['op']=='quest-travel' else self.seat_travel_command(step))
                      if command is None else self.request(command))
            for _ in range(2):
                if step['op'] != 'walk' or result.get('reasonCode') != 'route-health-reserve':
                    break
                if getattr(self, 'recover_retreats', False):
                    raise SafetyRetreat("Travel reached its health reserve; recover before replanning.")
                self.report(dict(status='route-recovery', mapId=step['mapId']))
                self.recover_travel_health(step['mapId'])
                # The prior walk finished explicitly. Replan from the actual
                # position; the host never replays the old movement packet.
                result = self.request(command)
            # Compatibility with hosts that split long walks into256-step chunks.
            # Continue only after explicit completion AND fresh settled progress.
            chunk_positions={origin}
            while (step['op']=='walk' and result.get('status')=='stopped'
                    and result.get('detail')=='256-step action limit reached.'):
                fresh=self.state(step['mapId']);pending=fresh.get('pending') or {}
                position=(fresh['player']['X'],fresh['player']['Y'])
                if (position in chunk_positions or pending.get('MovePending') is not False
                        or pending.get('TransitionPending') is not False or pending.get('controllerAction') is not None):break
                chunk_positions.add(position)
                self.report(dict(status='route-continue',mapId=step['mapId'],x=position[0],y=position[1]))
                result=self.request(command)
            # Opt-in travel recovery for an explicitly finished, unreachable walk.
            # Moving occupants can close a route briefly; never retry unknown
            # outcomes, transport, or an unsettled shared-engine step.
            for retry in range(2 if getattr(self,'recover_blocked_walks',False) and step['op']=='walk' else 0):
                movement=(result.get('changes') or {}).get('movement') or {}
                refused=result.get('reasonCode')=='position-refused' and movement.get('settled') is True and movement.get('mapId')==step['mapId']
                if result.get('status')!='blocked' or not (result.get('reasonCode')=='route-unreachable' or refused):break
                fresh=self.state(step['mapId'])
                pending=fresh.get('pending') or {}
                if pending.get('MovePending') or pending.get('TransitionPending') or pending.get('controllerAction'):break
                if refused:
                    if (fresh['player']['X'],fresh['player']['Y'])!=(movement.get('x'),movement.get('y')):break
                    if self.cancelled.is_set():raise RequestCancelled('Stopped by user.')
                elif self.cancelled.wait(2):raise RequestCancelled('Stopped by user.')
                self.report(dict(status='route-replan',mapId=step['mapId'],attempt=retry+1,cause=result.get('reasonCode')))
                result=self.request(command)
            exhausted_walk = result.get('status')=='stopped' and result.get('detail')=='256-step action limit reached.'
            ordinary='derivedArrival' in step
            if step['op']=='walk' and step['mapId']!=step['arrivalMap'] and not step.get('expectTransition') and not ordinary:
                from .costs import ROOT
                from .topology import effective_file,load_metadata
                file=effective_file(ROOT,step['mapId'])
                if file is not None:
                    stat=file.stat();metadata,_=load_metadata(str(file),stat.st_mtime_ns,stat.st_size)
                    ordinary=any((p.x,p.y,p.destination)==(step['x'],step['y'],step['arrivalMap']) and p.kind in (0,3) and not (p.key or p.level or p.flags) for p in metadata.portals)
            if (ordinary and (exhausted_walk or result.get('status')=='blocked'
                    and result.get('reasonCode')=='route-unreachable')):
                settled=self.state(step['mapId'])
                pending=settled.get('pending')
                if (isinstance(pending,dict) and all(pending.get(k) is False for k in ('MovePending','TransitionPending'))
                        and 'controllerAction' in pending and pending['controllerAction'] is None):
                    raise DerivedRouteBlocked(step)
            crossing = step['arrivalMap'] != step['mapId'] or step.get('expectTransition', False)
            if crossing:
                if result['status'] != 'stopped' or result.get('detail') != 'Map changed; observe before continuing.':
                    raise RouteError(f'Expected transition: {result.get("status")}: {result.get("detail")}')
            elif result['status'] != 'arrived':
                raise RouteError(f'Walk did not arrive: {result.get("status")}: {result.get("detail")}')
            state = self.state(step['arrivalMap'])
            p = state['player']
            if crossing and 'derivedArrival' in step:
                if [p['X'],p['Y']] != step['derivedArrival']:
                    raise RouteError('Derived portal arrived at unexpected coordinates; stopped before clearance.')
            if not crossing and (p['X'], p['Y']) != (step['x'], step['y']):
                raise RouteError('Destination coordinates were not confirmed.')
            history=getattr(self,'travel_times',None)
            if history is not None:
                from .costs import fingerprint
                history.record(step,origin,time.monotonic()-step_started,
                    [fingerprint(history.root,step[k]) for k in ('mapId','arrivalMap')])
            self.report({'status': 'route-progress', 'step': number, 'total': len(steps),
                  'mapId': state['map'], 'x': p['X'], 'y': p['Y'], 'hp': p['Hp'],
                  'seconds': round(time.monotonic()-step_started, 2)})
        self.report({'status': 'route-complete', 'steps': len(steps),
              'seconds': round(time.monotonic()-route_started, 2)})




def clear_destination_apron(host, map_id, *, model=None):
    """Finish map-only travel beyond the final portal's arrival apron.

    Coordinate routes retain their declared arrival. A map-only destination has
    no requested tile; leave the nearby exit before returning control to callers.
    """
    from .costs import CostModel
    state=host.state(map_id)
    player=state['player'];origin=(player['X'],player['Y'])
    entry=(model or CostModel()).metadata(map_id)
    if entry is None:raise RouteError('Destination clearance requires current map terrain.')
    metadata=entry[2]
    if not any(max(abs(origin[0]-p.x),abs(origin[1]-p.y))<2 for p in metadata.portals):return state
    point=metadata.clearance(*origin)
    if point is None:raise RouteError('Destination portal has no safe ordinary clearance.')
    if point==origin:return state
    if player.get('Sitting'):
        result=host.request(dict(op='stand',mapId=map_id))
        if result.get('status')!='confirmed':raise RouteError('Destination clearance posture was not confirmed.')
    command=dict(op='walk',mapId=map_id,x=point[0],y=point[1],travelOnly=True,useDash=False)
    if getattr(host,'health_floor_map',None)==map_id:
        reserve=math.ceil(player['MaxHp']*host.health_floor_fraction)
        command.update(minFightHp=reserve+1,combatReserveHp=reserve)
        command.update(getattr(host,'local_emergency_policy',{}))
    result=host.request(command)
    if result.get('status')!='arrived':
        raise RouteError('Destination clearance was not confirmed; observe before further travel.')
    fresh=host.state(map_id)
    if (fresh['player']['X'],fresh['player']['Y'])!=point:
        raise RouteError('Destination clearance position changed before confirmation.')
    host.report(dict(status='route-arrival-cleared',mapId=map_id,x=point[0],y=point[1]))
    return fresh

"""Shared gathering runner: observe/choose, then execute the selected activity."""
from __future__ import annotations
from playthrough.automation.gathering.runtime import runtime_for
import json
import queue
import time
from pathlib import Path

from playthrough.automation.routing import router
from playthrough.automation.gathering.locations import GatherLocations, RETURN_MAPS
from playthrough.automation.routing.errors import NoKnownRoute
from playthrough.automation.gathering.recovery import RecoveryActivity, HealingProgress
from playthrough.automation.gathering.outcomes import RecoveryRequired, MineReturnRequired, InventoryRefreshRequired, RetryableDisconnect, RequiredToolUnavailable
from playthrough.automation.gathering import work as activities
from playthrough.automation.gathering import mining_return
from playthrough.automation.gathering.mining_policy import count
from playthrough.automation.gathering.mining_history import MiningHistory
from playthrough.automation.gathering.mining_pursuit import MiningPursuit
from playthrough.automation.gathering.activities import GatherState, make_task
from playthrough.automation.gathering.mining_metrics import DamageLedger

ROOT = Path(__file__).resolve().parents[3]


class GatherJob:
    planning_section='mining-check'

    def observation_fields(self,section):
        return {}

    def respawn_approaches(self):
        return [a for a in self.planning_snapshot.get('approaches',[]) if a.get('valid')]

    def position_step(self,state):
        raise NotImplementedError('This collection strategy does not position at resource nodes.')

    def __init__(self, host, args, dashboard, clock=time.monotonic, sleep=time.sleep):
        self.host, self.args, self.dashboard = host, args, dashboard
        self.runtime=runtime_for(args)
        if self.runtime.exchange is None:self.runtime.exchange=dashboard.exchange
        self.exchange=self.runtime.exchange
        self.inherited_uncertain_harvest = self.runtime.uncertain_harvest
        self.clock, self.sleep = clock, sleep
        self.profile=self.runtime.profile
        if self.profile.get('avoidPortals'):
            exclusions=getattr(host,'route_exclusions',{})
            exclusions.update({tuple(p):float('inf') for p in self.profile['avoidPortals']})
            host.route_exclusions=exclusions
        self.map_id=self.profile['mapId']
        self.return_maps=RETURN_MAPS if self.profile['returnStrategy']=='grimite-corridor' else None
        self.end = self.runtime.deadline
        self.state = GatherState.CHECK
        self.work = None
        self.focus = None
        self.telemetry = queue.Queue(maxsize=256)
        self.latest_telemetry = None
        self.damage_ledger = DamageLedger()
        self.snapshot = None
        self.planning_snapshot = None
        self.last_check_timing = 0
        self.cycle = None
        self.retreating = False
        self.recovery_started = None
        self.recovery_kind = None
        self.healing = HealingProgress()
        self.recovery = RecoveryActivity(self)
        self.rest_waiting = False
        self.approach_active = False
        self.largest_hit = 0
        self.initial = None
        self.last_guardian_contacts = None
        self.last_report = 0
        self.last_progress = self.runtime.last_progress
        self.progress_pause_started = None
        self.waiting_since = None
        self.last_rest_memory = None
        self.last_plan_key = None
        self.last_plan_diagnostics = None
        self.last_plan_report = 0
        self.memory_path = getattr(args,'resource_memory_path',None) or ROOT / ('playthrough/runs/lotus-mining-state.json' if self.profile['id']=='grimite' else f"playthrough/runs/resource-{self.profile['id']}-state.json")
        if self.runtime.home_map is None:self.runtime.home_map=self.map_id
        self.areas=GatherLocations(self)
        if self.runtime.respawns is None:
            from playthrough.automation.gathering.respawns import RespawnTracker
            path=self.memory_path.with_name('resource-'+self.profile['id']+'-respawns.json')
            existed=path.exists()
            self.runtime.respawns=RespawnTracker(path,self.areas.profiles)
            if not existed:self.runtime.respawns.seed(self.memory_path.with_name('resource-'+self.profile['id']+'.jsonl'))
        else:self.runtime.respawns.begin_session()
        self.respawns=self.runtime.respawns
        self.history=MiningHistory(self.areas.history_path(self.map_id),clock)
        self.pursuit=MiningPursuit(self.history,self.map_id)
        self.metrics=self.history.nodes
        self.largest_hit=self.history.largest_hit
        self.areas.histories[self.map_id]=self.history

    def location_changed(self):
        """Collection strategies reconcile only their own map-local state."""

    def transition(self, state, activity='checking', note=''):
        self.state = state
        self.dashboard.activity(activity, fsmState=state.value, status={
            'checking': 'Checking state and nodes', 'moving': 'Moving to ore',
            'mining': 'Mining', 'healing': 'Healing', 'waiting': 'Waiting for a usable approach',
            'retreating': 'Retreating', 'connecting': 'Connecting', 'baiting': 'Baiting guardians',
        }[activity], note=note)

    def consume_telemetry(self):
        changed = False
        while True:
            try:sample=self.telemetry.get_nowait()
            except queue.Empty:break
            if sample.get('map')==self.map_id:self.latest_telemetry=sample
            player=sample.get('player') or {}
            if sample.get('map')==self.map_id and isinstance(player.get('Hp'),int):
                self.record_damage(player)
            changed = self.pursuit.observe(sample) or changed
        if changed:
            self.save(force=False)

    def sync_rest_memory(self):
        revision = self.history.pursuit_revision
        if revision == self.last_rest_memory:
            return
        maps = {int(key.split(':')[1]): value['bits']
                for key, value in self.history.pursuit_maps.items() if key.startswith(str(self.map_id)+':')}
        result = self.request('observe', section='mining-memory', miningPursuitBits=maps)
        if not (result.get('changes') or {}).get('accepted'):
            raise router.RouteError('Rest memory update was not accepted; reconcile the current scene.')
        self.last_rest_memory = revision

    def diagnostic(self, kind, value):
        if kind=='event' and value.get('status') in ('verification-progress','verification-packet'):
            self.report(**value)
            return
        if kind=='event' and value.get('status') in ('resource-receipt','resource-packet','mining-gather-summary','harvest-stage'):
            if value.get('status')=='resource-receipt':
                self.respawns.observe(value)
                if any(f"{value.get('mapId')}:{a.get('node')}" in self.respawns.config for a in value.get('amounts',[])):
                    self.runtime.resource_changed.set()
            self.report(**value)
            return
        if kind=='event' and value.get('status')=='safe-stop-confirmed':
            confirmed=getattr(self.args,'safe_stop_confirmed',None)
            if confirmed is not None:confirmed.set()
            self.report(**value)
            return
        if kind=='event' and value.get('status')=='verification-required':
            self.report(status='verification-required',cause=value.get('cause'))
            self.dashboard.activity('waiting',status='Verification failed',note=str(router.HumanVerificationRequired()))
            return
        if kind=='event' and value.get('status') in ('failed','host-exited','login-closed','play-ended','stopped'):
            # Persist structured failure evidence, never arbitrary host text.
            fields=('status','sessionRetryable','startupRetryable','portRetryable','failure','cause','source','method','file','line','networkError')
            self.report(**{key:value[key] for key in fields if key in value})
        if kind=='event' and value.get('status')=='mining-damage':
            if self.damage_ledger.record(value):self.report(**value)
            return
        if kind=='event' and value.get('status')=='mining-observation':
            self.dashboard.observe_vitals(value.get('player') or {},value.get('experience'))
            try:self.telemetry.put_nowait(dict(value,receivedAt=self.clock()))
            except queue.Full:
                # Keep the newest vitals rather than an arbitrarily old backlog.
                try:self.telemetry.get_nowait()
                except queue.Empty:pass
                self.telemetry_dropped=getattr(self,'telemetry_dropped',0)+1
                try:self.telemetry.put_nowait(dict(value,receivedAt=self.clock()))
                except queue.Full:self.telemetry_dropped+=1
                notify=getattr(self.dashboard,'telemetry_coalesced',None)
                if callable(notify):notify(self.telemetry_dropped)
            return
        if kind=='event' and value.get('status') in ('mining-route-progress','mining-route-summary','mining-route-filtered','mining-rest-choice','mining-route-refused','mining-side-updated','mining-posture-reconcile','route-dash'):
            self.report(**value)
        if kind=='event' and value.get('status') in ('retreat-progress','movement-requested'):
            now=self.clock()
            if now-getattr(self,'last_retreat_trace',0)>=2:
                self.last_retreat_trace=now
                self.report(status='mining-escape-progress',cause=value.get('cause'),map=value.get('mapId'),
                            x=value.get('x'),y=value.get('y'),hp=value.get('hp'),direction=value.get('direction'),
                            lastDamageMs=value.get('lastDamageMs'),threats=value.get('threats'),
                            movePending=value.get('movePending'),posturePending=value.get('posturePending'),movement=value.get('movement'))
        # Native compound mine emits its stage without completing the request.
        if kind == 'event' and value.get('status') in ('retreating', 'retreat-blocked'):
            self.dashboard.activity('retreating',status='Retreating')
            if self.approach_active and isinstance(value.get('hp'), int):
                self.record_approach(value['hp'])
            self.largest_hit=max(self.largest_hit, value.get('largestHit', 0))
            self.report(status=value['status'], cause=value.get('cause'), map=value.get('mapId'), x=value.get('x'), y=value.get('y'), hp=value.get('hp'), largestHit=self.largest_hit,threats=value.get('threats'),lastDamageMs=value.get('lastDamageMs'))
        if kind == 'event' and value.get('status') == 'mining-phase':
            if isinstance(value.get('hp'),int):
                self.record_approach(value['hp'])
                self.approach_active=False
            self.transition(GatherState.ACT, 'mining', 'Harvesting the selected ore node.')

    def save(self, *, force=True):
        self.history.save(self.largest_hit, force=force)

    def report(self, **fields):
        from playthrough.automation.common.diagnostics import BufferedDiagnostics
        if not hasattr(self,'report_writer'):
            self.report_writer=BufferedDiagnostics(self._write_report,
                passive=('mining-route-progress','mining-observation','route-dash','mining-escape-progress'))
        self.report_writer.submit('event',dict(time=time.time(),**fields))

    def _write_report(self,kind,fields):
        line = json.dumps(fields)
        with (ROOT / ('playthrough/runs/lotus-mining.jsonl' if self.profile['id']=='grimite' else f"playthrough/runs/resource-{self.profile['id']}.jsonl")).open('a') as log:
            log.write(line + '\n')
        print(line, flush=True)

    def scene(self, planning=False):
        # A ready notification can precede actor/vitals arrival; a portal or
        # respawn can also replace the scene between two read-only observations.
        until = min(self.end, self.clock()+60)
        reported = False
        while not self.args.stop_event.is_set():
            if planning:
                self.runtime.resource_changed.clear()
                began=time.perf_counter()
                bundle=self.section(self.planning_section)
                if not isinstance(bundle,dict) or not isinstance(bundle.get('state'),dict):
                    raise router.RouteError('Consistent planning snapshot unavailable.')
                self.planning_snapshot=bundle
                if self.respawns.active_map!=bundle['state'].get('map'):
                    self.respawns.observe(dict(mapId=bundle['state'].get('map'),kind='snapshot',
                        amounts=[dict(node=r['Id'],amount=r['amount']) for r in bundle.get('resources',[]) if type(r.get('amount')) is int]))
                self.respawns.save()
                self.dashboard.node_respawns([dict(self.respawns.forecast(p['mapId'],n['id']) or
                    dict(mapId=p['mapId'],node=n['id'],samples=0,availability='unknown',basis='respawn interval unknown'),mapName=p['mapName'])
                    for p in self.areas.profiles for n in p['nodes']])
                self.planning_snapshot['requestMs']=(time.perf_counter()-began)*1000
                state=bundle['state']
            else:
                state = self.host.farm_state()
            player = state.get('player') or {}
            self.dashboard.observe(state)
            if state.get('ready') and player.get('Hp', 0)>0:
                bag=state.get('inventory')
                if bag and not bag.get('unsupported'):
                    have=count(state,self.profile['itemId'])
                    if self.runtime.initial_count is None:self.runtime.initial_count=have
                    self.dashboard.observe(state,have)
                if self.return_maps is not None and state.get('map') not in self.return_maps and state.get('map') not in {p['mapId'] for p in self.areas.profiles}:
                    self.report(status='unsupported-location', map=state.get('map'), hp=player.get('Hp'))
                    raise router.RouteError(f"No supported mine return corridor from map {state.get('map')}.")
                return state
            if not reported:
                self.report(status='awaiting-scene', map=state.get('map'), ready=state.get('ready'),
                            playerAvailable=bool(player), hp=player.get('Hp'))
                reported = True
            self.dashboard.activity('waiting', note='Waiting for the player and map to become ready.')
            if self.clock()>=until:
                raise RetryableDisconnect('Player/map readiness stalled; refresh the session and reconcile.')
            self.sleep(min(.5, until-self.clock()))
        raise router.RequestCancelled('Stopped by user.')

    def observe(self, planning=False):
        state = self.scene(planning=planning)
        self.consume_telemetry()
        if state['map'] != self.map_id:
            raise MineReturnRequired()
        have = count(state,self.profile['itemId'])
        self.dashboard.observe(state, have)
        if self.cycle and self.cycle.deferred and have > self.cycle.before:
            # Reconcile a late confirmed gain without replaying the harvest.
            self.cycle.deferred = False
            self.last_progress = self.runtime.last_progress = self.clock()
        self.snapshot = state
        return state

    def request(self, op, **fields):
        result = self.host.request(dict(op=op, mapId=self.map_id, resourceTypes=self.profile['resourceTypes'], **fields))
        if op=='mine' and result.get('reasonCode')=='mining-node-guarded' and fields.get('target') is not None:
            self.history.set_guarded(fields['target'], True)
            self.save()
        if op != 'observe':
            self.report(status='action', op=op, outcome=result.get('status'),
                        reasonCode=result.get('reasonCode'), detail=result.get('detail'))
        if op in ('walk','collect','mine') and result.get('status') in ('blocked','rejected','stopped'):
            self.areas.blocked=True
            self.areas.selector.choose(self.map_id,[],lambda a,b:None)
        return result

    def position_for_respawn(self,state):
        approaches=self.respawn_approaches()
        by_node={}
        for a in sorted(approaches,key=lambda a:a.get('steps') or 0):by_node.setdefault(a['node'],a)
        forecasts={n['id']:self.respawns.forecast(self.map_id,n['id']) or {} for n in self.profile['nodes'] if n['id'] in by_node}
        nodes=[n for n in self.profile['nodes'] if forecasts.get(n['id'],{}).get('samples',0)>0
               and forecasts[n['id']].get('availability')!='available']
        forecast=self.respawns.best(self.map_id,nodes,lambda n:(by_node[n['id']].get('steps') or 0)*.3)
        if not forecast:return False
        a=by_node[forecast['node']]
        if (state['player']['X'],state['player']['Y'])==(a['x'],a['y']):return False
        if self.areas.predicted_destination(state,forecast['workAt']) is not None:return False
        self.schedule('position',node=a['node'],x=a['x'],y=a['y'])
        self.dashboard.activity('moving',status='Positioning for a predicted refill',
            note=f"Node {a['node']+1}: estimated refill; {forecast['samples']} observed interval(s). Stock will be checked before collecting.")
        self.report(status='respawn-position',**forecast,x=a['x'],y=a['y'])
        return True

    def wait_for_resources(self,seconds):
        if self.sleep is time.sleep:self.runtime.resource_changed.wait(seconds)
        else:self.sleep(seconds)

    def section(self, section):
        fields = dict(op='observe', section=section, resourceTypes=self.profile['resourceTypes'])
        fields.update(self.observation_fields(section))
        return self.host.request(fields).get('changes')

    def close_cycle(self, state):
        if self.cycle is not None:
            self.history.close_cycle(self.cycle, count(state,self.profile['itemId']), state['player']['Hp'], self.clock())
            self.cycle = None
            self.save()

    def record_approach(self, hp):
        self.history.record_approach(self.cycle, hp)

    def record_damage(self, player):
        self.history.record_damage(self.cycle, player['Hp'])

    def schedule(self, kind, **fields):
        self.work = make_task(kind, **fields)
        self.transition(GatherState.ACT, 'baiting' if kind=='lure' else 'moving' if kind in ('mine', 'return','ground','explore','hand') else 'checking')

    def wait(self, activity, note):
        self.work=make_task('rest')
        self.transition(GatherState.ACT,activity,note)

    def rest(self, hp, waiting=False, note=None, status=None):
        if waiting != self.rest_waiting:
            self.healing.reset()
        self.rest_waiting = waiting
        self.wait( 'waiting' if waiting else 'healing',
                        note or ('Waiting for a usable ore approach.' if waiting else f'Recovering to {hp} HP for the selected ore approach.'))
        if status:
            self.dashboard.activity('waiting' if waiting else 'healing',status=status)

    def record_collection(self, amount):
        self.runtime.collected_count += amount
        self.dashboard.collected(amount)

    def start_collection_window(self):
        if getattr(self.args,'minutes',0) and self.runtime.started_at is None:
            self.runtime.started_at=self.clock()
            self.runtime.deadline=self.end=self.runtime.started_at+self.args.minutes*60
            self.report(status='collection-window-started',seconds=self.args.minutes*60,map=self.map_id)

    def check_progress(self, state):
        have=count(state,self.profile['itemId'])
        player=state['player']
        self.record_damage(player)
        if self.initial is None:
            if self.runtime.initial_count is None:self.runtime.initial_count=have
            self.initial=self.runtime.initial_count
        if self.args.goal and have>=self.args.goal:
            self.close_cycle(state)
            self.report(status='complete',have=have,gained=have-self.initial)
            return True
        if self.clock()-self.last_report>=60:
            self.report(status='progress',have=have,goal=self.args.goal,hp=player['Hp'],maxHp=player['MaxHp'])
            self.last_report=self.clock()
        return False

    def choose(self):
        raise NotImplementedError("A gathering strategy must choose its next activity.")

    def check(self):
        began=time.perf_counter()
        try:
            if self.areas.pending is not None:
                self.schedule('relocate',destination=self.areas.pending)
                return
            if self.work and self.work.kind=='relocate':
                self.state=GatherState.ACT
                return
            return self.choose()
        finally:
            if self.clock()-self.last_check_timing>=30 and self.planning_snapshot:
                self.last_check_timing=self.clock()
                self.report(status='mining-check-timing',totalMs=(time.perf_counter()-began)*1000,
                    requestMs=self.planning_snapshot.get('requestMs'),nativePlanningMs=self.planning_snapshot.get('planningMs'))


    def stand(self, state):
        if state['player']['Sitting'] and self.request('stand').get('status') != 'confirmed':
            raise router.RouteError('Stand uncertain.')

    def crossing(self, source, destination, state):
        return mining_return.crossing(self, source, destination, state)

    def prepare_return(self, state):
        return mining_return.prepare_return(self, state)

    def return_steps(self, source):
        return mining_return.return_steps(source, ROOT) if self.profile['returnStrategy']=='grimite-corridor' else router.destination_route(source,self.map_id)


    def work_step(self):
        work = self.work
        if work.kind=='rest':return self.recovery.step()
        state = self.scene() if work.kind in ('return', 'recover','relocate') else self.observe()
        activities.execute(self, state)


    def defer_cycle(self):
        if self.cycle is None or self.cycle.deferred:
            return
        if self.snapshot is not None and count(self.snapshot,self.profile['itemId']) > self.cycle.before:
            return
        self.cycle.deferred = True


    def await_safe_shutdown(self):
        self.dashboard.activity('retreating',status='Stopping safely',note='Waiting for the host to confirm safety before disconnecting.')
        confirmed=self.args.safe_stop_confirmed
        while not confirmed.is_set():
            try:self.host.wait_until_safe(1)
            except router.PlayerDied:continue # Wait for authoritative respawn and safe confirmation.
            except router.HumanVerificationRequired:raise
            except router.RouteError:
                if confirmed.is_set():break
                if self.host.process.poll() is None:
                    # A queued action failure is not permission to disconnect.
                    # Retain this owner while the native escape is still alive.
                    self.sleep(.1)
                    continue
                raise router.RouteError('Session ended without safe-stop confirmation; replacement is blocked.')
            self.consume_telemetry()
            if not confirmed.is_set() and self.host.process.poll() is not None:
                raise router.RouteError('Session ended without safe-stop confirmation; replacement is blocked.')
        return 'user'

    def prepare(self):
        """Strategy startup on an already owned, ready session."""

    def run(self):
        if getattr(getattr(self,'report_writer',None),'closed',False):del self.report_writer
        try:
            while True:
                if self.args.stop_event.is_set():return 'user'
                if getattr(self.args,'safe_stop',None) is not None and self.args.safe_stop.is_set():
                    return self.await_safe_shutdown()
                if self.clock()>=self.end:return 'time-limit'
                try:
                    self.dashboard.activity('checking',status='Preparing gathering',ready=True,
                                            note='Checking inventory and planning travel to the gathering area.')
                    self.prepare()
                    break
                except (NoKnownRoute,RequiredToolUnavailable) as error:
                    # A missing transport leg is not a transaction failure and
                    # must not discard the owner or its reconciliation journal.
                    tool_missing=isinstance(error,RequiredToolUnavailable)
                    self.dashboard.activity('waiting',status='Waiting for gathering tool' if tool_missing else 'Waiting for a supported route',note=str(error))
                    self.report(status='tool-unavailable' if tool_missing else 'route-unavailable',reason=str(error))
                    until=min(self.end,self.clock()+15)
                    while self.clock()<until and not self.args.stop_event.is_set():
                        if getattr(self.args,'safe_stop',None) is not None and self.args.safe_stop.is_set():break
                        self.sleep(min(1,until-self.clock()))
            return self._run()
        finally:
            writer=getattr(self,'report_writer',None)
            if writer is not None:writer.close()

    def tick(self):
        # Recovery can supersede a read issued by an error handler as well as
        # ordinary work. Keep that race inside the owning FSM in both cases.
        try:
            return self._tick()
        except router.SafetyRetreat:
            self.recovery.begin()

    def _tick(self):
        try:
            if getattr(self.args,'safe_stop',None) is not None and self.args.safe_stop.is_set():
                return self.await_safe_shutdown()
            return self.check() if self.state==GatherState.CHECK else self.work_step()
        except MineReturnRequired:
            self.schedule('return')
        except router.PlayerDied:
            # Observe the server respawn; never replay the interrupted harvest.
            self.schedule('return')
        except router.SafetyRetreat:
            self.recovery.begin()
        except router.RequestCancelled:
            return 'user'
        except (InventoryRefreshRequired,RetryableDisconnect,router.SessionRefreshRequired,router.HumanVerificationRequired):
            raise
        except RecoveryRequired:
            self.healing.reset()
            self.schedule('recover')
        except router.TravelSupplyError:
            raise # Insufficient funds/ambiguous purchase require intervention.
        except RequiredToolUnavailable as error:
            self.report(status='tool-unavailable',note=str(error))
            self.dashboard.activity('waiting',status='Waiting for gathering tool',note=str(error))
            self.sleep(min(5,max(0,self.end-self.clock())))
        except router.RouteError as error:
            terminal=getattr(self.host,'terminal_event',None) or {}
            if getattr(self.host,'server_notice_seen',False):raise
            if str(error).startswith(('Unverified inventory','Recovery inventory requires')):raise InventoryRefreshRequired('Refresh the inventory snapshot before continuing.') from error
            if terminal.get('sessionRetryable'):raise RetryableDisconnect('Connection lost; reconcile a fresh session.') from error
            self.report(status='paused',note=str(error))
            self.dashboard.activity('waiting',status='Waiting for recovery',note=str(error))
            self.sleep(min(5,max(0,self.end-self.clock())))
            if self.work and self.work.kind=='relocate':
                current=self.scene()
                area=next((p for p in self.areas.profiles if p['mapId']==current.get('map')),None)
                pending=current.get('pending') or {}
                if area and not pending.get('MovePending') and not pending.get('TransitionPending'):
                    self.areas.selector.blocked(self.work.destination['mapId'])
                    self.areas.adopt(area)
                else:self.state=GatherState.ACT
                return
            if self.work and self.work.get('kind')=='return':self.schedule('return')
            else:self.transition(GatherState.CHECK)

    def _run(self):
        self.host.diagnostic_sink=self.diagnostic
        self.areas.start_nearest(self.scene())
        if getattr(self.args,'map',None)=='closest':
            self.profile={k:v for k,v in self.profile.items() if k!='locations'}
            self.runtime.profile=self.profile
            self.areas.profiles=[self.profile]
        self.schedule('return')
        while self.clock()<self.end and not self.args.stop_event.is_set():
            result=self.tick()
            self.save(force=False)
            if result:return result
        return 'user' if self.args.stop_event.is_set() else 'time-limit'

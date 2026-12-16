"""Recovery activity: reach safety, rest, observe readiness, then replan."""
from __future__ import annotations
from dataclasses import dataclass
from playthrough.automation.gathering.outcomes import RecoveryRequired
from playthrough.automation.gathering.mining_policy import entry_hp
from playthrough.automation.gathering.activities import GatherState
from playthrough.automation.routing import router


@dataclass
class HealingProgress:
    hp: int | None = None
    changed_at: float | None = None

    def reset(self):
        self.hp = self.changed_at = None

    def observe(self, hp, sitting, now):
        if not sitting or self.hp is not None and hp < self.hp:
            self.reset()
            return False
        if self.hp is None or hp > self.hp:
            self.changed_at = now
        self.hp = hp
        if now-self.changed_at >= 60:
            raise RecoveryRequired('Seated healing made no HP progress for60 seconds; relocating for recovery.')
        return True


class RecoveryActivity:
    def __init__(self, job):self.job=job

    def step(self):
        if self.job.retreating:
            until = min(self.job.end, self.job.clock()+180)
            while self.job.clock() < until:
                safe=self.job.host.wait_until_safe(1)
                self.job.consume_telemetry()
                if safe:
                    self.job.retreating = False
                    if self.job.focus and self.job.recovery_started is not None:
                        self.job.focus['began']+=self.job.clock()-self.job.recovery_started
                    arrival = self.job.host.farm_state()
                    actor = arrival.get('player') or {}
                    self.job.report(status='recovery-complete', kind=self.job.recovery_kind, map=arrival.get('map'),
                                x=actor.get('X'), y=actor.get('Y'), hp=actor.get('Hp'),
                                seconds=self.job.clock()-self.job.recovery_started if self.job.recovery_started is not None else None)
                    self.job.recovery_started = None
                    if arrival.get('map') == self.job.map_id:
                        self.job.transition(GatherState.CHECK)
                    else:
                        self.job.schedule('return')
                    return
            if self.job.clock() < self.job.end:
                # A missed completion event must not hold the FSM forever.
                # Reconcile live safety, or renew the idempotent recovery intent.
                arrival=self.job.host.farm_state()
                if arrival.get('ready') and (arrival.get('player') or {}).get('Hp',0)>0:
                    site=self.job.section('rest-site') or {}
                    if site.get('safe'):
                        self.job.retreating=False
                        self.job.recovery_started=None
                        if arrival.get('map')==self.job.map_id:self.job.transition(GatherState.CHECK)
                        else:self.job.schedule('return')
                        return
                    result=self.job.host.request(dict(op='recover',mapId=arrival['map']))
                    if result.get('status')!='recovering':
                        raise router.RouteError('Stalled retreat recovery was not accepted.')
                    self.job.report(status='recovery-renewed',note='Renewed stalled retreat from current server state.')
                self.job.sleep(min(5,max(0,self.job.end-self.job.clock())))
            return
        state = self.job.observe()
        site = self.job.section('rest-site') or {}
        safe = site.get('safe')
        if not safe and not state['player']['Sitting']:
            self.job.report(status='rest-relocation', map=state['map'], x=state['player']['X'], y=state['player']['Y'],
                        hp=state['player']['Hp'], threatened=site.get('threatened'), terrainSafe=site.get('terrainSafe'),
                        damageQuiet=site.get('damageQuiet'))
            required=entry_hp(state['player'],self.job.largest_hit)
            awaiting_resource=self.job.profile.get('collectionMode','tool')=='tool' and self.job.rest_waiting and required is not None and state['player']['Hp']>=required
            result = self.job.request('recover',**(dict(recoveryIntent='resources',miningResumeHp=required) if awaiting_resource else {}))
            if result.get('status') != 'recovering':
                raise router.RouteError('Safe recovery relocation was not accepted.')
            self.job.retreating = True
            self.job.healing.reset()
            self.job.recovery_started, self.job.recovery_kind = self.job.clock(), 'rest-site'
            self.job.wait( 'retreating', 'Reaching safe ground before healing.')
            return
        if safe and not state['player']['Sitting']:
            if self.job.request('sit').get('status') != 'confirmed':
                raise router.RouteError('Rest posture uncertain.')
        # Replan every five seconds: a cheaper node or respawn may become
        # usable before the original healing target is reached.
        if self.job.clock() >= self.job.end or self.job.args.stop_event.is_set():
            return
        began = self.job.clock()
        wait=min(5,max(0,self.job.end-self.job.clock()))
        if self.job.rest_waiting:self.job.wait_for_resources(wait)
        else:self.job.sleep(wait)
        if self.job.focus:
            self.job.focus['began']+=self.job.clock()-began
        compact = self.job.section('mining-status') or {}
        if compact.get('inventoryUnsupported'):
            raise router.RouteError('Recovery inventory requires reconciliation.')
        if compact.get('map') != self.job.map_id:
            arrival = self.job.host.farm_state()
            if arrival.get('ready') and (self.job.return_maps is None or arrival.get('map') in self.job.return_maps):
                self.job.schedule('return')
                return
            raise router.RouteError('Recovery left the supported mine corridor.')
        player = compact.get('player') or {}
        if not self.job.rest_waiting and self.job.healing.observe(player['Hp'],player.get('Sitting',False),self.job.clock()):
            self.job.last_progress += self.job.clock()-began
            self.job.runtime.last_progress = self.job.last_progress
        self.job.record_damage(player)
        self.job.largest_hit=max(self.job.largest_hit, compact.get('largestHit', 0))
        self.job.dashboard.observe(dict(self.job.snapshot, player=player))
        if player.get('Sitting') and self.job.snapshot['player'].get('Sitting'):
            gained = player['Hp']-self.job.snapshot['player']['Hp']
            if gained > 0:
                self.job.history.healing_seconds += self.job.clock()-began
                self.job.history.healing_hp += gained
                self.job.history.mark_dirty()
        if not player.get('Sitting') and (self.job.section('rest-site') or {}).get('safe'):
            if self.job.request('sit').get('status') != 'confirmed':
                raise router.RouteError('Rest posture uncertain.')
        self.job.transition(GatherState.CHECK)


    def begin(self):
        if self.job.work and self.job.work.kind in ('hand','mine','ground','explore'):
            self.job.areas.blocked=True
            self.job.areas.selector.choose(self.job.map_id,[],lambda a,b:None)
        if self.job.cycle:
            self.job.defer_cycle()
            if self.job.snapshot is not None:self.job.record_damage(self.job.snapshot['player'])
        self.job.save()
        self.job.report(status='recovering')
        self.job.healing.reset()
        if self.job.recovery_started is None:
            self.job.recovery_started, self.job.recovery_kind = self.job.clock(), 'automatic'
        self.job.retreating = True
        self.job.wait( 'retreating', 'The shared controller is moving to safety.')


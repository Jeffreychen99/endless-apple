"""Observed damage and comparable collection-window summaries; no gameplay policy."""
from collections import Counter
import threading


class DamageLedger:
    def __init__(self):
        self.lock=threading.Lock()
        self.by_phase=Counter()
        self.attribution=Counter()
        self.latest_identity=None

    def record(self, event):
        amount=event.get('amount')
        if type(amount) is not int or amount<=0:return False
        identity=(event.get('scene'),event.get('sequence'))
        if not all(type(n) is int for n in identity):return False
        with self.lock:
            if self.latest_identity is not None and identity<=self.latest_identity:return False
            self.latest_identity=identity
            self.by_phase[event.get('phase') or 'unknown']+=amount
            self.attribution['candidate' if event.get('candidateAttackers') else 'unknown']+=amount
        return True

    def snapshot(self):
        with self.lock:return dict(total=sum(self.by_phase.values()),byPhase=dict(self.by_phase),attribution=dict(self.attribution))


def harvest_outcome(attempt):
    """A safety interruption says nothing about node exhaustion or strikes needed."""
    if attempt.get('confirmedOre') == 1:
        return 'confirmed'
    if attempt.get('interrupted') or attempt.get('reasonCode') in ('health-low', 'mining-node-guarded', 'player-dead', 'map-changed'):
        return 'interrupted'
    if attempt.get('depleted') is True or attempt.get('reasonCode') == 'resource-depleted':
        return 'depleted'
    return 'unconfirmed'


def summarize_window(samples, events):
    if len(samples)<2:raise ValueError('At least two observations are required.')
    first,last=samples[0],samples[-1]
    duration=last['windowSeconds']-first['windowSeconds']
    if duration<=0:raise ValueError('Observation duration must be positive.')
    activities={k:round(v-first['activitySeconds'].get(k,0),3) for k,v in last['activitySeconds'].items()}
    damage=healing=0
    for a,b in zip(samples,samples[1:]):
        if type(a.get('hp')) is int and type(b.get('hp')) is int:
            delta=b['hp']-a['hp'];damage+=max(0,-delta);healing+=max(0,delta)
    # A zero-HP episode is evidence even when the runner awaits respawn without
    # forwarding a separate player-dead event. Do not double-count both forms.
    sampled_deaths=sum(type(a.get('hp')) is int and a['hp']>0 and b.get('hp')==0 for a,b in zip(samples,samples[1:]))
    damage_deaths=sum(e.get('status')=='mining-damage' and e.get('hp')==0 and (e.get('hpBefore') or 0)>0 for e in events)
    explicit_deaths=sum(e.get('status')=='player-dead' for e in events)
    deaths=max(sampled_deaths,damage_deaths,explicit_deaths)
    ore=last['have']-first['have']
    gathers=[e for e in events if e.get('status')=='mining-gather-summary' and type(e.get('strikes')) is int]
    pending_strikes=Counter();strikes_to_ore=[]
    for attempt in gathers:
        node=attempt.get('node');pending_strikes[node]+=attempt['strikes']
        if attempt.get('confirmedOre')==1:
            strikes_to_ore.append(dict(node=node,strikesThisAttempt=attempt['strikes'],
                strikesSinceFirstObservedAttempt=pending_strikes.pop(node),secondsThisAttempt=attempt.get('seconds')))
    gathering=dict(attempts=len(gathers),outcomes=dict(Counter(harvest_outcome(e) for e in gathers)),strikes=sum(e['strikes'] for e in gathers),
        confirmedOre=sum(e.get('confirmedOre',0) for e in gathers),oreStrikes=strikes_to_ore,
        noRewardAttempts=[dict(node=e.get('node'),strikes=e['strikes'],seconds=e.get('seconds'),reason=e.get('reasonCode') or e.get('outcome'),classification=harvest_outcome(e),remaining=e.get('remaining'))
            for e in gathers if not e.get('confirmedOre')])
    ledger=DamageLedger()
    for event in events:
        if event.get('status')=='mining-damage':ledger.record(event)
    return dict(duration=duration,ore=ore,initialOre=first['have'],finalOre=last['have'],
        initialHp=first['hp'],finalHp=last['hp'],minimumHp=min(s['hp'] for s in samples if type(s.get('hp')) is int),
        sampledDamage=damage,sampledHealing=healing,deaths=deaths,
        activitySeconds=activities,orePerMinute=ore*60/duration,
        orePerNonHealingMinute=ore*60/max(1,duration-activities.get('healing',0)),
        sampledDamagePerOre=damage/ore if ore>0 else None,
        blockedAttempts=sum(e.get('status')=='mining-route-summary' and e.get('outcome')=='blocked' for e in events),
        refusedSteps=sum(e.get('status')=='mining-route-refused' for e in events),
        followWaitGeometrySkipped=sum(e.get('status')=='lure-follow-wait' for e in events),
        gathering=gathering,
        nativeDamage=ledger.snapshot() if any(e.get('status')=='mining-damage' for e in events) else None,
        observationErrors=sum(bool(s.get('observationError')) for s in samples),events=len(events))


def compare_windows(baseline,candidate):
    def rate(s,key):return s[key]*60/s['duration']
    ore_before,ore_after=rate(baseline,'ore'),rate(candidate,'ore')
    damage_before,damage_after=rate(baseline,'sampledDamage'),rate(candidate,'sampledDamage')
    # Five-minute windows are noisy; the user's acceptance is broad comparability.
    ore_drop=ore_before-ore_after
    damage_rise=damage_after-damage_before
    clear_ore_regression=(candidate['ore']==0 and baseline['ore']>0) or ore_drop>max(.2,ore_before*.2)+1e-6
    clear_damage_regression=damage_rise>max(10,damage_before*.25)+1e-6
    regression=clear_ore_regression or clear_damage_regression or candidate['deaths']>baseline['deaths']
    return dict(keep=not regression,clearOreRegression=clear_ore_regression,clearDamageRegression=clear_damage_regression,
        orePerMinuteBefore=ore_before,orePerMinuteAfter=ore_after,
        sampledDamagePerMinuteBefore=damage_before,sampledDamagePerMinuteAfter=damage_after,
        policy='Comparable unless output drops by more than 20% and 0.2 ore/min, damage rises by more than25% and10HP/min, or deaths increase; inspect stalls separately.')

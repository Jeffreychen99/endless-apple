"""Gathering presentation and exclusive timing; no game commands or decisions."""
from pathlib import Path
import threading
import time

from playthrough.automation.common.metrics import ActivityTime
from playthrough.automation.common.inventory import inventory_counts
from playthrough.automation.gathering.exchange_state import ExchangeState
from playthrough.automation.common.dashboard import Display, STYLE, dashboard_page

ACTIVITIES = ('checking', 'moving', 'baiting', 'mining', 'healing', 'waiting', 'retreating', 'connecting', 'redeeming', 'fighting')


class GatherStatus:
    def __init__(self, goal, clock=time.monotonic, profile=None, usage_path=None, usage_clock=time.time, exchange=None):
        self.profile=profile
        self.exchange=exchange if exchange is not None else ExchangeState(usage_path,usage_clock)
        self.clock = clock
        self.started = clock()
        self.lock = threading.RLock()
        self.timing = ActivityTime(clock, ACTIVITIES)
        self.data = dict(status='Connecting', fsmState='check', activity='connecting',
                         goal=goal, have=None, initial=None, node=None, mapName='Waiting for map',
                         xp=None, initialXp=None, hp=None, maxHp=None, weight=None, capacity=None, reconnects=0,
                         session=0, spectatorPort=None, ready=False, finished=False, note='',
                         redemptionEnabled=bool(profile and profile['id'] in ('rare-shell','ancient-pearl') and profile.get('turnIn',{}).get('enabled')),
                         redemptionLabel=(profile or {}).get('turnIn',{}).get('buttonLabel','Redeem shells'),
                         redemptionBatch=(profile or {}).get('turnIn',{}).get('amount',10),
                         ancientCoins=None,redeemedCoins=0,redeemedPearls=0,redemptionPending=False,
                         collectedCount=0 if profile and profile.get('collectionMode') in ('ground','hand') else None,
                         redemptionState='idle',redeemedShells=0,redeemedBatches=0,redemptionEons=0,resourceName=profile['name'] if profile else 'Grimite Ore')
        self.finished_at = None
        self.activity('connecting')

    def telemetry_coalesced(self,count):
        with self.lock:
            self.data.update(telemetryCoalesced=count,note=f'Coalesced {count} stale telemetry samples; newest vitals retained.')

    def activity(self, activity, **changes):
        with self.lock:
            self.timing.switch(activity)
            self.data.update(activity=activity, **changes)
            self.publish_compact()

    def request_redemption(self):
        with self.lock:
            if not self.data['redemptionEnabled'] or self.data['finished']  or not self.data['redemptionPending'] and (self.data['have'] or 0)<self.data['redemptionBatch']:
                return False
            if not self.exchange.request():return False
            self.data.update(redemptionState='requested',note='Redemption requested; finishing the current action.')
            return True

    def pending_redemption(self, pending):
        with self.lock:self.data['redemptionPending']=pending

    def redemption(self, state, note):
        with self.lock:
            self.data.update(redemptionState=state,note=note)

    def collected(self, amount):
        with self.lock:
            if self.data['collectedCount'] is not None:self.data['collectedCount']+=amount

    def redeemed_pearls(self):
        with self.lock:
            self.data['redeemedPearls']+=10
            self.data['redeemedCoins']+=1
            self.data['redeemedBatches']+=1

    def redeemed(self):
        with self.lock:
            self.data['redeemedShells']+=10
            self.data['redeemedBatches']+=1
            self.data['redemptionEons']+=400

    def node_respawns(self,rows):
        with self.lock:self.data['nodeRespawns']=rows

    def observe_vitals(self, player, experience=None):
        with self.lock:
            self.data.update(hp=player.get('Hp'),maxHp=player.get('MaxHp'))
            xp=(experience or {}).get('Total')
            if isinstance(xp,int):
                if self.data['initialXp'] is None:
                    self.data['initialXp']=xp
                self.data['xp']=xp

    def observe(self, state, have=None):
        with self.lock:
            limit=state.get('quest-limit') or {}
            quest=(self.profile or {}).get('turnIn',{}).get('questId')
            if limit and limit.get('QuestId') in (None,quest):
                self.data['questQuotaStatus']=limit.get('message') or ('Server limit reported: '+str(limit.get('kind','unknown')))
            player = state.get('player') or {}
            bag = state.get('inventory') or {}
            totals=inventory_counts(state)
            if self.profile and 'inventory' in state:
                if have is None and totals is not None:have=totals.get(self.profile['itemId'],0)
                if have is None:self.data['have']=None
                if self.profile['id']=='ancient-pearl':
                    self.data['ancientCoins']=totals.get(828,0) if totals is not None else None
            self.data.update(hp=player.get('Hp'), maxHp=player.get('MaxHp'),
                             weight=bag.get('Weight'), capacity=bag.get('Capacity'),
                             ready=bool(state.get('ready')), mapName=(self.profile['mapName'] if self.profile and state.get('map')==self.profile['mapId'] else 'Underworld Mine' if not self.profile and state.get('map')==368 else 'Map %s' % state.get('map')))
            xp = (state.get('experience') or {}).get('Total')
            if isinstance(xp, int) and state.get('ready'):
                if self.data['initialXp'] is None:
                    self.data['initialXp'] = xp
                self.data['xp'] = xp
            if have is not None:
                if self.data['initial'] is None:
                    self.data['initial'] = have
                self.data['have'] = have
            self.publish_compact()

    def publish_compact(self):
        compact=getattr(self,'compact_status',None)
        if compact is not None:
            compact.update(status=self.data['activity'],hp=self.data['hp'],maxHp=self.data['maxHp'],
                progress=dict(have=self.data['have'],goal=self.data['goal'],redeemedShells=self.data['redeemedShells']),
                blocker=self.data['note'] if self.data['activity'] in ('waiting','retreating') else None)

    def snapshot(self):
        with self.lock:
            result = dict(self.data)
            with self.exchange.lock:result['redemptionState']=self.exchange.state
            turn_in=(self.profile or {}).get('turnIn',{})
            quest=turn_in.get('questId')
            result['questUses24h'],result['dailyQuestUses24h']=self.exchange.quota(quest)
            result['questDailyLimit']=turn_in.get('referenceDailyLimit')
            result['quotaBasis']='Tracked, confirmed hand-ins in the last 24 hours. Earlier untracked hand-ins, server-day total/reset and other-client completions are unknown.'
            seconds = max(0, (self.finished_at if self.finished_at is not None else self.clock()) - self.started)
            result['seconds'] = seconds
            result['xpGained'] = None if result['xp'] is None else result['xp'] - result['initialXp']
            result['mined'] = None if result['have'] is None else result['have'] - result['initial'] + result['redeemedShells']
            if result['collectedCount'] is not None:result['mined']=result['collectedCount']
            result['orePerHour'] = result['mined'] * 3600 / seconds if seconds and result['mined'] is not None else None
            result['activitySeconds'] = self.timing.snapshot()
            measured = sum(result['activitySeconds'].values())
            result['activityPercent'] = {key: value * 100 / measured if measured else 0
                                         for key, value in result['activitySeconds'].items()}
            return result

    def finish(self, reason):
        with self.lock:
            self.timing.stop()
            self.finished_at = self.clock()
            note = {'time-limit': 'Time limit reached.', 'user': 'Stopped by user.',
                    'goal': 'Resource goal reached.', 'bag-full': 'Bag is full; collection stopped.'}.get(reason, reason)
            self.data.update(finished=True, status='Stopped', fsmState='stopped',
                             stopReason=reason, note=note, ready=False)


PAGE = dashboard_page(Path(__file__).with_suffix('.html').read_text().replace('STYLE', STYLE))

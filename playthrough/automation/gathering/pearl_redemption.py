"""On-demand Ancient Exchange; persist each give before sending, never replay it."""
import uuid
from playthrough.automation.gathering.quest_exchange import QuestExchange
from playthrough.automation.gathering.mining_policy import count, counts
from playthrough.automation.routing import router


MAX_EXCHANGES_PER_REDEEM = 2  # Existing bounded click; each allowance is checked with the server.


class PearlRedemption(QuestExchange):
    map_id=392
    checkpoint_file='ancient-pearl-redemption.json'
    checkpoint_stages=('pending','deferred')
    report_pending=True

    def limit(self, state, revision):
        limit = state.get('quest-limit') or {}
        return limit.get('QuestId') in (None, 3208) and bool(limit) and limit.get('revision') != revision

    def person(self):
        people = self.job.host.request(dict(op='observe', section='landmarks')).get('changes')
        found = [p for p in people or [] if p.get('name') == 'Ancient Collector' and not p.get('dead')]
        if not found:
            # Server NPC visibility is local. Reach the reference vicinity,
            # then require the NPC's fresh identity before sending dialogue.
            result=self.command('walk',x=58,y=39,groundCollection=True,threatRadius=8)
            if result.get('status')!='arrived':
                raise router.RouteError('Could not safely reach the Ancient Collector vicinity.')
            people=self.job.host.request(dict(op='observe',section='landmarks')).get('changes')
            found=[p for p in people or [] if p.get('name')=='Ancient Collector' and not p.get('dead')]
        if len(found) != 1:
            raise router.RouteError('A unique observed Ancient Collector is required.')
        return found[0]

    def approach(self, person):
        s = self.state(); p = s['player']
        if abs(p['X']-person['X'])+abs(p['Y']-person['Y']) <= 1:return
        points = [(person['X']+dx, person['Y']+dy) for dx,dy in ((0,1),(-1,0),(0,-1),(1,0))]
        points.sort(key=lambda q:abs(p['X']-q[0])+abs(p['Y']-q[1]))
        for x,y in points:
            if x<0 or y<0:continue
            result = self.command('walk', x=x, y=y, groundCollection=True, threatRadius=8)
            if result.get('status') == 'arrived':return
            s = self.state()
            if result.get('status') not in ('blocked','rejected') or (s.get('pending') or {}).get('MovePending'):
                raise router.RouteError('Collector approach unsettled; no hand-in sent.')
        raise router.RouteError('No safe reachable adjacent Collector tile; collecting continues.')

    def offer(self, person):
        revision = (self.state().get('quest-limit') or {}).get('revision')
        opened = self.open_conversation(person)
        if opened.get('status') != 'received':
            if self.limit(self.state(), revision):return None
            detail = opened.get('detail') or opened.get('reason') or opened.get('status')
            raise router.RouteError(f'Ancient Collector dialogue was not received ({detail}).')
        for _ in range(8):
            self.checkpoint()
            if self.limit(self.state(), revision):return None
            d = self.dialogue()
            if not d:raise router.RouteError('Ancient Exchange dialogue is unavailable.')
            if d.get('QuestId') != 3208:
                if len([t for t in d.get('Titles', []) if t.get('Id') == 3208]) != 1:
                    raise router.RouteError('Ancient Exchange is not offered.')
                if self.command('quest-select', key=d['key'], target=3208).get('status') != 'received':
                    raise router.RouteError('Ancient Exchange selection was not confirmed.')
                continue
            choices = d.get('Choices') or []
            give = [c for c in choices if c.get('Text', '').strip().rstrip('.').casefold() == 'give 10 ancient pearls']
            if len(give) == 1:return d, give[0]['Id']
            accept = [c for c in choices if c.get('Text', '').strip().rstrip('.') == "I'll work on it"]
            if len(accept) != 1:
                raise router.RouteError('Expected pearl hand-in/acceptance choice absent; no items submitted.')
            if self.command('reply', key=d['key'], target=accept[0]['Id']).get('status') != 'sent':
                raise router.RouteError('Quest acceptance is uncertain; no pearl hand-in sent.')
            fresh = self.wait_dialogue_change(d['key'])
            if fresh is None:
                if self.open_conversation(person).get('status') != 'received':
                    if self.limit(self.state(), revision):return None
                    raise router.RouteError('Could not reopen Ancient Exchange.')
        raise router.RouteError('Ancient Exchange did not reach its hand-in choice.')

    def reopen_pending(self):
        """Recover the reward dialogue after reconnect; never select a give."""
        if self.dialogue():return
        person=self.person()
        self.approach(person)
        if self.open_conversation(person['Id']).get('status')!='received':return
        d=self.dialogue()
        if d and d.get('QuestId')!=3208 and len([t for t in d.get('Titles',[]) if t.get('Id')==3208])==1:
            self.command('quest-select',key=d['key'],target=3208)

    def verify(self):
        pending = self.record['pending']
        until = self.job.clock() + 12
        while True:
            s = self.state()
            stock = counts(s)
            if stock.get(676,0) == pending['pearls'] - 10 and not pending.get('deductionConfirmed'):
                pending['deductionConfirmed'] = True
                self.save()
            baseline=pending.get('rewardBaseline') or pending
            if (pending.get('deductionConfirmed') and stock.get(828,0) == baseline['coins'] + 1
                    and stock.get(1,0) == baseline['eons']
                    and (s.get('experience') or {}).get('Total', -1) >= baseline['xp'] + 2000):
                # Persist confirmation before exposing it to another request/reconnect.
                self.job.exchange.confirmed(pending['id'],3208,self.job.profile)
                self.record = None
                self.save()
                self.job.dashboard.redeemed_pearls()
                self.job.report(status='pearls-redeemed', pearls=10, coins=1)
                return True
            if pending.get('deductionConfirmed') and not pending.get('rewardAckDispatched'):
                d = self.dialogue()
                observation=dict(pearls=stock.get(676,0),coins=stock.get(828,0),eons=stock.get(1,0),
                    xp=(s.get('experience') or {}).get('Total'),
                    dialogue={k:v for k,v in d.items() if k!='key'} if d else None)
                if pending.get('lastObservation')!=observation:
                    pending['lastObservation']=observation
                    self.save()
                text = ' '.join(d.get('Pages',[])).casefold() if d else ''
                if d and d.get('QuestId') == 3208 and not d.get('Choices') and ('ancient coin' in text or text.strip()==
                        'thank you for bringing the ancient pearls, your efforts are truly appreciated. please accept this humble random reward.'):
                    if not self.acknowledge_reward(pending,d,dict(coins=stock.get(828,0),eons=stock.get(1,0),
                            xp=(s.get('experience') or {}).get('Total'))):
                        raise router.RouteError('Reward acknowledgment unconfirmed; saved without replay.')
            if self.job.clock() >= until:return False
            # Never acknowledge an unknown post-give page or submit again.
            self.job.sleep(.15)

    def run(self, resume=False, *, max_exchanges=MAX_EXCHANGES_PER_REDEEM):
        if type(max_exchanges) is not int or not 1 <= max_exchanges <= MAX_EXCHANGES_PER_REDEEM:
            raise ValueError('Request one or two pearl exchanges.')
        self.last_error=None
        j = self.job
        self.progress('active', 'Exchanging pearls at Ancient Collector.')
        try:
            s = self.state()
            level = (s.get('levelProgress') or {}).get('Level')
            if type(level) is not int or level < 32:
                raise router.RouteError('Ancient Exchange requires confirmed level 32 or higher.')
            if s.get('player', {}).get('Sitting'):
                if j.host.request(dict(op='stand', mapId=s['map'])).get('status') != 'confirmed':
                    raise router.RouteError('Could not stand before pearl redemption.')
            if s.get('map') != 392:
                self.travel_to_collector(s['map'])
            # A saved give can only be observed; it is never sent a second time.
            if self.record:
                self.reopen_pending()
                if not self.verify():
                    self.progress('idle', 'Previous pearl hand-in awaits confirmation; collection continues. Redeem checks it without resubmitting.')
                    return 'pending'
            if resume:
                self.command('close')
                self.progress('idle', 'Pearl transaction reconciled; collecting again.')
                return 'reconciled'
            person = self.person()
            self.approach(person)
            # Reference cap is two/day. A click attempts at most two, with fresh
            # server allowance checks; this is not a locally invented reset clock.
            for _ in range(max_exchanges):
                s = self.state()
                if count(s, 676) < 10:break
                offered = self.offer(person['Id'])
                if offered is None:
                    self.progress('idle', 'Server quest allowance reached; pearl collection continues. Try Redeem after reset.')
                    self.command('close')
                    return 'daily-limit'
                d, choice = offered
                s = self.state()
                xp = (s.get('experience') or {}).get('Total')
                if type(xp) is not int:raise router.RouteError('Confirmed EXP required before pearl hand-in.')
                if count(s, 676) < 10:raise router.RouteError('Pearl stock changed before hand-in; no submission sent.')
                self.record = dict(version=1, stage='pending', pending=dict(id=uuid.uuid4().hex,
                    pearls=count(s, 676), coins=count(s, 828), eons=count(s, 1), xp=xp))
                self.save()
                self.command('reply', key=d['key'], target=choice)
                if not self.verify():
                    self.progress('idle', 'Pearl hand-in unconfirmed; collecting continues. Saved give will not be replayed.')
                    return 'pending'
            self.command('close')
            self.progress('idle', 'Pearl exchange finished; collecting again.')
            return 'complete'
        except router.RequestCancelled:
            raise
        except router.RouteError as error:
            self.last_error=str(error)
            j.report(status='pearl-redemption-waiting', note=str(error))
            self.progress('idle', str(error) + ' Collection continues; Redeem retries safely.')
            return 'waiting'

    def travel_to_collector(self, source):
        self.checkpoint()
        self.job.host.travel_to(source, 392)
        if self.state().get('map') != 392:
            raise router.RouteError('Ancient Collector travel did not reach Atlantis Big Ocean.')

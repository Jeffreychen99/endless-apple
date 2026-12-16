"""Verified Rare Shell dialogue and travel; durable write-ahead hand-in ledger."""
from playthrough.automation.gathering.runtime import runtime_for
from playthrough.automation.gathering.quest_exchange import QuestExchange
import uuid
from playthrough.automation.routing import router
from playthrough.automation.gathering.mining_policy import count, counts


class UnconfirmedShellReward(router.RouteError):
    """Quarantine the saved hand-in while independent gathering continues."""


class ShellRedemption(QuestExchange):
    report_pending=True
    map_id=391
    action_event="shell-redemption-action"
    checkpoint_file='rare-shell-redemption.json'
    checkpoint_stages=('outbound','redeeming','returning','deferred')

    def __init__(self, job):
        super().__init__(job)
        self.seen=runtime_for(job.args).redemption_seen

    def offer(self):
        state=self.state()
        people=[n for n in state.get('nearby',{}).get('npcs',[]) if n.get('name')=='Shelldon' and not n.get('dead')]
        if len(people)!=1:raise router.RouteError('A unique nearby Shelldon is required; no hand-in sent.')
        if self.open_conversation(people[0]['Id']).get('status')!='received':
            raise router.RouteError('Shelldon dialogue was not received.')
        # Accept/reaccept the verified repeatable quest and finish acknowledgment
        # pages, always using the fresh server-offered key and choice identity.
        for _ in range(8):
            self.checkpoint();d=self.dialogue()
            if not d or d.get('QuestId')!=235:raise router.RouteError('Unexpected Shelldon quest; no hand-in sent.')
            choices=d.get('Choices') or []
            give=[c for c in choices if c.get('Text','').strip()=='Give 10 rare shells']
            if len(give)==1:return d,give[0]['Id']
            accept=[c for c in choices if c.get('Text','').strip() in ('I will find them','I will find them.','Working on it.','Working on it')]
            if choices and len(accept)!=1:raise router.RouteError('Shelldon no longer offers the verified shell choices.')
            result=self.command('reply',key=d['key'],target=accept[0]['Id'] if accept else None)
            if result.get('status')!='sent':raise router.RouteError('Quest acknowledgment was not sent; reconcile before retrying.')
            fresh=self.wait_dialogue_change(d['key'])
            if fresh is None:
                if self.open_conversation(people[0]['Id']).get('status')!='received':
                    raise router.RouteError('Shelldon could not reopen the repeatable quest.')
        raise router.RouteError('Shelldon dialogue exceeded the verified flow; no infinite reply loop.')

    def verify(self):
        pending=self.record['pending'];until=self.job.clock()+12
        initial_limit=(self.state().get('quest-limit') or {}).get('revision')
        acknowledged=bool(pending.get('rewardAckDispatched'))
        while True:
            state=self.state();stock=counts(state);xp=(state.get('experience') or {}).get('Total')
            deducted=pending.get('deductionConfirmed',False) or stock.get(865,0)==pending['shells']-10
            baseline=pending.get('rewardBaseline') or pending
            if (deducted and stock.get(1,0)==baseline['eons']+400
                    and isinstance(xp,int) and xp>=baseline['xp']+5400):
                if pending['id'] not in self.seen:
                    self.job.exchange.confirmed(pending['id'],235,self.job.profile)
                    self.job.dashboard.redeemed();self.seen.add(pending['id'])
                    self.job.report(status='shell-redeemed',shells=10,eons=400,experience=5400,remaining=stock.get(865,0))
                self.record['pending']=None;self.save();return True
            if not acknowledged and deducted and isinstance(xp,int):
                d=self.dialogue()
                if d is None:
                    people=[n for n in state.get('nearby',{}).get('npcs',[]) if n.get('name')=='Shelldon' and not n.get('dead')]
                    if len(people)!=1:raise router.RouteError('Cannot reconcile Shelldon reward without its observed NPC.')
                    self.open_conversation(people[0]['Id']);d=self.dialogue()
                if d and d.get('QuestId')==235 and not d.get('Choices') and any('Thanks a lot for the shells.' in page for page in d.get('Pages',[])):
                    # The fresh reward page proves this is an outstanding reward.
                    # Travel and collection may have changed the old baseline.
                    pending['deductionConfirmed']=True
                    if not self.acknowledge_reward(pending,d,dict(eons=stock.get(1,0),xp=xp)):
                        raise UnconfirmedShellReward('Reward acknowledgment remains unconfirmed; no replay.')
                    acknowledged=True
                    self.wait_dialogue_change(d['key'])
                    continue
            limit=state.get('quest-limit')
            if acknowledged and limit and limit.get('revision')!=initial_limit and (limit.get('QuestId') in (None,235)):
                if deducted:pending['deductionConfirmed']=True
                pending.pop('rewardAckDispatched',None)
                pending.pop('rewardBaseline',None)
                self.record['limit']=limit;self.save()
                self.job.report(status='shell-redemption-deferred',limit=limit,remaining=stock.get(865,0))
                return False
            if self.job.clock()>=until:
                raise UnconfirmedShellReward('Shell hand-in remains unconfirmed; saved for reconciliation and will not be replayed.')
            self.job.sleep(.15)

    def verify_or_defer(self):
        try:
            confirmed=self.verify()
        except UnconfirmedShellReward as error:
            self.record['reconciliationRequired']=str(error)
            self.save()
            return False
        self.record.pop('reconciliationRequired',None)
        self.save()
        return confirmed

    def more_batches(self):
        state=self.state();stock=counts(state)
        return stock.get(865,0)>=10

    def run(self, resume=False):
        j=self.job
        self.progress('active','Returning to Shelldon to redeem complete batches.')
        j.dashboard.activity('redeeming',status='Redeeming shells')
        try:
            if self.record is None:
                if not self.more_batches():
                    self.progress('idle','Fewer than10shells; continuing collection.');return
                self.record=dict(version=1,stage='outbound',pending=None);self.save()
            if self.record['stage']=='deferred':
                # Startup resumes collection; only an explicit button request
                # tries the outstanding reward again, never another shell give.
                self.record['stage']='returning' if resume else 'redeeming'
                if not resume:self.record.pop('limit',None)
                self.save()
            state=self.state()
            if state.get('player',{}).get('Sitting'):
                if j.host.request(dict(op='stand',mapId=state['map'])).get('status')!='confirmed':
                    raise router.RouteError('Could not stand before redemption travel.')
            if self.record['stage']!='returning':
                state=self.state()
                if state['map']!=391:j.host.travel_to(state['map'],391)
                self.record['stage']='redeeming';self.save()
                deferred=bool(self.record['pending']) and not self.verify_or_defer()
                while not resume and not deferred and self.more_batches():
                    d,choice=self.offer();state=self.state()
                    xp=(state.get('experience') or {}).get('Total')
                    if not isinstance(xp,int):raise router.RouteError('Confirmed EXP baseline required before shell hand-in.')
                    self.record['pending']=dict(id=uuid.uuid4().hex,shells=count(state,865),eons=count(state,1),xp=xp)
                    self.save() # Before dispatch, including timeout/disconnect paths.
                    self.command('reply',key=d['key'],target=choice)
                    if not self.verify_or_defer():break
                    # Complete the fresh reward acknowledgment before reopening.
                    d=self.dialogue()
                    if d and d.get('QuestId')==235 and not d.get('Choices'):
                        self.command('reply',key=d['key'],target=None)
                        self.wait_dialogue_change(d['key'])
                    self.progress('active','Redeeming remaining complete batches at Shelldon.')
                self.command('close')
                self.record['stage']='returning';self.save()
            state=self.state()
            if state['map']!=j.map_id:j.host.travel_to(state['map'],j.map_id)
            if self.state()['map']!=j.map_id:raise router.RouteError('Redemption return did not reach the ocean.')
            if self.record.get('pending'):
                self.record['stage']='deferred';self.save()
                if self.record.get('reconciliationRequired'):
                    self.progress('idle','Saved shell reward needs reconciliation. Redeem retries the reward check; gathering continues without replaying the hand-in.')
                else:
                    self.progress('idle','Server quest limit reached. Collecting continues; Redeem shells after reset to claim the pending reward first.')
                return
            self.record=None;self.save()
            self.progress('idle','Shell redemption complete; collecting again.')
            j.report(status='shell-redemption-complete')
        except Exception:
            self.progress('blocked','Redemption interrupted; checkpoint retained for reconciliation.')
            raise

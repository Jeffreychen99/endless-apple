"""Tool-free resource nodes using the collector's ownership, recovery and dashboard."""
import math
from playthrough.automation.gathering.runner import GatherJob
from playthrough.automation.gathering.collection_attempts import CollectionAttempts
from playthrough.automation.gathering.mining_policy import count, entry_hp
from playthrough.automation.gathering.activities import GatherState, BaitManeuver
from playthrough.automation.gathering import mining_lure
from playthrough.automation.routing import router


def available_approaches(profile, bundle):
    """Only configured, currently available nodes with safe reachable approaches."""
    configured={n['id']:(n['x'],n['y'],n['type']) for n in profile['nodes']}
    ready={r['Id'] for r in bundle.get('resources',[])
           if configured.get(r['Id'])==(r['X'],r['Y'],r['Type'])
           and not r.get('depleted')
           and (r.get('amount') is None or type(r.get('amount')) is int and
                (r['amount']>0 or r['amount']==0 and r.get('depleted') is False))}
    return sorted((a for a in bundle.get('approaches',[]) if a['node'] in ready and a.get('valid')
                   and (a.get('budgetedHand') or a.get('guardianDistance') is None or a['guardianDistance']>profile['threatRadius'])),
                  key=lambda a:(not any(r['Id']==a['node'] and (r.get('amount') or 0)>0 for r in bundle.get('resources',[])),
                                (a.get('steps') or 0)+(a.get('routeRisk') or 0)+50*a.get('exposure',0)))


class HandResourceJob(CollectionAttempts,GatherJob):
    def __init__(self,*args,**kwargs):
        super().__init__(*args,**kwargs)
        self.init_collection_attempts()
        self.blocked_approaches={}
        from playthrough.automation.gathering.clearing import NodeClearing
        self.clearing=NodeClearing(self)
        from playthrough.automation.gathering.pearl_redemption import PearlRedemption
        self.redemption = PearlRedemption(self) if self.profile['id']=='ancient-pearl' and self.profile.get('turnIn',{}).get('enabled') else None

    def observation_fields(self,section):
        if section!='mining-check':return {}
        fields=dict(threatRadius=self.profile['threatRadius'])
        if self.profile.get('clearing'):fields['isolatedFight']=True
        if self.snapshot and self.snapshot.get('player'):
            fields.update(handCollection=True,gatherReserveHp=max(math.ceil(self.snapshot['player']['MaxHp']*.25),self.largest_hit))
        return fields

    def respawn_approaches(self):
        approaches=[a for a in super().respawn_approaches() if a['node'] not in self.quarantined
                    and (a['node'],a['x'],a['y']) not in self.blocked_approaches]
        state=(self.planning_snapshot or {}).get('state')
        return self.clearing.safe_approaches(state,approaches) if state else approaches

    def position_step(self,state):
        self.stand(state)
        target=self.work
        result=self.request('walk',x=target.x,y=target.y,groundCollection=True,threatRadius=self.profile['threatRadius'])
        if result.get('status')!='arrived':
            self.blocked_approaches[(target.node,target.x,target.y)]=self.clock()+60
        self.transition(GatherState.CHECK)

    def location_changed(self):
        self.blocked_approaches.clear()
        self.quarantined={r['node'] for r in self.uncertain if r.get('map')==self.map_id}

    def prepare(self):
        # Base startup/return routing remains the authority for map access.
        self.resume_redemption = bool(self.redemption and self.redemption.record)

    def choose(self):
        self.transition(GatherState.CHECK)
        if self.redemption and (getattr(self,'resume_redemption',False) or self.exchange.requested()):
            resume = getattr(self,'resume_redemption',False)
            self.resume_redemption = False
            self.redemption.run(resume=resume)
            # Redemption may leave the collection map. Reuse the normal return
            # work item, including its recovery/retry policy, before gathering.
            if self.scene().get('map') != self.map_id:
                self.schedule('return')
            return
        state=self.observe(planning=True);p=state['player'];have=count(state,self.profile['itemId'])
        self.reconcile_collection_session(state)
        self.start_collection_window()
        if self.check_progress(state):return 'goal'
        if (state.get('pending') or {}).get('harvestPending'):
            self.sleep(.25)
            return # Observe the existing action; never overlap/replay it.
        required=math.ceil(self.profile['minimumHpFraction']*p['MaxHp'])
        if p['Hp']<required:
            # A gather's collection threshold is not its fighter's admission
            # threshold. Clear an approved blocker with the measured farmer
            # budget when no safe harvest is available, rather than repeatedly
            # trying to sit beside a creature that follows the player.
            if (not self.clearing.safe_approaches(state,available_approaches(self.profile,self.planning_snapshot))
                and self.clearing.schedule(state)):return
            self.rest(required,note='Healing before hand collection.');return
        if state['inventory']['Weight']+self.profile['yieldWeight']>state['inventory']['Capacity']:
            self.rest(required,waiting=True,status='Bag full');return
        self.refresh_availability(state)
        self.blocked_approaches={k:v for k,v in self.blocked_approaches.items() if v>self.clock()}
        approaches=[a for a in available_approaches(self.profile,self.planning_snapshot) if a['node'] not in self.quarantined
                    and (a['node'],a['x'],a['y']) not in self.blocked_approaches]
        approaches=self.clearing.safe_approaches(state,approaches)
        if not approaches:
            if self.clearing.schedule(state):return
            if self.schedule_lure():return
            if self.position_for_respawn(state):return
            note='Waiting for configured nodes to refill or safe approaches to open.'
            if self.quarantined:note+=' Unconfirmed attempts excluded: '+str(len(self.quarantined))+'.'
            if self.areas.consider(state,note):return
            self.rest(required,waiting=True,note=note);return
        a=approaches[0]
        self.schedule('hand',node=a['node'],x=a['x'],y=a['y'],direction=a['direction'])

    def schedule_lure(self):
        if not self.profile['baiting']:return False
        ready={r['Id'] for r in self.planning_snapshot.get('resources',[]) if not r.get('depleted')
               and (r.get('amount') is None or r.get('amount',0)>0 or r.get('depleted') is False)}
        candidates=[a for a in self.planning_snapshot.get('approaches',[]) if a['node'] in ready
                    and a['node'] not in self.quarantined and not a.get('occupied')
                    and a.get('guardianAttackSteps') is not None]
        candidates.sort(key=lambda a:(not (self.focus and self.focus['node']==a['node']),a.get('guardianAttackSteps',0)))
        for a in candidates:
            focus=self.focus if self.focus and self.focus['node']==a['node'] else {}
            work=BaitManeuver(node=a['node'],x=a['x'],y=a['y'],direction=a['direction'],
                              guardian=focus.get('guardian'),guardian_definition=focus.get('guardian_definition'))
            info=mining_lure.observe_lure(self,work)
            if not info.get('available') or not info.get('point'):continue
            self.focus=dict(node=a['node'],began=self.clock(),mode='bait',guardian=work.guardian,
                            guardian_definition=work.guardian_definition)
            self.schedule('lure',node=a['node'],x=a['x'],y=a['y'],direction=a['direction'],
                          guardian=work.guardian,guardian_definition=work.guardian_definition,began=self.clock())
            self.dashboard.activity('baiting',status='Drawing guardians away',note='Reusing the mining lure before hand collection.')
            return True
        return False

    def defer_approach(self):
        w=self.work
        if w and w.kind=='hand':
            # Match the farmer's refused-path cooldown; recheck moving threats
            # without replaying the same approach every control tick.
            self.blocked_approaches[(w.node,w.x,w.y)]=self.clock()+60

    def work_step(self):
        if self.work.kind=='clear':return self.clearing.step()
        if self.work.kind=='lure':
            state=self.observe(planning=True)
            self.refresh_availability(state)
            if any(a['node'] not in self.quarantined for a in available_approaches(self.profile,self.planning_snapshot)):
                self.focus=None;self.transition(GatherState.CHECK);return
        if self.work['kind']!='hand':return super().work_step()
        try:return self.hand_step()
        except router.SafetyRetreat:
            self.defer_approach()
            raise

    def hand_step(self):
        w=self.work;state=self.observe();p=state['player']
        if p['Hp']<math.ceil(.95*p['MaxHp']):self.transition(GatherState.CHECK);return
        if p['Sitting']:
            self.stand(state);return
        guarded=dict(handCollection=True,gatherReserveHp=max(math.ceil(p['MaxHp']*.25),self.largest_hit),
                     combatReserveHp=max(math.ceil(p['MaxHp']*.25),self.largest_hit),
                     minFightHp=entry_hp(p,self.largest_hit))
        if (p['X'],p['Y'])!=(w.x,w.y):
            result=self.request('walk',x=w.x,y=w.y,**guarded)
            if result.get('status')!='arrived':
                if result.get('status') in ('blocked','rejected','stopped'):
                    self.defer_approach()
                    self.transition(GatherState.CHECK);return
                self.transition(GatherState.CHECK)
                return # No collection dispatched; reconcile the move afresh.
            self.sleep(.35) # Let the final ordinary walking tick settle before interacting.
        # The official hand-node click sends only the collection request; the
        # server supplies facing. An explicit turn is unnecessary and can
        # overlap/cancel the shared harvest intent.
        # Fresh coherent planning after arrival also catches another
        # player consuming the resource during travel. Never use an old amount.
        settled=self.observe(planning=True);p=settled['player']
        if (p['X'],p['Y'])!=(w.x,w.y) or (settled.get('pending') or {}).get('MovePending'):
            self.transition(GatherState.CHECK)
            return
        safe=self.clearing.safe_approaches(settled,available_approaches(self.profile,self.planning_snapshot))
        if not any(a['node']==w.node and (a['x'],a['y'])==(w.x,w.y) for a in safe):
            self.transition(GatherState.CHECK);return
        before=count(settled,self.profile['itemId'])
        record=self.begin_collection_attempt(w.node,before)
        self.dashboard.activity('mining',status='Collecting '+self.profile['name'],node=w.node)
        result=self.request('collect',target=w.node,**guarded)
        changes=result.get('changes') or {}
        # A confirmed native result includes the changed inventory. Reconcile
        # that receipt before an immediate post-harvest escape can interrupt a
        # separate observation and leave a successful collection quarantined.
        observed=(dict(settled,**changes) if result.get('status')=='confirmed' and 'inventory' in changes
                  else self.observe())
        after=count(observed,self.profile['itemId'])
        self.report(status='collection-outcome',node=w.node,before=before,after=after,
                    requestBefore=settled.get('collection',{}).get('requestRevision'),
                    requestAfter=observed.get('collection',{}).get('requestRevision'),outcome=result.get('status'))
        if result.get('status')=='confirmed' and after==before+1:
            self.resolve_collection_attempt(record)
            self.areas.working()
            self.record_collection(1)
            self.last_progress=self.runtime.last_progress=self.clock()
            self.report(status='collected',have=after,gained=after-self.initial)
        elif result.get('status')=='rejected' and after==before:
            self.resolve_collection_attempt(record)
        else:
            self.report(status='collection-quarantined',node=w.node,note='Outcome unconfirmed; this node will not be replayed. Other nodes remain eligible.')
        self.transition(GatherState.CHECK)

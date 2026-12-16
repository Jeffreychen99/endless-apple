"""Tool gathering decisions; shared GatherJob owns execution and recovery."""
import math
from playthrough.automation.gathering.runner import GatherJob
from playthrough.automation.gathering.collection_attempts import CollectionAttempts
from playthrough.automation.gathering.outcomes import InventoryRefreshRequired, RequiredToolUnavailable
from playthrough.automation.gathering.mining_policy import count, entry_hp, MIN_GUARDIAN_ATTACK_STEPS
from playthrough.automation.gathering.mining_planner import plan_mining
from playthrough.automation.gathering.activities import GatherState, BaitManeuver
from playthrough.automation.gathering import mining_lure
from playthrough.automation.routing import router


class ToolResourceJob(CollectionAttempts,GatherJob):
    def __init__(self,*args,**kwargs):
        super().__init__(*args,**kwargs)
        self.init_collection_attempts()

    def require_tool(self,state):
        # Check settled ownership before destination selection/travel, and again
        # before work. Banked ownership is not carried/equipped ownership.
        count(state,self.profile['toolItemId'])  # Reject an unverified bag first.
        if any(item['id']==self.profile['toolItemId'] for item in state['equipment']):
            return None
        tools=[item for item in state['inventory']['items']
               if item['id']==self.profile['toolItemId'] and item.get('Amount',0)>0]
        if len(tools)!=1:
            raise RequiredToolUnavailable(
                self.profile['toolName']+' is missing from your bag and equipment. '
                'Retrieve the tool from storage to resume gathering; healing will not resolve this.')
        return tools[0]

    def prepare(self):
        self.require_tool(self.scene())

    def location_changed(self):
        self.quarantined={r['node'] for r in self.uncertain if r.get('map')==self.map_id}

    def respawn_approaches(self):
        return [a for a in super().respawn_approaches()
                if a['node'] not in self.quarantined
                and (a.get('guardianAttackSteps') is None or a['guardianAttackSteps']>=6)]

    def position_step(self,state):
        self.stand(state)
        self.request('walk',x=self.work.x,y=self.work.y,miningLure=True,
                     minFightHp=entry_hp(state['player'],self.largest_hit),
                     combatReserveHp=math.ceil(.25*state['player']['MaxHp']))
        self.transition(GatherState.CHECK)

    def choose(self):
        self.transition(GatherState.CHECK)
        state = self.observe(planning=True)
        player, now = state['player'], self.clock()
        have=count(state,self.profile['itemId'])
        self.reconcile_collection_session(state)
        self.refresh_availability(state)
        if self.check_progress(state):return 'goal'
        if (state.get('pending') or {}).get('harvestPending'):
            raise InventoryRefreshRequired('Refresh inventory after an unsettled harvest.')
        tool=self.require_tool(state)
        if tool is not None:
            self.schedule('equip', key=tool['key'])
            return
        if state['inventory']['Weight']+self.profile['yieldWeight'] > state['inventory']['Capacity']:
            self.close_cycle(state)
            self.report(status='bank-required', have=have, gained=have-self.initial)
            self.rest(entry_hp(player,self.largest_hit) or player['MaxHp'],waiting=True,status='Waiting for inventory space',note='Bag full; waiting for inventory space. Mining resumes when space is available.')
            return
        uncertain=self.runtime.uncertain_harvest
        if uncertain is not None:
            if have>uncertain or self.inherited_uncertain_harvest is not None:
                self.report(status='harvest-reconciled', before=uncertain, have=have,
                            gained=max(0, have-uncertain))
                self.runtime.uncertain_harvest=None
                self.inherited_uncertain_harvest=None
            else:
                raise InventoryRefreshRequired('Refresh the session to reconcile the uncertain harvest.')
        if self.areas.blocked and self.areas.consider(state,'Repeatedly blocked collection; checking another configured area.'):return
        self.sync_rest_memory()
        resources = self.planning_snapshot['resources']
        if not isinstance(resources, list):
            raise router.RouteError('No resource snapshot.')
        # Exclude intentional availability waits from the active-work budget.
        if self.progress_pause_started is not None:
            self.last_progress += now-self.progress_pause_started
            self.runtime.last_progress = self.last_progress
            self.progress_pause_started = None
        safety = self.planning_snapshot['safety'] or {}
        self.largest_hit = max(self.largest_hit, safety.get('largestHit', 0))
        contacts = safety.get('guardianContacts')
        if contacts and contacts != self.last_guardian_contacts:
            self.last_guardian_contacts = contacts
            self.report(status='guardian-observations', contacts=contacts)
        # A wider observed contact can raise the tool's minimum four-tile guard;
        # these samples are observations, not a claim about server aggro range.
        self.history.record_contact_distance(max([self.history.guardian_contact_distance]+[c['Distance'] for c in contacts or []]))
        guard_radius = max(safety.get('idleDangerRadius',4), self.history.guardian_contact_distance+1)
        approaches=[a for a in self.planning_snapshot['approaches'] if a['node'] not in self.quarantined]
        for approach in approaches or []:
            if (approach.get('guardianAttackSteps') is not None and approach['guardianAttackSteps']>=MIN_GUARDIAN_ATTACK_STEPS) or (approach.get('guardianAttackSteps') is None and approach.get('guardianDistance') is not None and approach['guardianDistance']>=12):
                self.history.set_guarded(approach['node'], False)
        plan = self.executable_plan(resources,state,approaches,guard_radius)
        if self.focus and plan.selected and plan.selected.node!=self.focus['node']:
            self.report(status='mining-focus-ended',node=self.focus['node'],reason='nearby-ready-alternative',nextNode=plan.selected.node)
            self.focus=None
        if self.focus and not any(a.node==self.focus['node'] and a.reason not in ('depleted','terrain','route','health-budget') for a in plan.approaches):
            self.focus=None
        self.report_plan(plan, now)
        if plan.kind == 'wait':
            if self.areas.consider(state,plan.note):return
            if self.position_for_respawn(state):return
            self.close_cycle(state)
            if self.waiting_since is None:
                self.waiting_since = now
            self.progress_pause_started = now
            self.rest(entry_hp(player,self.largest_hit) or player['MaxHp'], waiting=True, note=plan.note,
                      status='Waiting for ore respawn' if plan.reason=='depleted' else 'Waiting for a safe approach')
            return
        self.waiting_since = None
        selected = plan.selected
        if plan.kind=='lure':
            if self.focus is None:
                self.focus=dict(node=selected.node,began=now,mode='bait')
            self.schedule('lure',node=selected.node,x=selected.x,y=selected.y,direction=selected.direction,stage='approach',began=now,
                          guardian=self.focus.get('guardian'),guardian_definition=self.focus.get('guardian_definition'))
            self.dashboard.activity('baiting',status='Drawing guardians away',note=plan.note)
        elif plan.kind == 'heal':
            self.rest(selected.required_hp, note=plan.note)
        else:
            self.healing.reset()
            self.schedule('mine', node=selected.node, x=selected.x, y=selected.y, direction=selected.direction,route_risk=selected.route_risk)
            self.dashboard.activity('moving', note=plan.note)


    def executable_plan(self, resources, state, approaches, guard_radius):
        # These exclusions exist only during this decision, never as a cooldown
        # or persisted penalty. Every later check probes current geometry again.
        unavailable=set()
        while True:
            plan=plan_mining(resources,state,approaches,self.metrics,self.largest_hit,guard_radius,
                recovery_seconds_per_hp=self.history.recovery_seconds_per_hp,
                guarded_nodes=self.history.guarded_nodes,focus=self.focus,resource_profile=self.profile,
                unavailable_bait_nodes=unavailable)
            if plan.kind!='lure':return plan
            selected=plan.selected
            focus=self.focus if self.focus and self.focus['node']==selected.node else {}
            work=BaitManeuver(node=selected.node,x=selected.x,y=selected.y,stage='approach',
                      guardian=focus.get('guardian'),guardian_definition=focus.get('guardian_definition'))
            info=mining_lure.observe_lure(self,work)
            if not isinstance(info.get('available'),bool):
                raise router.RouteError('Bait feasibility snapshot unavailable.')
            if info.get('available') and info.get('point'):return plan
            if selected.node in unavailable:
                raise router.RouteError('Bait planner repeated an excluded node.')
            unavailable.add(selected.node)
            self.report(status='mining-bait-unavailable',node=selected.node,reason='no-legal-bait-move')
            if self.focus and self.focus['node']==selected.node:
                self.report(status='mining-focus-ended',node=selected.node,reason='bait-route-unavailable')
                self.focus=None


    def report_plan(self, plan, now):
        focus = tuple(sorted((self.focus or {}).items()))
        signature = (plan.kind, plan.reason, plan.approaches, focus, self.profile['id'])
        changed = signature != self.last_plan_key
        if changed or now-self.last_plan_report >= 30:
            diagnostics = plan.diagnostics()
            payload = dict(kind=plan.kind, reason=plan.reason, nodes=diagnostics,
                           focus=dict(self.focus) if self.focus else None, resource=self.profile['id'])
            self.report(status='mining-plan', **payload)
            self.last_plan_key, self.last_plan_report = signature, now
            self.last_plan_diagnostics = diagnostics
        self.dashboard.activity('checking', note=plan.note, decisionReason=plan.reason,
                                nodePlans=self.last_plan_diagnostics)

    def lure_step(self, state):
        return mining_lure.lure_step(self, state)


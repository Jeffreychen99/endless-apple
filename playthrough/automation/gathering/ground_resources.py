"""Ground-pickup strategy sharing mining recovery, history, dashboard and ownership.

Optional Rare Shell redemption follows its verified dialogue and routes.
"""
from playthrough.automation.common.persistence import atomic_json
import math
import json
from playthrough.automation.routing import router
from playthrough.automation.gathering.runner import GatherJob
from playthrough.automation.gathering.mining_policy import count
from playthrough.automation.gathering.mining_history import MiningCycle
from playthrough.automation.gathering.activities import GatherState


def identity(item, map_id=None):
    token=(item['Id'],item['ItemId'],item['X'],item['Y'],item['Amount'])
    return (map_id,*token) if map_id is not None else token


class GroundResourceJob(GatherJob):
    planning_section='ground-resource-check'

    def observation_fields(self,section):
        if section!='ground-resource-check':return {}
        return dict(target=self.profile['itemId'],threatRadius=self.profile['threatRadius'],excludeTargets=list(self.visited))

    def __init__(self,*args,**kwargs):
        super().__init__(*args,**kwargs)
        self.visited={}
        self.quarantine=self.runtime.uncertain_ground
        self.quarantine_path=self.memory_path.with_name('resource-'+self.profile['id']+'-uncertain-pickups.json')
        if self.quarantine_path.exists():
            self.quarantine.update(tuple(row) for row in json.loads(self.quarantine_path.read_text()))
        self.quarantine={(self.map_id,*row) if len(row)==5 else row for row in self.quarantine}
        self.runtime.uncertain_ground=self.quarantine
        self.last_progress=self.clock()
        from playthrough.automation.gathering.shell_redemption import ShellRedemption
        self.redemption=ShellRedemption(self) if self.profile['id']=='rare-shell' and self.profile.get('turnIn',{}).get('enabled') else None

    def save_quarantine(self):
        atomic_json(self.quarantine_path,sorted(self.quarantine),durable=True)

    def location_changed(self):
        self.visited.clear()

    def prepare(self):
        # Shared return work owns travel, including escape/healing on startup.
        # Resume uncertain redemption only once collection reaches its ready map.
        self.resume_redemption = bool(self.redemption and self.redemption.record)

    def choose(self):
        self.transition(GatherState.CHECK)
        if self.redemption and (getattr(self,'resume_redemption',False) or self.exchange.requested()):
            resume=getattr(self,'resume_redemption',False)
            self.resume_redemption=False
            self.redemption.run(resume=resume)
            return
        state=self.observe(planning=True);p=state['player'];now=self.clock()
        self.start_collection_window()
        have=count(state,self.profile['itemId'])
        self.close_cycle(state)
        if self.check_progress(state):return 'goal'
        if (state.get('pending') or {}).get('PendingPickup') is not None:
            raise router.RouteError('Unsettled pickup; reconcile without replay.')
        if state['inventory']['Weight']+self.profile['yieldWeight']>state['inventory']['Capacity']:
            self.rest(p['MaxHp'],waiting=True,status='Bag full');return
        required=math.ceil(self.profile['minimumHpFraction']*p['MaxHp'])
        if p['Hp']<required:
            self.rest(required,note='Healing before conservative ground collection.');return
        if self.areas.blocked and self.areas.consider(state,'Repeatedly blocked pickups; checking another configured area.'):return
        candidates=[i for i in self.planning_snapshot['candidates'] if identity(i,self.map_id) not in self.quarantine]
        if candidates:
            item=candidates[0]
            self.selected_item=item
            self.schedule('ground',node=item['Id'],x=item['approachX'],y=item['approachY'],key=item['key']);return
        points=[q for q in self.planning_snapshot['exploration'] if q['id'] not in self.visited]
        if points:
            point=points[0];self.visited[point['id']]=now
            self.schedule('explore',node=point['id'],x=point['x'],y=point['y']);return
        if self.visited:
            if self.areas.consider(state,'Local pickup circuit is empty; checking another configured area.'):return
            self.report(status='ground-exploration-restart',attempted=len(self.visited))
            self.visited.clear()
            return
        if self.areas.consider(state,'No safe pickup or exploration route.'):return
        self.rest(required,waiting=True,note='No safe visible pickup or exploration route; no combat or baiting.')

    def work_step(self):
        work=self.work
        if work['kind'] not in ('ground','explore'):return super().work_step()
        state=self.observe();p=state['player']
        if p['Hp']<math.ceil(.95*p['MaxHp']):self.transition(GatherState.CHECK);return
        if p['Sitting']:
            self.stand(state);return
        before=count(state,self.profile['itemId'])
        self.cycle=MiningCycle(work['node'],self.clock(),before,p['Hp'],'ground')
        fields=dict(x=work['x'],y=work['y'],threatRadius=self.profile['threatRadius'])
        if work['kind']=='ground':
            item=self.selected_item
            # Quarantine BEFORE dispatch: disconnects/retreats cannot lose this
            # identity and accidentally replay an uncertain pickup after reconnect.
            token=identity(item,self.map_id)
            if len(self.quarantine)>=256:raise router.RouteError('Uncertain-pickup quarantine full; intervention required.')
            self.quarantine.add(token);self.save_quarantine()
            result=self.request('gather-ground',target=item['Id'],index=self.profile['itemId'],key=work['key'],**fields)
        else:
            result=self.request('walk',groundCollection=True,**fields)
        if work['kind']=='ground' and result.get('reasonCode')=='pickup-unavailable':
            self.report(status='ground-pickup-rejected',evidence=(result.get('changes') or {}).get('movement'))
        if result.get('status')=='busy' and result.get('reasonCode')=='engine-busy':
            # The controller rejects this command before walking/pickup dispatch.
            # Let the existing action settle, then plan from a fresh observation.
            if work['kind']=='ground':
                self.quarantine.discard(token);self.save_quarantine()
            else:
                self.visited.pop(work['node'],None)
            self.cycle=None
            self.report(status='ground-action-pending',action=work['kind'])
            self.sleep(.1)
            self.transition(GatherState.CHECK)
            return
        after_state=self.observe();after=count(after_state,self.profile['itemId'])
        if work['kind']=='ground':
            if result.get('status')=='confirmed' and after>before:
                self.areas.working()
                self.quarantine.discard(token);self.save_quarantine()
                self.record_collection(after-before)
                self.last_progress=self.runtime.last_progress=self.clock()
                self.report(status='collected',have=after,gained=self.runtime.collected_count)
            elif result.get('status')=='rejected' and result.get('reasonCode') in ('ground-stale','pickup-unavailable'):
                # These controller rejections precede RequestPickup dispatch. They
                # cannot represent an uncertain server mutation.
                self.quarantine.discard(token);self.save_quarantine()
            elif result.get('status') not in ('rejected','blocked','stopped','unconfirmed'):
                raise router.RouteError('Unknown pickup outcome; identity retained in quarantine.')
        elif result.get('status') not in ('arrived','rejected','blocked','stopped'):
            raise router.RouteError('Ground exploration movement uncertain.')
        self.transition(GatherState.CHECK)

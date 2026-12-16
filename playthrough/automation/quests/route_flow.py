"""Journal-driven route quests; movement and keyed replies use existing controls."""
import time
import uuid
from playthrough.automation.common.inventory import inventory_counts
from playthrough.automation.farming.outcomes import RunStopped, StopReason, SessionRefreshNeeded, HealthBudgetExceeded
from playthrough.automation.quests.catalog import entry, select_variant, ineligibility_reason
from playthrough.automation.quests.context import Context
from playthrough.automation.quests.conversation import Conversation, matches_quest
from playthrough.automation.quests.job import QuestJob
from playthrough.automation.routing import router


def inside(point, bounds):
    return bounds is None or bounds[0] <= point[0] <= bounds[2] and bounds[1] <= point[1] <= bounds[3]


def validate_flow(task):
    seen=set()
    for plan in task.get('travelRoutes',[]):
        router.validate(plan['steps'])
        if plan['steps'][0]['mapId'] != plan['fromMap'] or plan['steps'][-1]['arrivalMap'] != plan['toMap']:
            raise ValueError('Quest travel hint does not connect its declared maps.')
        for key in ('sourceBounds','targetBounds'):
            b=plan.get(key)
            if b is not None and (not isinstance(b,list) or len(b)!=4 or any(type(v) is not int or v<0 for v in b) or b[0]>b[2] or b[1]>b[3]):
                raise ValueError('Quest travel bounds must be valid map rectangles.')
    stages=task.get('stages')
    if not isinstance(stages,list) or not stages:raise ValueError('Route quest requires stages.')
    for stage in stages:
        ids=stage.get('stateIds')
        if not isinstance(ids,list) or not ids or any(v is not None and (type(v) is not int or v<0) for v in ids):
            raise ValueError('Route stages require explicit journal state IDs; null means not active.')
        if seen.intersection(ids):raise ValueError('Route quest journal stages overlap.')
        seen.update(ids)
        if not stage.get('id') or not stage.get('waypoints') and not stage.get('dialogue'):
            raise ValueError('Every route stage needs an identity and supported action.')
        for point in stage.get('waypoints',[]):
            if type(point.get('mapId')) is not int or point['mapId']<=0 or any(type(point.get(k)) is not int or not 0<=point[k]<250 for k in ('x','y')):
                raise ValueError('Route waypoint requires bounded map coordinates.')
        d=stage.get('dialogue')
        if d and (not d.get('npcName') or type(d.get('npcMap')) is not int or d['npcMap']<=0 or not isinstance(d.get('npcPosition'),list) or len(d['npcPosition'])!=2 or any(type(v) is not int or not 0<=v<250 for v in d['npcPosition'])):
            raise ValueError('Route dialogue requires a named NPC and valid approach.')
    if None not in seen or not any(s.get('reward') and s.get('dialogue') for s in stages):
        raise ValueError('Route quest requires acceptance and a reward dialogue stage.')


def choose_stage(task, progress):
    state=None if progress is None else progress['StateId']
    matches=[s for s in task['stages'] if state in s['stateIds']]
    if len(matches)!=1:raise router.RouteError('Unsupported route quest state '+str(state)+'; no action guessed.')
    return matches[0]


class RouteContext(Context):
    def navigate_point(self, point):
        visited=set()
        initial=self.scene()
        if initial['player']['Hp'] < .7*initial['player']['MaxHp']:
            self.job.report('recovering','Recovering safely before continuing the quest route.')
            self.host.recover_travel_health(initial['map'])
        # A newly advanced journal may still leave its instruction page open.
        # Close presentation before movement; never acknowledge another quest.
        if self.scene().get('dialogue'):
            self.command('close',mapId=self.scene()['map'])
        while True:
            s=self.scene();mid=s['map'];p=s['player'];origin=(p['X'],p['Y'])
            plans=[r for r in self.job.runner.task.get('travelRoutes',[]) if r['fromMap']==mid and r['toMap']==point['mapId']
                   and inside(origin,r.get('sourceBounds')) and inside((point['x'],point['y']),r.get('targetBounds'))]
            if len(plans)>1:raise router.RouteError('Ambiguous quest travel hints; no route guessed.')
            if plans:
                marker=(mid,origin,plans[0]['id'])
                if marker in visited:raise router.RouteError('Quest travel made no confirmed progress.')
                visited.add(marker);self.host.route(plans[0]['steps']);continue
            if mid==point['mapId']:break
            # Unknown origins still use the shared automatic router. Configured
            # local hints prevent repeated global optimization on the fixed loop.
            self.host.travel_to(mid,point['mapId'])
        if s['player'].get('Sitting') and self.command('stand',mapId=mid).get('status')!='confirmed':
            raise router.RouteError('Quest travel posture is unconfirmed.')
        if origin != (point['x'],point['y']):
            self.host.route([dict(op='walk',mapId=mid,x=point['x'],y=point['y'],arrivalMap=mid)])
        self.scene()

    def navigate(self, endpoint):
        self.navigate_point(dict(mapId=endpoint['npcMap'],x=endpoint['npcPosition'][0],y=endpoint['npcPosition'][1]))


class RouteQuestJob(QuestJob):
    def __init__(self,runner,start_map):
        super().__init__(runner,start_map)
        self.context=RouteContext(self)
        self.initial_cycles=runner.ledger.row(runner.task['id']).get('cycles',0)
        self.history=None

    def reward_confirmed(self,contract,row,state):
        if not super().reward_confirmed(contract,row,state):return False
        seconds=round(time.time()-row.get('cycleStarted',time.time()),3)
        row['lastReceipt'].update(seconds=seconds,confirmedAt=time.time())
        row.pop('cycleStarted',None)
        row.pop('routeProgress',None)
        self.context.ledger.save()
        self.runner.quest_status.update(lastCycleSeconds=seconds,runCycles=row['cycles']-self.initial_cycles)
        self.runner.report['questExperience'] = (row['cycles']-self.initial_cycles)*contract['rewardExperience']
        self.report('reward-confirmed','Quest reward confirmed.',cycles=row['cycles'])
        return True

    def converse_stage(self,contract,stage,row):
        c=self.context;t=dict(contract,**stage['dialogue'],routeTask=True,approachReady=True)
        c.navigate(t)
        state=c.refresh_journal();progress=entry(state,t['questId'])
        if stage.get('reward') and not row.get('reward'):
            stock=inventory_counts(state);xp=(state.get('experience') or {}).get('Total')
            if stock is None or type(xp) is not int or progress is None:raise router.RouteError('Reward baseline unavailable.')
            row['reward']=dict(id=uuid.uuid4().hex,questId=t['questId'],cash=stock.get(t.get('rewardItem',1),0),xp=xp,objectiveState=progress['StateId'])
            c.ledger.save()
        conversation=Conversation(c,t);dialogue=conversation.open();seen=set()
        if dialogue is None:raise router.RouteError('Quest service unavailable; waiting without a reply.')
        while dialogue is not None:
            c.check()
            if not matches_quest(dialogue,t) or dialogue['key'] in seen:raise router.RouteError('Unexpected route quest dialogue; no reply sent.')
            seen.add(dialogue['key']);choices=dialogue.get('Choices') or []
            if choices:
                matched=[v for v in choices if v['Text'].strip() in t['acceptChoices']]
                if len(matched)!=1:raise router.RouteError('Unknown route quest choice; no choice guessed.')
                target=matched[0]['Id']
            else:target=None
            dialogue=conversation.reply(dialogue,target)
            fresh=c.refresh_journal();progress=entry(fresh,t['questId'])
            if self.reward_confirmed(t,row,fresh):return
            if (None if progress is None else progress['StateId']) not in stage['stateIds']:return

    def run(self):
        c=self.context
        while True:
            c.check()
            try:
                state=c.refresh_journal();row=c.ledger.row(self.runner.task['id'])
                saved_id=(row.get('reward') or {}).get('questId') or (row.get('pending') or {}).get('quest')
                saved=next((v for v in self.runner.task['variants'] if v['questId']==saved_id),None)
                if saved is None and self.history is None:self.history=c.history()
                history=self.history
                contract=dict(self.runner.task,**saved) if saved else select_variant(self.runner.task,state,history)
                if contract is None:
                    self.report('ineligible',ineligibility_reason(self.runner.task,state,history));raise RunStopped(StopReason.GOAL)
                if self.reconcile(contract,row,state)=='reward':
                    self.report('reward-confirmed','Quest reward confirmed.',cycles=row['cycles'])
                    if not self.runner.options.repeat:raise RunStopped(StopReason.GOAL)
                    continue
                progress=entry(state,contract['questId']);stage=choose_stage(contract,progress)
                if not row.get('cycleStarted'):
                    row['cycleStarted']=time.time();c.ledger.save()
                self.report(stage['id'],stage.get('note',stage['id']),questId=contract['questId'],cycles=row.get('cycles',0))
                cursor=row.get('routeProgress') or {}
                if cursor.get('stage')!=stage['id']:
                    cursor=dict(stage=stage['id'],completed=[])
                    row['routeProgress']=cursor;c.ledger.save()
                for index,point in enumerate(stage.get('waypoints',[])):
                    if index in cursor['completed']:continue
                    c.navigate_point(point)
                    # Reconcile server objective credit after every visited terminal.
                    after=c.refresh_journal();p=entry(after,contract['questId'])
                    cursor['completed'].append(index);c.ledger.save()
                    if p is None or p['StateId'] not in stage['stateIds']:break
                if stage.get('dialogue'):self.converse_stage(contract,stage,row)
                if row.get('cycles',0)>self.initial_cycles and not self.runner.options.repeat:raise RunStopped(StopReason.GOAL)
            except (RunStopped,SessionRefreshNeeded,HealthBudgetExceeded,router.RequestCancelled):raise
            except (router.RouteError,ValueError) as error:
                if c.host.terminal_event:raise
                self.report('waiting',str(error));c.sleep(5)

"""Optional node-blocker orchestration over the farmer's native combat controls."""
import hashlib
import json
import math
from playthrough.automation.common.persistence import atomic_json
from playthrough.automation.common.inventory import inventory_counts
from playthrough.automation.farming.health import record_fight_measurement, health_limits
from playthrough.automation.gathering.activities import GatherState


def validate_policy(policy, mode):
    if policy is None:return
    if mode!='hand' or not isinstance(policy,dict):raise ValueError('Node clearing requires a hand gather policy.')
    if policy.get('strategy','isolated-melee') not in ('isolated-melee','farmer-melee'):
        raise ValueError('Unknown node clearing combat strategy.')
    for name in ('mapIds','monsters'):
        values=policy.get(name)
        if not isinstance(values,list) or not values or any(type(v) is not int or v<=0 for v in values) or len(set(values))!=len(values):
            raise ValueError('Node clearing requires distinct positive '+name+'.')
    gear=policy.get('equipment')
    if not isinstance(gear,dict) or set(gear)!= {'Weapon','Shield'} or any(type(v) is not int or v<=0 for v in gear.values()):
        raise ValueError('Node clearing requires explicit weapon and shield identities.')
    build=policy.get('minimumBuild')
    if not isinstance(build,dict) or set(build)!={'MinDamage','Accuracy','Armor','Evade','MaxHp'} or any(type(v) is not int or v<=0 for v in build.values()):
        raise ValueError('Node clearing requires a measured minimum build.')
    for name in ('measuredLossHp','largestHitHp'):
        if type(policy.get(name)) is not int or policy[name]<0:raise ValueError('Invalid clearing damage evidence.')
    if policy['largestHitHp']>policy['measuredLossHp'] or not isinstance(policy.get('evidence'),str) or not policy['evidence'].strip():
        raise ValueError('Node clearing requires consistent damage evidence and its source.')


def matches_build(state, policy):
    if inventory_counts(state) is None or any((state.get('pending') or {}).get(k) for k in ('EquipmentPending','harvestPending','MovePending','TransitionPending')):return False
    gear={r.get('slot'):r.get('id') for r in state.get('equipment',[])}
    if any(gear.get(k)!=v for k,v in policy['equipment'].items()):return False
    values=dict(state.get('attributes') or {},MaxHp=(state.get('player') or {}).get('MaxHp'))
    return all(type(values.get(k)) is int and values[k]>=v for k,v in policy['minimumBuild'].items())


def ready_nodes(profile,bundle,quarantined):
    configured={n['id']:(n['x'],n['y'],n['type']) for n in profile['nodes']}
    return [r for r in bundle.get('resources',[]) if r['Id'] not in quarantined
           and configured.get(r['Id'])==(r['X'],r['Y'],r['Type']) and not r.get('depleted')
           and (r.get('amount') is None or r.get('amount',0)>0 or r.get('depleted') is False)]


def creatures(state):
    return state.get('clearingCreatures',(state.get('nearby') or {}).get('npcs',[]))


def blockers(profile, bundle, quarantined,*,fresh_only=True):
    """Only fresh-looking approved creatures beside an eligible configured node."""
    policy=profile.get('clearing')
    if not policy or profile['mapId'] not in policy['mapIds']:return []
    nodes=ready_nodes(profile,bundle,quarantined)
    state=bundle['state'];player=state['player']
    if state.get('map')!=profile['mapId']:return []
    result=[]
    for npc in creatures(state):
        if npc.get('DefinitionId') not in policy['monsters'] or npc.get('dead'):continue
        if fresh_only and npc.get('HealthPercent') not in (None,100):continue
        # A harmless passive creature near a plant is not a guardian. Clear it
        # only if it occupies an adjacent collection tile. Actual threats use
        # the native recovery rules, including provoked passive attackers.
        threatening=npc.get('threatening',npc.get('aggressive',True))
        if any(abs(npc['X']-r['X'])+abs(npc['Y']-r['Y'])<=(profile['threatRadius'] if threatening else 1)
               for r in nodes):result.append(npc)
    return sorted(result,key=lambda n:abs(n['X']-player['X'])+abs(n['Y']-player['Y']))


def isolated(target,state,policy,radius):
    player=state['player']
    for npc in creatures(state):
        if npc.get('Id')==target['Id'] or npc.get('dead'):continue
        if 'clearingCreatures' not in state and not npc.get('aggressive') and npc.get('DefinitionId') not in policy['monsters']:continue
        if min(abs(npc['X']-target['X'])+abs(npc['Y']-target['Y']),
               abs(npc['X']-player['X'])+abs(npc['Y']-player['Y']))<=radius:return False
    return True


class NodeClearing:
    def __init__(self,job):
        self.job=job
        self.path=job.memory_path.with_name('resource-'+job.profile['id']+'-clearing.json')
        self.saved=json.loads(self.path.read_text()) if self.path.exists() else dict(builds={},pending=None)
        self.excluded=set() # A failed target is not attacked again in this session.

    def policy(self):
        p=self.job.profile.get('clearing')
        return p if p and self.job.map_id in p['mapIds'] else None

    def signature(self,state):
        # Keep counters per build and strategy. Farmer admission also considers
        # the retained worst damage from earlier contexts.
        data=dict(mode=self.policy().get('strategy','isolated-melee'),map=self.job.map_id,equipment=state.get('equipment'),attributes=state.get('attributes'),maxHp=state['player']['MaxHp'])
        return hashlib.sha256(json.dumps(data,sort_keys=True).encode()).hexdigest()

    def budget(self,state):
        policy=self.policy();samples=self.saved['builds'].get(self.signature(state),{})
        if policy.get('strategy')=='farmer-melee':
            # Retain the worst encounter from every earlier admission context,
            # including the failed pack/benchmark sample. A policy change does
            # not make damage evidence disappear.
            samples={str(i):sample for i,sample in enumerate(
                sample for build in self.saved['builds'].values() for sample in build.values())}
        loss=max([policy['measuredLossHp']]+[r['maxDamageHp'] for r in samples.values()])
        hit=max([policy['largestHitHp']]+[r['largestHitHp'] for r in samples.values()])
        if policy.get('strategy')=='farmer-melee':
            limits=health_limits(dict(status='selected',build=dict(maxHp=state['player']['MaxHp'])),
                                 observed_loss=loss,maximum=state['player']['MaxHp'],largest_hit=hit)
            return limits['start'],limits['reserve']
        reserve=math.ceil(.70*state['player']['MaxHp']) # Retain the native benchmark reserve.
        return max(math.ceil(.95*state['player']['MaxHp']),reserve+loss+hit+1),reserve

    def safe_approaches(self,state,approaches):
        policy=self.policy();job=self.job
        if not policy or not matches_build(state,policy):return approaches
        enemies=blockers(job.profile,job.planning_snapshot,job.quarantined,fresh_only=False)
        guarded={r['Id'] for r in ready_nodes(job.profile,job.planning_snapshot,job.quarantined)
                 if any(n.get('threatening',n.get('aggressive',True))
                        and abs(n['X']-r['X'])+abs(n['Y']-r['Y'])<=job.profile['threatRadius'] for n in enemies)}
        # Native budgeted hand approaches can permit a nearby guardian that
        # closes during the challenge. Clear it before starting that challenge.
        return [a for a in approaches if a['node'] not in guarded
                and not any((n['X'],n['Y'])==(a.get('x'),a.get('y')) for n in enemies)]

    def schedule(self,state):
        job=self.job;policy=self.policy()
        if not policy:return False
        candidates=[n for n in blockers(job.profile,job.planning_snapshot,job.quarantined)
                    if n['Id'] not in self.excluded and (policy.get('strategy')=='farmer-melee'
                        or isolated(n,state,policy,job.profile['threatRadius']))]
        if not candidates:return False
        if self.saved.get('pending'):
            job.report(status='clearing-paused',reason='An interrupted clearing fight needs reconciliation; gathering remains eligible.')
            return False
        if not matches_build(state,policy):
            job.report(status='clearing-paused',reason='Measured clearing equipment/build is not equipped; no combat sent.')
            return False
        required,_=self.budget(state)
        if state['player']['Hp']<required:
            job.rest(required,waiting=required>state['player']['MaxHp'],status='Recovering before clearing' if required<=state['player']['MaxHp'] else 'Clearing health budget exceeds maximum HP')
            return True
        n=candidates[0]
        job.schedule('clear',target=n['Id'],definition=n['DefinitionId'])
        return True

    def step(self):
        job=self.job;work=job.work;state=job.observe(planning=True);policy=self.policy()
        candidates={n['Id']:n for n in blockers(job.profile,job.planning_snapshot,job.quarantined)}
        if (not policy or work.target not in candidates or candidates[work.target]['DefinitionId']!=work.definition
            or not matches_build(state,policy) or (policy.get('strategy')!='farmer-melee'
                and not isolated(candidates[work.target],state,policy,job.profile['threatRadius']))):
            job.transition(GatherState.CHECK);return
        required,reserve=self.budget(state)
        if state['player']['Hp']<required:job.transition(GatherState.CHECK);return
        if state['player'].get('Sitting'):job.stand(state);return
        observed=job.host.request(dict(op='observe',section='hunt-target',mapId=job.map_id,target=work.definition,
            preferredTarget=work.target,huntContinuation=True,excludeTargets=list(self.excluded))).get('changes') or {}
        target=observed.get('target')
        if not target or target.get('Id')!=work.target or target.get('DefinitionId')!=work.definition:
            self.excluded.add(work.target);job.transition(GatherState.CHECK);return
        signature=self.signature(state)
        self.saved['pending']=dict(build=signature,mode=policy.get('strategy','isolated-melee'),map=job.map_id,target=work.target,definition=work.definition,hp=state['player']['Hp'])
        atomic_json(self.path,self.saved,durable=True)
        job.dashboard.activity('fighting',status='Clearing a node blocker',note='Fighting '+candidates[work.target].get('name','a blocking monster')+' before gathering.')
        result=job.request('fight',target=work.target,approachOnly=target.get('steps',0)>8,
                           huntContinuation=True,isolatedFight=policy.get('strategy')!='farmer-melee',
                           threatRadius=job.profile['threatRadius'],minFightHp=required,combatReserveHp=reserve)
        sample=self.saved['builds'].setdefault(signature,{})
        record_fight_measurement(sample,result)
        self.saved['pending']=None
        atomic_json(self.path,self.saved,durable=True)
        combat=(result.get('changes') or {}).get('combat') or {}
        job.report(status='clearing-result',target=work.target,definition=work.definition,outcome=result.get('status'),
                   damage=combat.get('fightDamage'),largestHit=combat.get('fightLargestHit'),seconds=(combat['elapsedMs']/1000 if type(combat.get('elapsedMs')) is int else None))
        if result.get('status') not in ('confirmed','approached') and result.get('reasonCode')!='fight-not-isolated':self.excluded.add(work.target)
        # The next Check re-observes resource stock, threats and HP. Combat never
        # authorizes a harvest or resolves an uncertain collection receipt.
        job.transition(GatherState.CHECK)

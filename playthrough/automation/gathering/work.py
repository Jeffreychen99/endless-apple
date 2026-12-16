"""Gathering activities; the shared runner chooses and dispatches one step."""
import math
from playthrough.automation.routing import router
from playthrough.automation.gathering import mining_lure
from playthrough.automation.gathering.activities import GatherState
from playthrough.automation.gathering.mining_policy import count, entry_hp
from playthrough.automation.gathering.mining_history import MiningCycle, approach_key


def recover(job, state):
    result=job.host.request(dict(op='recover',mapId=state['map']))
    if result.get('status')!='recovering':raise router.RouteError('Recovery was not accepted; waiting for readiness.')
    job.retreating=True
    job.recovery_started,job.recovery_kind=job.clock(),'stalled-healing'
    job.wait('retreating','Relocating to restore healing.')
    return


def return_to_mine(job, state):
    source = state.get('map')
    if source == job.map_id:
        job.last_progress=job.runtime.last_progress=job.clock()
        job.transition(GatherState.CHECK)
        return
    if not job.prepare_return(state):
        return
    job.dashboard.activity('moving',status='Returning to mine',note='Returning to the mine.')
    if job.profile['returnStrategy']=='grimite-corridor' and source in (362,367):
        job.crossing(source,{362:367,367:368}[source],state)
    else:
        if job.profile['returnStrategy']=='router':
            job.host.travel_to(source,job.map_id)
        else:
            job.host.route(job.return_steps(source))
    return


def relocate(job, state):
    destination=job.work.destination
    if not job.prepare_return(state):return
    if state['player']['Sitting']:
        if job.host.request(dict(op='stand',mapId=state['map'])).get('status')!='confirmed':
            raise router.RouteError('Could not stand before changing gathering area.')
    if state['map']!=destination['mapId']:
        job.host.travel_to(state['map'],destination['mapId'])
    arrived=job.scene()
    if arrived.get('map')==destination['mapId']:
        job.areas.adopt(destination)


def equip(job, state):
    work = job.work
    if job.request('equip', key=work.key).get('status') != 'confirmed':
        raise router.RouteError('Tool equip uncertain.')
    job.transition(GatherState.CHECK)


def mine(job, state):
    work = job.work
    key = approach_key(state['player'], work.x, work.y, work.direction)
    required = entry_hp(state['player'], job.largest_hit)
    if required is None or state['player']['Hp'] < required:
        job.work = None
        job.transition(GatherState.CHECK)
        return
    job.close_cycle(state)
    if state['player']['Sitting']:
        job.stand(state)
    else:
        ident = work.node
        before = count(state,job.profile['itemId'])
        job.cycle = MiningCycle(ident, job.clock(), before, state['player']['Hp'], key)
        job.dashboard.activity('moving', node=ident)
        job.approach_active = True
        attempt=job.begin_collection_attempt(ident,before)
        try:
            result = job.request('mine', target=ident, x=work.x, y=work.y,
                                  gatherReserveHp=math.ceil(.25*state['player']['MaxHp']),miningResumeHp=required)
            outcome = job.observe()
            if job.approach_active:job.record_approach(outcome['player']['Hp'])
        except router.SafetyRetreat:
            job.focus=job.focus if job.focus and job.focus['node']==ident else dict(node=ident,began=job.clock(),mode='bait')
            job.focus['mode']='bait'
            raise
        except (router.PlayerDied,router.RequestCancelled):
            raise
        except router.RouteError:
            job.runtime.uncertain_harvest=before
            raise
        finally:
            job.approach_active = False
        after = count(outcome,job.profile['itemId'])
        if result.get('status') == 'confirmed' and after > before:
            job.resolve_collection_attempt(attempt)
            job.areas.working()
            job.focus=None
            job.last_progress = job.runtime.last_progress = job.clock()
            job.report(status='ore', node=ident, have=after, gained=after-job.initial)
        elif result.get('status') == 'confirmed':
            job.runtime.uncertain_harvest=before
            raise router.RouteError('Harvest confirmation lacks inventory increase.')
        elif result.get('status')=='busy':
            job.resolve_collection_attempt(attempt)
            job.cycle=None
        elif result.get('status') in ('rejected', 'blocked', 'stopped'):
            job.resolve_collection_attempt(attempt)
            job.defer_cycle()
            if result.get('reasonCode') in ('mining-node-guarded','health-low','route-unreachable','resource-target-unavailable'):
                job.focus=job.focus if job.focus and job.focus['node']==ident else dict(node=ident,began=job.clock(),mode='bait' if result.get('reasonCode') in ('mining-node-guarded','health-low') else 'retry')
                if result.get('reasonCode') in ('mining-node-guarded','health-low'):job.focus['mode']='bait'
        else:
            job.defer_cycle()
            job.focus=None
            job.report(status='collection-quarantined',node=ident,
                       note='Harvest unconfirmed; holding this node while other nodes remain eligible.')
    job.transition(GatherState.CHECK)


def position(job,state):
    return job.position_step(state)


WORK_HANDLERS = {'position':position,'mine': mine, 'equip': equip, 'return': return_to_mine, 'relocate': relocate,
                 'recover': recover, 'lure': mining_lure.lure_step}


def execute(job, state):
    WORK_HANDLERS[job.work.kind](job, state)

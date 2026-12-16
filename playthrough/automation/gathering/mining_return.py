"""Mining maneuver execution; the job retains FSM and session ownership."""
import math
import json
from playthrough.automation.routing import router
from playthrough.automation.gathering.activities import GatherState


def crossing(job, source, destination, state):
    geometry = job.section('map') or {}
    portals = [p for p in geometry.get('Portals', []) if p.get('DestinationMapId') == destination]
    if not portals:
        raise router.RouteError('Observed mine return portal missing.')
    player = state['player']
    portals.sort(key=lambda p: abs(p['X']-player['X'])+abs(p['Y']-player['Y']))
    portal = portals[0]
    if source == job.map_id:
        job.stand(state)
    if source != job.map_id and player['Sitting']:
        if job.host.request(dict(op='stand', mapId=source)).get('status') != 'confirmed':
            raise router.RouteError('Return posture uncertain.')
    job.host.route([dict(op='walk', mapId=source, x=portal['X'], y=portal['Y'], arrivalMap=destination)])

def prepare_return(job, state):
    player = state['player']
    if player['Hp'] < math.ceil(.95*player['MaxHp']):
        site = job.section('rest-site') or {}
        if not site.get('safe'):
            result = job.host.request(dict(op='recover', mapId=state['map']))
            if result.get('status')!='recovering':
                raise router.RouteError('Return-route recovery was not accepted.')
            job.retreating=True
            job.recovery_started,job.recovery_kind=job.clock(),'return-site'
            job.wait('retreating','Reaching safe ground before the return trip.')
            return False
        if not player.get('Sitting'):
            result = job.host.request(dict(op='sit',mapId=state['map']))
            if result.get('status')!='confirmed':
                raise router.RouteError('Return-route rest posture uncertain.')
            job.healing.reset()
        else:
            job.healing.observe(player['Hp'],True,job.clock())
        job.transition(GatherState.ACT,'healing','Healing before returning to the mine.')
        began=job.clock()
        job.sleep(min(5,max(0,job.end-job.clock())))
        job.last_progress += job.clock()-began
        job.runtime.last_progress=job.last_progress
        return False
    job.healing.reset()
    if player.get('Sitting'):
        if job.host.request(dict(op='stand',mapId=state['map'])).get('status')!='confirmed':
            raise router.RouteError('Return-route stand posture uncertain.')
    return True

def return_steps(source, root):
    if source==59:return [dict(op='walk',mapId=59,x=5,y=12,arrivalMap=19)]
    # Reuse the existing published itinerary, never invent a teleport or
    # assume a respawn takes the character directly back to the mine.
    itinerary=json.loads((root/'playthrough/automation/routing/routes/aeven-to-shadow-border.json').read_text())['steps']
    itinerary=[step for step in itinerary if step['mapId']!=362]
    # The shared validated link catalog confirms the current south exit.
    for step in itinerary:
        if step['mapId']==15:step['x']=42
    indices=[i for i,step in enumerate(itinerary) if step['mapId']==source]
    if not indices:raise router.RouteError(f'No supported mine return corridor from map {source}.')
    steps=[]
    for step in itinerary[indices[0]:]:
        steps.append(step)
        if step['arrivalMap']!=source:break
    return steps

"""Pure resource identity, live health budgets and approach ranking."""
import math
from playthrough.automation.common.inventory import inventory_counts
from playthrough.automation.routing import router
from playthrough.automation.gathering.resource_profiles import DEFAULT_RESOURCE

MIN_GUARDIAN_ATTACK_STEPS = 2
# A failed harvest needs a materially new opening, not the same close retry.
MIN_BAIT_RETURN_STEPS = 6


def counts(state):
    totals=inventory_counts(state)
    if totals is None:
        raise router.RouteError('Unverified inventory; stop without another harvest.')
    return totals


def count(state, item_id=DEFAULT_RESOURCE['itemId']):
    return counts(state).get(item_id,0)


def entry_hp(player, largest_hit=0):
    """Live quarter-health reserve plus one observed hit; never a node cost.

    Historical trip damage ranks routes, but cannot demand near-full health
    before an otherwise safe retry. Keep a small margin until a hit is known.
    """
    maximum = player['MaxHp']
    floor = math.ceil(.25*maximum)
    hit = max(math.ceil(.05*maximum), largest_hit)
    required = floor+hit+1
    return required if required <= maximum else None


def validate_resource(resource, profile=DEFAULT_RESOURCE):
    expected=next((n for n in profile['nodes'] if n['id']==resource['Id']),None)
    if expected is None or (resource['X'],resource['Y'],resource['Type']) != (expected['x'],expected['y'],expected['type']):
        raise router.RouteError('Resource node geometry changed.')


def score_approach(state, approach, metric, recovery_seconds_per_hp=0):
    player = state['player']
    x,y = approach['x'],approach['y']
    exposure = approach.get('exposure')
    if exposure is None:
        exposure = sum(max(0,8-abs(n['X']-x)-abs(n['Y']-y))
            for n in state.get('nearby',{}).get('npcs',[]) if n.get('aggressive') and not n.get('dead'))
    if not metric.get('attempts'):
        cycle = 120
    elif metric.get('ore',0)>0:
        cycle = metric.get('seconds',0)/metric['ore']
    else:
        # Zero confirmed yield is not a cheap successful route.
        cycle = 120+metric.get('seconds',0)
    steps = approach.get('steps')
    if steps is None: steps=abs(player['X']-x)+abs(player['Y']-y)
    # Full-cycle history already includes some recovery. Use a lower bound,
    # rather than adding the same healing cost twice. Never invent a regen rate.
    cycle = max(cycle, metric.get('damage', 0)*recovery_seconds_per_hp)
    return cycle+.3*steps+(approach.get('routeRisk') or 0)+50*exposure


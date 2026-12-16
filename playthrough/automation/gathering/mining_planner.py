"""Pure mining decisions and explainable per-node rejection reasons."""
from __future__ import annotations
from collections import Counter
from dataclasses import dataclass, asdict, replace

from playthrough.automation.routing import router
from typing import Literal
from playthrough.automation.gathering.mining_history import approach_key
from playthrough.automation.gathering.resource_profiles import DEFAULT_RESOURCE
from playthrough.automation.gathering.mining_policy import MIN_GUARDIAN_ATTACK_STEPS, MIN_BAIT_RETURN_STEPS, entry_hp, score_approach, validate_resource

REASON_PRIORITY = {'ready':0, 'healing':1, 'guardian':2,
                   'depleted':3, 'route':4, 'health-budget':5, 'terrain':6}
WAIT_LABELS = {'guardian':'guarded', 'depleted':'depleted',
               'route':'without a usable route', 'health-budget':'over the health budget',
               'terrain':'without a walkable approach'}


@dataclass(frozen=True)
class Approach:
    node: int
    x: int
    y: int
    direction: int
    key: str
    score: float
    required_hp: int | None
    reason: str
    terrain: bool
    guardian_distance: int | None = None
    steps: int | None = None
    route_risk: int | None = None
    guardian_attack_steps: int | None = None


@dataclass(frozen=True)
class MiningPlan:
    kind: Literal["work", "heal", "wait", "lure"]
    reason: str
    note: str
    approaches: tuple[Approach, ...]
    selected: Approach | None = None

    def diagnostics(self):
        nodes = {}
        for approach in self.approaches:
            nodes.setdefault(approach.node, []).append(approach)
        result = []
        for node in sorted(nodes):
            rows = nodes[node]
            priority = min(REASON_PRIORITY[a.reason] for a in rows)
            best = select_approach([a for a in rows if REASON_PRIORITY[a.reason]==priority])
            result.append(dict(asdict(best), approachReasons=dict(sorted(Counter(a.reason for a in rows).items()))))
        return result


def select_approach(choices):
    """Choose the safest eligible side per node, then compare node trip costs."""
    best = {}
    def safety(approach):
        steps = approach.guardian_attack_steps
        if steps is None:
            steps = approach.guardian_distance
        return (float('inf') if steps is None else steps,
                float('inf') if approach.guardian_distance is None else approach.guardian_distance,
                -approach.score)
    for approach in choices:
        previous = best.get(approach.node)
        if previous is None or safety(approach) > safety(previous):
            best[approach.node] = approach
    return min(best.values(), key=lambda approach: approach.score)


def nearby_ready(rows, excluded_node):
    """An immediate verified opportunity, not a new cross-map target."""
    choices=[a for a in rows if a.node!=excluded_node and a.reason=='ready'
             and a.steps is not None and a.steps<=7]
    return select_approach(choices) if choices else None


def plan_mining(resources, state, approaches, metrics, largest_hit, guard_radius=4, recovery_seconds_per_hp=0, guarded_nodes=(), focus=None, resource_profile=DEFAULT_RESOURCE, unavailable_bait_nodes=()):
    if not isinstance(approaches, list):
        raise router.RouteError('No verified mining approach snapshot.')
    player = state['player']
    evaluated = []
    node_ids={n['id'] for n in resource_profile['nodes']}
    grouped={}
    for approach in approaches:grouped.setdefault(approach['node'],[]).append(approach)
    required=entry_hp(player,largest_hit)
    for resource in resources:
        if resource['Id'] not in node_ids:
            continue
        validate_resource(resource,resource_profile)
        node = resource['Id']
        metric = metrics.get(str(node), {})
        for a in grouped.get(node,[]):
            key = approach_key(player, a['x'], a['y'], a['direction'])
            # History ranks travel/recovery cost; health eligibility follows
            # the current escape reserve, independently of node history.
            route = metric.get('approaches', {}).get(key, {})
            terrain = a.get('terrainValid', True)
            distance = a.get('guardianDistance')
            attack_steps=a.get('guardianAttackSteps')
            guarded = attack_steps<MIN_GUARDIAN_ATTACK_STEPS if attack_steps is not None else distance<=guard_radius if distance is not None else a.get('exposure', 0)>0
            remembered_guard=node in guarded_nodes and (attack_steps<MIN_GUARDIAN_ATTACK_STEPS if attack_steps is not None else distance is None or distance<12)
            guarded=guarded or remembered_guard
            if not terrain: reason='terrain'
            elif required is None: reason='health-budget'
            elif resource.get('depleted', resource.get('amount') is not None and resource['amount']<=0): reason='depleted'
            elif remembered_guard: reason='guardian'
            elif not a['valid']: reason='route'
            elif guarded: reason='guardian'
            elif player['Hp']<required: reason='healing'
            else: reason='ready'
            evaluated.append(Approach(node,a['x'],a['y'],a['direction'],key,
                score_approach(state,a,route if route.get('attempts') else metric,recovery_seconds_per_hp),required,reason,terrain,distance,a.get('steps'),a.get('routeRisk'),attack_steps))
    rows = tuple(evaluated)
    bait_hp = entry_hp(player, largest_hit) or player['MaxHp']+1
    if focus and focus['node'] not in unavailable_bait_nodes:
        local = [a for a in rows if a.node==focus['node'] and a.reason not in ('depleted','terrain','route','health-budget')]
        if local:
            priority=min(REASON_PRIORITY[a.reason] for a in local)
            selected = select_approach([a for a in local if REASON_PRIORITY[a.reason]==priority])
            # After a failed approach, retain this node and create separation
            # before another long trip. Nearby clear approaches can mine now.
            needs_bait = selected.reason=='guardian' or (focus.get('mode')=='bait'
                and selected.guardian_attack_steps is not None and selected.guardian_attack_steps<MIN_BAIT_RETURN_STEPS)
            if needs_bait:
                alternative=nearby_ready(rows,selected.node)
                if alternative:
                    return MiningPlan('work','ready','Taking nearby ready ore instead of repeating blocked bait.',rows,alternative)
            if needs_bait and selected.guardian_distance is not None and resource_profile['baiting']:
                if player['Hp']>=bait_hp:
                    return MiningPlan('lure','guardian','Baiting at the retained node before reapproaching.',rows,selected)
                return MiningPlan('heal','healing','Recovering for the retained local bait maneuver.',rows,replace(selected,required_hp=bait_hp))
            if selected.reason in ('ready','healing'):
                return MiningPlan('work' if selected.reason=='ready' else 'heal',selected.reason,
                    'Reapproaching the retained node.' if selected.reason=='ready' else f'Recovering to {selected.required_hp} HP for the retained node.',rows,selected)
    remembered=[a for a in rows if a.reason=='guardian' and a.node not in unavailable_bait_nodes and a.node in guarded_nodes and a.guardian_distance is not None and player['Hp']>=bait_hp]
    if remembered and resource_profile['baiting']:
        alternative=nearby_ready(rows,None)
        if alternative:
            return MiningPlan('work','ready','Taking nearby ready ore before baiting a blocked node.',rows,alternative)
        return MiningPlan('lure','guardian','Drawing guardians away from a previously blocked node.',rows,select_approach(remembered))
    for reason, kind in (('ready','work'), ('guardian','lure'), ('healing','heal')):
        choices = [a for a in rows if a.reason==reason and (kind!='lure' or a.node not in unavailable_bait_nodes and resource_profile['baiting'] and a.guardian_distance is not None and player['Hp']>=bait_hp)]
        if choices:
            selected = select_approach(choices)
            if kind=='lure':return MiningPlan('lure','guardian','Drawing guardians away before another ore approach.',rows,selected)
            note = f'Recovering to {selected.required_hp} HP for the selected approach.' if kind=='heal' else 'Travelling to the selected ore approach.'
            return MiningPlan(kind,reason,note,rows,selected)
    draft = MiningPlan('wait','unavailable','',rows)
    counts = Counter(row['reason'] for row in draft.diagnostics())
    explanation = ', '.join(f"{n} {WAIT_LABELS.get(reason,reason)}" for reason,n in sorted(counts.items()))
    reason = next(iter(counts)) if len(counts)==1 else 'mixed'
    return MiningPlan('wait',reason,'Waiting: '+(explanation or 'no verified approaches')+'.',rows)

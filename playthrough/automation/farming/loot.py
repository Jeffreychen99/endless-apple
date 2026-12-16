"""Kill-local loot selection and collection, preserving uncertain-pickup exclusions."""

from __future__ import annotations

import re
from dataclasses import dataclass, replace
from collections import Counter

from playthrough.automation.farming.material_goals import goal_progress
from playthrough.automation.farming.outcomes import ActionError, ActionReason, RecoveryNeeded
from playthrough.automation.farming.runtime_support import Error, route


def drop_key(item):
    """Ground object identity for scope/exclusion, independent of stack size."""
    return item["Id"], item["X"], item["Y"]


def drop_identity(item):
    """Include stack size when quarantining an unconfirmed pickup."""
    return (*drop_key(item), item.get("Amount"))


@dataclass(frozen=True)
class KillLoot:
    map_id: int
    existing: frozenset
    center: tuple | None = None
    radius: int = 2
    remembered_only: bool = False

    @classmethod
    def from_fight(cls, snapshot, position=None):
        existing = frozenset(
            drop_key(item) for item in snapshot.get("nearby", {}).get("items", [])
        )
        return cls(snapshot["map"], existing, position)

    @classmethod
    def remembered(cls, map_id):
        return cls(map_id, frozenset(), remembered_only=True)

    def at_arrival(self, snapshot):
        if self.remembered_only or self.center is not None:
            return self
        player = snapshot["player"]
        return replace(self, center=(player["X"], player["Y"]))

    def includes(self, item):
        return self.center is not None and (
            drop_key(item) not in self.existing
            and abs(item["X"] - self.center[0]) + abs(item["Y"] - self.center[1]) <= self.radius
        )


def wanted_drop(profile, snapshot, item):
    """Optional per-hunt bag totals; missing inventory never authorizes pickup."""
    if 'lootTargets' not in profile:
        return True
    goals = [(target['id'], target['totalInBag']) for target in profile['lootTargets']]
    progress = goal_progress(snapshot, goals)
    return progress is not None and any(
        row['itemId'] == item.get('ItemId') and row['have'] < row['goal']
        for row in progress
    )


LOOT_NOTES = {
    'map-changed':'Map changed before loot could be collected.',
    'ground-unverified':'Ground items are unverified; pickup is paused.',
    'quarantine-full':'Unconfirmed pickups are awaiting reconciliation.',
    'bag-space':'Not enough free bag capacity for loot.',
    'nearby-danger':'Nearby danger prevented safe looting.',
    'health-reserve':'Low health prevented chasing the drop.',
    'no-drops':'No drops were visible at the post-kill check.',
    'inventory-unknown':'Inventory totals are unknown; material pickup is paused.',
    'goal-met':'The requested material total is already in the bag.',
    'not-requested':'Visible drops are not requested by this hunt.',
    'outside-kill-scope':'Visible drops were present before this fight or outside its kill area.',
    'pickup-uncertain':'An earlier pickup was unconfirmed; this drop is quarantined.',
    'route-deferred':'The drop has no reachable route; pickup is temporarily deferred.',
    'picked-up':'The server confirmed a pickup.',
}


def record_loot(farmer, reason, skips=None):
    decision=dict(reasonCode=reason,decisionNote=LOOT_NOTES[reason],
                  skips=[dict(reasonCode=code,count=count) for code,count in sorted((skips or {}).items())])
    if decision==getattr(farmer,'loot_decision',None):return
    farmer.loot_decision=decision
    diagnostic=getattr(farmer.host,'diagnostic',None)
    if diagnostic:diagnostic('loot',decision)
    farmer.explain('loot-'+reason,decision['decisionNote'])


def eligible_drops(farmer,snapshot,scope):
    """Explain the existing exclusion rules without weakening pickup guards."""
    candidates=[];skips=Counter()
    for item in snapshot['nearby']['items']:
        reason=None
        if not wanted_drop(farmer.profile,snapshot,item):
            goals=[(target['id'],target['totalInBag']) for target in farmer.profile.get('lootTargets',[])]
            progress=goal_progress(snapshot,goals)
            if progress is None:reason='inventory-unknown'
            elif any(row['itemId']==item.get('ItemId') for row in progress):reason='goal-met'
            else:reason='not-requested'
        elif scope is not None and not scope.includes(item) and (snapshot["map"], drop_key(item)) not in getattr(farmer, "deferred_loot", set()):reason='outside-kill-scope'
        elif farmer.drop_identity(item) in farmer.uncertain_pickups:reason='pickup-uncertain'
        elif drop_key(item) in farmer.skipped_drops:reason='route-deferred'
        if reason:skips[reason]+=1
        else:candidates.append(item)
    return candidates,skips


def collect_loot(farmer, scope=None):
    # The FSM supplies a confirmed-kill scope; standalone validation callers
    # may omit it. Reobserve identities and never replay uncertain pickups.
    initial_pickups=farmer.pickups
    for _ in range(32):
        snapshot = farmer.state(allow_low_health=True)
        if scope is not None:
            if snapshot["map"] != scope.map_id:
                record_loot(farmer,"map-changed")
                return snapshot
            scope = scope.at_arrival(snapshot)
        if not farmer.loot_available:
            record_loot(farmer,"ground-unverified")
            return snapshot  # Unknown ground snapshots cannot block safe combat.
        now = farmer.clock()
        farmer.skipped_drops = {
            key: until for key, until in farmer.skipped_drops.items() if until > now
        }
        visible_identities = {
            farmer.drop_identity(item) for item in snapshot["nearby"]["items"]
        }
        farmer.uncertain_pickups.intersection_update(visible_identities)
        if len(farmer.uncertain_pickups) >= 128:
            record_loot(farmer,"quarantine-full")
            return snapshot  # Pause looting until an identity clears; keep farming.
        visible = {(snapshot["map"], drop_key(item)) for item in snapshot["nearby"]["items"]}
        farmer.deferred_loot = getattr(farmer, "deferred_loot", set()) & visible
        if scope is not None:
            farmer.deferred_loot.update(
                (snapshot["map"], drop_key(item)) for item in snapshot["nearby"]["items"]
                if scope.includes(item)
            )
        items,skips=eligible_drops(farmer,snapshot,scope)
        player = snapshot["player"]
        if player["Hp"] < farmer.health_limits()["reserve"]:
            raise RecoveryNeeded("health-low", snapshot)
        bag = snapshot["inventory"]
        if bag["Capacity"] - bag["Weight"] < 5:
            # Eons are canonical item1 and carry no weight. Keep the existing
            # ordinary-item reserve without letting it block currency stacks.
            weighted = [item for item in items if item.get('ItemId') != 1]
            skips['bag-space'] += len(weighted)
            items = [item for item in items if item.get('ItemId') == 1]
        if not items:
            reason=skips.most_common(1)[0][0] if skips else ("picked-up" if farmer.pickups>initial_pickups else "no-drops")
            record_loot(farmer,reason,skips)
            return snapshot
        item = min(
            items,
            key=lambda i: abs(i["X"] - player["X"]) + abs(i["Y"] - player["Y"]),
        )
        # Reuse this observation for adjacent drops; walk returns a newly validated
        # arrival observation when movement is necessary.
        fresh = snapshot
        if abs(item["X"] - player["X"]) + abs(item["Y"] - player["Y"]) > 1:
            try:
                fresh = farmer.walk({"x": item["X"], "y": item["Y"]}, snapshot=snapshot)
            except Error as error:
                if not farmer.no_route(error):
                    raise
                farmer.state()
                farmer.skipped_drops[drop_key(item)] = farmer.clock() + 30
                record_loot(farmer,"route-deferred")
                route.emit(
                    {"status": "loot-skipped", "reason": "No reachable route"}
                )
                continue
        if not farmer.loot_available:
            record_loot(farmer,"ground-unverified")
            return fresh
        match = next((i for i in fresh["nearby"]["items"] if i == item), None)
        if match is None or not wanted_drop(farmer.profile, fresh, item):
            continue
        farmer.pickup_in_flight = {farmer.drop_identity(item)}
        result = farmer.action(
            "pickup", ("confirmed", "unconfirmed", "rejected"), target=item["Id"]
        )
        if (
            result["status"] == "rejected"
            and result.get("reasonCode") != ActionReason.PICKUP_UNAVAILABLE
        ):
            raise ActionError("pickup", result)
        if result["status"] == "confirmed":
            farmer.pickup_in_flight.clear()
            farmer.pickups += 1
            receipt = re.fullmatch(r"Picked up ([0-9]+)x (.+)", result.get("detail") or "")
            item_id = item.get("ItemId")
            if receipt and type(item_id) is int and item_id > 0:
                quantity, name = receipt.groups()
                materials = farmer.collected_materials
                previous = materials.get(item_id, {}).get("collected", 0)
                materials[item_id] = dict(itemId=item_id, name=name, collected=previous + int(quantity))
                farmer.publish()
            record_loot(farmer,"picked-up")
            continue
        # The engine has ended its bounded pickup wait. Re-observe inventory
        # and pending state, then quarantine this identity without replay.
        reconciled = farmer.state()
        pending = farmer.pending_state(reconciled)
        if pending.get("PendingPickup") is not None:
            raise ActionError("pickup", result)
        farmer.pickup_in_flight.clear()
        identity = farmer.drop_identity(item)
        if identity in {
            farmer.drop_identity(drop) for drop in reconciled["nearby"]["items"]
        }:
            farmer.uncertain_pickups.add(identity)
        record_loot(farmer,"pickup-uncertain")
        route.emit(
            dict(
                status="loot-skipped",
                reason="Pickup was not confirmed; item deferred without retry.",
            )
        )
    return farmer.state()


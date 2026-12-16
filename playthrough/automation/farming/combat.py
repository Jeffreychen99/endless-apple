"""Read-only target selection and one bounded fight; Check chooses subsequent work."""

from playthrough.automation.common.inventory import inventory_counts
from playthrough.automation.farming.potions import has_pending as potion_pending
from playthrough.automation.farming.health import uses_health_limits, record_fight_measurement
from playthrough.automation.farming.outcomes import ActionError, ActionReason, FightKind, FightOutcome, StateUnavailable
from playthrough.automation.farming.profiles import easy_monsters, monster_groups
from playthrough.automation.farming.runtime_support import route
from playthrough.automation.farming.telemetry import timed_activity


def configure_monsters(farmer):
    """Load primary/fallback eligibility when installing a hunt, not on each tick."""
    farmer.primary_monsters, secondary = monster_groups(farmer.profile)
    farmer.easy_monsters = easy_monsters(farmer.profile) if secondary is None else secondary


def exclude_target(farmer, target_id, seconds):
    """Reconcile, then forget a target temporarily without growing memory forever."""
    farmer.state()
    now = farmer.clock()
    farmer.blocked_targets = {
        key: until for key, until in farmer.blocked_targets.items() if until > now
    }
    farmer.blocked_targets[target_id] = now + seconds
    farmer.approach_target = None


def target(farmer, *, include_secondary=True):
    now = farmer.clock()
    farmer.blocked_targets = {
        key: until for key, until in farmer.blocked_targets.items() if until > now
    }
    nearest_ranged = farmer.kite and farmer.profile.get("nearestRangedTarget", False)
    include_secondary = include_secondary or nearest_ranged
    result = farmer.host.request(
        {
            "op": "observe",
            "section": "hunt-target",
            "target": farmer.profile["monsterDefinitionId"],
            "primaryDefinitions": list(farmer.primary_monsters),
            "preferredTarget": farmer.approach_target,
            "huntContinuation": farmer.approach_target is not None,
            "excludeTargets": list(farmer.blocked_targets),
            "opportunityDefinitions": (
                list(farmer.easy_monsters)
                if include_secondary and (not farmer.kite or "secondaryMonsters" in farmer.profile)
                else []
            ),
            "kite": farmer.kite,
            "nearestRangedTarget": nearest_ranged,
            **(
                {"minFightHp": farmer.health_limits()["start"]}
                if uses_health_limits(farmer.profile)
                else {}
            ),
        }
    )
    selection = result.get("changes") or {}
    if (
        result.get("status") != "observed"
        or selection.get("available") is not True
        or selection.get("grouped") is not True
        or selection.get("mapId") != farmer.profile["mapId"]
    ):
        raise StateUnavailable(
            "Reachable target selection is unavailable; rebuild the playtest host."
        )
    farmer.target_selection_note=selection.get("selectionNote")
    farmer.targets_present=selection.get("candidateCount",0)>0
    target = selection.get("target")
    if target is not None:
        definition = target.get("DefinitionId")
        allowed = definition in farmer.primary_monsters or (include_secondary and definition in farmer.easy_monsters)
        name = farmer.easy_monsters.get(definition, farmer.primary_monsters.get(definition))
        if not allowed or target.get("name") != name:
            raise StateUnavailable("Target selection returned an unexpected monster.")
    if target is None or target["Id"] != farmer.approach_target:
        farmer.approach_target = None
    return target


def stalled_attack_batches(farmer, target, snapshot, combat):
    """Carry the native 12-second health-progress budget across potion checks."""
    previous = getattr(farmer, 'stationary_batch', None)
    farmer.stationary_batch = None
    elapsed = combat.get('elapsedMs')
    hp = combat.get('targetHpPercent')
    if (not snapshot or not isinstance(elapsed, int) or elapsed <= 0 or type(hp) is not int
            or combat.get('attacks', 0) <= 0 or combat.get('noHealthProgressMs', 0) < elapsed
            or combat.get('targetDead') is not False or combat.get('targetId') != target['Id']
            or combat.get('definitionId') != target['DefinitionId']):
        return False
    key = (snapshot['map'], snapshot.get('scene'), target['Id'], target['DefinitionId'], hp,
           combat.get('playerX'), combat.get('playerY'), combat.get('targetX'), combat.get('targetY'))
    now = farmer.clock()
    if previous and previous[0] == key and now - previous[1] <= elapsed / 1000 + 3:
        elapsed += previous[2]
        if elapsed > 12000:
            return True
    farmer.stationary_batch = key, now, elapsed
    return False


def can_finish_before_potion(farmer, state, target):
    """Allow a few final swings at the hold while a single known enemy is losing HP."""
    threshold = farmer.profile.get("finishBeforePotionPercent")
    if not threshold:
        return False
    player = state["player"]
    hold = farmer.profile["combatPosition"]
    if ((player["X"], player["Y"]) != (hold["x"], hold["y"])
            or player["Hp"] * 4 < player["MaxHp"] * 3
            or player["Hp"] <= farmer.health_limits()["start"] + 2 * farmer.observed_largest_hit):
        return False
    health = None
    for npc in (state.get("nearby") or {}).get("npcs", []):
        if npc.get("dead"):
            continue
        if npc.get("Id") != target["Id"] and not npc.get("aggressive"):
            continue
        if type(npc.get("X")) is not int or type(npc.get("Y")) is not int:
            return False
        distance = abs(npc["X"] - player["X"]) + abs(npc["Y"] - player["Y"])
        if npc["Id"] == target["Id"]:
            if npc.get("DefinitionId") == target["DefinitionId"] and distance == 1:
                health = npc.get("HealthPercent")
        elif distance <= 8 or npc.get("followingPlayer") or npc.get("attackTargetIsPlayer"):
            return False
    if type(health) is not int or not 1 <= health <= threshold:
        return False
    key = (state["map"], state.get("scene"), target["Id"], target["DefinitionId"])
    previous = getattr(farmer, "potion_finish_attempt", None)
    now = farmer.clock()
    started = now
    if previous and previous[0] == key:
        _, started, last_health = previous
        if now - started >= 4 or health >= last_health:
            return False
    farmer.potion_finish_attempt = key, started, health
    farmer.host.diagnostic("finishing-before-potion", dict(hp=player["Hp"], targetHpPercent=health, targetId=target["Id"]))
    return True


@timed_activity("fighting")
def fight(farmer, target, allow_opportunity=True, *, snapshot=None):
    """Execute one fight/approach and return its outcome; the FSM chooses next work."""
    corner_options = None
    if farmer.profile.get("cornerMelee") and not farmer.kite:
        from playthrough.automation.farming.corners import prepare
        corner_options = prepare(farmer, target, snapshot=snapshot)
        if corner_options is None:
            return FightOutcome(FightKind.APPROACHED)
    approaching = corner_options is None and target.get("steps", 0) > 8
    farmer.approach_target = target["Id"] if approaching else None
    options = dict(huntContinuation=True, primaryDefinitions=list(farmer.primary_monsters))
    if corner_options is not None:
        options.update(corner_options)
        farmer.approach_target = target["Id"]
    accepted = (
        "confirmed",
        "approached",
        "primary-ready",
        "target-unreachable",
        "target-unavailable",
        "target-stalled",
        "fight-not-ready",
        "opportunity",
    )
    options["excludeTargets"] = [
        key for key, until in farmer.blocked_targets.items() if until > farmer.clock()
    ]
    if approaching:
        options["approachOnly"] = True
    else:
        if (
            allow_opportunity
            and target.get("DefinitionId") in farmer.primary_monsters
        ):
            options["opportunityDefinitions"] = list(farmer.easy_monsters)
    combat_potions = (bool(farmer.profile.get("combatPotionStock") or farmer.profile.get("useOwnedCombatPotions")) and not approaching
                      and target.get("DefinitionId") == farmer.profile.get("monsterDefinitionId"))
    check_potion = combat_potions
    if not approaching and options.get("holdPosition") and farmer.profile.get("fixedCornerPull") and not combat_potions:
        options["attackBatchSize"] = 12
    if combat_potions:
        options["attackBatchSize"] = 3
        if farmer.profile.get("useOwnedCombatPotions") and options.get("holdPosition"):
            options["attackBatchSize"] = 12
            policy = farmer.profile["healingPotion"]
            stock = inventory_counts(snapshot or {})
            check_potion = (stock is None or stock.get(policy["itemId"], 0) > 0
                            or potion_pending(policy, getattr(farmer, "potion_intent_path", None)))
            if check_potion:
                options["healAtMissingHp"] = policy["restoreHp"]
    try:
        result = farmer.action("fight", accepted, target=target["Id"], **options)
    except ActionError as error:
        if error.reason != ActionReason.TARGET_CONTESTED:
            raise
        farmer.exclude_target(target["Id"], 15)
        route.emit(
            dict(
                status="target-skipped",
                reason="Contested target; selecting another creature.",
            )
        )
        return FightOutcome(FightKind.UNAVAILABLE)

    status = result["status"]
    if combat_potions and status == "approached":
        combat = (result.get("changes") or {}).get("combat") or {}
        if (check_potion and combat.get("attacks", 0) > 0 and combat.get("targetId") == target["Id"]
                and combat.get("definitionId") == target["DefinitionId"] and combat.get("targetDead") is False
                and combat.get("maxHp", 0) - combat.get("hp", 0) >= farmer.profile["healingPotion"]["restoreHp"]):
            from .potions import restore_owned
            state = farmer.state()
            if (state["map"] == farmer.profile["mapId"]
                    and not (options.get("holdPosition") and can_finish_before_potion(farmer, state, target))):
                farmer.potion_finish_attempt = None
                restore_owned(farmer.host, farmer.profile["healingPotion"], state, state["player"]["MaxHp"],
                              farmer.state, combat_target=target, receipt_file=getattr(farmer, "potion_intent_path", None))
        if stalled_attack_batches(farmer, target, snapshot, combat):
            farmer.host.diagnostic('batch-stalled', dict(targetId=target['Id'], hp=combat['targetHpPercent']))
            return FightOutcome(FightKind.STALLED, target)
    else:
        farmer.stationary_batch = None
        farmer.potion_finish_attempt = None
    if status in ("approached", "primary-ready"):
        return FightOutcome(FightKind.APPROACHED)
    if status == "fight-not-ready":
        return FightOutcome(FightKind.NEEDS_RECOVERY)
    if status == "target-stalled":
        return FightOutcome(FightKind.STALLED, target)
    if status == "opportunity":
        opportunity = (result.get("changes") or {}).get("opportunityTarget") or {}
        definition = opportunity.get("DefinitionId")
        if (
            definition not in options.get("opportunityDefinitions", [])
            or opportunity.get("name") != farmer.easy_monsters.get(definition)
            or type(opportunity.get("Id")) is not int
        ):
            raise StateUnavailable(
                "Unexpected opportunistic target; no attack sent."
            )
        farmer.state()
        route.emit(
            dict(
                status="opportunity",
                reason="Clearing a nearby easy monster on the way to the target.",
            )
        )
        return FightOutcome(FightKind.OPPORTUNITY, opportunity)
    if status in ("target-unreachable", "target-unavailable"):
        farmer.exclude_target(target["Id"], 10)
        route.emit(
            dict(
                status="target-skipped",
                reason=result.get("detail")
                or "Target unavailable; choosing another reachable target.",
            )
        )
        return FightOutcome(FightKind.UNAVAILABLE)
    if approaching:
        raise StateUnavailable("An approach-only command cannot confirm a kill.")
    farmer.kills += 1
    farmer.life_kills += 1
    combat = (result.get("changes") or {}).get("combat") or {}
    if combat.get("ownKillingBlow") is True and combat.get("experienceDelta") == 0:
        farmer.kills_without_exp = getattr(farmer, "kills_without_exp", 0) + 1
    definition = combat.get("definitionId") or target.get("DefinitionId")
    if type(definition) is int:
        name = farmer.primary_monsters.get(definition) or farmer.easy_monsters.get(definition)
        row = farmer.kills_by_enemy.setdefault(
            definition, dict(definitionId=definition, name=name or f"Enemy {definition}", kills=0)
        )
        row["kills"] += 1
    if farmer.hunt_manager:
        farmer.hunt_manager.trial(farmer.profile)["kills"] += 1
    confirmed = getattr(farmer, 'on_confirmed_kill', None)
    if confirmed is not None:
        confirmed(dict(target, DefinitionId=definition))
    coordinates = (combat.get("targetX"), combat.get("targetY"))
    position = coordinates if all(type(v) is int for v in coordinates) else None
    return FightOutcome(FightKind.KILLED, target, kill_position=position)


def record_result(farmer, operation, fields, result):
    """Retain damage evidence before rejected/interrupted outcomes propagate."""
    if operation == "fight":
        from playthrough.automation.farming.corners import remember_overrun
        remember_overrun(farmer, fields, result)
    combat_diagnostics = (result.get("changes") or {}).get("combat") or {}
    if operation == "fight" and not fields.get("approachOnly"):
        if (
            type(combat_diagnostics.get("maxHp")) is int
            and combat_diagnostics["maxHp"] != farmer.max_hp
        ):
            if farmer.hunt_manager:
                trial = farmer.hunt_manager.trial(farmer.profile)
                trial["mixedBuildFights"] = trial.get("mixedBuildFights", 0) + 1
        else:
            record_fight_measurement(farmer.fight_measurements, result)
    if type(combat_diagnostics.get("fightDamage")) is int:
        farmer.observed_fight_loss = max(
            farmer.observed_fight_loss, combat_diagnostics["fightDamage"]
        )
    # Session-wide history includes travel and unrelated monsters; use fight-scoped evidence.
    fight_hit = combat_diagnostics.get("fightLargestHit", combat_diagnostics.get("largestHit"))
    if type(fight_hit) is int:
        farmer.observed_largest_hit = max(farmer.observed_largest_hit, fight_hit)
    if farmer.hunt_manager:
        trial = farmer.hunt_manager.trial(farmer.profile)
        trial["liveMaxDamageHp"] = farmer.observed_fight_loss
        trial["liveLargestHitHp"] = farmer.observed_largest_hit


def restore_evidence(farmer, trial):
    """Reconnect and hunt adoption restore the same build-scoped damage evidence."""
    farmer.fight_measurements = trial["fightMeasurements"]
    samples = farmer.fight_measurements.values()
    farmer.observed_largest_hit = (
        trial["liveLargestHitHp"] if "liveLargestHitHp" in trial
        else max((sample.get("largestHitHp", 0) for sample in samples), default=0)
    )
    farmer.observed_fight_loss = (
        trial["liveMaxDamageHp"] if "liveMaxDamageHp" in trial
        else max((sample["maxDamageHp"] for sample in samples), default=0)
    )

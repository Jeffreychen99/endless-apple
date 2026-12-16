"""Safe resting and spawn observation; never stand merely because a wait ended."""

from playthrough.automation.common.observations import has_pending
from playthrough.automation.farming.decisions import plan_rest
from playthrough.automation.farming.health import pull_health_floor, uses_health_limits
from playthrough.automation.farming.outcomes import HealthBudgetExceeded, RecoveryNeeded
from playthrough.automation.farming.runtime_support import route
from playthrough.automation.farming.telemetry import timed_activity


def has_threats(snapshot):
    # The native controller owns threat identity, range and recent-hit evidence.
    # Visible aggressive creatures are not necessarily an immediate danger.
    danger=(snapshot.get("safety") or {}).get("immediateDanger")
    if type(danger) is bool:
        return danger
    # Older hosts cannot prove separation; keep the conservative fallback.
    return any(
        npc.get("aggressive") and not npc["dead"]
        for npc in snapshot["nearby"]["npcs"]
    )


def can_finish_seated_tick(farmer, snapshot, checked_seat, limits):
    """A distant idle spawn can briefly invalidate a previously safe seat."""
    player = snapshot['player']
    if (not farmer.profile.get('fixedCornerPull') or not farmer.profile.get('emergencyMelee')
            or not player.get('Sitting') or snapshot['map'] != farmer.profile['mapId']
            or checked_seat != (snapshot['map'], player['X'], player['Y'], player['Hp'])
            or player['Hp'] <= limits['start'] + farmer.observed_largest_hit
            or (snapshot.get('safety') or {}).get('immediateDanger') is not False):
        return False
    living = [n for n in (snapshot.get('nearby') or {}).get('npcs', [])
              if n.get('aggressive') and not n.get('dead')]
    if not living or not all(n.get('DefinitionId') in farmer.primary_monsters
            and n.get('followingPlayer') is False and n.get('attackTargetIsPlayer') is False
            and type(n.get('X')) is int and type(n.get('Y')) is int
            and abs(n['X'] - player['X']) + abs(n['Y'] - player['Y']) >= 11 for n in living):
        return False
    from playthrough.automation.routing.costs import CostModel
    entry = CostModel().metadata(snapshot['map'])
    return entry is not None and entry[2].trap_tiles == frozenset()


@timed_activity("healing")
def recover(farmer, snapshot, full=False, resume=False, *, for_pull=False):
    """The only healing routine, usable both on the hunt and before relocation."""
    limits = farmer.health_limits()
    plan = plan_rest(
        snapshot["player"]["Hp"], snapshot["player"]["MaxHp"], limits,
        policy_enabled=uses_health_limits(farmer.profile), full=full, resume=resume,
    )
    if plan.budget_exceeded:
        raise HealthBudgetExceeded(
            "Observed damage exceeds the hunt recovery budget "
            f"(reserve {limits['reserve']}, resume {limits['resume']}); "
            "a validated alternative or an explicit stop is required."
        )
    target_health = plan.target_hp
    if for_pull:
        target_health = pull_health_floor(farmer.profile, limits, snapshot["player"], farmer.flow.healing_to_resume)
        if snapshot["player"]["Hp"] >= target_health:
            return snapshot
    elif not plan.needed:
        return snapshot  # Check decides whether there is actual work to stand for.
    farmer.explain("healing", f"Healing in place to {target_health} HP before resuming.")
    started_at = farmer.clock()
    farmer.recovery_started = started_at
    previous_health = snapshot["player"]["Hp"]
    last_healing = started_at
    posture_requested = snapshot["player"]["Sitting"]
    unsuitable_since = None
    checked_seat = None
    seated_since = None
    rest_before_potion = farmer.profile.get('restBeforePotionSeconds', 0)
    try:
        while True:
            player = snapshot["player"]
            if player["Hp"] < previous_health or farmer.has_threats(snapshot):
                # Native escape has yielded the character to the farmer for own-kill loot.
                # An observe-only retry would leave that handoff active while enemies hit us.
                if (snapshot.get("emergency-loot") is True and snapshot["map"] == farmer.profile["mapId"]
                        and (snapshot.get("pending") or {}).get("controllerActivity") == "Idle"
                        and not has_pending(snapshot["pending"])):
                    if farmer.deferred_loot and player["Hp"] > limits["start"]:
                        from playthrough.automation.farming.loot import KillLoot
                        snapshot = farmer.loot(KillLoot.remembered(snapshot["map"]))
                    if (snapshot.get("emergency-loot") is True and farmer.has_threats(snapshot)
                            and (snapshot.get("pending") or {}).get("controllerActivity") == "Idle"
                            and not has_pending(snapshot["pending"])):
                        farmer.action("recover", ("recovering",), mapId=snapshot["map"], recoveryIntent="heal")
                        raise route.SafetyRetreat("Returning control to native escape after emergency loot.")
                raise RecoveryNeeded("danger", snapshot)
            if player["Hp"] >= target_health:
                return snapshot
            if has_pending(snapshot.get("pending") or {}):
                raise RecoveryNeeded("rest-ownership", snapshot)
            safe_to_sit = farmer.safe_rest_site(snapshot)
            # A distant enemy can rule out sitting while still leaving time for
            # an owned potion at a surveyed, trap-free defensive hold.
            hold = farmer.profile.get('combatPosition')
            at_hold = (for_pull and hold and snapshot['map'] == farmer.profile['mapId']
                       and (player['X'], player['Y']) == (hold['x'], hold['y']))
            standing_dose = False
            if (farmer.profile.get('healingPotion') and not farmer.profile.get('restPotionCooldownSeconds')
                    and at_hold and not safe_to_sit):
                from playthrough.automation.routing.costs import CostModel
                entry = CostModel().metadata(snapshot['map'])
                standing_dose = entry is not None and entry[2].trap_tiles == frozenset()
            if safe_to_sit and player['Sitting']:
                checked_seat = (snapshot['map'], player['X'], player['Y'], player['Hp'])
                if seated_since is None:
                    seated_since = farmer.clock()
            else:
                seated_since = None
            rest_first = (rest_before_potion and safe_to_sit and player['Hp'] > limits['start']
                          and (seated_since is None or farmer.clock() - seated_since < rest_before_potion))
            if at_hold and not safe_to_sit and player['Hp'] > limits['start']:
                from playthrough.automation.farming.areas import post_kill_rest_window
                if post_kill_rest_window(farmer, snapshot, allow_distant=True) and farmer.clock()-farmer.last_kill_at[1] < 16:
                    farmer.explain("seeking-rest", "Waiting at the cleared hold for the recent-hit guard to settle.")
                    previous_health = player['Hp']
                    farmer.host.cancelled.wait(1)
                    snapshot = farmer.state(at_hunt=False, allow_low_health=True)
                    continue
                from playthrough.automation.farming.corners import can_defend_hold
                if can_defend_hold(farmer, snapshot, select=True):
                    farmer.explain("defending-hold", "A reachable enemy interrupted resting. Rechecking it from the hold.")
                    return snapshot
            if farmer.profile.get('healingPotion') and (standing_dose or (safe_to_sit and not rest_first)):
                from playthrough.automation.farming.potions import restore
                restored=restore(farmer,snapshot,player["MaxHp"] if for_pull else target_health)
                if restored is not None:
                    snapshot=restored
                    previous_health=restored['player']['Hp']
                    posture_requested=restored['player']['Sitting']
                    last_healing=farmer.clock()
                    continue  # Recheck danger, target HP and inventory before another use.
            if safe_to_sit:
                unsuitable_since = None
                farmer.explain("healing", f"Healing in place to {target_health} HP before resuming.")
                if not player["Sitting"] and not posture_requested:
                    farmer.action("sit", mapId=snapshot["map"])
                    posture_requested = True
                    last_healing = farmer.clock()
                if player["Hp"] > previous_health:
                    last_healing = farmer.clock()
                elif farmer.clock() - last_healing >= 120:
                    if player["Sitting"]:
                        farmer.action("stand", mapId=snapshot["map"])
                    farmer.action("sit", mapId=snapshot["map"])
                    last_healing = farmer.clock()
                    route.emit(
                        dict(
                            status="recovery-recheck",
                            reason="Healing stalled; posture renewed.",
                        )
                    )
            else:
                if unsuitable_since is None:
                    unsuitable_since = farmer.clock()
                if (for_pull and farmer.clock() - unsuitable_since < 18
                        and can_finish_seated_tick(farmer, snapshot, checked_seat, limits)):
                    # Keep the current posture for at most one regeneration tick.
                    # This never authorizes a new sit, dose or combat action.
                    farmer.explain("finishing-rest", "Watching a distant spawn while finishing one seated heal.")
                    farmer.host.cancelled.wait(.25)
                    snapshot = farmer.state(at_hunt=False, allow_low_health=True)
                    continue
                checked_seat = None
                farmer.explain("seeking-rest", "Current tile is unsuitable for resting; finding safe ground.")
                if farmer.clock() - unsuitable_since >= 3:
                    # The controller owns terrain/threat-aware escape. Do not
                    # sit on an unsafe tile or invent a fixed recovery route.
                    farmer.action("recover", ("recovering",), mapId=snapshot["map"], recoveryIntent="heal")
                    raise route.SafetyRetreat("Native recovery is finding a safe resting tile.")
            previous_health = player["Hp"]
            # A spawn can cross the band from six to four tiles in under a
            # second. React before native idle escape takes the player away.
            watching = (at_hold and farmer.profile.get('fixedCornerPull')
                        and farmer.profile.get('emergencyMelee') and not farmer.flow.healing_to_resume
                        and player['Hp'] * 10 >= player['MaxHp'] * 7)
            farmer.host.cancelled.wait(.25 if watching else 1)
            snapshot = farmer.state(at_hunt=False, allow_low_health=True)
    finally:
        farmer.rest_seconds += farmer.clock() - started_at
        farmer.recovery_started = None


def safe_rest_site(farmer, state):
    player = state["player"]
    command = {"op": "observe", "section": "rest-site"}
    hold = farmer.profile.get("combatPosition")
    if (hold and farmer.profile.get("fixedCornerPull") and farmer.profile.get("emergencyMelee")
            and state["map"] == farmer.profile["mapId"]
            and (player["X"], player["Y"]) == (hold["x"], hold["y"])
            and player["Hp"] > farmer.health_limits()["start"] + farmer.observed_largest_hit):
        command.update(holdPosition=True, mapId=state["map"], x=player["X"], y=player["Y"])
    result = farmer.host.request(command)
    site = result.get("changes") or {}
    return (
        result.get("status") == "observed"
        and site.get("safe") is True
        and site.get("mapId") == state["map"]
        and (site.get("x"), site.get("y")) == (player["X"], player["Y"])
    )


def settling_kill(farmer, snapshot, health_floor):
    recent = getattr(farmer, 'last_kill_at', None)
    npcs = snapshot.get('nearby', {}).get('npcs')
    return (recent is not None and recent[0] == snapshot['map'] and farmer.clock() - recent[1] < 3
            and snapshot['player']['Hp'] > health_floor and isinstance(npcs,list)
            and all(n.get('dead') is True for n in npcs))


@timed_activity("waiting")
def wait_for_spawn(farmer, seconds=30):
    """Wait seated on safe ground; target checks/timeouts never request standing."""
    snapshot = farmer.state()
    limits = farmer.health_limits()
    healing = snapshot["player"]["Hp"] <= limits["start"]
    farmer.wait_started = farmer.clock()
    wait_deadline = farmer.wait_started + seconds
    previous_hp = snapshot["player"]["Hp"]
    try:
        while True:
            sitting = snapshot["player"]["Sitting"]
            health = snapshot["player"]["Hp"]
            if health < previous_hp:
                raise RecoveryNeeded("danger", snapshot)
            if farmer.has_threats(snapshot):
                # A slain attacker's last hit briefly outlives its NPC. Reobserve
                # without moving or sitting while the native danger guard stays active.
                if settling_kill(farmer, snapshot, limits["start"]):
                    farmer.host.cancelled.wait(.25)
                    snapshot = farmer.state()
                    continue
                raise RecoveryNeeded("danger", snapshot)
            previous_hp = health
            target = farmer.target()
            ready = (
                health >= limits["resume"] if healing else health > limits["start"]
            )
            if target is not None and ready:
                farmer.explain("target-ready", "A reachable enemy is available; checking before hunting.")
                return target
            safe = farmer.safe_rest_site(snapshot)
            auction = getattr(farmer, "auction", None)
            if safe and auction is not None and auction.tick(farmer.host):
                snapshot = farmer.state()
                continue
            if safe and not sitting:
                farmer.action("sit")
            elif not safe and sitting:
                farmer.action("stand")
            if farmer.clock() >= wait_deadline:
                return None
            remaining = wait_deadline - farmer.clock()
            farmer.host.cancelled.wait(min(2, max(0, remaining)))
            if farmer.clock() >= wait_deadline:
                farmer.ensure_running()
                return None  # The caller immediately obtains fresh state and a target.
            snapshot = farmer.state()
    finally:
        farmer.wait_seconds += farmer.clock() - farmer.wait_started
        farmer.wait_started = None

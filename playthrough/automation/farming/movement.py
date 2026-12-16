"""Verified movement, positioning observations and bounded stuck correction."""

from playthrough.automation.farming.areas import ready_to_pull
from playthrough.automation.farming.decisions import coordinates, is_adjacent_step
from playthrough.automation.farming.outcomes import ActionError, ActionReason, ReconciledMovement, RecoveryNeeded, StateUnavailable
from playthrough.automation.farming.runtime_support import Error, route


def reset_positioning(farmer, *, cooldown_until=None, reset_timers=False):
    """Release a positioning goal; preserve its timing unless explicitly reset."""
    farmer.position_candidate = None
    farmer.position_active = False
    if reset_timers:
        farmer.position_check_at = farmer.position_cooldown = 0
    if cooldown_until is not None:
        farmer.position_cooldown = cooldown_until


def walk(farmer, point, *, snapshot=None):
    snapshot = farmer.state() if snapshot is None else farmer.state(snapshot=snapshot)
    destination = point["x"], point["y"]
    for attempt in range(2):
        if coordinates(snapshot["player"]) == destination:
            return snapshot
        result = farmer.action("walk", ("arrived", "blocked", "unconfirmed"), **point)
        if result.get("status") == "arrived":
            snapshot = farmer.state()
            if coordinates(snapshot["player"]) != destination:
                raise RecoveryNeeded("movement-unsettled", snapshot)
            return snapshot
        confirmation = (result.get("changes") or {}).get("movement") or {}
        refused = (
            confirmation.get("cause") == ActionReason.POSITION_REFUSED
            and confirmation.get("settled") is True
            and confirmation.get("mapId") == farmer.profile["mapId"]
            and all(
                type(confirmation.get(k)) is int
                for k in ("x", "y", "attemptedX", "attemptedY")
            )
        )
        if refused or result.get("status") == "unconfirmed":
            refreshed = farmer.state()
            diagnostics = farmer.pending_state(refreshed)
            settled = (
                all(
                    diagnostics.get(k) is False
                    for k in ("MovePending", "TransitionPending", "PosturePending")
                )
                and diagnostics.get("controllerAction") is None
            )
            matches = not refused or coordinates(refreshed["player"]) == (confirmation["x"], confirmation["y"])
            if settled and matches:
                snapshot = refreshed
                if coordinates(snapshot["player"]) == destination:
                    return snapshot
                farmer.reconciliation.movement_failed(refreshed)
                if attempt == 0:
                    route.emit({"status": "movement-retry", "attempt": 1, **point})
                    continue
                raise ReconciledMovement(
                    "Movement retry ended at a settled position; choosing a fresh approach."
                )
        raise ActionError("walk", result)


def no_route(error):
    return isinstance(error, ReconciledMovement) or (
        isinstance(error, ActionError)
        and error.operation == "walk"
        and error.reason == ActionReason.NO_ROUTE
    )


def positioning_destination(farmer, snapshot=None):
    """Observe/confirm an exploration goal without standing or moving."""
    now = farmer.clock()
    if now < farmer.position_check_at or now < farmer.position_cooldown:
        return None
    farmer.position_check_at = now + (0 if farmer.position_active else 10)
    snapshot = farmer.state() if snapshot is None else snapshot
    if snapshot["player"]["Hp"] < farmer.health_limits()["resume"]:
        return None
    result = farmer.host.request(
        {
            "op": "observe",
            "section": "hunt-position",
            "kite": farmer.kite,
            "opportunityDefinitions": list(farmer.primary_monsters),
        }
    )
    positioning = result.get("changes") or {}
    destination = positioning.get("position")
    if (
        result.get("status") != "observed"
        or positioning.get("mapId") != farmer.profile["mapId"]
        or not destination
    ):
        if farmer.position_active and positioning.get("mode") != "explore":
            farmer.position_cooldown = now + 20
        farmer.reset_positioning()
        return None
    if (
        any(
            type(destination.get(k)) is not int
            for k in ("x", "y", "nextX", "nextY", "steps")
        )
        or not is_adjacent_step(snapshot["player"], destination, x="nextX", y="nextY")
    ):
        raise StateUnavailable("Invalid positioning step; no movement sent.")
    goal = (destination["x"], destination["y"])
    if not farmer.position_active:
        if positioning.get("mode") != "explore" and farmer.position_candidate != goal:
            farmer.position_candidate = goal
            return None  # Moving activity clusters need confirmation; committed exploration does not.
        farmer.position_active = True
        farmer.position_check_at = now
    return destination


def reposition(farmer, destination=None, *, snapshot=None):
    if destination is None:
        destination = farmer.positioning_destination()
    if destination is None:
        return False
    snapshot = farmer.state() if snapshot is None else farmer.state(snapshot=snapshot)
    player = snapshot["player"]
    if (
        not ready_to_pull(farmer, player)
        or not is_adjacent_step(player, destination, x="nextX", y="nextY")
    ):
        farmer.reset_positioning(cooldown_until=farmer.clock() + 20)
        return False  # A queued step became stale; Check will choose fresh work.
    now = farmer.clock()
    if snapshot["player"]["Sitting"]:
        farmer.action("stand")
        snapshot = None  # A posture mutation ends the read-only snapshot's lifetime.
    try:
        point = {"x": destination["nextX"], "y": destination["nextY"]}
        if farmer.profile.get("fixedCornerPull"):
            point.update(directStep=True,useDash=False)
        farmer.walk(point, snapshot=snapshot)
    except Error as error:
        if not farmer.no_route(error):
            raise
        if farmer.profile.get("fixedCornerPull") and not getattr(farmer, "area_return_pending", False):
            # The fixed scout has a separate timer. Reobserve actors before its
            # next attempt. Target checks and a guarded return still run first.
            farmer.area_scout_after = now + 20
            farmer.area_refresh_after = 0
        farmer.reset_positioning(cooldown_until=now + 20)
        farmer.state()
        return False
    route.emit(
        {
            "status": "repositioning",
            "x": destination["x"],
            "y": destination["y"],
            "steps": destination["steps"],
        }
    )
    return True


def unstick(farmer, target_id):
    """Defer the stalled objective and permit one settled, legal correction step."""
    farmer.exclude_target(target_id, 15)
    farmer.unstuck_attempts += 1
    result = farmer.host.request({"op": "observe", "section": "hunt-unstuck"})
    recovery = result.get("changes") or {}
    if (
        result.get("status") != "observed"
        or recovery.get("mapId") != farmer.profile["mapId"]
    ):
        raise StateUnavailable(
            "Unstuck observation is unavailable; rebuild the playtest host."
        )
    point = recovery.get("position")
    if point is not None:
        fresh = farmer.state()
        pending = farmer.pending_state(fresh)
        if any(
            pending.get(k)
            for k in ("MovePending", "TransitionPending", "PosturePending")
        ):
            return
        player = fresh["player"]
        if not is_adjacent_step(player, point):
            raise StateUnavailable("Invalid unstuck step; no movement sent.")
        if player["Hp"] <= farmer.health_limits()["start"]:
            return  # The next CHECK resumes healing before any correction move.
        if player["Sitting"]:
            farmer.action("stand")
        try:
            farmer.walk(point)
        except Error as error:
            if not farmer.no_route(error):
                raise
    route.emit(
        {
            "status": "unstuck",
            "targetId": target_id,
            "attempt": farmer.unstuck_attempts,
            "reason": "Stalled target deferred; selecting a fresh route.",
        }
    )

"""Machine-readable action results and explicit farming decisions."""

from __future__ import annotations

from dataclasses import dataclass
from enum import Enum

from playthrough.automation.farming.runtime_support import Error


class ActionReason(str, Enum):
    ENGINE_BUSY = "engine-busy"
    NO_ROUTE = "route-unreachable"
    POSITION_REFUSED = "position-refused"
    TARGET_CONTESTED = "target-contested"
    PICKUP_UNAVAILABLE = "pickup-unavailable"
    PICKUP_UNCONFIRMED = "pickup-unconfirmed"


class ActionError(Error):
    def __init__(self, operation, result):
        self.operation = operation
        self.status = result.get("status")
        self.reason = result.get("reasonCode")
        self.changes = result.get("changes") or {}
        self.detail = result.get("detail") or ""
        super().__init__(
            f"{operation} was not confirmed; no replay ({self.status}): {self.detail}"
        )


class ReconciledMovement(Error):
    """A refused move with a fresh settled position; its objective may be skipped."""


class FightKind(str, Enum):
    KILLED = "killed"
    APPROACHED = "approached"
    UNAVAILABLE = "unavailable"
    NEEDS_RECOVERY = "needs-recovery"
    OPPORTUNITY = "opportunity"
    STALLED = "stalled"


@dataclass(frozen=True)
class FightOutcome:
    kind: FightKind
    target: dict | None = None
    kill_position: tuple | None = None

    def __bool__(self):
        """Only a confirmed kill is truthy; attempted fights never earn kill credit."""
        return self.kind == FightKind.KILLED


class StopReason(str, Enum):
    USER = "user"
    DURATION = "duration"
    GOAL = "goal"
    FAILURE = "failure"
    VERIFICATION = "verification-required"


class RunStopped(Error):
    def __init__(self, reason):
        self.reason = reason
        super().__init__(
            "Requested duration ended."
            if reason == StopReason.DURATION
            else "Material goals reached." if reason == StopReason.GOAL else "Stopped by user."
        )


class RecoveryNeeded(Error):
    """A verified condition requiring observation/recovery, not a stopped run."""

    def __init__(self, reason, snapshot=None):
        self.reason = reason
        self.snapshot = snapshot
        super().__init__(reason)


class HealthBudgetExceeded(Error):
    """Observed damage cannot fit the current hunt's unchanged recovery budget."""


class StateUnavailable(Error):
    """World data cannot support actions yet; remain connected and re-observe."""


class StartupTimeout(Error):
    """World readiness expired without an explicit login refusal or server notice."""


class SessionRefreshNeeded(Error):
    """A known observation failure can be reconciled through a fresh world login."""


RECOVERABLE_ACTIONS = frozenset({"walk", "fight", "sit", "stand", "pickup"})
RECOVERABLE_STATUSES = frozenset({"blocked", "unconfirmed", "stopped", "busy", "rejected"})
RECOVERABLE_REJECTIONS = frozenset({
    "engine-busy", "route-unreachable", "position-refused", "target-contested",
    "pickup-unavailable", "scene-not-ready", "map-changed", "health-low",
    "player-dead", "health-policy-invalid", "inventory-unverified", "experience-unavailable",
})


def recoverable_action(error):
    """Unknown pre-dispatch refusals remain errors rather than silent retry loops."""
    return (
        error.operation in RECOVERABLE_ACTIONS
        and error.status in RECOVERABLE_STATUSES
        and (error.status != "rejected" or error.reason in RECOVERABLE_REJECTIONS)
    )


def engine_busy(result):
    return result.get("status") == "busy" or result.get("reasonCode") == ActionReason.ENGINE_BUSY

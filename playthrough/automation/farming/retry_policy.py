"""Pure session-failure classification and capped reconnect backoff."""

from __future__ import annotations

from dataclasses import dataclass


def startup_retry_delay(attempts, remaining, *, continuous=False):
    delays = (5, 15, 30, 60) if continuous else (5, 15, 30)
    if not continuous and attempts >= len(delays):
        return None
    delay = delays[min(attempts, len(delays) - 1)]
    return delay if remaining > delay + 60 else None


def retry_delay(event, pending, retries, remaining, stopped=False, *, continuous=False):
    """Retry only a classified session failure, after fully releasing its host."""
    eligible = isinstance(event, dict) and (
        event.get("sessionRetryable") is True
        or (
            event.get("networkRetryable") is True
            and event.get("networkError")
            in (
                "NetworkDown",
                "NetworkUnreachable",
                "HostUnreachable",
                "HostNotFound",
                "TryAgain",
            )
        )
    )
    if (
        stopped
        or not eligible
        or event.get("status") not in ("failed", "verification-required")
        or pending
        not in (
            (None, "observe", "walk", "fight", "sit", "stand", "pickup")
            if continuous
            else (None, "observe", "walk", "fight", "sit", "stand")
        )
    ):
        return None
    return startup_retry_delay(retries, remaining, continuous=continuous)


@dataclass(frozen=True)
class SessionFailure:
    terminal: dict | None
    pending_operation: str | None
    server_notice: bool = False
    startup_timeout: bool = False
    refresh_needed: bool = False
    retry_candidate: bool = False


@dataclass(frozen=True)
class RetryPlan:
    delay: int | None
    startup: bool = False


def plan_session_retry(failure, *, startup_attempts, reconnects, remaining):
    """Classify only after the previous host has released its connection."""
    terminal = failure.terminal or {}
    startup = not failure.server_notice and (
        failure.startup_timeout
        or terminal.get("startupRetryable") is True
        or terminal.get("portRetryable") is True
        or terminal.get("status") == "invalid-initialization"
    )
    if startup:
        return RetryPlan(startup_retry_delay(startup_attempts, remaining, continuous=True), startup=True)
    event = (
        dict(status="failed", sessionRetryable=True)
        if failure.refresh_needed and not failure.server_notice else failure.terminal
    )
    # A classified dead connection can fail between commands too. The operation
    # allowlist below still prevents replay of unsupported uncertain mutations.
    return RetryPlan(retry_delay(
        event, failure.pending_operation, reconnects, remaining,
        failure.server_notice or not (failure.retry_candidate or failure.refresh_needed
            or terminal.get("status") in ("failed","verification-required")),
        continuous=True,
    ))


def likely_respawn(previous, current):
    """Infer a missed respawn after a movement or combat confirmation timeout."""
    before, after = (previous or {}).get("player") or {}, current.get("player") or {}
    return bool(
        current.get("ready") and previous and previous.get("map") != current.get("map")
        and before.get("Hp", 0) > 0 and after.get("MaxHp", 0) > 0
        and 0 < after.get("Hp", 0) <= after["MaxHp"] * 0.25
    )

"""Reconnect timing shared by session owners; never classifies retry safety.

Call only after the old host has released ownership and the activity has
classified the disconnect. Delay calculation does not authorize a retry.
"""


def reconnect_backoff(failures, remaining=float("inf"), *, random_fraction=0.5):
    """Capped exponential delay; inject jitter for deterministic offline tests."""
    base = min(60, 5 * 2 ** min(max(0, failures), 4))
    delay = min(60, base * (0.8 + 0.4 * max(0, min(1, random_fraction))))
    return delay if remaining > delay + 60 else None

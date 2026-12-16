"""Deterministic hunt ranking and sustained contention decisions; no game mutations."""

import time


def key(profile):
    ids = sorted(
        x["id"]
        for x in profile.get("primaryMonsters", [])
        or [{"id": profile["monsterDefinitionId"]}]
    )
    return str(profile["mapId"]) + ":" + ",".join(map(str, ids))


def rate(profile):
    # Explicit selected hunts have no measured benchmark yet. Unknown yield
    # cannot outrank a measured hunt, and must not crash recovery or selection.
    b = profile.get("benchmark") or {}
    return max(0, b.get("expGained", 0)) * 60 / max(1, b.get("seconds", 0))


def travel_score(profile, transitions):
    """Five-minute payoff horizon, allowing 30 seconds per map transition."""
    return rate(profile) * 300 / (300 + 30 * transitions)


def best_hunt(ranked):
    """Choose the highest score with a stable hunt-identity tie break in one pass."""
    best = min(ranked, key=lambda row: (-row[0], row[1]), default=None)
    return dict(best[2]) if best is not None else None


class Competition:
    def __init__(self, saved=None, clock=time.time):
        self.clock = clock
        self.saved = saved or {}
        self.reset()

    def reset(self):
        self.arrived = self.clock()
        self.crowded_since = None
        self.recent = []
        self.last_sample = None

    def observe(self, identity, population, unavailable):
        now = self.clock()
        entry = self.saved.setdefault(identity, {"peak": 0, "cooldownUntil": 0})
        entry["peak"] = max(entry.get("peak", 0), population["alive"])
        # A current failed primary selection corroborates lack of available targets.
        self.recent = [(t, v) for t, v in self.recent if now - t <= 60]
        self.recent.append((now, bool(unavailable)))
        gap = self.last_sample is not None and now - self.last_sample > 45
        self.last_sample = now
        crowded = entry["peak"] > 0 and population["competitors"] > 0.5 * entry["peak"]
        if not crowded or gap:
            self.crowded_since = None
        if crowded and self.crowded_since is None:
            self.crowded_since = now
        corroborated = (
            len(self.recent) >= 3
            and sum(v for _, v in self.recent) / len(self.recent) >= 0.5
        )
        # Warm up each visit, and require sustained crowding rather than one packet.
        return (
            now - self.arrived >= 90
            and self.crowded_since is not None
            and now - self.crowded_since >= 60
            and corroborated
        )

    def alternatives(self, current, profiles, route_steps):
        from playthrough.automation.farming.profiles import compatible_build

        now = self.clock()
        ranked = []
        current_key = key(current)
        for profile in profiles:
            identity = key(profile)
            if (
                identity == current_key
                or profile["mapId"] == current["mapId"]
                or not compatible_build(current["build"], profile["build"])
            ):
                continue
            if self.saved.get(identity, {}).get("cooldownUntil", 0) > now:
                continue
            try:
                steps = route_steps(current["mapId"], profile["mapId"])
            except (ValueError, RuntimeError, OSError):
                continue
            score = travel_score(profile, len(steps))
            ranked.append((score, identity, profile))
        return [p for _, _, p in sorted(ranked, key=lambda row: (-row[0], row[1]))]

    def departed(self, identity):
        self.saved.setdefault(identity, {"peak": 0})["cooldownUntil"] = (
            self.clock() + 600
        )
        self.reset()

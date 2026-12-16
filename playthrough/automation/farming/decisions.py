"""Pure farming decisions; these helpers never observe the host or send commands."""

from dataclasses import dataclass
from enum import Enum


class HealingMode(str, Enum):
    NORMAL = "normal"
    RESUME = "resume"
    FULL = "full"


@dataclass(frozen=True)
class RestPlan:
    target_hp: int
    needed: bool
    budget_exceeded: bool


def healing_mode(limits, *, policy_enabled, travelling=False, forced=False):
    if policy_enabled and limits["start"] >= limits["resume"]:
        return HealingMode.FULL
    return HealingMode.RESUME if travelling or forced else HealingMode.NORMAL


def plan_rest(hp, maximum, limits, *, policy_enabled, full=False, resume=False):
    target = maximum if full else limits["resume"]
    trigger = target if full or resume else limits["start"]
    inclusive = policy_enabled and not (full or resume)
    return RestPlan(
        target_hp=target,
        needed=hp < trigger or (inclusive and hp == trigger),
        budget_exceeded=policy_enabled and limits["start"] >= limits["resume"] and not (full or resume),
    )


def can_start_fight(hp, limits, *, policy_enabled):
    return hp > limits["start"] or (not policy_enabled and hp == limits["start"])


def coordinates(player):
    return player["X"], player["Y"]


def is_adjacent_step(player, point, *, x="x", y="y"):
    return all(type(point.get(key)) is int for key in (x, y)) and (
        abs(point[x] - player["X"]) + abs(point[y] - player["Y"]) == 1
    )

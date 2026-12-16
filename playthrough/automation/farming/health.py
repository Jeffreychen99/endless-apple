"""Pure hunt-health calibration and bounded per-monster measurement aggregates."""

import math

from playthrough.automation.farming.runtime_support import Error


def derive_health_policy(profile, trial, evidence, *, resume_percent=50):
    if (
        trial.get("status") != "completed"
        or trial.get("mapId") != profile["mapId"]
        or trial.get("build") != profile["build"]
        or trial.get("kills", 0) < 3
        or trial.get("seconds", 0) < 120
    ):
        raise Error(
            "Health policy requires a matching completed 2-minute/3-kill trial."
        )
    maximum = profile["build"]["maxHp"]
    measurements = trial.get("fightMeasurements")
    if not isinstance(measurements, dict) or not measurements:
        raise Error(
            "Per-fight damage measurements required; minimum HP alone is insufficient."
        )
    checked = {}
    for definition, sample in measurements.items():
        if (
            not str(definition).isdigit()
            or int(definition) <= 0
            or not isinstance(sample, dict)
            or any(
                type(sample.get(k)) is not int or sample[k] < 0
                for k in (
                    "attempts",
                    "confirmedKills",
                    "maxDamageHp",
                    "largestHitHp",
                    "totalDurationMs",
                    "maxDurationMs",
                )
            )
            or not 0 <= sample["confirmedKills"] <= sample["attempts"]
            or sample["attempts"] == 0
            or sample["largestHitHp"] > sample["maxDamageHp"]
            or sample["maxDurationMs"] > sample["totalDurationMs"]
        ):
            raise Error("Invalid per-monster fight measurements.")
        checked[str(definition)] = dict(sample)
    count = sum(v["confirmedKills"] for v in checked.values())
    if count < 3 or count != trial["kills"]:
        raise Error(
            "Every confirmed trial kill needs a complete damage measurement (minimum three)."
        )
    loss = max(1, max(v["maxDamageHp"] for v in checked.values()))
    start = max(25, math.ceil(300 * loss / maximum))
    if start >= resume_percent:
        raise Error("Measured damage is too high for a reduced recovery threshold.")
    return dict(
        startPercent=start,
        resumePercent=resume_percent,
        reserveHp=max(math.ceil(0.10 * maximum), 2 * loss),
        measuredLossHp=loss,
        sampleKills=count,
        evidence=evidence,
        measurementMethod="observed-fight-damage-v1",
        byMonster=checked,
    )


def record_fight_measurement(measurements, result):
    """Keep one aggregate per observed definition; incomplete diagnostics are not zero damage."""
    combat = (result.get("changes") or {}).get("combat") or {}
    definition = combat.get("definitionId")
    damage, hit, duration = (
        combat.get(k) for k in ("fightDamage", "fightLargestHit", "elapsedMs")
    )
    if (
        type(definition) is not int
        or definition <= 0
        or any(type(v) is not int or v < 0 for v in (damage, hit, duration))
        or hit > damage
    ):
        return False
    # Preflight/yield results never establish a completed fight sample.
    if result.get("status") in (
        "fight-not-ready",
        "target-unavailable",
        "opportunity",
        "rejected",
    ):
        return False
    key = str(definition)
    sample = measurements.setdefault(
        key,
        dict(
            attempts=0,
            confirmedKills=0,
            maxDamageHp=0,
            largestHitHp=0,
            totalDurationMs=0,
            maxDurationMs=0,
        ),
    )
    sample["attempts"] += 1
    sample["confirmedKills"] += int(result.get("status") == "confirmed")
    sample["maxDamageHp"] = max(sample["maxDamageHp"], damage)
    sample["largestHitHp"] = max(sample["largestHitHp"], hit)
    sample["totalDurationMs"] += duration
    sample["maxDurationMs"] = max(sample["maxDurationMs"], duration)
    return True


def uses_health_limits(profile):
    return bool(profile.get("healthPolicy")) or profile.get("status") == "selected"


def _base_health_limits(profile, observed_loss=0, maximum=None, largest_hit=0):
    policy = profile.get("healthPolicy")
    maximum = profile["build"]["maxHp"] if maximum is None else maximum
    if not policy and profile.get("status") == "selected":
        # Explicit unbenchmarked hunts follow the user's 50% resume preference.
        # Keep a quarter-HP reserve and raise it with observed fight damage.
        reserve = max(math.ceil(0.25 * maximum), observed_loss)
        # Full fight loss already includes its largest hit. Cover that loss
        # plus the reserve, or the native one-hit margin, whichever is larger;
        # adding both would charge the same observed hit twice.
        start = max(math.ceil(0.40 * maximum), reserve + 1,
                    reserve + max(largest_hit, observed_loss))
        resume = min(maximum, max(math.ceil(0.50 * maximum),
                                 start + math.ceil(0.10 * maximum)))
        return dict(start=start, resume=resume, reserve=reserve)
    if not policy:
        return dict(
            start=math.ceil(0.95 * maximum),
            resume=math.ceil(0.95 * maximum),
            reserve=math.ceil(0.70 * maximum),
        )
    # Stored HP values are evidence from the measured build, not fixed live cutoffs.
    measured_maximum = profile["build"]["maxHp"]
    loss = max(maximum * policy["measuredLossHp"] / measured_maximum, observed_loss)
    resume = math.ceil(maximum * policy["resumePercent"] / 100)
    reserve = math.ceil(max(maximum * policy["reserveHp"] / measured_maximum, 2 * loss))
    # Adaptive early healing must leave a usable band below the user's resume
    # target. Keep the emergency reserve intact, even if it makes a hunt unsafe.
    adaptive_ceiling = resume - max(1, math.ceil(0.10 * maximum))
    start = max(
        math.ceil(maximum * policy["startPercent"] / 100),
        min(math.ceil(3 * loss), adaptive_ceiling),
        reserve + 1,
    )
    return dict(start=start, resume=resume, reserve=reserve)


def health_limits(profile, observed_loss=0, maximum=None, largest_hit=0):
    limits = _base_health_limits(profile, observed_loss, maximum, largest_hit)
    policy = profile.get('roomRecovery')
    if not policy:
        return limits
    maximum = profile['build']['maxHp'] if maximum is None else maximum
    reserve = max(limits['reserve'], math.ceil(maximum*policy['retreatPercent']/100))
    start = max(limits['start'], reserve+1)
    resume = min(maximum, max(limits['resume'], math.ceil(maximum*policy['resumePercent']/100), start+1))
    return dict(start=start, resume=resume, reserve=reserve)


def pull_health_floor(profile, limits, player, healing_to_resume=False):
    percent = profile.get('minPullHealthPercent')
    if percent is None or healing_to_resume:
        return limits['resume']
    return max(limits['start'] + 1, math.ceil(player['MaxHp'] * percent / 100))

"""Validated hunt profiles, immutable evidence records, and catalog publication."""

import csv
import hashlib
import json
import math
import time

from playthrough.automation.farming import hunts
from playthrough.automation.farming.health import derive_health_policy, health_limits
from playthrough.automation.farming.runtime_support import ROOT, HERE, HUNTS, Error, route, save


COMBAT_ATTRIBUTES = ("MinDamage", "MaxDamage", "Accuracy", "Evade", "Armor")


def signature(state):
    if (
        not state.get("attributes")
        or not state.get("equipment")
        or state.get("attributeIssue")
    ):
        raise Error("Verified equipment and attributes are required.")
    return {
        "attributes": {
            k: state["attributes"][k]
            for k in COMBAT_ATTRIBUTES
            if k in state["attributes"]
        },
        "equipment": sorted(
            [{"slot": e["slot"], "id": e["id"]} for e in state["equipment"]],
            key=lambda e: e["slot"],
        ),
        "maxHp": state["player"]["MaxHp"],
    }


def compatible_build(live, measured):
    if live == measured:
        return True
    if live.get("equipment") != measured.get("equipment"):
        return False
    if type(live.get("maxHp")) is not int or live["maxHp"] < measured.get("maxHp", 0):
        return False
    current, baseline = live.get("attributes") or {}, measured.get("attributes") or {}
    return any(key in baseline for key in COMBAT_ATTRIBUTES) and all(
        type(current.get(key)) is int and current[key] >= baseline[key]
        for key in COMBAT_ATTRIBUTES
        if key in baseline
    )


def supported_runtime_build(build):
    """Enough observed combat data to adapt a hunt without rewriting its evidence."""
    attributes = build.get("attributes") or {}
    return (
        type(build.get("maxHp")) is int
        and build["maxHp"] > 0
        and all(
            type(attributes.get(k)) is int and attributes[k] >= 0
            for k in COMBAT_ATTRIBUTES
        )
        and 0 < attributes["MinDamage"] <= attributes["MaxDamage"]
        and any(
            e.get("slot") == "Weapon" and type(e.get("id")) is int and e["id"] > 0
            for e in build.get("equipment", [])
        )
    )


def monster_groups(profile):
    """Explicit current profiles; legacy single-target profiles remain readable."""
    if "primaryMonsters" not in profile:
        return {profile["monsterDefinitionId"]: profile["monsterName"]}, None
    if not isinstance(profile.get("mapName"), str) or not profile["mapName"].strip():
        raise Error("A named farming map is required.")
    groups = []
    seen = set()
    for field, minimum in (("primaryMonsters", 1), ("secondaryMonsters", 0)):
        entries = profile.get(field)
        if not isinstance(entries, list) or not minimum <= len(entries) <= 32:
            raise Error(
                "Explicit primary and secondary monster lists are required (maximum 32 each)."
            )
        group = {}
        for entry in entries:
            if (
                not isinstance(entry, dict)
                or type(entry.get("id")) is not int
                or entry["id"] <= 0
                or not isinstance(entry.get("name"), str)
                or not entry["name"].strip()
                or type(entry.get("aggressive")) is not bool
                or entry["id"] in seen
            ):
                raise Error(
                    "Monster entries require unique positive IDs, names and explicit aggression flags."
                )
            seen.add(entry["id"])
            group[entry["id"]] = entry["name"]
        groups.append(group)
    first = next(iter(groups[0]))
    if (
        profile.get("monsterDefinitionId") != first
        or profile.get("monsterName") != groups[0][first]
    ):
        raise Error("Legacy display fields must match the first primary monster.")
    return tuple(groups)


def validate(profile, now=None):
    now = time.time() if now is None else now
    explicit = profile.get("status") == "selected"
    if profile.get("version") != 1 or profile.get("status") not in ("ready", "selected"):
        raise Error(
            profile.get("reason", "No validated farming recommendation is ready.")
        )
    if not explicit and (
        not isinstance(profile.get("expiresAt"), (int, float))
        or not now < profile["expiresAt"] <= now + 7 * 86400
    ):
        raise Error("Profile expired or has an invalid expiry (maximum seven days).")
    for key in ("mapId", "monsterDefinitionId"):
        if type(profile.get(key)) is not int or profile[key] <= 0:
            raise Error("Positive map and monster definition IDs required.")
    if not isinstance(profile.get("monsterName"), str) or not profile["monsterName"]:
        raise Error("Monster name required.")
    monster_groups(profile)
    if 'lootTargets' in profile:
        targets = profile['lootTargets']
        if (not isinstance(targets, list)
            or any(not isinstance(target, dict)
                   or type(target.get('id')) is not int or target['id'] <= 0
                   or type(target.get('totalInBag')) is not int or target['totalInBag'] <= 0
                   for target in targets)
            or len({target['id'] for target in targets}) != len(targets)):
            raise Error('lootTargets requires unique positive item IDs and totalInBag quantities.')
    if profile.get("combatMode", "melee") not in ("melee", "ranged", "kite"):
        raise Error("combatMode must be melee, ranged or kite.")
    if 'cornerMelee' in profile and (type(profile['cornerMelee']) is not bool or profile.get('combatMode')!='melee'):
        raise Error('cornerMelee requires a boolean in melee mode.')
    if 'emptyScoutDelaySeconds' in profile and (
            type(profile['emptyScoutDelaySeconds']) is not int or profile['emptyScoutDelaySeconds'] < 0
            or not profile.get('fixedCornerPull')):
        raise Error('A scouting delay requires a fixed corner and a nonnegative duration.')
    if 'minPullHealthPercent' in profile and (
            type(profile['minPullHealthPercent']) is not int or not 1 <= profile['minPullHealthPercent'] <= 100
            or not profile.get('fixedCornerPull') or not profile.get('roomRecovery')):
        raise Error('A pull health percentage requires a fixed corner and room recovery.')
    if 'cornerStride' in profile and (type(profile['cornerStride']) is not bool or not profile.get('cornerMelee')):
        raise Error('Corner strides require an explicit corner melee hunt.')
    if 'fixedCornerPull' in profile and (type(profile['fixedCornerPull']) is not bool
            or not all(profile.get(k) for k in ('cornerMelee','combatPosition','scoutPosition'))):
        raise Error('Fixed corner pulls require a melee corner and a scouting position.')
    if 'meleeLoadout' in profile:
        loadout=profile['meleeLoadout']
        if (profile.get('combatMode')!='melee' or not isinstance(loadout,dict) or not loadout
                or any(k not in ('Weapon','Shield') or type(v) is not int or v<=0 for k,v in loadout.items())):
            raise Error('meleeLoadout requires positive owned Weapon/Shield identities in melee mode.')
    if 'healingPotion' in profile:
        potion=profile['healingPotion']
        if (not isinstance(potion,dict) or set(potion)!= {'itemId','restoreHp'}
                or any(type(potion[k]) is not int or potion[k]<=0 for k in potion)):
            raise Error('healingPotion requires a verified positive itemId and restoreHp.')
    if 'postKillRestSeconds' in profile and (type(profile['postKillRestSeconds']) is not int
            or not 0 <= profile['postKillRestSeconds'] <= 120 or not profile.get('fixedCornerPull')):
        raise Error('Post-kill rest requires a fixed hold and 0–120 seconds.')
    if 'restPotionCooldownSeconds' in profile and (
            type(profile['restPotionCooldownSeconds']) is not int or profile['restPotionCooldownSeconds'] <= 0
            or not profile.get('healingPotion') or profile.get('combatPotionStock')
            or profile.get('useOwnedCombatPotions')):
        raise Error('Timed rest doses require a positive interval and a recovery-only healing potion.')
    if 'restPotionMaxHealthPercent' in profile and (
            type(profile['restPotionMaxHealthPercent']) is not int
            or not 1 <= profile['restPotionMaxHealthPercent'] <= 100
            or not profile.get('restPotionCooldownSeconds')):
        raise Error('A rest potion HP ceiling requires a timed recovery dose and a percentage from 1 to 100.')
    if 'restBeforePotionSeconds' in profile and (
            type(profile['restBeforePotionSeconds']) is not int or profile['restBeforePotionSeconds'] < 0
            or not profile.get('healingPotion')):
        raise Error('Seated recovery before a potion requires a nonnegative duration and a healing potion.')
    if 'restPotionMinHpGain' in profile and (
            type(profile['restPotionMinHpGain']) is not int or not profile.get('healingPotion')
            or not 1 <= profile['restPotionMinHpGain'] <= profile['healingPotion']['restoreHp']):
        raise Error('Rest potion minimum HP gain must fit the configured potion.')
    if 'useOwnedCombatPotions' in profile and (
            type(profile['useOwnedCombatPotions']) is not bool or
            profile.get('combatMode') != 'melee' or profile.get('healingPotion') != {'itemId':143, 'restoreHp':200}):
        raise Error('Owned combat healing requires a melee hunt with Small Health Potions.')
    if 'finishBeforePotionPercent' in profile and (
            type(profile['finishBeforePotionPercent']) is not int or not 1 <= profile['finishBeforePotionPercent'] <= 15
            or not profile.get('useOwnedCombatPotions') or not profile.get('fixedCornerPull') or not profile.get('combatPosition')):
        raise Error('Finishing before a potion requires owned melee potions, a fixed hold and a 1–15% enemy HP limit.')
    if 'combatPotionStock' in profile:
        goal = profile['combatPotionStock']
        if (type(goal) is not int or not 1 <= goal <= 1000
                or profile.get('healingPotion') != {'itemId': 143, 'restoreHp': 200}
                or profile['mapId'] != 666 or profile['monsterDefinitionId'] not in (886, 888)):
            raise Error('Hall combat supplies require a stock target of 1–1000 Small Health Potions.')
    # Legacy publication inputs may carry routes, but active travel is shared.
    for start, steps in profile.get("routes", {}).items():
        route.validate(steps)
        if (
            str(steps[0]["mapId"]) != start
            or steps[-1]["arrivalMap"] != profile["mapId"]
        ):
            raise Error("Travel route does not connect its start to the hunt.")
    build = profile.get("build") or {}
    if not explicit and (
        not build.get("equipment")
        or not build.get("attributes")
        or build.get("maxHp", 0) <= 0
    ):
        raise Error("Measured build signature required.")
    if 'emergencyMelee' in profile:
        if (type(profile['emergencyMelee']) is not bool or profile['emergencyMelee']
                and (profile.get('combatMode')!='melee'
                     or not all(type(profile.get('meleeLoadout',{}).get(k)) is int
                                for k in ('Weapon','Shield')))):
            raise Error('Emergency melee requires an explicit melee weapon and shield.')
    room = profile.get('roomRecovery')
    if 'stagingPosition' in profile and 'combatPosition' not in profile:
        raise Error('Staging position requires a selected combat position.')
    for field in ('combatPosition','stagingPosition','scoutPosition'):
        if field not in profile:continue
        point=profile[field]
        if (not isinstance(point,dict) or any(type(point.get(k)) is not int or not 0<=point[k]<250 for k in ('x','y'))
                or not profile.get('cornerMelee')):
            raise Error('Combat position requires explicit map coordinates and corner melee.')
    if 'pullRadius' in profile:
        hold, scout = profile.get('combatPosition'), profile.get('scoutPosition')
        if (not profile.get('fixedCornerPull') or not hold or not scout
                or type(profile['pullRadius']) is not int
                or not abs(hold['x']-scout['x']) + abs(hold['y']-scout['y']) <= profile['pullRadius'] <= 48):
            raise Error('Pull radius must cover the fixed scout position within 48 tiles.')
    if room is not None:
        if (not isinstance(room,dict)
                or any(type(room.get(k)) is not int for k in ('retreatPercent','resumePercent'))
                or not 50<=room['retreatPercent']<room['resumePercent']<=100):
            raise Error('Room recovery requires ordered retreat/resume percentages.')
        if 'localOnly' in room and type(room['localOnly']) is not bool:
            raise Error('Local room recovery requires an explicit boolean.')
        if room.get('localOnly'):
            if 'mapId' in room or 'localFallback' in room:
                raise Error('Local-only recovery cannot also configure an outside exit.')
        elif (type(room.get('mapId')) is not int or room['mapId']<=0 or room['mapId']==profile['mapId']):
            raise Error('Room recovery requires another map or explicit local-only recovery.')
        if 'localFallback' in room and type(room['localFallback']) is not bool:
            raise Error('Local room recovery fallback requires an explicit boolean.')
    if explicit and profile.get("healthPolicy"):
        raise Error("Selected unbenchmarked hunts use conservative health defaults until calibrated.")
    policy = profile.get("healthPolicy")
    if policy is not None:
        if (
            not isinstance(policy, dict)
            or any(
                type(policy.get(k)) is not int
                for k in (
                    "startPercent",
                    "resumePercent",
                    "reserveHp",
                    "measuredLossHp",
                    "sampleKills",
                )
            )
            or not 25 <= policy["startPercent"] < policy["resumePercent"] <= 100
            or policy["sampleKills"] < 3
            or policy["measuredLossHp"] < 1
            or not isinstance(policy.get("evidence"), str)
            or not policy["evidence"]
            or policy["reserveHp"]
            < max(math.ceil(0.1 * build["maxHp"]), 2 * policy["measuredLossHp"])
            or health_limits(profile)["reserve"] >= health_limits(profile)["start"]
            or health_limits(profile)["start"] >= health_limits(profile)["resume"]
        ):
            raise Error("Invalid measured hunt health policy.")
        if "measurementMethod" in policy:
            if policy["measurementMethod"] != "observed-fight-damage-v1":
                raise Error("Unknown health measurement method.")
            derived = derive_health_policy(
                profile,
                dict(
                    status="completed",
                    mapId=profile["mapId"],
                    build=build,
                    kills=policy["sampleKills"],
                    seconds=120,
                    fightMeasurements=policy.get("byMonster"),
                ),
                policy["evidence"],
                resume_percent=policy["resumePercent"],
            )
            if any(policy.get(k) != derived[k] for k in derived):
                raise Error("Health thresholds do not match measured fight evidence.")

    benchmark = profile.get("benchmark") or {}
    if not explicit and (
        benchmark.get("kills", 0) < 3
        or benchmark.get("seconds", 0) < 120
        or benchmark.get("deaths") != 0
        or benchmark.get("lootConfirmed") is not True
        or benchmark.get("recoveryConfirmed") is not True
        or not 0 <= benchmark.get("restFraction", 1) <= 0.35
        or not benchmark.get("evidence")
    ):
        raise Error(
            "Need a measured 2-minute/3-kill benchmark, confirmed loot/recovery, no deaths and <=35% rest."
        )
    if not isinstance(profile.get("mapFiles"), dict) or not profile["mapFiles"]:
        raise Error("Validated map file hashes required.")
    for name, digest in profile["mapFiles"].items():
        file = (ROOT / name).resolve()
        try:
            file.relative_to((ROOT / ".local").resolve())
        except ValueError:
            raise Error("Map hashes must identify local .emf files.")
        if file.suffix.lower() != ".emf" or len(digest) != 64:
            raise Error("Map hashes must identify local .emf files.")
    return profile


# Persist strategy separately from its measurement/safety record. The runtime still
# receives one validated snapshot, so gameplay checks do not depend on file layout.
VALIDATION_FIELDS = (
    "build",
    "mapFiles",
    "benchmark",
    "expiresAt",
    "updatedAt",
    "selectionReason",
    "routeEvidence",
)


def hunt_digest(hunt):
    return hashlib.sha256(
        json.dumps(
            hunt, sort_keys=True, separators=(",", ":"), allow_nan=False
        ).encode()
    ).hexdigest()


def resolve_profile(hunt):
    if "validationRecord" not in hunt:
        return dict(hunt)  # Legacy self-contained publication inputs remain supported.
    if any(key in hunt for key in VALIDATION_FIELDS):
        raise Error(
            "Validation fields must live in the referenced record, not catalog entries."
        )
    reference = hunt["validationRecord"]
    if not isinstance(reference, str):
        raise Error("Invalid validation record reference.")
    path = (ROOT / reference).resolve()
    try:
        path.relative_to((ROOT / "playthrough/state").resolve())
    except ValueError:
        raise Error("Validation records must be under playthrough/state.")
    record = json.loads(path.read_text())
    strategy = {k: v for k, v in hunt.items() if k not in ("validationRecord","locations")}
    if record.get("version") != 1 or record.get("huntSha256") != hunt_digest(strategy):
        raise Error(
            "Hunt changed without matching validation; republish the recommendation."
        )
    resolved=dict(strategy, **{k: record[k] for k in VALIDATION_FIELDS if k in record})
    if 'locations' in hunt:resolved['locations']=hunt['locations']
    return resolved


def select_monster(entries, selector):
    needle=str(selector).strip().casefold()
    matches=[]
    for entry in entries:
        identities=[hunts.key(entry),entry.get('monsterName',''),entry.get('monsterDefinitionId','')]
        identities += [v for m in entry.get('primaryMonsters',[]) for v in (m.get('id',''),m.get('name',''))]
        if needle in {str(v).casefold() for v in identities}:matches.append(entry)
    if len(matches)!=1:
        raise Error('Monster selection is unknown or ambiguous: '+str(selector)+'. Use a unique map:monster-id key from --list.')
    return matches[0]


def prepare_profile(entry):
    """Resolve, validate and normalize every launcher input identically."""
    profile = validate(resolve_profile(entry))
    maps_match(profile)
    if profile.get('status') == 'selected' and profile.get('build') is None:
        profile['build'] = {}  # Replaced with the observed build before farming.
    if 'locations' in profile:
        if not isinstance(profile['locations'],list):raise Error('Hunt locations must be a list of independently validated profiles.')
        areas=[];seen={profile['mapId']}
        for location in profile['locations']:
            if not isinstance(location,dict) or 'locations' in location:raise Error('Hunt locations cannot nest.')
            candidate=prepare_profile(location)
            if candidate.get('status')!='ready':raise Error('Alternate hunt locations require independent ready validation.')
            if set(monster_groups(candidate)[0])!=set(monster_groups(profile)[0]):
                raise Error('Every hunt location must preserve the selected primary monsters.')
            if candidate['mapId'] in seen:raise Error('Duplicate hunt map.')
            seen.add(candidate['mapId']);areas.append(candidate)
        profile['locations']=areas
    return profile


def validate_unique_targets(entries, *, skip_invalid=False):
    """One preferred location per primary enemy; secondary overlap is allowed."""
    seen = set()
    for entry in entries:
        try:
            primary, _ = monster_groups(entry)
        except (Error, TypeError, KeyError, ValueError):
            if skip_invalid:
                continue  # Ranked fallback already excludes individually malformed entries.
            raise Error("Malformed hunt target group.")
        overlap = seen.intersection(primary)
        if overlap:
            raise Error("Duplicate primary enemy in hunt catalog: " + ", ".join(map(str, sorted(overlap)))
                        + ". Keep one preferred location per enemy.")
        seen.update(primary)


def load_profile(path, monster=None, map_id=None):
    profile=_load_profile(path,monster)
    if map_id in (None,'closest'):return profile
    areas=[profile,*profile.get('locations',[])]
    matches=[area for area in areas if area['mapId']==map_id]
    if len(matches)!=1:raise Error('Selected map is not configured for this hunt.')
    return {k:v for k,v in matches[0].items() if k!='locations'}


def _load_profile(path, monster=None):
    document = json.loads(path.read_text())
    if not isinstance(document, dict):
        raise Error("Hunt configuration must be a JSON object.")
    if "hunts" in document and (document.get("version")!=1 or not isinstance(document["hunts"],list)):
        raise Error("Invalid hunt catalog.")
    if "hunts" in document:
        validate_unique_targets(document["hunts"])
    if monster is not None:
        entry=select_monster(document.get("hunts",[document]),monster)
        return prepare_profile(entry)
    if "hunts" in document:
        if document.get("version") != 1 or not isinstance(document["hunts"], list):
            raise Error("Invalid hunt catalog.")
        default = document.get("defaultHunt")
        if default is not None:
            matches = [h for h in document["hunts"] if isinstance(h, dict) and hunts.key(h) == default]
            if len(matches) != 1:
                raise Error("The default hunt must identify exactly one catalog entry.")
            return prepare_profile(matches[0])
        available = validated_catalog(path)
        if not available:
            raise Error(
                document.get("unavailableReason")
                or "No valid hunts remain in the catalog; publish validated hunt evidence."
            )
        return max(available, key=hunts.rate)
    return prepare_profile(document)


def publish_profile(candidate):
    catalog_path = HUNTS
    catalog = (
        json.loads(catalog_path.read_text())
        if catalog_path.exists()
        else {"version": 1, "hunts": []}
    )
    if (
        not isinstance(catalog, dict)
        or catalog.get("version") != 1
        or not isinstance(catalog.get("hunts"), list)
    ):
        raise Error("Invalid hunt catalog; publication did not replace it.")
    p = resolve_profile(candidate)
    for field in ("recovery", "patrol"):
        p.pop(field, None)
    if p.get("status") == "blocked" and p.get("version") == 1 and p.get("reason"):
        catalog["unavailableReason"] = p["reason"]
        save(catalog_path, catalog)
        return
    p=prepare_profile(p)
    retained = [h for h in catalog["hunts"] if hunts.key(h) != hunts.key(p)]
    validate_unique_targets(retained + [p])  # Reject before writing evidence or catalog.
    hunt = {k: v for k, v in p.items() if k not in VALIDATION_FIELDS and k!='locations'}
    record = dict(
        version=1,
        huntSha256=hunt_digest(hunt),
        **{k: p[k] for k in VALIDATION_FIELDS if k in p},
    )
    # Write an immutable record before atomically updating the sole catalog. Readers
    # holding the previous hunt can still load its exact matching evidence.
    reference = "playthrough/state/farming-validation/" + hunt_digest(record) + ".json"
    path = ROOT / reference
    if not path.exists():
        save(path, record)
    elif json.loads(path.read_text()) != record:
        raise Error("Existing validation record does not match its publication.")
    published = dict(hunt, validationRecord=reference)
    if 'locations' in p:published['locations']=p['locations']
    catalog.pop("unavailableReason", None)
    catalog["hunts"] = [
        h for h in catalog["hunts"] if hunts.key(h) != hunts.key(published)
    ] + [published]

    def ranking(h):
        try:
            return -hunts.rate(resolve_profile(h))
        except (Error, OSError, ValueError, KeyError):
            return 0

    catalog["hunts"].sort(key=ranking)
    save(catalog_path, catalog)


def maps_match(p):
    for name, digest in p["mapFiles"].items():
        if hashlib.sha256((ROOT / name).read_bytes()).hexdigest() != digest:
            raise Error("Map changed; the playthrough must revalidate the profile.")


def check_state(
    snapshot, profile, *, recovering=False, allow_full_bag=False, allow_build_change=False
):
    from playthrough.automation.farming.outcomes import StateUnavailable

    if not snapshot.get("ready") or snapshot.get("map") != profile["mapId"]:
        raise StateUnavailable("Unexpected map or incomplete scene.")
    try:
        build = signature(snapshot)
    except Error as error:
        raise StateUnavailable(str(error)) from error
    if not compatible_build(build, profile["build"]) and not (
        allow_build_change and supported_runtime_build(build)
    ):
        differences = []
        if build["equipment"] != profile["build"].get("equipment"):
            expected = {
                e["slot"]: e["id"] for e in profile["build"].get("equipment", [])
            }
            actual = {e["slot"]: e["id"] for e in build["equipment"]}
            differences.extend(
                f"{slot} {expected.get(slot)} -> {actual.get(slot)}"
                for slot in sorted(expected.keys() | actual.keys())
                if expected.get(slot) != actual.get(slot)
            )
        baseline = profile["build"].get("attributes", {})
        differences.extend(
            f"{key} {baseline.get(key)} -> {build['attributes'].get(key)}"
            for key in COMBAT_ATTRIBUTES
            if baseline.get(key) != build["attributes"].get(key)
        )
        if build["maxHp"] != profile["build"].get("maxHp"):
            differences.append(
                f"maxHP {profile['build'].get('maxHp')} -> {build['maxHp']}"
            )
        raise StateUnavailable(
            "Build changed; refresh the farming recommendation. "
            + "; ".join(differences)
        )
    hp = snapshot["player"]
    if not recovering and (
        hp["Hp"] <= 0
        or hp["Hp"] < health_limits(profile, maximum=hp["MaxHp"])["reserve"]
    ):
        raise StateUnavailable("Health below the farming reserve.")
    bag = snapshot.get("inventory") or {}
    if (
        bag.get("unsupported")
        or not isinstance(bag.get("Weight"), int)
        or not isinstance(bag.get("Capacity"), int)
    ):
        raise StateUnavailable("Inventory cannot be verified.")
    if not allow_full_bag and bag["Capacity"] - bag["Weight"] < 5:
        raise StateUnavailable("Bag reserve reached; no items discarded.")
    if snapshot.get("cutsceneIssue") or (snapshot.get("cutscene") or {}).get("Playing"):
        raise StateUnavailable("Unexpected scene/challenge.")
    return build


def easy_monsters(profile, path=ROOT / "playthrough/guide/data/drops.csv"):
    """Historical HP is an eligibility estimate, not a live damage/kill-time guarantee."""
    damage = profile["build"]["attributes"].get("MinDamage", 0)
    result = {}
    if not path.exists() or damage <= 0:
        return result
    with path.open(newline="") as source:
        for row in csv.DictReader(source):
            try:
                definition, hp, xp = (
                    int(row["monster_external_id"]),
                    int(row["monster_hp"]),
                    int(row["base_xp"]),
                )
            except (ValueError, KeyError):
                continue
            if (
                definition != profile["monsterDefinitionId"]
                and 0 < hp <= damage
                and xp > 0
            ):
                result[definition] = row["monster"]
    return dict(list(result.items())[:128])


def validated_catalog(path=None):
    """Read current publications, excluding only entries that fail their own checks."""
    path = path or HUNTS
    try:
        catalog = json.loads(path.read_text())
    except (OSError, ValueError):
        return []
    if (
        not isinstance(catalog, dict)
        or catalog.get("version") != 1
        or not isinstance(catalog.get("hunts"), list)
    ):
        return []
    validate_unique_targets(catalog["hunts"], skip_invalid=True)
    profiles = []
    for entry in catalog["hunts"]:
        if not isinstance(entry, dict) or entry.get("status") != "ready":
            continue
        try:
            profile = prepare_profile(entry)
            profiles.append(profile)
        except (Error, OSError, ValueError, TypeError, KeyError):
            continue
    return profiles

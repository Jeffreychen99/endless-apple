"""Hunt choice, competition history and per-build measurement accounting."""

from copy import deepcopy
import json
import time

from playthrough.automation.farming.health_history import previous_damage, inherit_damage
from playthrough.automation.farming import hunts
from playthrough.automation.farming.combat import restore_evidence
from playthrough.automation.farming.health import health_limits
from playthrough.automation.farming.profiles import check_state, compatible_build, validated_catalog, hunt_digest, maps_match, signature, validate, monster_groups
from playthrough.automation.farming.runtime_support import HERE, HUNTS, Error, route, save


class HuntManager:
    def __init__(self, clock=time.monotonic, catalog_path=None, *, selected_profile=None):
        self.clock = clock
        self.catalog_path = catalog_path
        try:
            self.default_hunt = json.loads((catalog_path or HUNTS).read_text()).get("defaultHunt")
        except (OSError, ValueError):
            self.default_hunt = None
        self.path = HERE / "state/farming-runtime/competition.json"
        try:
            saved = json.loads(self.path.read_text())
        except (OSError, ValueError):
            saved = {}
        self.competition = hunts.Competition(saved)
        self.profiles = ([deepcopy(selected_profile)] if selected_profile is not None
                         else validated_catalog(getattr(self, "catalog_path", None)))
        self.trials = {}
        self.previous_damage = previous_damage(HERE / "runs/farming-last-run.json")
        self._trial_cache = {}
        self.live_builds = {}
        self.last_tick = self.clock()
        self.last_check = self.last_tick - 10
        self.switches = 0
        from playthrough.automation.common.locations import LocationSelector
        self.location_selector=LocationSelector(clock)

    def lock_to(self, profile):
        """Keep an explicit target through startup, contention and reconnects."""
        self.default_hunt=hunts.key(profile)
        root=deepcopy(profile)
        areas=root.pop('locations',[])
        self.profiles=[root,*deepcopy(areas)]
        self.target_locked=True

    def consider_locations(self, farmer, snapshot):
        """Same target, independently admitted locations, one shared wait policy."""
        current=farmer.profile
        build=signature(snapshot)
        candidates={}
        for profile in self.profiles:
            if set(monster_groups(profile)[0]) != set(farmer.primary_monsters):continue
            if not compatible_build(build,profile['build']):continue
            try:validate(profile);maps_match(profile)
            except (Error,OSError,ValueError):continue
            if profile.get('healthPolicy'):
                limits=health_limits(profile,0,snapshot['player']['MaxHp'])
                if limits['reserve']>=snapshot['player']['MaxHp']:continue
            candidates[profile['mapId']]=profile
        destination=self.location_selector.choose(current['mapId'],candidates,self.location_selector.round_trip)
        if destination is None:return None
        # Requested loot goals belong to the target, not to its location.
        selected=dict(candidates[destination])
        for key in ('lootTargets',):
            if key in current:selected[key]=deepcopy(current[key])
        return selected

    def ensure_profile(self, current_profile):
        """Keep valid evidence; fall back only to another current compatible record."""
        try:
            validate(current_profile)
            maps_match(current_profile)
            return False
        except (Error, OSError, ValueError, TypeError, KeyError):
            pass
        if getattr(self, "default_hunt", None) == hunts.key(current_profile):
            raise Error("The explicit default hunt is unavailable; repair its configuration before farming.")
        self.profiles = validated_catalog(getattr(self, "catalog_path", None))
        build = self.live_build(current_profile)
        eligible = [p for p in self.profiles if compatible_build(build, p["build"])]
        if not eligible:
            raise Error(
                "No valid compatible hunt remains; publish refreshed validation."
            )
        replacement = max(eligible, key=hunts.rate)
        self.tick(current_profile)
        current_profile.clear()
        current_profile.update(replacement)
        route.emit(
            dict(
                status="hunt-fallback",
                mapId=current_profile["mapId"],
                mapName=current_profile.get("mapName"),
                target=current_profile["monsterName"],
                reason="Previous hunt is no longer valid; using a validated alternative.",
            )
        )
        return True

    @staticmethod
    def validated_route(profile, start_map):
        """Revalidate evidence and routing for each decision; never cache eligibility."""
        try:
            validate(profile)
            maps_match(profile)
            return route.destination_route(start_map, profile["mapId"])
        except (Error, OSError, ValueError, TypeError, KeyError):
            return None

    def cooling_down(self, profile):
        return self.competition.saved.get(hunts.key(profile), {}).get(
            "cooldownUntil", 0
        ) > time.time()

    def live_build(self, profile):
        return self.live_builds.get(hunts.key(profile), profile["build"])

    def select_start(self, current_profile, start_map):
        # An explicit default is intentional even when travel must wait for a route.
        # Do not silently replace it with a faster/closer ranked alternative.
        if getattr(self, "default_hunt", None) == hunts.key(current_profile):
            for candidate in self.profiles:
                if candidate['mapId']==start_map and compatible_build(self.live_build(current_profile),candidate['build']) and self.validated_route(candidate,start_map) is not None:
                    return dict(candidate)
            return dict(current_profile)
        eligible = []
        build = self.live_build(current_profile)
        for candidate in self.profiles:
            if not compatible_build(build, candidate["build"]):
                continue
            steps = self.validated_route(candidate, start_map)
            if steps is None:
                continue
            score = hunts.travel_score(candidate, len(steps))
            eligible.append((score, hunts.key(candidate), candidate))
        fresh = [row for row in eligible if not self.cooling_down(row[2])]
        return hunts.best_hunt(fresh or eligible) or dict(current_profile)

    def set_build(self, profile, build):
        self.live_builds[hunts.key(profile)] = build

    def trial(self, profile):
        """Reuse the active trial until its hunt/build changes; preserve provenance."""
        hunt_key = hunts.key(profile)
        build = self.live_build(profile)
        cache = getattr(self, "_trial_cache", None)
        if cache is None:
            self._trial_cache = cache = {}
        cached = cache.get(hunt_key)
        if cached is not None and cached["build"] == build:
            return cached
        identity = hunt_key + ":" + hunt_digest(build)
        trial = self.trials.get(identity)
        if trial is None:
            trial = dict(
                mapId=profile["mapId"],
                build=deepcopy(build),
                kills=0,
                seconds=0,
                fightMeasurements={},
            )
            inherit_damage(trial, getattr(self, "previous_damage", ()))
            self.trials[identity] = trial
        cache[hunt_key] = trial
        return trial

    def tick(self, profile):
        now = self.clock()
        self.trial(profile)["seconds"] += now - self.last_tick
        self.last_tick = now

    def consider(self, farmer, target):
        if getattr(self,'target_locked',False) and len(self.profiles)>1:
            if target is not None:
                self.location_selector.working(farmer.profile['mapId'])
                return False
            return self.consider_locations(farmer,farmer.state(at_hunt=False,allow_low_health=True))
        now = self.clock()
        if now - self.last_check < 10:
            return False
        self.last_check = now
        current_profile = farmer.profile
        observation = farmer.host.request(
            {
                "op": "observe",
                "section": "competition",
                "opportunityDefinitions": list(farmer.primary_monsters),
            }
        )
        population = observation.get("changes") or {}
        if (
            observation.get("status") != "observed"
            or population.get("mapId") != current_profile["mapId"]
        ):
            return False
        if any(
            type(population.get(k)) is not int or population[k] < 0
            for k in ("alive", "competitors")
        ):
            return False
        identity = hunts.key(current_profile)
        previous_saved = dict(self.competition.saved.get(identity, {}))
        crowded = self.competition.observe(
            identity,
            population,
            target is None or target.get("DefinitionId") not in farmer.primary_monsters,
        )
        if self.competition.saved.get(identity, {}) != previous_saved:
            save(self.path, self.competition.saved)
        if not crowded:
            return False

        def route_steps(start, end):
            try:
                return route.destination_route(start, end)
            except Error as e:
                raise ValueError(str(e))

        candidates = self.competition.alternatives(
            current_profile, self.profiles, route_steps
        )
        destination = None
        for candidate in candidates:
            try:
                validate(candidate)
                maps_match(candidate)
            except (Error, OSError, ValueError):
                continue
            destination = dict(candidate)
            break
        if destination is None:
            return False  # All crowded/unreachable: continue here and reassess.
        return destination

    def depart(self, profile, destination, reason):
        """Record departure intent; all travel is owned by Relocator."""
        previous_hunt_key = hunts.key(profile)
        self.tick(profile)
        self.competition.saved.setdefault(previous_hunt_key, {"peak": 0})[
            "cooldownUntil"
        ] = (time.time() + 600)
        save(self.path, self.competition.saved)
        route.emit(
            {
                "status": "hunt-switch",
                "mapId": destination["mapId"],
                "mapName": destination.get("mapName"),
                "target": destination["monsterName"],
                "reason": "Sustained competition and scarce primary targets.",
                "cause": reason,
            }
        )

    def adopt(self, farmer, destination, arrival_state):
        """Install a hunt only after authoritative arrival and build validation."""
        build = check_state(
            arrival_state, destination, allow_full_bag=True, allow_build_change=True
        )
        maps_match(destination)
        self.location_selector.arrived()
        profile = farmer.profile
        previous_hunt_key = hunts.key(profile)
        changed = previous_hunt_key != hunts.key(destination)
        changed_map = profile["mapId"] != destination["mapId"]
        profile.clear()
        profile.update(destination)
        farmer.configure_monsters()
        farmer.blocked_targets.clear()
        farmer.skipped_drops.clear()
        if changed_map:
            farmer.uncertain_pickups.clear()
        farmer.approach_target = None
        farmer.reset_positioning(reset_timers=True)
        self.set_build(profile, build)
        farmer.max_hp = arrival_state["player"]["MaxHp"]
        trial = self.trial(profile)
        restore_evidence(farmer, trial)
        farmer.host.health_floor_map = profile["mapId"]
        farmer.host.health_floor_fraction = (
            farmer.health_limits()["reserve"] / farmer.max_hp
        )
        self.last_tick = self.clock()
        if changed:
            self.competition.departed(previous_hunt_key)
            self.switches += 1
        save(self.path, self.competition.saved)
        route.emit(
            {
                "status": "hunt-selected",
                "mapId": profile["mapId"],
                "mapName": profile.get("mapName"),
                "target": profile["monsterName"],
            }
        )
        return True

    def after_health_budget(self, farmer, snapshot):
        return self.safe_alternative(farmer, snapshot)

    def after_inactivity(self, farmer, snapshot):
        if getattr(self,'target_locked',False):return self.consider_locations(farmer,snapshot)
        return self.safe_alternative(farmer, snapshot)

    def safe_alternative(self, farmer, snapshot):
        """Rank validated reachable alternatives using their own retained health evidence."""
        build = signature(snapshot)
        maximum = snapshot["player"]["MaxHp"]
        candidates = []
        for candidate in self.profiles:
            if hunts.key(candidate) == hunts.key(farmer.profile):
                continue
            if not compatible_build(build, candidate["build"]):
                continue
            if self.cooling_down(candidate):
                continue
            steps = self.validated_route(candidate, snapshot["map"])
            if steps is None:
                continue
            # Previously observed damage belongs to this hunt AND live build.
            # Looking up a candidate must not reset or overwrite its trial.
            trial = self.trials.get(hunts.key(candidate) + ":" + hunt_digest(build), {})
            observed = max(
                trial.get("liveMaxDamageHp", 0),
                max(
                    (sample["maxDamageHp"] for sample in trial.get("fightMeasurements", {}).values()),
                    default=0,
                ),
            )
            limits = health_limits(candidate, observed, maximum)
            if limits["reserve"] >= maximum or (
                candidate.get("healthPolicy") and limits["start"] >= limits["resume"]
            ):
                continue
            score = hunts.travel_score(candidate, len(steps))
            candidates.append((score, hunts.key(candidate), candidate))
        return hunts.best_hunt(candidates)

    def after_death(self, current_profile, respawn_map):
        """Next eligible entry in ranking order, wrapping; incumbent is fallback."""
        if getattr(self, "target_locked", False):
            return dict(current_profile)
        ranked = sorted(self.profiles, key=lambda p: (-hunts.rate(p), hunts.key(p)))
        current_index = next(
            (
                i
                for i, p in enumerate(ranked)
                if hunts.key(p) == hunts.key(current_profile)
            ),
            -1,
        )
        ordered = ranked[current_index + 1 :] + ranked[: current_index + 1]
        build = self.live_build(current_profile)
        for candidate in ordered:
            if hunts.key(candidate) == hunts.key(current_profile):
                continue
            if not compatible_build(build, candidate["build"]):
                continue
            if self.cooling_down(candidate):
                continue
            if self.validated_route(candidate, respawn_map) is None:
                continue
            return dict(candidate)
        return dict(current_profile)

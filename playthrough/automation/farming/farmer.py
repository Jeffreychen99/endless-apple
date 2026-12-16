"""Run context and observation coordinator; Check owns decisions, handlers execute them."""

import time

from playthrough.automation.farming import combat
from playthrough.automation.farming import dispatch
from playthrough.automation.farming import movement
from playthrough.automation.farming import resting

from playthrough.automation.farming.flow import FarmFlow, FarmState
from playthrough.automation.farming.health import uses_health_limits, health_limits
from playthrough.automation.farming.loot import collect_loot, drop_identity
from playthrough.automation.farming.material_goals import goal_progress
from playthrough.automation.farming.outcomes import RunStopped, StopReason, RecoveryNeeded, StateUnavailable, SessionRefreshNeeded
from playthrough.automation.farming.profiles import check_state
from playthrough.automation.farming.runtime_support import route
from playthrough.automation.farming.recovery import Reconciliation, has_pending
from playthrough.automation.farming.telemetry import ActivityTime, timed_activity


class Farmer:
    def __init__(self, host, profile, seconds, clock=time.monotonic):
        self.host = host
        self.profile = profile
        self.clock = clock
        self.started = clock()
        self.activity = ActivityTime(clock)
        self.decision_code = "checking"
        self.decision_note = "Checking current game state."
        self.last_snapshot = None
        self.last_kill_at = None
        self.deadline = self.started + seconds
        self.kills = self.pickups = 0
        self.kills_without_exp = 0
        self.collected_materials = {}
        self.kills_by_enemy = {}
        self.hunt_manager = None
        self.max_hp = profile["build"]["maxHp"]
        self.observed_fight_loss = 0
        self.observed_largest_hit = 0
        self.kite = False
        self.fight_measurements = {}
        if uses_health_limits(profile):
            host.health_floor_map = profile["mapId"]
            host.health_floor_fraction = (
                health_limits(profile)["reserve"] / profile["build"]["maxHp"]
            )
        self.rest_seconds = 0
        self.approach_target = None
        self.position_candidate = None
        self.corner_anchor = self.corner_map = None
        self.blocked_corners = {}
        self.position_active = False
        self.position_check_at = 0
        self.position_cooldown = 0
        self.last_report = self.started
        self.observer = None
        self.auction = None
        self.recovery_started = None
        self.unstuck_attempts = 0
        self.host.recover_retreats = True
        self.flow = FarmFlow(self)
        self.last_action = None
        self.last_position = None
        self.skipped_drops = {}
        self.uncertain_pickups = set()
        self.pickup_in_flight = set()
        self.blocked_targets = {}
        self.configure_monsters()
        self.wait_seconds = 0
        self.wait_started = None
        self.deaths = 0
        self.life_kills = 0
        self.death_switch_kills = 10
        self.reconciliation = Reconciliation(self)
        self.loot_available = True
        self.combat_issue_since = None
        self.observed_map = profile["mapId"]
        self.live_build = profile["build"]
        self.emergency_armed = False

    @property
    def phase(self):
        return self.flow.current.value

    def publish(self, *, fresh=False):
        if fresh and getattr(self, "material_goals", ()):
            progress = goal_progress(self.last_snapshot or {}, self.material_goals)
            if progress is not None and progress != getattr(self, "_last_material_progress", None):
                self._last_material_progress = progress
                totals = ", ".join(f"{item['itemId']}={item['have']}/{item['goal']}" for item in progress)
                print("Material totals: " + totals, flush=True)
                diagnostic = getattr(self.host, "diagnostic", None)
                if diagnostic:
                    diagnostic("material-progress", {"materialProgress": progress})
        if self.observer and self.last_snapshot is not None:
            self.observer(self.last_snapshot, dict(self.summary(), freshObservation=fresh))

    def explain(self, code, note):
        if (code, note) == (self.decision_code, self.decision_note):
            return
        self.decision_code, self.decision_note = code, note
        diagnostic = getattr(self.host, "diagnostic", None)
        if diagnostic:
            diagnostic("decision", dict(decisionCode=code, decisionNote=note))
        self.publish()

    def ensure_running(self):
        if self.clock() >= self.deadline:
            raise RunStopped(StopReason.DURATION)
        if self.host.cancelled.is_set():
            raise RunStopped(StopReason.USER)

    def configure_monsters(self):
        return combat.configure_monsters(self)

    def reset_positioning(self, *, cooldown_until=None, reset_timers=False):
        return movement.reset_positioning(self, cooldown_until=cooldown_until, reset_timers=reset_timers)

    @staticmethod
    def has_threats(snapshot):
        return resting.has_threats(snapshot)

    def health_limits(self):
        return health_limits(
            self.profile, self.observed_fight_loss, maximum=self.max_hp,
            largest_hit=self.observed_largest_hit
        )

    def state(self, *, at_hunt=True, allow_low_health=False, snapshot=None):
        """Reused snapshots are valid only within an operation's read-only portion."""
        self.ensure_running()
        fresh_observation = snapshot is None
        snapshot = self.raw_state() if fresh_observation else snapshot
        from playthrough.automation.farming.emergency import reconcile_kills
        reconcile_kills(self,snapshot)
        player = snapshot.get("player") or {}
        if (
            player.get("Hp") == 0
            or getattr(self.host, "death_revision", 0)
            > self.reconciliation.death_revision
        ):
            raise RecoveryNeeded("player-dead", snapshot)
        if not snapshot.get("ready"):
            raise RecoveryNeeded("scene-not-ready", snapshot)
        if at_hunt and snapshot.get("map") != self.profile["mapId"]:
            raise RecoveryNeeded("return-to-hunt", snapshot)
        self.reconciliation.dead_latched = False
        if snapshot["map"] != self.observed_map:
            self.uncertain_pickups.clear()
            self.observed_map = snapshot["map"]
        self.last_snapshot = snapshot
        if fresh_observation:
            self.activity.observe_state(snapshot)
        self.publish(fresh=fresh_observation)
        checked_profile = (
            self.profile if at_hunt else dict(self.profile, mapId=snapshot["map"])
        )
        if (snapshot.get("pending") or {}).get("EquipmentPending"):
            raise StateUnavailable("Waiting for equipment change to settle.")
        if self.reconciliation.awaiting_respawn and (snapshot.get("inventory") or {}).get("unsupported"):
            raise SessionRefreshNeeded("Inventory is unconfirmed after respawn; reconnect to read it again.")
        build = check_state(
            snapshot, checked_profile, recovering=True, allow_full_bag=True,
            allow_build_change=True,
        )
        if self.profile.get('restPotionCooldownSeconds') and fresh_observation:
            from playthrough.automation.farming.potions import observe_recovery_stock
            observe_recovery_stock(self, snapshot)
        self.update_build(snapshot, build)
        self.check_observation_issues(snapshot)
        if self.profile.get('emergencyMelee') and snapshot['map']==self.profile['mapId'] and not self.emergency_armed:
            gear=self.profile['meleeLoadout'];limits=self.health_limits()
            receipt=self.host.request(dict(op='recover',mapId=snapshot['map'],recoveryIntent='policy',
                minFightHp=limits['start'],combatReserveHp=limits['reserve'],
                emergencyMeleeDefinitions=[*self.primary_monsters, *(m["id"] for m in self.profile.get("secondaryMonsters", []))],recoveryMeleeLoadout=[gear['Weapon'],gear['Shield']]))
            if receipt.get('status')!='confirmed':raise StateUnavailable('Emergency recovery policy was not acknowledged.')
            self.emergency_armed=True
        if not allow_low_health and player["Hp"] < self.health_limits()["reserve"]:
            raise RecoveryNeeded("health-low", snapshot)
        self.reconciliation.observe_progress(snapshot)
        return snapshot

    def update_build(self, snapshot, build):
        """Adopt live combat data without changing the published validation."""
        player = snapshot["player"]
        if build != self.live_build:
            # Runtime adaptation is not republication of the old benchmark. Keep
            # damage reserves and let the existing health/death policies respond
            # to actual outcomes with the newly observed gear.
            self.live_build = build
            self.approach_target = None
            self.reset_positioning()
            self.flow.target = None
            self.flow.force_recovery = True
            diagnostic = getattr(self.host, "diagnostic", None)
            if diagnostic:
                diagnostic(
                    "build-adapted",
                    dict(
                        cause="Verified combat build changed; rechecking health and resuming.",
                        maxHp=build["maxHp"],
                    ),
                )
        if self.hunt_manager:
            self.hunt_manager.tick(self.profile)
            self.hunt_manager.set_build(self.profile, build)
            self.fight_measurements = self.hunt_manager.trial(self.profile)[
                "fightMeasurements"
            ]
        self.max_hp = player["MaxHp"]
        if uses_health_limits(self.profile):
            self.host.health_floor_map = self.profile["mapId"]
            self.host.health_floor_fraction = (
                self.health_limits()["reserve"] / self.max_hp
            )
        self.last_position = {
            "mapId": snapshot.get("map"),
            "x": player.get("X"),
            "y": player.get("Y"),
        }

    def check_observation_issues(self, snapshot):
        """Separate optional loot loss, recoverable combat data and input locks."""
        diagnostics = self.observation_section(snapshot, "issues")
        self.loot_available = not bool(diagnostics.get("GroundItemIssue"))
        if diagnostics.get("CutsceneInputLocked"):
            # A server-controlled scene/challenge is not a stale combat snapshot.
            # Never reconnect merely to bypass its input lock.
            self.combat_issue_since = None
            raise StateUnavailable("Scene/challenge input is locked; waiting for verified state.")
        if diagnostics.get("NpcCombatIssue"):
            if self.combat_issue_since is None:
                self.combat_issue_since = self.clock()
            if self.clock() - self.combat_issue_since >= 15 and not has_pending(
                self.pending_state(snapshot)
            ):
                raise SessionRefreshNeeded(
                    "Combat observations remain unsupported after15 seconds; refreshing the session."
                )
            raise StateUnavailable("Combat observations unsupported; waiting briefly for reconciliation.")
        self.combat_issue_since = None

    def raw_state(self):
        self.ensure_running()
        observe = getattr(self.host, "farm_state", None)
        return observe() if observe else self.host.state(self.profile["mapId"])

    def observation_section(self, snapshot, section):
        """Prefer the combined snapshot; query diagnostics only for older hosts."""
        value = snapshot.get(section)
        if value is not None:
            return value
        return self.host.request({"op": "observe", "section": "diagnostics"}).get("changes") or {}

    def pending_state(self, state):
        return self.observation_section(state, "pending")

    def exclude_target(self, target_id, seconds):
        return combat.exclude_target(self, target_id, seconds)

    def apply_action_health(self, command):
        return dispatch.apply_action_health(self, command)

    def action(self, operation, accepted=("confirmed",), **fields):
        return dispatch.action(self, operation, accepted, **fields)

    def walk(self, point, *, snapshot=None):
        return movement.walk(self, point, snapshot=snapshot)

    @staticmethod
    def no_route(error):
        return movement.no_route(error)

    def recover(self, snapshot, full=False, resume=False, *, for_pull=False):
        return resting.recover(self, snapshot, full, resume, for_pull=for_pull)

    drop_identity = staticmethod(drop_identity)

    @timed_activity("looting")
    def loot(self, scope=None):
        self.explain("looting", "Collecting new drops near the confirmed kill.")
        return collect_loot(self, scope)

    def target(self):
        return combat.target(self)

    def primary_target(self):
        return combat.target(self, include_secondary=False)

    def fight(self, target, allow_opportunity=True, *, snapshot=None):
        return combat.fight(self, target, allow_opportunity, snapshot=snapshot)

    def safe_rest_site(self, state):
        return resting.safe_rest_site(self, state)

    def wait_for_spawn(self, seconds=30):
        return resting.wait_for_spawn(self, seconds)

    def positioning_destination(self, snapshot=None):
        return movement.positioning_destination(self, snapshot)

    def reposition(self, destination=None, *, snapshot=None):
        return movement.reposition(self, destination, snapshot=snapshot)

    def unstick(self, target_id):
        return movement.unstick(self, target_id)

    def run(self):
        try:
            while self.clock() < self.deadline:
                if self.auction is not None:
                    self.auction.tick(self.host)
                self.flow.tick()
                if self.clock() - self.last_report >= 30:
                    route.emit({"status": "farming", **self.summary()})
                    self.last_report = self.clock()
        finally:
            self.activity.stop()
            self.flow.transition(FarmState.STOPPED, "run-ended")

    def summary(self):
        return {
            "deaths": self.deaths,
            "lifeKills": self.life_kills,
            "kills": self.kills,
            "killsWithoutExp": self.kills_without_exp,
            "pickups": self.pickups,
            "killsByEnemy": [dict(row) for row in self.kills_by_enemy.values()],
            "collectedMaterials": list(self.collected_materials.values()),
            "phase": self.phase,
            "fsmState": self.flow.current.value,
            "activity": self.activity.current,
            "activitySeconds": self.activity.snapshot(),
            "lootDecision":getattr(self,"loot_decision",None),
            "decisionCode": self.decision_code,
            "decisionNote": self.decision_note,
            "inactivityRechecks": self.reconciliation.inactivity_rechecks,
            "unstuckAttempts": self.unstuck_attempts,
            "waitingSeconds": round(
                self.wait_seconds
                + (
                    self.clock() - self.wait_started
                    if self.wait_started is not None
                    else 0
                )
            ),
            "seconds": round(self.clock() - self.started),
            "recoverySeconds": round(
                self.rest_seconds
                + (
                    self.clock() - self.recovery_started
                    if self.recovery_started is not None
                    else 0
                )
            ),
        }


def create_job(host,profile,seconds,*,goals=(),clock=time.monotonic,factory=Farmer):
    """Construct the standard farmer with optional material completion goals."""
    job=factory(host,profile,seconds,clock=clock)
    job.material_goals=tuple(goals)
    return job

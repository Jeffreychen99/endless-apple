"""Reconcile pending actions and death bookkeeping; never heal or route here."""

from playthrough.automation.farming.runtime_support import route
from playthrough.automation.farming.outcomes import SessionRefreshNeeded, StateUnavailable, recoverable_action

from playthrough.automation.common.observations import PENDING_ACTIONS, has_pending


class Reconciliation:
    def __init__(self, farmer):
        self.farmer = farmer
        self.reason = None
        self.death_revision = getattr(farmer.host, "death_revision", 0)
        self.awaiting_respawn = False
        self.dead_latched = False
        self.choose_after_death = False
        self.previous_life_kills = 0
        self.next_notice = 0
        self.failed_target = None
        self.failed_pickup = None
        self.waiting_for_experience = False
        self.movement_origin = None
        self.last_productive_at = farmer.clock()
        self.productive_origin = None
        self.last_progress_at = farmer.clock()
        self.next_inactivity_check = farmer.clock() + 120
        self.inactivity_rechecks = 0
        self.idle_rechecks = 0
        self.movement_failures = 0
        self.movement_failed_at = None
        self.next_hunt_handoff = 0
        self.room_exit_requested = False

    def leave_room(self, snapshot):
        """Attach an explicit adjacent exit to native recovery; never replay travel."""
        farmer = self.farmer
        room = farmer.profile.get('roomRecovery')
        if not room:
            return False
        if snapshot.get('map') != farmer.profile['mapId']:
            self.room_exit_requested = False
            return False
        from playthrough.automation.farming.areas import local_recovery
        if local_recovery(farmer,snapshot):return False
        pending = snapshot.get('pending') or {}
        if self.room_exit_requested:
            return pending.get('controllerActivity') == 'Recovery'
        if (not snapshot.get('ready') or snapshot['player']['Hp']<=0
                or pending.get('controllerActivity') not in (None,'Idle','Recovery')
                or snapshot['player']['Hp']>farmer.health_limits()['start']
                or has_pending(dict(pending,controllerActivity='Idle'))):
            return False
        farmer.ensure_running()
        result = farmer.host.request(dict(op='recover', mapId=snapshot['map'],
            recoveryIntent='exit', target=room['mapId']))
        if result.get('status') != 'recovering':
            raise StateUnavailable('Room recovery exit was not accepted; reconcile before further work.')
        self.room_exit_requested = True
        farmer.explain('leaving-room','Leaving the hunting room before healing.')
        return True

    def recovery_finished(self, snapshot):
        """Fresh settled safety can replace a notification consumed by observe."""
        pending = snapshot.get('pending') or {}
        if (not snapshot.get('ready') or (snapshot.get('player') or {}).get('Hp',0)<=0
                or pending.get('controllerActivity')!='Idle' or has_pending(pending)):
            return False
        if (snapshot.get('emergency-loot') is True and snapshot['map']==self.farmer.profile['mapId']
                and snapshot['player']['Hp']>self.farmer.health_limits()['reserve']):return True
        if (snapshot.get('safety') or {}).get('immediateDanger') is not False:return False
        return self.farmer.safe_rest_site(snapshot)

    def resume_hunt(self,snapshot):
        """Ask native recovery to yield; the controller rechecks every guard."""
        farmer=self.farmer
        pending=snapshot.get('pending') or {}
        player=snapshot.get('player') or {}
        limits=farmer.health_limits()
        # A short tactical retreat inside the room is not the outside-healing
        # cycle. Resume eligible combat after safe separation above entry HP.
        handoff_hp = (limits['start']+1 if farmer.profile.get('roomRecovery')
            and not farmer.profile.get('fixedCornerPull')
            and not getattr(farmer.flow,'healing_to_resume',False) else limits['resume'])
        if farmer.profile.get('minPullHealthPercent') and player.get('MaxHp'):
            from playthrough.automation.farming.health import pull_health_floor
            handoff_hp = pull_health_floor(farmer.profile, limits, player, farmer.flow.healing_to_resume)
        if (not snapshot.get('ready') or snapshot.get('map')!=farmer.profile['mapId']
                or pending.get('controllerActivity')!='Recovery'
                or player.get('Hp',0)<handoff_hp
                or limits['reserve']>=handoff_hp
                or (snapshot.get('safety') or {}).get('immediateDanger') is not False
                or has_pending(dict(pending,controllerActivity='Idle'))
                or farmer.clock()<self.next_hunt_handoff):
            return False
        self.next_hunt_handoff=farmer.clock()+1
        farmer.ensure_running()
        receipt=farmer.host.request(dict(op='recover',mapId=snapshot['map'],recoveryIntent='hunt',
            huntContinuation=True,minFightHp=handoff_hp,combatReserveHp=limits['reserve']))
        if receipt.get('status')!='confirmed':return False
        farmer.explain('recovery-handoff','Health and safe separation confirmed; rechecking hunt targets.')
        return True

    def observe_progress(self, snapshot):
        player = snapshot["player"]
        if (
            snapshot["map"] != self.farmer.profile["mapId"]
            or player["Hp"] < self.farmer.health_limits()["resume"]
            or has_pending(snapshot.get("pending") or {})
        ):
            self.next_inactivity_check = self.farmer.clock() + 120
        progress = (
            snapshot["map"],
            player["X"],
            player["Y"],
            self.farmer.kills,
            self.farmer.pickups,
        )
        if progress != self.movement_origin:
            self.movement_origin = progress
            self.last_progress_at = self.farmer.clock()
            self.movement_failures = 0
            self.movement_failed_at = None
        elif (
            self.movement_failures >= 2
            and self.movement_failed_at is not None
            and self.farmer.clock() - self.movement_failed_at >= 60
            and not player["Sitting"]
            and not has_pending(snapshot.get("pending") or {})
        ):
            raise SessionRefreshNeeded(
                "Repeated settled movement failures without progress for60 seconds; refreshing the session."
            )

        productive=(self.farmer.kills,self.farmer.pickups,
                    (snapshot.get('experience') or {}).get('Total'))
        if productive!=self.productive_origin:
            self.productive_origin=productive
            self.last_productive_at=self.farmer.clock()
            self.next_inactivity_check=self.last_productive_at+120
            self.idle_rechecks=0

    def reassess_inactivity(self, snapshot):
        """Reconsider choices, never replay inputs or reconnect just for an empty map."""
        farmer = self.farmer
        now = farmer.clock()
        if (
            snapshot["map"] != farmer.profile["mapId"]
            or snapshot["player"]["Hp"] < farmer.health_limits()["resume"]
            or has_pending(farmer.pending_state(snapshot))
            or self.awaiting_respawn or self.waiting_for_experience
        ):
            self.next_inactivity_check = now + 120
            return False
        if now < self.next_inactivity_check or now - self.last_productive_at < 120:
            return False
        self.next_inactivity_check = now + 120
        self.inactivity_rechecks += 1
        self.idle_rechecks += 1
        farmer.approach_target = None
        farmer.reset_positioning(reset_timers=True)
        # Preserve active contest/blocked-target cooldowns and all pickup quarantine.
        farmer.blocked_targets = {key: end for key, end in farmer.blocked_targets.items() if end > now}
        if farmer.hunt_manager:
            farmer.hunt_manager.last_check = now - 10
        farmer.explain("reassessing", "No recent progress; reassessing targets, exploration and hunt availability.")
        route.emit(dict(status="inactivity-recheck", inactivityRechecks=self.inactivity_rechecks,
                        seconds=round(now - self.last_productive_at)))
        return True

    def movement_failed(self, snapshot):
        # Called only after a fresh observation establishes settled ownership.
        self.observe_progress(snapshot)
        if self.movement_failed_at is None:
            self.movement_failed_at = self.farmer.clock()
        self.movement_failures += 1

    def reconcile_shutdown_death(self):
        """Capture a death received while the old host was stopping safely."""
        if getattr(self.farmer.host, "death_revision", 0) <= self.death_revision:
            return False
        self.begin("player-dead")
        return True

    def begin(self, reason):
        self.farmer.uncertain_pickups.update(self.farmer.pickup_in_flight)
        if reason == "player-dead":
            revision = getattr(self.farmer.host, "death_revision", 0)
            if not self.dead_latched or revision > self.death_revision:
                self.dead_latched = True
                self.awaiting_respawn = True
                self.choose_after_death = True
                self.previous_life_kills = self.farmer.life_kills
                self.farmer.life_kills = 0
                self.farmer.deaths += 1
                # Retain fatal evidence but start the new life with the validated
                # health policy. A lethal hit cannot make recovery demand >100% HP.
                self.farmer.observed_fight_loss = 0
                self.farmer.observed_largest_hit = 0
                if self.farmer.hunt_manager:
                    trial = self.farmer.hunt_manager.trial(self.farmer.profile)
                    trial["deaths"] = trial.get("deaths", 0) + 1
                    trial["liveMaxDamageHp"] = 0
                    trial["liveLargestHitHp"] = 0
                self.clear_objectives()
            self.death_revision = getattr(self.farmer.host, "death_revision", 0)
        self.notice(reason)

    def clear_objectives(self):
        farmer = self.farmer
        farmer.approach_target = None
        farmer.reset_positioning()
        farmer.blocked_targets.clear()
        farmer.skipped_drops.clear()
        # Only a confirmed map change makes a pickup identity irrelevant.

    def notice(self, reason):
        now = self.farmer.clock()
        if now >= self.next_notice or self.reason != reason:
            route.emit(
                dict(
                    status="reconciling",
                    reason=reason,
                    deaths=self.farmer.deaths,
                    lifeKills=self.farmer.life_kills,
                )
            )
            self.next_notice = now + 15
        self.reason = reason

    def wait(self, reason, seconds=1):
        self.notice(reason)
        self.farmer.ensure_running()
        self.next_inactivity_check = self.farmer.clock() + 120
        with self.farmer.activity.measure("paused"):
            self.farmer.explain("reconciling", str(reason))
            self.farmer.host.cancelled.wait(seconds)
        self.farmer.ensure_running()
        return False

    def settle(self, snapshot):
        """Wait for ownership to clear; reconcile exclusions without acting."""
        farmer = self.farmer
        if self.waiting_for_experience:
            if type((snapshot.get("experience") or {}).get("Total")) is not int:
                return self.wait("Waiting for verified EXP before combat")
            self.waiting_for_experience = False
        if has_pending(farmer.pending_state(snapshot)):
            if self.resume_hunt(snapshot):return False  # Reobserve after releasing recovery ownership.
            return self.wait("Waiting for pending action reconciliation")
        farmer.host.pending_operation = None
        farmer.pickup_in_flight.clear()
        if self.failed_pickup is not None:
            for drop in snapshot.get("nearby", {}).get("items", []):
                if drop["Id"] == self.failed_pickup:
                    farmer.uncertain_pickups.add(farmer.drop_identity(drop))
            self.failed_pickup = None
        if self.failed_target is not None:
            farmer.blocked_targets[self.failed_target] = farmer.clock() + 15
            self.failed_target = None
        return True

    def death_destination(self, snapshot):
        if not self.choose_after_death:
            return None
        self.choose_after_death = False
        if (
            self.previous_life_kills < self.farmer.death_switch_kills
            and self.farmer.hunt_manager
        ):
            return self.farmer.hunt_manager.after_death(
                self.farmer.profile, snapshot["map"]
            )
        return dict(self.farmer.profile)

    def action_failed(self, error, target=None):
        """Only action types this farmer sends qualify for settled replanning."""
        if not recoverable_action(error):
            return False
        if error.operation in ("sit","stand") and error.status=="unconfirmed":
            # A timed-out posture can leave local sitting state stale. Starting
            # another healing loop only renews its watchdog, not the posture.
            # Reconcile once through session recovery; never replay this command.
            raise SessionRefreshNeeded(
                "Posture was not confirmed; safely reconnect to reconcile sitting and position."
            )
        if error.reason == "inventory-unverified":
            self.farmer.uncertain_pickups.update(self.farmer.pickup_in_flight)
            raise SessionRefreshNeeded(
                "Inventory requires a fresh verified login; no action replayed."
            )
        if error.reason == "experience-unavailable":
            self.waiting_for_experience = True
        if error.operation == "pickup":
            self.failed_pickup = (self.farmer.last_action or {}).get("target")
        if target is not None:
            self.failed_target = target["Id"]
        self.begin(
            "player-dead" if error.reason == "player-dead" else "action-unsettled"
        )
        return True

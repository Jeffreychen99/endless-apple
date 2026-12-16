"""Three gameplay states. Check owns decisions; the session runner owns login."""

from enum import Enum

from playthrough.automation.farming.decisions import HealingMode, healing_mode, can_start_fight
from playthrough.automation.farming.health import pull_health_floor, uses_health_limits
from playthrough.automation.farming.material_goals import goals_reached
from playthrough.automation.farming.outcomes import ActionError, FightKind, HealthBudgetExceeded, RecoveryNeeded, RunStopped, StateUnavailable, StopReason
from playthrough.automation.farming.relocation import Relocator, RelocationPlan
from playthrough.automation.farming.loot import KillLoot
from playthrough.automation.farming.runtime_support import route


_UNSELECTED = object()

class FarmState(str, Enum):
    CHECK = "check"
    ACT = "act"
    STOPPED = "stopped"


TRANSITIONS = {
    FarmState.CHECK: {FarmState.ACT},
    FarmState.ACT: {FarmState.ACT},
    FarmState.STOPPED: set(),
}


class FarmFlow:
    def __init__(self, farmer):
        self.farmer = farmer
        self.current = FarmState.CHECK
        self.target = None
        self.waiting_for_safety = False
        self.force_recovery = False
        self.healing_to_resume = False
        self.relocator = Relocator(farmer)
        self.handlers = {FarmState.CHECK:self.check, FarmState.ACT:self.act}

    def act(self):
        return self.relocate() if self.relocator.plan is not None else self.hunt()

    def transition(self, next_state, cause="completed"):
        if self.current == FarmState.STOPPED and next_state != FarmState.STOPPED:
            raise RuntimeError("A stopped farming flow cannot resume.")
        if next_state not in TRANSITIONS[self.current] and next_state not in (
            FarmState.CHECK, FarmState.STOPPED,
        ):
            raise RuntimeError(f"Invalid farming transition: {self.current.value} -> {next_state.value}")
        previous = self.current
        self.current = next_state
        self.farmer.host.diagnostic_phase = next_state.value
        diagnostic = getattr(self.farmer.host, "diagnostic", None)
        if diagnostic and previous != next_state:
            diagnostic("transition", dict(fromState=previous.value, toState=next_state.value, cause=cause))

    def recheck(self, reason, *, heal=False):
        self.farmer.reconciliation.begin(reason)
        self.target = None
        self.force_recovery |= heal
        self.transition(FarmState.CHECK, reason)

    def tick(self):
        if self.current == FarmState.STOPPED:
            return
        self.farmer.ensure_running()
        self.farmer.host.diagnostic_phase = self.current.value
        try:
            next_state = self.handlers[self.current]()
        except (RecoveryNeeded, route.PlayerDied) as error:
            reason = error.reason if isinstance(error, RecoveryNeeded) else "player-dead"
            self.recheck(reason, heal=True)
            self.farmer.reconciliation.wait(reason)
            return
        except StateUnavailable as error:
            diagnostic = getattr(self.farmer.host, "diagnostic", None)
            if diagnostic and self.farmer.reconciliation.reason != str(error):
                diagnostic("pause", dict(cause=str(error), fsmState=self.current.value))
            self.recheck("state-unavailable")
            self.farmer.reconciliation.wait(str(error), 5)
            return
        except ActionError as error:
            if not self.farmer.reconciliation.action_failed(error, self.target):
                raise
            self.recheck("action-unsettled", heal=True)
            return
        except route.ResponseTimeout:
            self.recheck("response-timeout", heal=True)
            return
        except route.SafetyRetreat:
            self.waiting_for_safety = True
            self.recheck("host-retreat", heal=True)
            return
        self.transition(next_state)

    def check(self):
        farmer = self.farmer
        # Urgent conditions precede healing, hunt selection and movement.
        snapshot = None
        if getattr(farmer, 'profile', {}).get('roomRecovery'):
            snapshot = farmer.state(at_hunt=False, allow_low_health=True)
            if (snapshot["map"] == farmer.profile["mapId"]
                    and snapshot["player"]["Hp"] <= farmer.health_limits()["start"]):
                self.healing_to_resume = True
            if farmer.reconciliation.leave_room(snapshot):
                self.waiting_for_safety=True
                farmer.host.cancelled.wait(.5)
                return FarmState.CHECK

        if self.waiting_for_safety and (
            farmer.reconciliation.awaiting_respawn
            or getattr(farmer.host, "death_revision", 0) > farmer.reconciliation.death_revision
        ):
            self.waiting_for_safety = False  # A new life cannot wait for the old retreat's safe event.
        if self.waiting_for_safety:
            with farmer.activity.measure("retreating"):
                if not farmer.host.wait_until_safe(timeout=1):
                    snapshot=farmer.state(at_hunt=False,allow_low_health=True)
                    if (farmer.reconciliation.recovery_finished(snapshot)
                            or farmer.reconciliation.resume_hunt(snapshot)):
                        self.waiting_for_safety=False
                    return FarmState.CHECK
                self.waiting_for_safety = False
                snapshot = None  # A safety wait can span movement or recovery.
        if snapshot is None:
            snapshot = farmer.state(at_hunt=False, allow_low_health=True)
        if not farmer.reconciliation.settle(snapshot):
            return FarmState.CHECK
        objective = getattr(farmer, 'objective_complete', None)
        if objective is not None and objective(snapshot):
            farmer.explain('quest-objective', 'Server quest objective is complete; returning to the quest coordinator.')
            raise RunStopped(StopReason.GOAL)
        reached = goals_reached(snapshot, getattr(farmer, 'material_goals', ()))
        if reached is None:
            raise StateUnavailable('Material goals require a supported inventory snapshot.')
        if reached:
            farmer.explain('material-goal', 'Requested material totals confirmed in the bag.')
            raise RunStopped(StopReason.GOAL)
        destination = farmer.reconciliation.death_destination(snapshot)
        if destination:
            self.relocator.schedule(RelocationPlan("death", destination))
        elif snapshot["map"] != farmer.profile["mapId"] and not self.relocator.travelling:
            self.relocator.schedule(RelocationPlan("return", dict(farmer.profile)))
        snapshot = self.prepare_health(snapshot) or snapshot
        if self.relocator.plan is not None:
            return FarmState.ACT
        from playthrough.automation.farming.areas import outside_pull_area, prepare as prepare_area
        snapshot=prepare_area(farmer,snapshot)
        if getattr(farmer, "deferred_loot", None):
            # Only remembered own-kill drops qualify; preexisting ground loot stays excluded.
            snapshot = farmer.loot(KillLoot.remembered(snapshot["map"]))
        if outside_pull_area(farmer.profile,snapshot):
            farmer.area_return_pending=True
            return self.choose_fallback_work(snapshot,False,secondary=None)
        reassessed = farmer.reconciliation.reassess_inactivity(snapshot)
        # The native kite selector ranks reachable primaries before configured
        # secondaries. Reuse that single read-only selection within this Check.
        secondary = _UNSELECTED
        if farmer.kite and farmer.profile.get("secondaryMonsters"):
            target = farmer.target()
            secondary = None
            if target is not None and target["DefinitionId"] not in farmer.primary_monsters:
                secondary, target = target, None
        else:
            target = farmer.primary_target()
        if farmer.hunt_manager:
            destination = farmer.hunt_manager.consider(farmer, target)
            if destination:
                self.target = None
                self.relocator.schedule(RelocationPlan("competition", destination))
                return FarmState.CHECK  # The next check prepares travel health.
        if target is None:
            return self.choose_fallback_work(snapshot, reassessed, secondary=secondary)
        return self.choose_hunt(target)

    def choose_hunt(self, target):
        self.target = target
        self.farmer.explain("target-ready", "A reachable enemy is selected; ready to hunt.")
        return FarmState.ACT

    def choose_fallback_work(self, snapshot, reassessed, *, secondary=_UNSELECTED):
        """Use configured kiting secondaries before exploring for another primary."""
        farmer = self.farmer
        self.target = None
        if reassessed and farmer.reconciliation.idle_rechecks >= 2 and farmer.hunt_manager:
            destination = farmer.hunt_manager.after_inactivity(farmer, snapshot)
            if destination:
                farmer.explain("idle-hunt-switch", "Prolonged inactivity; travelling to another eligible hunt.")
                self.relocator.schedule(RelocationPlan("inactivity", destination))
                return FarmState.CHECK
        kite_secondaries = farmer.kite and bool(farmer.profile.get("secondaryMonsters"))
        if kite_secondaries:
            if secondary is _UNSELECTED:
                secondary = farmer.target()
            if secondary is not None:
                return self.choose_hunt(secondary)
        fixed=farmer.profile.get('combatPosition')
        if fixed:
            from playthrough.automation.farming.areas import scout_destination
            position=scout_destination(farmer,snapshot)
        else:position=farmer.positioning_destination(snapshot)
        if position is not None:
            farmer.explain("exploring", "Moving to a confirmed better farming area.")
            self.relocator.schedule(RelocationPlan("explore", position=position))
            return FarmState.ACT
        if not kite_secondaries and farmer.profile.get("secondaryMonsters") != []:
            secondary = farmer.target()
            if secondary is not None:
                return self.choose_hunt(secondary)
        if (fixed and farmer.profile.get('minPullHealthPercent')
                and snapshot.get('map') == farmer.profile['mapId']
                and snapshot.get('safety', {}).get('immediateDanger') is False
                and snapshot['player']['Hp'] < pull_health_floor(
                    farmer.profile, farmer.health_limits(), snapshot['player'], self.healing_to_resume)):
            farmer.recover(snapshot, for_pull=True)
            return FarmState.CHECK
        if farmer.position_candidate is not None:
            farmer.explain("confirm-position", "Confirming a better farming area; resting until a move is selected.")
        elif farmer.blocked_targets:
            farmer.explain("targets-deferred", "Nearby targets are temporarily unavailable or contested; resting and rechecking.")
        else:
            farmer.explain("targets-deferred" if getattr(farmer,"targets_present",False) else "no-target",
                           getattr(farmer,"target_selection_note",None) or "No reachable enemies; resting and watching for spawns.")
        visible_pull = (fixed and farmer.profile.get('minPullHealthPercent')
                        and getattr(farmer, 'targets_present', False))
        target = farmer.wait_for_spawn(seconds=.75 if visible_pull else 2)
        if target is not None:
            farmer.approach_target = target["Id"]
        return FarmState.CHECK

    def prepare_health(self, snapshot):
        farmer = self.farmer
        limits = farmer.health_limits()
        player = snapshot['player']
        in_hunt_room = bool(farmer.profile.get('roomRecovery') and snapshot['map'] == farmer.profile['mapId'])
        if in_hunt_room and player['Hp'] <= limits['start']:
            self.healing_to_resume = True
        elif player['Hp'] >= limits['resume']:
            self.healing_to_resume = False
        tactical_pull = (in_hunt_room and farmer.profile.get('fixedCornerPull')
                         and self.force_recovery and not self.healing_to_resume
                         and player['Hp'] < pull_health_floor(farmer.profile, limits, player))
        if tactical_pull and not farmer.profile.get("minPullHealthPercent"):
            self.healing_to_resume = True
        mode = healing_mode(
            limits, policy_enabled=uses_health_limits(farmer.profile),
            travelling=self.relocator.travelling,
            forced=self.healing_to_resume or (self.force_recovery and not in_hunt_room),
        )
        if mode == HealingMode.FULL:
            self.schedule_health_budget_relocation(snapshot, limits)
            snapshot = farmer.recover(snapshot, full=True)
        elif mode == HealingMode.RESUME:
            snapshot = farmer.recover(snapshot, resume=True)
        elif tactical_pull:
            snapshot = farmer.recover(snapshot, for_pull=True)
        else:
            snapshot = farmer.recover(snapshot)
        if snapshot['player']['Hp']>=limits['resume']:
            self.healing_to_resume=False
            if mode!=HealingMode.NORMAL and farmer.profile.get('combatPosition'):farmer.area_return_pending=True
        self.force_recovery = False
        return snapshot

    def schedule_health_budget_relocation(self, snapshot, limits):
        """Choose a usable alternative without lowering the old emergency reserve."""
        detail = (
            f"Observed damage exceeds the hunt recovery budget "
            f"(reserve {limits['reserve']}, resume {limits['resume']}, "
            f"maximum {snapshot['player']['MaxHp']})."
        )
        if limits["reserve"] >= snapshot["player"]["MaxHp"]:
            raise HealthBudgetExceeded(detail + " The emergency reserve leaves no safe travel budget.")
        if self.relocator.plan is None or self.relocator.plan.reason != "health-budget":
            destination = (
                self.farmer.hunt_manager.after_health_budget(self.farmer, snapshot)
                if self.farmer.hunt_manager else None
            )
            if destination is None:
                raise HealthBudgetExceeded(detail + " No validated, compatible, reachable alternative is available.")
            self.target = None
            self.relocator.schedule(RelocationPlan("health-budget", destination))
            route.emit(dict(
                status="health-budget-relocation", mapId=snapshot["map"],
                destinationMapId=destination["mapId"], reserveHp=limits["reserve"],
                resumeHp=limits["resume"], observedDamageHp=self.farmer.observed_fight_loss,
                reason="Recover fully before switching to a validated alternative.",
            ))

    def hunt_ready(self, snapshot):
        farmer = self.farmer
        return (
            self.target is not None
            and not self.force_recovery
            and can_start_fight(
                snapshot["player"]["Hp"], farmer.health_limits(),
                policy_enabled=uses_health_limits(farmer.profile),
            )
            and farmer.reconciliation.settle(snapshot)
        )

    def hunt(self):
        farmer = self.farmer
        if self.target is None:
            raise RuntimeError("Hunt requires a target selected by Check.")
        before_fight = farmer.state()
        if not self.hunt_ready(before_fight):
            return FarmState.CHECK
        if before_fight["player"]["Sitting"]:
            farmer.action("stand")
            before_fight = farmer.state()
            if not self.hunt_ready(before_fight):
                return FarmState.CHECK
        cooldown = farmer.clock() + 20 if farmer.position_active else None
        farmer.reset_positioning(cooldown_until=cooldown)
        approaching = self.target.get("steps", 0) > 8
        farmer.explain("approaching" if approaching else "fighting",
                       "Approaching the selected enemy." if approaching else "Fighting the selected enemy.")
        outcome = farmer.fight(self.target, allow_opportunity=False, snapshot=before_fight)
        if outcome.kind == FightKind.KILLED:
            farmer.last_kill_at = (before_fight["map"], farmer.clock())
            scope = KillLoot.from_fight(before_fight, outcome.kill_position)
            self.target = None
            farmer.loot(scope)
            if farmer.clock() < farmer.deadline and not farmer.host.cancelled.is_set():
                farmer.action("loot-end")
            return FarmState.CHECK
        if outcome.kind == FightKind.APPROACHED:
            return FarmState.CHECK  # Keep target commitment; Check refreshes its route.
        self.target = None
        if outcome.kind == FightKind.NEEDS_RECOVERY:
            self.force_recovery = True
        elif outcome.kind == FightKind.STALLED:
            self.relocator.schedule(RelocationPlan("stuck", target_id=outcome.target["Id"]))
        return FarmState.CHECK

    def relocate(self):
        if self.relocator.travelling and self.farmer.clock() < self.relocator.next_attempt:
            # No travel is being dispatched during backoff; preserve the useful
            # route failure instead of repeatedly announcing movement.
            self.farmer.reconciliation.wait(self.relocator.wait_reason)
            return FarmState.CHECK
        snapshot = self.farmer.state(at_hunt=False, allow_low_health=True)
        with self.farmer.activity.measure("moving"):
            self.farmer.explain("relocating", "Executing the selected exploration or travel plan.")
            self.relocator.step(snapshot)
        return FarmState.CHECK

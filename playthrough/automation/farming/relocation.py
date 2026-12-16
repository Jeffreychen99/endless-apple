"""One relocation mechanism for exploration, correction and cross-map travel."""

from dataclasses import dataclass
from typing import Optional

from playthrough.automation.farming.runtime_support import Error, route


@dataclass(frozen=True)
class RelocationPlan:
    reason: str
    profile: Optional[dict] = None
    target_id: Optional[int] = None
    position: Optional[dict] = None
    adopt_profile: bool = True


class Relocator:
    def __init__(self, farmer):
        self.farmer = farmer
        self.plan = None
        self.next_attempt = 0
        self.wait_reason = "Waiting to replan relocation"

    @property
    def travelling(self):
        return self.plan is not None and self.plan.profile is not None

    def schedule(self, plan):
        self.plan = plan
        self.next_attempt = 0
        self.wait_reason = "Waiting to replan relocation"
        if plan.reason == "competition":
            self.farmer.hunt_manager.depart(
                self.farmer.profile, plan.profile, plan.reason
            )

    def step(self, snapshot):
        farmer = self.farmer
        plan = self.plan
        if plan is None:
            return
        if plan.profile is None:
            if plan.reason == "stuck":
                farmer.unstick(plan.target_id)
            else:
                farmer.reposition(plan.position, snapshot=snapshot)
            self.plan = None
            return
        destination = plan.profile
        if snapshot["map"] != destination["mapId"]:
            if farmer.clock() < self.next_attempt:
                farmer.reconciliation.wait(self.wait_reason)
                return
            self.next_attempt = farmer.clock() + 15
            if snapshot["player"]["Sitting"]:
                farmer.action("stand", mapId=snapshot["map"])
            try:
                if destination["mapId"]==666 and destination.get("combatPosition"):
                    from .areas import reach_hunt
                    reach_hunt(farmer.host,destination)
                else:
                    farmer.host.travel_to(snapshot["map"], destination["mapId"])
            except (
                route.SafetyRetreat,
                route.PlayerDied,
                route.RequestCancelled,
                route.ResponseTimeout,
                route.SessionRefreshRequired,
                route.TravelSupplyError,
            ):
                raise
            except Error as error:
                previous_reason=self.wait_reason
                self.wait_reason = (
                    f"Cannot travel from map {snapshot['map']} to "
                    f"{destination.get('mapName', destination['mapId'])}: {error} "
                    "Waiting for a supported route."
                )
                if self.wait_reason!=previous_reason:
                    route.emit(dict(status="relocation-blocked",reason=self.wait_reason))
                diagnostic = getattr(farmer.host, "diagnostic", None)
                if diagnostic:
                    diagnostic("relocation-blocked", dict(cause=self.wait_reason))
                farmer.reconciliation.wait(self.wait_reason)
                return
            snapshot = farmer.state(at_hunt=False, allow_low_health=True)
        if snapshot["map"] != destination["mapId"]:
            return  # A partial route will be replanned from its observed endpoint.
        if farmer.hunt_manager and plan.adopt_profile:
            farmer.hunt_manager.adopt(farmer, destination, snapshot)
        self.plan = None
        farmer.reconciliation.awaiting_respawn = False
        route.emit(
            dict(status="farming-resumed", cause=plan.reason, deaths=farmer.deaths)
        )

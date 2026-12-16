"""Mutable state of one gather run, retained across reconnects; options stay inputs."""
from __future__ import annotations
from dataclasses import dataclass, field
import threading
from playthrough.automation.gathering.resource_profiles import DEFAULT_RESOURCE


@dataclass
class GatherRuntime:
    profile: dict
    deadline: float
    last_progress: float
    exchange: object = None
    collected_count: int = 0
    initial_count: int | None = None
    started_at: float | None = None
    home_map: int | None = None
    selector: object = None
    respawns: object = None
    resource_changed: object = field(default_factory=threading.Event)
    uncertain_harvest: int | None = None
    uncertain_ground: set = field(default_factory=set)
    redemption_seen: set = field(default_factory=set)
    disable_dash: bool = False


def runtime_for(options):
    if not hasattr(options,'runtime'):
        options.runtime=GatherRuntime(
            profile=getattr(options,'resource_profile',DEFAULT_RESOURCE),
            deadline=getattr(options,'deadline',float('inf')),
            last_progress=getattr(options,'last_progress',0),
            disable_dash=getattr(options,'disable_dash',False))
    return options.runtime

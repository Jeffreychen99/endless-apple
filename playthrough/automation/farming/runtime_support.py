"""Repository paths, shared routing transport, and atomic JSON persistence."""

from playthrough.automation.routing import router as route
from playthrough.automation.common.persistence import atomic_json
from playthrough.automation.common.paths import ROOT, PLAYTHROUGH, HUNTS

HERE = PLAYTHROUGH
Error = route.RouteError


def save(path, value):
    atomic_json(path,value,durable=True,indent=2)

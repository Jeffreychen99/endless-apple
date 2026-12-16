"""Named gathering outcomes; session refresh stays distinct from ordinary recovery."""
from playthrough.automation.routing import router


class RecoveryRequired(router.RouteError):
    pass


class RequiredToolUnavailable(router.RouteError):
    """A missing tool cannot be repaired by healing or travelling to a node."""


class MineReturnRequired(Exception):
    pass


class InventoryRefreshRequired(router.RouteError):
    """Close this live owner safely before loading a fresh inventory."""


class RetryableDisconnect(router.RouteError):
    pass


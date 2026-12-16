"""Shared automation outcomes; preserve uncertainty across all runners."""

class RouteError(Exception):
    pass


class NoKnownRoute(RouteError):
    """No path in the supplied graph; eligible for bounded topology discovery."""


class TransportDeferred(RouteError):
    """Explicit server refusal; safe to reconsider after a polling interval."""
    def __init__(self, step, message):
        self.step = step
        super().__init__(message)


class DerivedRouteBlocked(RouteError):
    def __init__(self, step):
        self.step = step
        super().__init__('Derived ordinary portal is unreachable in settled live state.')


class SessionRefreshRequired(RouteError):
    """Session cannot safely accept further actions; close safely before refreshing."""


class MovementRefreshRequired(SessionRefreshRequired):
    """A sent dash has no authoritative outcome; refresh rather than replay it."""


class HumanVerificationRequired(RouteError):
    """The old playtest session closed on CAPTCHA; its owner decides recovery."""
    def __init__(self):
        super().__init__("Server CAPTCHA response was not confirmed; the session closed without resuming gameplay.")


class TravelSupplyError(RouteError):
    """A ticket purchase needs intervention; do not retry it automatically."""


class InsufficientTravelFunds(TravelSupplyError):
    """The observed wallet cannot cover the offered ticket shortfall."""


class RequestCancelled(RouteError):
    """The caller cancelled an in-flight request; distinct from an action failure."""


class ResponseTimeout(RouteError):
    """Request did not finish; observation must reconcile controller ownership."""


class PlayerDied(RouteError):
    """Authoritative zero HP observed; await the server respawn scene."""
    def __init__(self, message, *, event=None):
        super().__init__(message)
        self.event = event


class LowTravelHealth(RouteError):
    """Ready scene below the minimum health for travel."""


class SafetyRetreat(RouteError):
    """The host owns a retreat; interrupted commands must not replay."""



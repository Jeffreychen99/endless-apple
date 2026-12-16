"""Bounded observation metrics; no gameplay decisions or background polling."""

from collections import deque
from contextlib import contextmanager
from functools import wraps

from playthrough.automation.common.metrics import ActivityTime as SharedActivityTime

ACTIVITIES = ("checking", "fighting", "moving", "looting", "healing", "retreating", "waiting", "paused")


class ActivityTime(SharedActivityTime):
    def __init__(self, clock, activities=ACTIVITIES):
        self.requested = activities[0]
        self.observed = None
        self.resting_injured = False
        super().__init__(clock, activities)

    def switch(self, activity):
        self.requested = activity
        seated_recovery = self.resting_injured and activity in ('waiting', 'checking')
        super().switch(self.observed or ('healing' if seated_recovery else activity))

    @contextmanager
    def measure(self, activity):
        previous = self.requested
        self.switch(activity)
        try:
            yield
        finally:
            self.switch(previous)

    def observe_state(self, snapshot):
        """Native recovery can outlive a Python command or its safety notice."""
        controller = (snapshot.get('pending') or {}).get('controllerActivity')
        if controller is None:
            return  # Unknown does not manufacture a native recovery transition.
        sitting = (snapshot.get('player') or {}).get('Sitting')
        if controller == 'Recovery' and type(sitting) is not bool:
            return
        observed = ('healing' if sitting is True else 'retreating') if controller == 'Recovery' else None
        player = snapshot.get('player') or {}
        injured = (controller == 'Idle' and sitting is True and type(player.get('Hp')) is int
                   and type(player.get('MaxHp')) is int and 0 < player['Hp'] < player['MaxHp'])
        if observed != self.observed or injured != self.resting_injured:
            self.observed = observed
            self.resting_injured = injured
            self.switch(self.requested)


def timed_activity(activity):
    """Measure an action helper without changing its return/error semantics."""
    def decorate(function):
        @wraps(function)
        def measured(farmer, *args, **kwargs):
            with farmer.activity.measure(activity):
                return function(farmer, *args, **kwargs)
        return measured
    return decorate


def sum_activity(previous, current):
    return {key: round(previous.get(key, 0) + current.get(key, 0), 3) for key in ACTIVITIES}


class RecentExperience:
    """At most one point/second, a five-minute window, and no stale zero estimates."""
    WINDOW = 300
    MINIMUM = 60
    STALE = 15

    def __init__(self):
        self.samples = deque()

    def observe(self, now, total):
        if type(total) is not int:
            self.samples.clear()
            return
        if self.samples and (now < self.samples[-1][0] or now - self.samples[-1][0] > self.STALE):
            self.samples.clear()
        if self.samples and int(now) == int(self.samples[-1][0]):
            # Preserve the observation time; use the freshest total in that second.
            self.samples[-1] = (self.samples[-1][0], total)
        else:
            self.samples.append((now, total))
        while self.samples and self.samples[0][0] < now - self.WINDOW:
            self.samples.popleft()

    def rate(self, now):
        if len(self.samples) < 2 or now - self.samples[-1][0] > self.STALE:
            return None
        first = next((row for row in self.samples if row[0] >= now - self.WINDOW), None)
        last = self.samples[-1]
        if first is None or last[0] - first[0] < self.MINIMUM:
            return None
        return round((last[1] - first[1]) * 3600 / (last[0] - first[0]))

"""Exclusive activity timing shared by automation jobs."""
from contextlib import contextmanager

class ActivityTime:
    """Exclusive wall time: a nested action temporarily replaces its parent's label."""
    def __init__(self, clock, activities):
        self.clock = clock
        self.current = activities[0]
        self.since = clock()
        self.totals = dict.fromkeys(activities, 0.0)
        self.stopped = False

    def switch(self, activity):
        now = self.clock()
        if not self.stopped:
            self.totals[self.current] += max(0, now - self.since)
        self.since = now
        self.current = activity

    @contextmanager
    def measure(self, activity):
        previous = self.current
        self.switch(activity)
        try:
            yield
        finally:
            self.switch(previous)

    def snapshot(self):
        result = dict(self.totals)
        if not self.stopped:
            result[self.current] += max(0, self.clock() - self.since)
        return {key: round(value, 3) for key, value in result.items()}

    def stop(self):
        self.switch(self.current)
        self.stopped = True


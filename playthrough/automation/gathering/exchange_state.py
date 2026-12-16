"""Run-owned exchange requests and confirmed quota evidence, independent of the UI."""
import threading
import time
from playthrough.automation.common.quest_usage import QuestUsage


class ExchangeState:
    def __init__(self, usage_path=None, usage_clock=time.time):
        self.lock = threading.RLock()
        self.state = 'idle'
        self.usage = QuestUsage(usage_path, usage_clock)

    def request(self):
        with self.lock:
            if self.state != 'idle':
                return False
            self.state = 'requested'
            return True

    def requested(self):
        with self.lock:
            return self.state == 'requested'

    def update(self, state):
        with self.lock:
            self.state = state

    def confirmed(self, transaction, quest, profile):
        turn_in = (profile or {}).get('turnIn', {})
        with self.lock:
            return self.usage.confirmed(transaction, quest, daily=(
                turn_in.get('questId') == quest and
                turn_in.get('referenceDailyLimit') is not None))

    def quota(self, quest):
        with self.lock:
            return self.usage.recent(quest) if quest else None, self.usage.recent(daily_only=True)

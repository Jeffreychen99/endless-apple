"""Durable confirmed quest uses, without guessing the server's reset clock."""
import json
import time
from pathlib import Path
from playthrough.automation.common.persistence import atomic_json


class QuestUsage:
    def __init__(self, path=None, clock=time.time):
        self.path=Path(path) if path else None
        self.clock=clock
        saved=json.loads(self.path.read_text()) if self.path and self.path.exists() else dict(version=1,events=[])
        if saved.get('version')!=1 or not isinstance(saved.get('events'),list):
            raise ValueError('Unsupported quest usage ledger; retain it for reconciliation.')
        self.events=saved['events']

    def confirmed(self, transaction, quest, *, daily=False):
        if any(e['transaction']==transaction for e in self.events):return False
        events=self.events+[dict(transaction=transaction,quest=quest,at=self.clock(),daily=daily)]
        if self.path:atomic_json(self.path,dict(version=1,events=events),durable=True)
        self.events=events
        return True

    def recent(self, quest=None, *, daily_only=False):
        now=self.clock()
        return sum((quest is None or e['quest']==quest) and (not daily_only or e.get('daily',False))
                   and now-86400<e['at']<=now for e in self.events)

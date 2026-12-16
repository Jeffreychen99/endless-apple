"""Task results and uncertain dialogue writes; dates never invent server eligibility."""
import json
import time
from pathlib import Path
from playthrough.automation.common.persistence import atomic_json


class Ledger:
    def __init__(self,path,clock=time.time):
        self.path=Path(path);self.clock=clock
        self.data=json.loads(self.path.read_text()) if self.path.exists() else dict(version=1,tasks={})
        if self.data.get('version')!=1 or not isinstance(self.data.get('tasks'),dict):raise ValueError('Unsupported task ledger; retain for reconciliation.')
    def row(self,key):return self.data['tasks'].setdefault(key,{})
    def save(self):atomic_json(self.path,self.data,durable=True)
    def update(self,key,status,**fields):
        self.row(key).update(status=status,checkedAt=self.clock(),**fields);self.save()
    def pending(self,key,intent):
        self.row(key)['pending']=intent;self.save()
    def resolve(self,key):
        self.row(key).pop('pending',None);self.save()

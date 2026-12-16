"""Observed per-node refill windows, never an assertion of off-map stock."""
import json
import threading
import statistics
import time
from playthrough.automation.common.persistence import atomic_json


class RespawnTracker:
    def __init__(self,path,profiles,clock=time.time):
        self.path,self.clock=path,clock
        self.lock=threading.RLock()
        self.config={f"{p['mapId']}:{n['id']}":(p['mapSha256'],n['x'],n['y'],n['type'])
                     for p in profiles for n in p['nodes']}
        try:saved=json.loads(path.read_text())
        except (OSError,ValueError):saved={}
        self.rows={k:v for k,v in saved.get('nodes',{}).items()
                   if k in self.config and tuple(v.get('identity',[]))==self.config[k]}
        self.epoch=0;self.active_map=None;self.dirty=False
        self.begin_session()

    def begin_session(self):
        with self.lock:
            self.epoch+=1;self.active_map=None
            for row in self.rows.values():
                row['availability']='unknown';row.pop('depletionEpoch',None)
            self.dirty=bool(self.rows)

    def observe(self,receipt,at=None):
        at=self.clock() if at is None else at
        mid=receipt.get('mapId')
        with self.lock:
            snapshot=receipt.get('kind')=='snapshot' or receipt.get('action')==13
            if snapshot:
                self.epoch+=1
                for row in self.rows.values():row['availability']='unknown'
                self.active_map=mid
            if not snapshot and self.active_map!=mid:return
            for entry in receipt.get('amounts',[]):
                key=f"{mid}:{entry.get('node')}"
                if key not in self.config or type(entry.get('amount')) is not int:continue
                row=self.rows.setdefault(key,dict(identity=list(self.config[key]),availability='unknown',samples=0))
                if at<row.get('observedAt',0):continue
                old=row['availability'];amount=entry['amount']
                if amount>0:
                    if not snapshot and old=='empty' and row.get('depletionExact') and row.get('depletionEpoch')==self.epoch:
                        upper=max(0,at-row['depletedAt'])
                        lower=upper if receipt.get('action')==22 else max(0,row.get('lastEmptyAt',row['depletedAt'])-row['depletedAt'])
                        if upper>0:
                            row.setdefault('intervals',[]).append([lower,upper])
                            row['samples']+=1
                            row['lowerTotal']=row.get('lowerTotal',0)+lower
                            row['upperTotal']=row.get('upperTotal',0)+upper
                            row['minInterval']=min(row.get('minInterval',lower),lower)
                            row['maxInterval']=max(row.get('maxInterval',upper),upper)
                    row['availability']='available';row['lastReadyAt']=at
                    row.pop('depletionEpoch',None)
                elif not snapshot:
                    if old=='available':
                        row['depletedAt']=at;row['depletionEpoch']=self.epoch;row['depletionExact']=receipt.get('action')==22
                    row['availability']='empty';row['lastEmptyAt']=at
                # Entry display zero is unknown, not evidence of depletion.
                row['observedAt']=at;self.dirty=True

    def forecast(self,map_id,node,at=None):
        now=self.clock() if at is None else at
        with self.lock:
            row=self.rows.get(f'{map_id}:{node}')
            if not row:return None
            count=row.get('samples',0)
            result=dict(mapId=map_id,node=node,samples=count,availability=row['availability'])
            if row['availability']=='available' and self.active_map==map_id:
                return dict(result,expectedAt=now,earliestAt=now,latestAt=now,basis='observed available')
            if not count or 'depletedAt' not in row or not row.get('depletionExact'):return dict(result,basis='respawn interval unknown')
            origin=row['depletedAt']
            intervals=row.get('intervals',[])
            earliest=statistics.median(v[0] for v in intervals) if intervals else row['minInterval']
            latest=statistics.median(v[1] for v in intervals) if intervals else row['maxInterval']
            expected=statistics.median((v[0]+v[1])/2 for v in intervals) if intervals else (row['lowerTotal']+row['upperTotal'])/(2*count)
            if row['availability']=='empty' and row.get('lastEmptyAt',origin)>origin+row['maxInterval']:
                return dict(result,basis='overdue estimate; needs another observed refill')
            return dict(result,expectedAt=origin+expected,
                        earliestAt=origin+earliest,latestAt=origin+latest,
                        basis='estimated; current stock requires observation')

    def best(self,map_id,nodes,travel,at=None):
        now=self.clock() if at is None else at
        choices=[]
        for node in nodes:
            estimate=self.forecast(map_id,node['id'],now)
            seconds=travel(node)
            if estimate is None or 'expectedAt' not in estimate or seconds is None:continue
            choices.append(dict(estimate,arrivalAt=now+seconds,
                                workAt=max(now+seconds,estimate['expectedAt'])))
        return min(choices,key=lambda e:(e['workAt'],e['arrivalAt'],e['node'])) if choices else None

    def save(self):
        with self.lock:
            if self.dirty:
                atomic_json(self.path,dict(version=1,nodes=self.rows))
                self.dirty=False

    def seed(self,path):
        """Replay recorded observations only; snapshots break timing continuity."""
        try:
            with path.open() as stream:
                for line in stream:
                    try:event=json.loads(line)
                    except ValueError:continue
                    if event.get('status')=='finished':self.begin_session()
                    if event.get('status')=='resource-receipt' and isinstance(event.get('time'),(int,float)):
                        self.observe(event,event['time'])
        except FileNotFoundError:pass
        self.begin_session();self.save()

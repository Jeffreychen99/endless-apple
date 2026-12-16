"""Compact private last-known runner state; never an account ownership lock."""
import json
import os
from pathlib import Path
import threading
import time
import uuid

ROOT=Path(__file__).resolve().parents[3]
DIRECTORY=ROOT/'playthrough/state/automation'

from playthrough.automation.common.persistence import atomic_json as atomic

class CompactStatus:
    def __init__(self, kind, target=None, *, path=None, clock=time.time, interval=2):
        self.path=Path(path) if path else DIRECTORY/(kind+'.json')
        self.clock,self.interval=clock,interval
        self.lock=threading.RLock();self.written=-float('inf');self.pending={};self.confirmed=set();self.emergency_revision=0
        self.data=dict(version=1,runId=uuid.uuid4().hex,kind=kind,ownerPid=os.getpid(),
                       ownerActive=True,startedAt=clock(),updatedAt=clock(),status='starting',
                       target=target,mapId=None,hp=None,maxHp=None,progress={},lastConfirmed=None,blocker=None)
        self.error=None
        self.heartbeat_stop=threading.Event();self.heartbeat=None
        self.update(force=True)

    def update(self, *, force=False, **fields):
        with self.lock:
            # Callers supply already scoped data; never arbitrary host/argv/key objects.
            allowed={'status','mapId','hp','maxHp','progress','lastConfirmed','blocker','ownerActive','target','guardedCombat'}
            self.data.update({k:v for k,v in fields.items() if k in allowed})
            now=self.clock()
            if not force and now-self.written<self.interval:return
            self.data['updatedAt']=now
            try:atomic(self.path,self.data);self.written=now
            except OSError as error:self.error=type(error).__name__ # Status never changes action/retry ownership.

    def consume(self,kind,value):
        if not isinstance(value,dict):return
        if kind=='session-start':self.confirmed.clear();self.pending.clear();self.emergency_revision=0
        if kind=='command' and type(value.get('id')) is int:
            self.pending[value['id']]=value.get('op')
            if len(self.pending)>128:self.pending.pop(next(iter(self.pending)))
        changes=value.get('changes') or {}
        if not isinstance(changes,dict):changes={}
        player=changes.get('player') or {}
        if not isinstance(player,dict):player={}
        fields={}
        mid=changes.get('map',changes.get('mapId',value.get('mapId')))
        # A command or run summary can name the destination before the player arrives.
        if type(mid) is int and kind not in ('command', 'run-start', 'run-end', 'hall-passage'):
            fields['mapId']=mid
        for key,source in (('hp','Hp'),('maxHp','MaxHp')):
            if type(player.get(source)) is int:fields[key]=player[source]
        status=value.get('status')
        if kind == 'event' and status in ('retreating','retreat-progress','retreat-blocked','safe','player-dead'):
            hp, maximum = value.get('hp'), value.get('maxHp')
            if type(hp) is int and type(maximum) is int and 0 <= hp <= maximum and maximum > 0:
                fields.update(hp=hp, maxHp=maximum)
        action=self.pending.get(value.get('id'))
        if status in ('confirmed','arrived'):
            fields['lastConfirmed']=dict(at=self.clock(),action=self.pending.pop(value.get('id'),kind),commandId=value.get('id'),mapId=mid or self.data['mapId'])
        combat=changes.get('combat') or {}
        if not isinstance(combat,dict):combat={}
        ident=value.get('id')
        if status=='confirmed' and type(ident) is int and ident not in self.confirmed:
            progress=dict(self.data['progress'])
            if combat.get('targetDead') is True:progress['kills']=progress.get('kills',0)+1
            if action=='pickup':progress['pickups']=progress.get('pickups',0)+1
            if progress!=self.data['progress']:fields['progress']=progress
            self.confirmed.add(ident)
            if len(self.confirmed)>256:self.confirmed.remove(min(self.confirmed))
        if status=='emergency-kill' and type(value.get('killRevision')) is int and value['killRevision']>self.emergency_revision:
            progress=dict(self.data['progress']);progress['kills']=progress.get('kills',0)+1
            fields['progress']=progress;self.emergency_revision=value['killRevision']
        if kind=='decision':
            fields['status']=value.get('decisionCode','running')
            fields['blocker']=value.get('decisionNote') if fields['status'] in ('paused','reconciling','blocked') else None
        if kind=='material-progress':fields['progress']={**self.data['progress'],'materials':[{k:v[k] for k in ('itemId','have','goal') if k in v} for v in value.get('materialProgress',[]) if isinstance(v,dict)]}
        if status in ('host-exited','play-ended'):fields.update(status='disconnected')
        if status=='ready':fields.update(status='running',ownerActive=True)
        if kind=='run-end':
            fields.update(status=value.get('status','stopped'),ownerActive=False,
                          progress={k:value[k] for k in ('kills','pickups','expGained','deaths') if k in value},blocker=value.get('reason'))
        # Recovery can still be fighting a blocker while the last high-level
        # decision reads "healing". Don't lose that distinction between kills.
        if self.data['kind'] == 'farm':
            if fields.get('status') == 'corner-fighting' or status == 'emergency-attack':
                fields['guardedCombat'] = True
            elif (kind == 'session-start' or status in ('player-dead', 'host-exited', 'play-ended')
                  or status == 'confirmed' and action == 'sit'
                  or status == 'arrived' and action == 'walk'
                  or status == 'safe' and value.get('cause') != 'emergency-loot'
                  or fields.get('status') == 'no-target'):
                fields['guardedCombat'] = False
        changed = 'guardedCombat' in fields and fields['guardedCombat'] != self.data.get('guardedCombat', False)
        self.update(force=changed, **fields)

    def start_heartbeat(self):
        if self.heartbeat is not None:return
        def beat():
            while not self.heartbeat_stop.wait(10):self.update(force=True)
        self.heartbeat=threading.Thread(target=beat,daemon=True)
        try:self.heartbeat.start()
        except (RuntimeError,OSError) as error:
            self.heartbeat_stop.set();self.error=type(error).__name__;self.heartbeat=None

    def finish(self,status='stopped',blocker=None):
        self.heartbeat_stop.set()
        if self.heartbeat is not None and self.heartbeat.is_alive():self.heartbeat.join(timeout=1)
        self.update(force=True,status=status,ownerActive=False,blocker=blocker)


def read_status(path, *, max_age=30, clock=time.time):
    value=json.loads(Path(path).read_text())
    value['stale']=type(value.get('updatedAt')) not in (int,float) or not 0<=clock()-value['updatedAt']<=max_age
    try:
        pid=value.get('ownerPid')
        if type(pid) is not int or pid<=0:raise ProcessLookupError()
        os.kill(pid,0);value['processAlive']=True
    except (ProcessLookupError,PermissionError,OSError,TypeError):value['processAlive']=False
    if not value['processAlive']:value['stale']=True
    value['ownershipAuthority']=False
    return value


if __name__=='__main__':
    import argparse
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('kind',choices=('farm','gathering','all'))
    args=parser.parse_args()
    kinds=('farm','gathering') if args.kind=='all' else (args.kind,)
    values={}
    for kind in kinds:
        try:values[kind]=read_status(DIRECTORY/(kind+'.json'))
        except (OSError,ValueError):values[kind]={'status':'unknown','stale':True,'ownershipAuthority':False}
    print(json.dumps(values,separators=(',',':')))

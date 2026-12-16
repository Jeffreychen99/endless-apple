"""One daily session; existing router, exchange and farmer own gameplay actions."""
import json
import time
from pathlib import Path
from playthrough.automation.routing import router
from playthrough.automation.gathering.exchange_state import ExchangeState
from playthrough.automation.gathering.dashboard import GatherStatus
from playthrough.automation.gathering.resource_profiles import catalog,select
from playthrough.automation.dailies.catalog import ROOT


class Context:
    def __init__(self,host,args,ledger,publish):
        self.host=host;self.args=args;self.ledger=ledger;self.publish=publish
        self.clock=time.monotonic;self.end=float('inf');self.task=None
        self.memory_path=ROOT/'playthrough/runs/dailies-state.json'
        self.exchange=ExchangeState(ROOT/'playthrough/state/quest-usage.json')
        self.profile=select(catalog(),'ancient-pearl')
        self.dashboard=GatherStatus(0,profile=self.profile,exchange=self.exchange)
    def check(self):
        if self.args.stop_event.is_set():raise router.RequestCancelled('Stopped by user.')
    def sleep(self,seconds):
        if self.args.stop_event.wait(seconds):self.check()
    def report(self,**fields):
        record=dict(at=time.time(),task=self.task['id'] if self.task else None,**fields)
        with (ROOT/'playthrough/runs/dailies.jsonl').open('a') as f:f.write(json.dumps(record)+'\n')
        print(json.dumps(record),flush=True);self.publish(record)
    def scene(self):
        while True:
            self.check()
            try:
                state=self.host.farm_state()
                if state.get('ready') and state.get('player',{}).get('Hp',0)>0:
                    from playthrough.automation.common.inventory import inventory_counts
                    stock=inventory_counts(state)
                    self.publish(dict(mapId=state['map'],hp=state['player']['Hp'],maxHp=state['player']['MaxHp'],supplies=({str(k):stock.get(k,0) for k in (676,828,908)} if stock is not None else None)))
                    return state
            except (router.SafetyRetreat,router.PlayerDied):
                self.host.wait_until_safe(1)
            self.sleep(.2)
    def travel(self,destination):
        state=self.scene()
        if state['map']!=destination:
            self.report(status='traveling',destination=destination)
            self.host.travel_to(state['map'],destination)
        if self.scene()['map']!=destination:raise router.RouteError('Daily travel did not confirm destination.')
    def command(self,op,**fields):
        self.check();result=self.host.request(dict(op=op,**fields))
        if op!='observe':self.report(status='action',op=op,outcome=result.get('status'),reasonCode=result.get('reasonCode'))
        return result
    def journal(self,quest):
        return next((e for e in (self.scene().get('quests') or {}).get('Entries',[]) if e['QuestId']==quest),None)
    def history(self):
        result=self.command('quest-history',mapId=self.scene()['map'])
        if result.get('status')!='received':raise router.RouteError('Completed quest history was not confirmed.')
        history=self.command('observe',section='quest-history').get('changes') or {}
        if history.get('pending') or not isinstance(history.get('questIds'),list):raise router.RouteError('Completed quest history is unavailable.')
        return history['questIds']

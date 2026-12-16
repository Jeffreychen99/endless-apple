"""Durable per-node collection attempts, shared by hand and tool gathers.

Unanswered collection is not proof of gain or depletion. Hold that node while
other work continues; only a fresh server opportunity or reconciled session
releases it. Inventory failures still use the owning runner's refresh policy.
"""
import json
import uuid
from playthrough.automation.common.persistence import atomic_json
from playthrough.automation.common.inventory import inventory_counts
from playthrough.automation.gathering.mining_policy import count


class CollectionAttempts:
    def init_collection_attempts(self):
        self.intent_path=self.memory_path.with_name('resource-'+self.profile['id']+'-uncertain-collection.json')
        saved=json.loads(self.intent_path.read_text()) if self.intent_path.exists() else []
        self.uncertain=saved if isinstance(saved,list) else [saved]
        self.quarantined={r['node'] for r in self.uncertain if r.get('map')==self.map_id}
        if not hasattr(self.host,'collection_session'):
            self.host.collection_session=uuid.uuid4().hex
        self.session=self.host.collection_session
        self.reconcile_session=True
        self.reconciled_maps=set()

    def reconcile_collection_session(self, state):
        have=count(state,self.profile['itemId'])
        if self.reconcile_session or self.map_id not in self.reconciled_maps:
            pending=state.get('pending') or {}
            if (state.get('map')==self.map_id and pending.get('harvestPending') is False
                and inventory_counts(state) is not None):
                self.reconcile_session=False
                self.reconciled_maps.add(self.map_id)
                resolved=[r for r in self.uncertain if r.get('map')==self.map_id
                          and r.get('session')!=self.session and r.get('item')==self.profile['itemId']]
                if resolved:
                    audit=self.intent_path.with_suffix('.reconciled.jsonl')
                    with audit.open('a') as stream:
                        for record in resolved:
                            # A new connection's settled inventory is the new
                            # baseline even after unrelated purchases/hand-ins.
                            # Preserve attribution uncertainty in the audit;
                            # never credit those changes as harvested output.
                            outcome=('fresh-session-inventory-unchanged' if record.get('before')==have
                                     else 'fresh-session-inventory-reconciled-unattributed')
                            stream.write(json.dumps(dict(record,observed=have,outcome=outcome))+'\n')
                    self.uncertain=[r for r in self.uncertain if r not in resolved]
                    self.quarantined={r['node'] for r in self.uncertain if r.get('map')==self.map_id}
                    atomic_json(self.intent_path,self.uncertain,durable=True)
                    self.report(status='collection-reconciled',nodes=[r['node'] for r in resolved],have=have)

    def refresh_availability(self,state):
        # A newly observed positive quantity supplies a fresh collection
        # opportunity; absence/unknown alone never releases an uncertain node.
        fresh={r['Id']:r['amount'] for r in self.planning_snapshot.get('resources',[])
               if type(r.get('amount')) is int and r['amount']>0 and not r.get('depleted')}
        depleted={r['Id'] for r in self.planning_snapshot.get('resources',[]) if r.get('depleted')}
        changed=False
        for record in self.uncertain:
            if record.get('map')==self.map_id and record['node'] in depleted and not record.get('depletionObserved'):
                record['depletionObserved']=True;changed=True
        if changed:atomic_json(self.intent_path,self.uncertain,durable=True)
        refillable={r['node'] for r in self.uncertain if r.get('map')==self.map_id
                    and (not r.get('amountBefore') or r.get('depletionObserved')
                         or fresh.get(r['node'],0)>r['amountBefore'])}
        released=self.quarantined & fresh.keys() & refillable
        if released and not (state.get('pending') or {}).get('harvestPending'):
            self.quarantined-=released
            self.uncertain=[r for r in self.uncertain if not (r.get('map')==self.map_id and r['node'] in released)]
            atomic_json(self.intent_path,self.uncertain,durable=True)
            self.report(status='collection-availability-refreshed',nodes=sorted(released))

    def begin_collection_attempt(self, node, before):
        record=dict(map=self.map_id,node=node,item=self.profile['itemId'],before=before,session=self.session,
                    amountBefore=next((r.get('amount') for r in (self.planning_snapshot or {}).get('resources',[]) if r['Id']==node),None))
        atomic_json(self.intent_path,self.uncertain+[record],durable=True)
        self.uncertain.append(record)
        self.quarantined.add(node)
        return record

    def resolve_collection_attempt(self, record):
        self.uncertain.remove(record)
        self.quarantined={r['node'] for r in self.uncertain if r.get('map')==self.map_id}
        if self.uncertain:atomic_json(self.intent_path,self.uncertain,durable=True)
        else:self.intent_path.unlink(missing_ok=True)

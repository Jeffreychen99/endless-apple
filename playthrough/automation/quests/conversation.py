"""Shared keyed quest conversations with durable write-before-send reconciliation."""
import time
import uuid
from playthrough.automation.common.inventory import inventory_counts
from playthrough.automation.common.quest_dialogue import matches_quest
from playthrough.automation.gathering.quest_exchange import QuestExchange
from playthrough.automation.routing import router


class Conversation(QuestExchange):
    checkpoint_file='dailies-dialogue-unused.json'
    checkpoint_stages=()
    def __init__(self,context,task):
        self.job=context;self.task=task;self.map_id=task['npcMap']
    def open(self):
        c=self.job;t=self.task
        if t.get('routeTask'):
            if not t.get('approachReady'):c.navigate(t)
        else:c.travel(self.map_id)
        state=c.scene()
        if state['player'].get('Sitting'):
            if self.command('stand').get('status')!='confirmed':raise router.RouteError('Quest approach posture unconfirmed.')
        if not t.get('routeTask'):
            result=self.command('walk',x=t['npcPosition'][0],y=t['npcPosition'][1])
            if result.get('status')!='arrived':raise router.RouteError('Quest NPC approach unconfirmed.')
        people=c.command('observe',section='landmarks').get('changes') or []
        matches=[p for p in people if p.get('name')==t['npcName'] and not p.get('dead')]
        if t.get('npcLocation'):
            matches=[p for p in matches if [p.get('X'),p.get('Y')]==t['npcLocation']]
        if matches:
            distance=lambda p:abs(p['X']-t['npcPosition'][0])+abs(p['Y']-t['npcPosition'][1])
            closest=min(map(distance,matches));matches=[p for p in matches if distance(p)==closest]
        if len(matches)!=1:raise router.RouteError('Expected a unique nearest '+t['npcName']+'.')
        revision=(c.scene().get('quest-limit') or {}).get('revision')
        result=self.open_conversation(matches[0]['Id'])
        limit=c.scene().get('quest-limit') or {}
        if limit.get('revision')!=revision and limit.get('QuestId') in (None,t['questId']):return None
        if result.get('status')!='received':raise router.RouteError('Quest dialogue unavailable.')
        d=self.dialogue()
        if d and not matches_quest(d,t):
            titles=[v for v in d.get('Titles',[]) if v['Id']==t['questId']]
            if len(titles)!=1:raise router.RouteError('Requested quest is not offered; no other quest selected.')
            if self.command('quest-select',key=d['key'],target=t['questId']).get('status')!='received':raise router.RouteError('Quest selection unconfirmed.')
            d=self.dialogue()
        return d
    def reply(self,dialogue,target):
        c=self.job;t=self.task;key=t['id'];row=c.ledger.row(key)
        if row.get('pending'):raise router.RouteError('Uncertain quest dialogue requires reconciliation; no reply replayed.')
        before=inventory_counts(c.scene())
        if before is None:raise router.RouteError('Quest inventory unconfirmed.')
        intent=dict(id=uuid.uuid4().hex,quest=t['questId'],state=c.journal(t['questId']),target=target,
                    rewardBefore=before.get(t.get('rewardItem',1),0),at=time.time())
        c.ledger.pending(key,intent)
        result=self.command('reply',key=dialogue['key'],target=target)
        if result.get('status')!='sent':raise router.RouteError('Quest reply unconfirmed; intent retained.')
        fresh=self.wait_dialogue_change(dialogue['key'])
        # Closure alone is not advancement evidence. A disconnected/vanished
        # page retains the durable write until quest/reward reconciliation.
        if fresh is None and getattr(c,'retain_closed_dialogue',False):
            return None
        # A different keyed page proves this exact dialogue write advanced.
        c.ledger.resolve(key)
        return fresh



"""Shared exchange plumbing; quest-specific offers and reward checks stay explicit."""
import json
from playthrough.automation.common.persistence import atomic_json
from playthrough.automation.routing import router


class QuestExchange:
    map_id: int
    action_event = None

    checkpoint_file: str
    checkpoint_stages: tuple
    report_pending = False

    def __init__(self, job):
        self.job=job
        self.path=job.memory_path.with_name(self.checkpoint_file)
        self.record=json.loads(self.path.read_text()) if self.path.exists() else None
        if self.record is not None and (self.record.get('version')!=1 or self.record.get('stage') not in self.checkpoint_stages):
            raise router.RouteError('Unsupported exchange checkpoint; no hand-in sent.')
        if self.report_pending:self.job.dashboard.pending_redemption(self.record is not None)

    def progress(self, state, note):
        self.job.exchange.update(state)
        self.job.dashboard.redemption(state, note)

    def save(self):
        atomic_json(self.path,self.record,durable=True)
        if self.report_pending:self.job.dashboard.pending_redemption(self.record is not None)

    def acknowledge_reward(self, pending, dialogue, baseline):
        """Call only for a quest-specific verified reward page, never a give.

        The hand-in and reward are separate writes. Travel/collection can change
        balances between them; durable pre-ack accounting survives reconnects.
        """
        if pending.get('rewardAckDispatched'):return False
        if not baseline or any(type(v) is not int or v<0 for v in baseline.values()):
            raise router.RouteError('Confirmed reward balances are required before claiming.')
        pending['rewardBaseline']=dict(baseline)
        pending['rewardAckDispatched']=True
        self.save()
        return self.command('reply',key=dialogue['key'],target=None).get('status')=='sent'

    def checkpoint(self):
        j=self.job
        if j.args.stop_event.is_set() or getattr(j.args,'safe_stop',None) is not None and j.args.safe_stop.is_set() or j.clock()>=j.end:
            raise router.RequestCancelled('Redemption interrupted; checkpoint retained.')

    def state(self):
        self.checkpoint()
        state=self.job.scene()
        bag=state.get('inventory') or {}
        if not state.get('ready') or bag.get('unsupported') or not isinstance(bag.get('items'),list):
            raise router.RouteError('Redemption requires confirmed inventory.')
        if (state.get('pending') or {}).get('PendingPickup') is not None:
            raise router.RouteError('Finish the pending pickup before redemption.')
        self.job.dashboard.observe(state)
        return state

    def command(self,op,**fields):
        self.checkpoint()
        # Long same-map approaches can exceed20seconds; retain the one in-flight walk
        # instead of reporting a false timeout while the native controller completes it.
        result=self.job.host.request(dict(op=op,mapId=self.map_id,**fields),timeout=150 if op=='walk' else 20)
        if self.action_event:self.job.report(status=self.action_event,op=op,outcome=result.get('status'))
        return result

    def open_conversation(self, person):
        """Release any finished NPC interaction before opening a fresh one.

        Callers reconcile pending rewards first; this never submits a choice.
        """
        self.command('close')
        return self.command('talk', target=person)

    def dialogue(self):
        return self.job.host.request(dict(op='observe',section='dialogue')).get('changes')

    def wait_dialogue_change(self, key):
        until=self.job.clock()+8
        while True:
            self.checkpoint();fresh=self.dialogue()
            if fresh is None or fresh.get('key')!=key:return fresh
            if self.job.clock()>=until:
                raise router.RouteError('NPC dialogue did not advance; no reply replayed.')
            self.job.sleep(.15)


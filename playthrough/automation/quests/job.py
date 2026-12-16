"""Check quest → accept → existing farmer → claim; no duplicate combat loop."""
import uuid

from playthrough.automation.common.inventory import inventory_counts
from playthrough.automation.farming import reporting
from playthrough.automation.farming.outcomes import RunStopped, StopReason, StateUnavailable, SessionRefreshNeeded, HealthBudgetExceeded
from playthrough.automation.farming.session import SessionRunner
from playthrough.automation.routing import router
from playthrough.automation.quests.catalog import entry, ineligibility_reason, ready_to_claim, select_variant
from playthrough.automation.quests.context import Context
from playthrough.automation.quests.conversation import Conversation, matches_quest


class QuestJob:
    def __init__(self, runner, start_map):
        self.runner = runner
        self.start_map = start_map
        self.context = Context(self)
        self.current = None
        self.completed = dict.fromkeys(reporting.COUNTERS, 0)
        self.last_snapshot = None
        self.note = 'Checking quest state.'
        self.stage = 'checking'

    @property
    def pickup_in_flight(self):
        return getattr(self.current, 'pickup_in_flight', set())

    @property
    def last_action(self):
        return getattr(self.current, 'last_action', None)

    @property
    def last_position(self):
        return getattr(self.current, 'last_position', None)

    def summary(self):
        counts = self.current.summary() if self.current else {}
        return dict(counts, **reporting.accumulated(self.completed, counts),
                    lifeKills=counts.get('lifeKills', self.runner.report['lifeKills']),
                    decisionCode=self.stage, decisionNote=self.note)

    def report(self, stage, note, **fields):
        self.stage, self.note = stage, note
        updated = dict(self.runner.quest_status, stage=stage, note=note, **fields)
        if updated == self.runner.quest_status:
            return
        self.runner.quest_status.update(updated)
        self.runner.save_checkpoint()
        router.emit(dict(status='quest-progress', decisionCode=stage, decisionNote=note))
        if self.last_snapshot:
            self.runner.dashboard.observe(self.last_snapshot, self.summary())

    def farmer(self):
        if self.current is None:
            self.current = SessionRunner.prepare_farmer(self.runner, self.context.scene()['map'])
            previous = self.current.observer
            self.current.observer = lambda state, counts: previous(
                state, dict(counts, **reporting.accumulated(self.completed, counts)))
        return self.current

    def retire_farmer(self):
        if self.current is not None:
            self.completed = reporting.accumulated(self.completed, self.current.summary())
            self.runner.report['lifeKills'] = self.current.life_kills
            self.current = None

    def reward_confirmed(self, contract, row, state):
        receipt = row.get('reward')
        if not receipt or receipt['questId'] != contract['questId']:
            return False
        stock = inventory_counts(state)
        xp = (state.get('experience') or {}).get('Total')
        fresh = entry(state, contract['questId'])
        changed = fresh is None or fresh.get('StateId') != receipt['objectiveState']
        if (not changed or stock is None or type(xp) is not int
            or stock.get(contract.get('rewardItem', 1), 0) < receipt['cash'] + contract['rewardAmount']
            or xp < receipt['xp'] + contract['rewardExperience']):
            return False
        # The receipt is durable before the first acknowledgement. Counters and
        # clearing pending writes are committed together, so restart cannot count twice.
        row['cycles'] = row.get('cycles', 0) + 1
        row['lastReceipt'] = dict(receipt, confirmed=True)
        row.pop('reward', None)
        row.pop('pending', None)
        self.context.ledger.save()
        self.runner.quest_status['cycles'] = row['cycles']
        return True

    def reconcile(self, contract, row, state):
        if self.reward_confirmed(contract, row, state):
            return 'reward'
        pending = row.get('pending')
        if pending:
            if pending.get('quest') != contract['questId']:
                raise router.RouteError('Pending reply belongs to another quest; retained without replay.')
            before, after = pending.get('state'), entry(state, contract['questId'])
            advanced = (before is None and after is not None or before is not None and after is not None
                        and before.get('StateId') != after.get('StateId'))
            if not advanced:
                raise router.RouteError('Waiting for the previous quest reply outcome; no reply replayed.')
            self.context.ledger.resolve(contract['id'])
        return None

    def hunt(self, contract, initial):
        if contract['id'] == 'bogo-nightmare' and self.context.scene()['map'] != contract['huntProfile']['mapId']:
            self.report('traveling', 'Traveling to the Bogo Supremes.',
                        current=initial['Current'], target=initial['Target'], questId=contract['questId'])
        self.context.travel(contract['huntProfile']['mapId'])
        farmer = self.farmer()
        last_credit = initial['Current']
        checked_kills = farmer.kills
        row = self.context.ledger.row(contract['id'])

        def confirmed_kill(target):
            if contract.get('creditMonsterId') is not None and target.get('DefinitionId') != contract['creditMonsterId']:
                return
            row['creditPending'] = dict(questId=contract['questId'], current=last_credit)
            self.context.ledger.save()

        def objective(snapshot):
            nonlocal last_credit, checked_kills
            state = snapshot
            if (contract['id'] == 'bogo-nightmare' and snapshot.get('ready')
                    and snapshot.get('map') != contract['huntProfile']['mapId']):
                raise router.RouteError('The hunt map changed; recheck quest progress and route from the new scene.')
            if farmer.kills != checked_kills:
                state = self.context.refresh_journal()
            progress = entry(state, contract['questId'])
            if ready_to_claim(contract, progress):
                row.pop('creditPending', None)
                self.context.ledger.save()
                self.report('hunting', f"{contract['name']}: {contract['quota']}/{contract['quota']}",
                            current=contract['quota'], target=contract['quota'], questId=contract['questId'])
                return True
            if progress is None or progress.get('Target') != contract['quota']:
                raise StateUnavailable('Quest objective changed; waiting for a supported kill objective.')
            self.report('hunting', f"{contract['name']}: {progress['Current']}/{progress['Target']}",
                        current=progress['Current'], target=progress['Target'], questId=contract['questId'])
            expects_credit = not contract.get('creditMonsterId') or bool(row.get('creditPending'))
            if expects_credit and farmer.kills != checked_kills and progress['Current'] <= last_credit:
                # A kill is not quest credit. Wait for the journal before any
                # further attack rather than repeatedly farming a broken objective.
                raise StateUnavailable('Confirmed kill has not advanced the quest journal; waiting for quest credit.')
            last_credit, checked_kills = progress['Current'], farmer.kills
            if row.pop('creditPending', None) is not None:
                self.context.ledger.save()
            return False

        farmer.objective_complete = objective
        farmer.on_confirmed_kill = confirmed_kill
        try:
            farmer.run()
        except RunStopped as stopped:
            if stopped.reason != StopReason.GOAL:
                raise
        finally:
            self.last_snapshot = farmer.last_snapshot or self.last_snapshot
            self.retire_farmer()

    def converse(self, contract, row, progress):
        context = self.context
        context.travel(contract['npcMap'])
        if ready_to_claim(contract, progress) and not row.get('reward'):
            state = context.scene()
            bag = inventory_counts(state)
            xp = (state.get('experience') or {}).get('Total')
            if bag is None or type(xp) is not int:
                raise router.RouteError('Confirmed reward balances required.')
            row['reward'] = dict(id=uuid.uuid4().hex, questId=contract['questId'],
                                 cash=bag.get(contract.get('rewardItem', 1), 0), xp=xp,
                                 objectiveState=progress['StateId'])
            context.ledger.save()
        conversation = Conversation(context, contract)
        dialogue = conversation.open()
        if dialogue is None:
            raise router.RouteError('Server quest limit observed; waiting for eligibility.')
        if not matches_quest(dialogue, contract):
            raise router.RouteError('Unexpected quest dialogue; no choice sent.')
        seen = set()
        while dialogue is not None:
            context.check()
            if not matches_quest(dialogue, contract) or dialogue['key'] in seen:
                raise router.RouteError('Unexpected or unchanged dialogue; no reply replayed.')
            seen.add(dialogue['key'])
            choices = dialogue.get('Choices') or []
            if choices:
                matches = [choice for choice in choices if choice['Text'].strip() in contract['acceptChoices']]
                if len(matches) != 1:
                    raise router.RouteError('Quest dialogue needs a matching choice. Offered: ' + repr([c['Text'] for c in choices]))
                target = matches[0]['Id']
            else:
                target = None
            dialogue = conversation.reply(dialogue, target)
            state = context.refresh_journal()
            progress = entry(state, contract['questId'])
            if row.get('reward'):
                # Return to the single receipt reconciliation path; do not
                # submit another acknowledgement after the objective disappears.
                if progress is None or progress.get('StateId') != row['reward']['objectiveState']:
                    return
            elif progress and progress.get('Target') == contract['quota']:
                return

    def run(self):
        context = self.context
        while True:
            context.check()
            try:
                state = context.refresh_journal()
                row = context.ledger.row(self.runner.task['id'])
                # Reconcile the exact previous variant before selecting another.
                saved_id = (row.get('reward') or row.get('pending') or {}).get('questId') or (row.get('pending') or {}).get('quest')
                variants = self.runner.task['variants']
                saved = next((v for v in variants if v['questId'] == saved_id), None)
                history = context.history() if saved is None else None
                contract = dict(self.runner.task, **saved) if saved else select_variant(self.runner.task, state, history)
                if contract is None:
                    self.report('ineligible', ineligibility_reason(self.runner.task, state, history))
                    raise RunStopped(StopReason.GOAL)
                if self.reconcile(contract, row, state) == 'reward':
                    self.report('reward-confirmed', 'Quest reward confirmed.', cycles=row['cycles'])
                    if not self.runner.options.repeat:
                        raise RunStopped(StopReason.GOAL)
                    continue
                progress = entry(state, contract['questId'])
                credit = row.get('creditPending')
                if credit:
                    if (credit['questId'] != contract['questId'] or progress is None
                        or not ready_to_claim(contract, progress) and progress.get('Current', 0) <= credit['current']):
                        observed = (f"journal state {progress.get('StateId')}, {progress.get('Text', '')}"
                                    if progress else 'no entry in the refreshed journal')
                        raise router.RouteError('Waiting for quest credit from the previous confirmed kill; ' + observed)
                    row.pop('creditPending')
                    context.ledger.save()
                if progress and progress.get('Target') == contract['quota'] and progress['Current'] < progress['Target']:
                    context.command('close', mapId=state['map'])
                    self.hunt(contract, progress)
                else:
                    self.report('claiming' if ready_to_claim(contract, progress) else 'accepting',
                                'Checking the matching NPC conversation.')
                    self.converse(contract, row, progress)
            except (RunStopped, SessionRefreshNeeded, router.SessionRefreshRequired, HealthBudgetExceeded, router.RequestCancelled):
                raise
            except (router.RouteError, ValueError) as error:
                if context.host.terminal_event:
                    raise
                self.report('waiting', str(error))
                context.sleep(5)

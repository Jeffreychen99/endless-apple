"""Quest observations and travel delegated to an existing session and farmer."""
from playthrough.automation.farming.relocation import RelocationPlan
from playthrough.automation.routing import router
from playthrough.automation.quests.catalog import entry


class Context:
    retain_closed_dialogue = True
    def __init__(self, job):
        self.job = job
        self.host = job.runner.host
        self.args = job.runner.options
        self.ledger = job.runner.ledger
        self.clock = job.runner.clock
        self.end = job.runner.deadline

    def check(self):
        if self.job.runner.stop_event.is_set():
            raise router.RequestCancelled('Stopped by user.')

    def sleep(self, seconds):
        if self.job.runner.stop_event.wait(seconds):
            self.check()

    def scene(self):
        while True:
            self.check()
            try:
                state = self.host.farm_state()
                if state.get('ready') and (state.get('player') or {}).get('Hp', 0) > 0:
                    self.job.last_snapshot = state
                    self.job.runner.dashboard.observe(state, self.job.summary())
                    return state
            except (router.SafetyRetreat, router.PlayerDied):
                pass
            self.sleep(.2)

    def command(self, op, **fields):
        self.check()
        return self.host.request(dict(op=op, **fields))

    def refresh_journal(self):
        result = self.command('quest-journal', mapId=self.scene()['map'])
        if result.get('status') != 'received':
            raise router.RouteError('Fresh quest journal not confirmed; no quest decision made.')
        return self.scene()

    def journal(self, quest):
        return entry(self.scene(), quest)

    def history(self):
        if self.command('quest-history', mapId=self.scene()['map']).get('status') != 'received':
            raise router.RouteError('Quest history not confirmed.')
        result = self.command('observe', section='quest-history').get('changes') or {}
        if result.get('pending') or not isinstance(result.get('questIds'), list):
            raise router.RouteError('Quest history unavailable.')
        return result['questIds']

    def travel(self, destination):
        if self.job.runner.task['id'] == 'bogo-nightmare':
            from playthrough.automation.quests import nightmare
            return nightmare.travel(self, destination)
        if self.scene()['map'] == destination:
            return
        farmer = self.job.farmer()
        farmer.objective_complete = None
        while self.scene()['map'] != destination or farmer.flow.relocator.plan is not None:
            self.check()
            if farmer.flow.relocator.plan is None:
                target = dict(farmer.profile, mapId=destination)
                farmer.flow.relocator.schedule(RelocationPlan('quest', target, adopt_profile=False))
            farmer.flow.tick()
        # No second login, combat implementation, or hunt-profile adoption.
        self.job.report('travel-complete', 'Arrived at the quest destination.')

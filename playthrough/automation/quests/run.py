#!/usr/bin/env python3
"""Autoquest menu and single-session coordinator. No login for --list/--check."""
import argparse
import fcntl
from dataclasses import replace
from pathlib import Path
import subprocess
import sys
import time
import webbrowser

if __package__ in (None, ''):
    sys.path.insert(0, str(Path(__file__).resolve().parents[3]))

from playthrough.automation.common.paths import login_path, ROOT, QUESTS, RUNNER_LOCK, map_assets
from playthrough.automation.common.persistence import atomic_json
from playthrough.automation.common.selection import select_target, choose
from playthrough.automation.common.session_control import replacement_session
from playthrough.automation.dailies.ledger import Ledger
from playthrough.automation.farming.outcomes import StopReason
from playthrough.automation.farming.run_log import RunLog
from playthrough.automation.farming.hunt_manager import HuntManager
from playthrough.automation.farming.session import SessionRunner
from playthrough.automation.farming.watch_display import Status, Display, PAGE
from playthrough.automation.quests.catalog import load
from playthrough.automation.quests.job import QuestJob
from playthrough.automation.quests.route_flow import RouteQuestJob
from playthrough.automation.routing import router


QUEST_PAGE = PAGE.replace('· Farming', '· Quests').replace('/ FARMING', '/ QUESTS').replace('Hunting <span', 'Quest <span')
QUEST_PAGE = QUEST_PAGE.replace('<dl><div><dt>Kills', '<dl><div><dt>Quest progress</dt><dd id="questProgress">—</dd></div><div><dt>Cycles completed</dt><dd id="questCycles">0</dd></div><div><dt>Kills')
QUEST_PAGE += '''<script>
setInterval(async()=>{try{const r=await fetch('/TOKEN/stats',{cache:'no-store'}),s=await r.json();
document.getElementById('questProgress').textContent=s.questCurrent==null?'—':s.questCurrent+' / '+s.questTarget;
document.getElementById('questCycles').textContent=s.questCycles||0;}catch{}},1000);
</script>'''


class QuestStatus(Status):
    def __init__(self, task, quest_state):
        self.quest_state = quest_state
        super().__init__(task['name'])

    def snapshot(self):
        data = super().snapshot()
        state = dict(self.quest_state)
        data.update(questCurrent=state.get('current'), questTarget=state.get('target'),
                    questCycles=state.get('cycles', 0))
        if not self.finished and state.get('stage'):
            data.update(status=state['stage'].replace('-', ' ').capitalize(), note=state.get('note', ''))
        return data


class QuestRunner(SessionRunner):
    def __init__(self, options, task):
        self.task = task
        self.ledger = Ledger(ROOT / 'playthrough/state/autoquest-ledger.json')
        self.quest_status = dict(stage='connecting', cycles=self.ledger.row(task['id']).get('cycles', 0))
        options.dashboard = QuestStatus(task, self.quest_status)
        profile = task.get('huntProfile') or dict(mapId=task['npcMap'], monsterDefinitionId=0, build={})
        super().__init__(options, profile, manager=HuntManager(selected_profile=profile))
        options.stop_event = self.stop_event

    def save_checkpoint(self):
        atomic_json(ROOT / 'playthrough/state/autoquest.json',
                    dict(version=1, task=self.task['id'], updatedAt=time.time(), **self.quest_status))

    def ensure_activity_profile(self):
        if self.task.get("kind") == "route":
            # Route quests have no hunt to admit. Recheck their own catalog,
            # including effective map hashes, before each new connection.
            current = next(t for t in load(self.options.catalog) if t["id"] == self.task["id"])
            if current != self.task:raise router.RouteError("Quest configuration changed; restart to adopt it.")
            return False
        return super().ensure_activity_profile()

    def prepare_farmer(self, start_map):
        # Eligibility and uncertain rewards are checked before combat setup.
        self.host.recover_retreats = self.task.get("kind") != "route"
        return (RouteQuestJob if self.task.get('kind') == 'route' else QuestJob)(self, start_map)

    def open_spectator(self):
        self.dashboard.event(dict(status='viewer-port', port=self.spectator_port))
        if self.display is None:
            self.display = Display(self.spectator_port, self.request_stop,
                                   self.dashboard.snapshot, notify=self.dashboard.event, page=QUEST_PAGE)
            print('Playtest: '+self.display.url, flush=True)
            if not getattr(self.options,'no_open',False):webbrowser.open(self.display.url)
        else:
            self.display.port = self.spectator_port

    def retry_failure(self, failure):
        safe_reads = ('quest-journal', 'quest-history', 'talk', 'quest-select', 'close')
        pending_reply = (failure.pending_operation == 'reply'
                         and self.ledger.row(self.task['id']).get('pending'))
        if failure.pending_operation in safe_reads or pending_reply:
            # This authorizes reconnection, never replay. QuestJob reconciles
            # durable replies against fresh quest/reward evidence first.
            return replace(failure, pending_operation=None)
        return failure

    def finish_report(self):
        failure = self.report.get('reason') or self.report.get('shutdown')
        status = 'blocked' if failure else 'complete' if self.stop_reason == StopReason.GOAL else 'stopped'
        self.report.update(status=status, task=self.task['id'], quest=dict(self.quest_status),
                           finishedAt=time.time(), reason=failure)
        self.save_checkpoint()
        atomic_json(ROOT / 'playthrough/runs/autoquest-last-run.json', self.report)
        self.run_log.record('run-end', self.report)
        self.dashboard.event(dict(status='blocked' if failure else 'stopped', reason=failure))
        self.dashboard.finish_terminal()

    def run(self):
        try:
            return super().run()
        finally:
            self.save_checkpoint()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--quest', help='Configured quest name or ID; omit for menu')
    parser.add_argument('--catalog', type=Path, default=QUESTS)
    modes = parser.add_mutually_exclusive_group()
    modes.add_argument('--repeat', action='store_true', help='Repeat while eligible, until explicitly stopped')
    modes.add_argument('--once', action='store_true', help='Complete one eligible cycle')
    parser.add_argument('--port',type=int,default=0,help='Preferred spectator port; occupied ports select an available one')
    parser.add_argument('--no-open',action='store_true',help='Print the viewer URL without opening another browser tab')
    parser.add_argument('--list', action='store_true')
    parser.add_argument('--check', action='store_true', help='Inspect configuration without replacing a session')
    parser.add_argument('--login-file', type=Path, default=login_path())
    parser.add_argument('--assets', type=Path, default=map_assets())
    options = parser.parse_args()
    tasks = load(options.catalog)
    selector = options.quest
    if selector:
        matches = [t for t in tasks if selector.casefold() in (t['id'].casefold(), t['name'].casefold())]
        if len(matches) != 1:
            raise ValueError('Unknown or ambiguous quest.')
        selector = matches[0]['id']
    selected = select_target(selector, tasks, '--quest', key=lambda t: t['id'],
                             label=lambda t: t['name'] + ' [not yet validated]', list_only=options.list)
    if options.list:
        return 0
    task = next(t for t in tasks if t['id'] == selected)
    for assumption in task.get('unverified', []):
        print('Unverified: ' + assumption, flush=True)
    if options.check:
        print('Configuration read; no login, build, tests or session cancellation.', flush=True)
        return 0
    if not options.repeat and not options.once and sys.stdin.isatty():
        options.repeat = choose(None, [('once', 'Complete one cycle'), ('repeat', 'Repeat while eligible')], '--once/--repeat') == 'repeat'
    if not options.login_file.is_file() or not options.assets.is_dir():
        raise ValueError('Credentials file or assets are unavailable.')
    options.stop_on_verification = True
    options.minutes = 0
    options.kite = False
    options.monster = str(task['huntProfile']['monsterDefinitionId']) if task.get('huntProfile') else None
    options.map = (task.get('huntProfile') or {}).get('mapId',task['npcMap'])
    options.profile = None
    options.watch_close = not options.no_open
    options.stop_item = ()
    options.status_path = ROOT / 'playthrough/state/automation/quest.json'
    options.status_kind = 'quest'
    options.status_target = dict(quest=task['id'])
    with replacement_session(RUNNER_LOCK) as lock:
        result = subprocess.run([str(ROOT / 'client/scripts/dotnet-local.sh'), 'build',
                                 'tools/playtest/host', '--nologo', '-v', 'quiet'], cwd=ROOT)
        if result.returncode:
            return result.returncode
        options.release_session_lock = lambda: fcntl.flock(lock, fcntl.LOCK_UN)
        options.run_log = RunLog(ROOT / 'playthrough/runs/quest-logs')
        runner = QuestRunner(options, task)
        previous_emit = router.emit
        router.emit = options.dashboard.event
        try:
            print('Autoquest: ' + task['name'] + (' · repeat' if options.repeat else ' · once'), flush=True)
            return runner.run()
        finally:
            router.emit = previous_emit
            options.dashboard.close()
            options.run_log.close()


if __name__ == '__main__':
    try:
        raise SystemExit(main())
    except (ValueError, OSError, router.RouteError) as error:
        print('Autoquest: ' + str(error), file=sys.stderr)
        raise SystemExit(1)

"""Shared session ownership and shutdown for every automation entry point."""
import argparse
import sys

if __package__ in (None, ''):
    from pathlib import Path
    sys.path.insert(0, str(Path(__file__).resolve().parents[3]))

from contextlib import contextmanager
from dataclasses import dataclass
import fcntl
from playthrough.automation.common.persistence import atomic_json
import json
import os
from pathlib import Path
import shlex
import signal
import subprocess
import time

from playthrough.automation.common.paths import ROOT
from playthrough.automation.routing.errors import RouteError as Error


@dataclass(frozen=True)
class Process:
    pid: int
    parent: int
    command: str

    def arguments(self):
        try:
            return shlex.split(self.command)
        except ValueError:
            return []


def processes():
    # Command lines are inspected locally only; never print or persist them.
    output = subprocess.check_output(
        ["ps", "-axo", "pid=,ppid=,command="], text=True
    )
    result = {}
    for line in output.splitlines():
        fields = line.strip().split(None, 2)
        if len(fields) == 3 and fields[0].isdigit() and fields[1].isdigit():
            process = Process(int(fields[0]), int(fields[1]), fields[2])
            result[process.pid] = process
    return result


def is_host(process):
    args = process.arguments()
    if "--play" not in args:
        return False
    for arg in args:
        path = Path(arg)
        if path.name != "Endless.Probe.dll":
            continue
        # Only this checkout's playtest host, never unrelated dotnet programs.
        resolved = path if path.is_absolute() else ROOT / path
        for directory in (ROOT / "tools/playtest/host/bin", ROOT / "tools/Endless.Probe/bin"):
            try:
                resolved.relative_to(directory)
            except ValueError:
                continue
            return True
    return False


def is_farmer(process):
    args = process.arguments()
    if not args or not Path(args[0]).name.lower().startswith("python"):
        return False
    script = "playthrough/automation/farming/farm.py"
    for arg in args[1:]:
        if arg in (str(ROOT / script), script) and "run" in args:
            return True
    # Existing agent-launched runners may use runpy rather than a script argv.
    return "-c" in args and "runpy.run_path" in process.command and (
        str(ROOT / script) in process.command or script in process.command
    )


def is_launcher(process):
    args=process.arguments()
    return bool(args and Path(args[0]).name.lower().startswith('python') and
        any(os.path.normpath(arg) in (relative,str(ROOT/relative)) for arg in args[1:] for relative in ('playthrough/automation/farming/launch.py','playthrough/automation/gathering/launch_mining.py','playthrough/automation/dailies/run.py','playthrough/automation/quests/run.py')))


def is_miner(process):
    args = process.arguments()
    if not args or not Path(args[0]).name.lower().startswith("python"):
        return False
    scripts = ("playthrough/automation/gathering/collect_resources.py",)
    return any(arg in (script, str(ROOT / script)) for arg in args[1:] for script in scripts)


def is_market(process):
    args=process.arguments()
    script='playthrough/automation/market/session.py'
    return bool(args and Path(args[0]).name.lower().startswith('python') and
                any(arg in (script,str(ROOT/script)) for arg in args[1:]))


def is_supervisor(process):
    return is_farmer(process) or is_miner(process) or is_launcher(process) or is_market(process)


def previous_sessions(snapshot):
    own_pid = os.getpid()
    ancestors=set()
    current=own_pid
    while current in snapshot and current not in ancestors:
        ancestors.add(current);current=snapshot[current].parent
    hosts = {pid: p for pid, p in snapshot.items() if pid not in ancestors and is_host(p)}
    farmers = {pid: p for pid, p in snapshot.items() if pid not in ancestors and
               (is_farmer(p) or is_launcher(p) or is_miner(p) or is_market(p))}
    return {**hosts, **farmers}


def signal_existing(target, signum):
    # Recheck identity before each signal so PID reuse cannot kill a new process.
    current = processes().get(target.pid)
    if current != target:
        return
    try:
        os.kill(target.pid, signum)
    except ProcessLookupError:
        pass


def stop_miner_cooperatively(targets, clock, sleep):
    directory=ROOT/'playthrough/state/farming-runtime'
    control=directory/'mining-control.json'
    try:record=json.loads(control.read_text())
    except (OSError,ValueError):record={}
    owner=targets.get(record.get('pid'))
    if owner is None or not is_miner(owner) or not isinstance(record.get('token'),str):
        raise Error('The existing miner has no verified safe-shutdown channel; it was left running. No replacement login started.')
    request=directory/'mining-stop-request.json'
    atomic_json(request,dict(pid=record['pid'],token=record['token']),durable=True)
    print('Waiting for the existing miner to reach confirmed safety…',flush=True)
    started=clock()
    while previous_sessions(processes()):
        if clock()-started>=75:
            raise Error('Safe shutdown is still pending. The existing miner was left in control; no replacement login started.')
        sleep(.2)
    try:finished=json.loads(control.read_text())
    except (OSError,ValueError):finished={}
    if finished.get('token')!=record['token'] or not finished.get('closed') or not finished.get('safe'):
        raise Error('The previous miner exited without confirmed safety; no replacement login started.')


def report_stopped(targets):
    hosts=sum(is_host(p) for p in targets.values())
    supervisors=sum(is_supervisor(p) for p in targets.values())
    print(f"Stopped existing runs: {hosts} playtest(s), {supervisors} automation process(es).", flush=True)


def stop_previous_sessions(clock=time.monotonic, sleep=time.sleep, *, report_empty=True):
    targets = previous_sessions(processes())
    if not targets:
        if report_empty:print('No existing playtests or automation were running.', flush=True)
        return
    stopped=dict(targets)
    if any(is_miner(target) for target in targets.values()):
        stop_miner_cooperatively(targets,clock,sleep)
        report_stopped(stopped)
        return
    print("Waiting for the existing playtest to stop safely…", flush=True)
    started = clock()
    interrupted=set()
    while targets:
        for pid,target in sorted(targets.items(),key=lambda item:not is_supervisor(item[1])):
            parent=targets.get(target.parent)
            if pid not in interrupted and not (parent is not None and is_supervisor(parent)):
                signal_existing(target,signal.SIGINT)
                interrupted.add(pid)
        if clock()-started>=75:
            raise Error('Safe shutdown is still pending; previous owner left in control. No replacement login started.')
        sleep(.2)
        targets=previous_sessions(processes())
        stopped.update(targets)
    report_stopped(stopped)


@contextmanager
def launch_gate(directory):
    """One mutex for preparation, replacement and manual stop requests."""
    directory.mkdir(parents=True, exist_ok=True)
    with (directory / 'launch.lock').open('a') as lock:
        fcntl.flock(lock, fcntl.LOCK_EX)
        yield lock


def prepare_launch(stopping=lambda:False):
    """Serialize replacement before building; never hold the session lock here."""
    directory=ROOT/'playthrough/state/farming-runtime'
    with launch_gate(directory):
        if stopping():return False
        stop_previous_sessions()
        return not stopping()


@contextmanager
def available_session(lock_path):
    """Acquire an idle character only; never replace or stop another owner."""
    with launch_gate(lock_path.parent) as gate:
        if previous_sessions(processes()):
            raise Error('Another playtest owns the character. It was left running.')
        with lock_path.open('a') as lock:
            try:fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
            except BlockingIOError:raise Error('Another session is starting. No new login started.')
            fcntl.flock(gate,fcntl.LOCK_UN)
            yield lock


@contextmanager
def replacement_session(lock_path):
    """Only one new launch may replace a session and acquire its runner lock."""
    with launch_gate(lock_path.parent) as launch_lock:
        stop_previous_sessions(report_empty=False)
        with lock_path.open("a") as session_lock:
            try:
                fcntl.flock(session_lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
            except BlockingIOError:
                raise Error("The previous automation has not released session ownership; no new login started.")
            # Serialize takeover, not the whole run. Another launch can now ask
            # this owner to stop, rather than waiting forever on launch.lock.
            fcntl.flock(launch_lock, fcntl.LOCK_UN)
            yield session_lock


def request_safe_stop(host):
    """Request native safe shutdown; never force-close or invent confirmation."""
    if host.process.poll() is not None:
        return False
    try:
        host.send({'op': 'safe-stop'})
    except (BrokenPipeError, OSError):
        return False
    return True


def finish_host(host, *, pending=None):
    """Wait for the exact owner, then release its reader and command stream."""
    from playthrough.automation.common.processes import wait_for_exit
    if host.process.poll() is None:
        wait_for_exit(host.process, pending=pending)
    reader = getattr(host, 'reader', None)
    if reader is not None:
        reader.join(timeout=2)
    stream = getattr(host.process, 'stdin', None)
    if stream is not None:
        try:
            stream.close()
        except (BrokenPipeError, OSError):
            pass


def release_host(host):
    """Close a daily/control session only after native safety proof."""
    if host.process.poll() is not None:
        finish_host(host)
        return
    request_safe_stop(host)
    finish_host(host)
    confirmed = getattr(host, 'safe_stop_confirmed', None)
    if host.world_ready and not (confirmed is not None and confirmed.is_set()):
        raise Error('Host exited without confirmed safety; no replacement login.')


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('action', choices=['stop'], help='Safely stop this checkout’s existing runs')
    parser.parse_args(argv)
    print('Stopping Endless Online playtests and automation…', flush=True)
    try:
        if not prepare_launch():
            print('Stop canceled.', file=sys.stderr)
            return 130
    except KeyboardInterrupt:
        print('Stop interrupted; shutdown may still be pending.', file=sys.stderr)
        return 130
    except (Error, OSError) as error:
        print('Could not finish stopping: ' + str(error), file=sys.stderr)
        return 1
    print('Shutdown check complete.', flush=True)
    return 0


if __name__ == '__main__':
    raise SystemExit(main())

#!/usr/bin/env python3
"""Manual resource collector with a visible spectator."""
import argparse
import json
import urllib.request
import subprocess
import sys
import time
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
# Direct file execution needs the repository root before namespace imports.
if __package__ in (None, ""):
    repository = str(Path(__file__).resolve().parents[3])
    if repository not in sys.path:
        sys.path.insert(0, repository)

from playthrough.automation.common.processes import ChildProcessRunner
from playthrough.automation.common.selection import choose, select_target
from playthrough.automation.gathering import resource_profiles
from playthrough.automation.common.paths import login_path, RUNNER_LOCK
from playthrough.automation.common.session_control import replacement_session, Error,prepare_launch

runner = ChildProcessRunner(ROOT)
stop = runner.stop


def spectator_ready(dashboard_file):
    """Use this child's dashboard readiness, never an unrelated fixed listener."""
    if dashboard_file is None:return False
    try:
        url=dashboard_file.read_text().strip()
        with urllib.request.urlopen(url+'/stats',timeout=.5) as response:
            state=json.load(response)
        return bool(state.get('ready') and type(state.get('spectatorPort')) is int and state['spectatorPort']>0)
    except (OSError,ValueError):
        return False


def wait_for_spectator(process, dashboard_file=None, timeout=90):
    deadline = time.monotonic() + timeout
    while not runner.stopping and process.poll() is None and time.monotonic() < deadline:
        if spectator_ready(dashboard_file):return True
        time.sleep(.2)
    return False


def run(argv, *, spectator=False, dashboard_file=None):
    child = runner.start(argv)
    if child is None:
        return 130
    if spectator:
        print('Starting mining; waiting for the spectator…', flush=True)
        if wait_for_spectator(child,dashboard_file):
            url = dashboard_file.read_text().strip()
            subprocess.Popen(['open', url],
                             stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
            print('Mining display ready: ' + url, flush=True)
        elif child.poll() is None and not runner.stopping:
            print('Spectator is not ready yet. Mining startup is still running; see messages below.', flush=True)
    return child.wait()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--allow-unvalidated',action='store_true',help='Permit an offline-only resource for explicit later live validation')
    parser.add_argument('--resource',help='Resource name; omit to choose from the menu')
    parser.add_argument('--map',help='Gathering map name, ID or closest; omit for the interactive map menu')
    parser.add_argument('--catalog',type=Path,default=resource_profiles.DEFAULT_CATALOG)
    parser.add_argument('--from-map',type=int,help='Known origin for offline route check')
    parser.add_argument('--snapshot',type=Path,help='Optional scoped live-state snapshot')
    parser.add_argument('--check',action='store_true',help='Validate the selected resource and local map without logging in')
    parser.add_argument('--list',action='store_true',help='List configured resources without logging in')
    parser.add_argument('--no-dash',dest='disable_dash',action='store_true',help='Use ordinary walking for this run')
    parser.add_argument('--goal', type=int, default=0, help='Total ore in bag, not additional ore (default continuous)')
    parser.add_argument('--minutes', type=int, default=0, help='Optional time limit;0 means no time limit (default)')
    args = parser.parse_args()
    try:resource_profiles.validate_run_limits(args.goal,args.minutes)
    except ValueError as error:parser.error(str(error))
    try:
        profiles=resource_profiles.catalog(args.catalog)
        args.resource=select_target(args.resource,profiles,'--resource',key=lambda p:p['id'],
            label=resource_profiles.selection_label,list_only=args.list,chooser=choose)
        if args.list:return 0
        profile=resource_profiles.select(profiles,args.resource)
        from playthrough.automation.common.map_selection import select_map
        args.map=select_map(args.map,resource_profiles.locations(profile),count=lambda p:len(p.get('nodes',[])),unit='nodes',interactive=not args.check)
        profile=resource_profiles.at_map(profile,args.map)
        args.disable_dash = args.disable_dash or profile.get('useDash') is False
        from playthrough.automation.common.preflight import inspect_target,read_snapshot
        report,_=inspect_target('gathering',lambda:profile,resource_profiles.verify_map,
            source_map=args.from_map,snapshot=read_snapshot(args.snapshot),
            access_check=lambda p:resource_profiles.ensure_runnable(p,args.allow_unvalidated))
        print(report.text())
        if report.blocked:return 1
        if args.check:
            print(profile['name']+' profile and local map pass; no session started.')
            return 0
    except (ValueError,OSError,Error,resource_profiles.router.RouteError) as error:
        parser.error(str(error))
    try:resource_profiles.ensure_runnable(profile,args.allow_unvalidated)
    except resource_profiles.router.RouteError as error:parser.error(str(error))
    login = login_path()
    if not login.is_file():
        print('Missing configured login file; no login attempted.')
        return 1
    if not prepare_launch(lambda:runner.stopping):return 130
    duration = f'{args.minutes} minutes' if args.minutes else 'no time limit'
    print(f"{profile['name']} gathering: resource goal {args.goal or 'continuous'}; {duration}.\nStop with Control-C or close this terminal. Do not open another game login.", flush=True)
    result = run([str(ROOT/'client/scripts/dotnet-local.sh'), 'build', 'tools/playtest/host', '--nologo', '-v', 'quiet'])
    if result:
        return result
    try:
        with replacement_session(RUNNER_LOCK):
            with tempfile.TemporaryDirectory(prefix='eo-mining-') as directory:
                dashboard_file = Path(directory) / 'dashboard-url'
                result = run([sys.executable, str(ROOT/'playthrough/automation/gathering/collect_resources.py'),
                              *(['--allow-unvalidated'] if args.allow_unvalidated else []),
                              *(['--no-dash'] if args.disable_dash else []),
                              '--resource',profile['id'],'--catalog',str(args.catalog.resolve()),
                              *(['--map',str(args.map)] if args.map is not None else []),
                              '--goal', str(args.goal), '--minutes', str(args.minutes),
                              '--login-file', str(login), '--dashboard-url-file', str(dashboard_file)],
                             spectator=True, dashboard_file=dashboard_file)
    except Error as error:
        print(str(error))
        return 1
    print('\nMining stopped. See progress above; no automatic restart.', flush=True)
    return result


if __name__ == '__main__':
    runner.install_handlers()
    try:
        result = main()
    finally:
        runner.close()
    raise SystemExit(result)

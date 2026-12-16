#!/usr/bin/env python3
"""Double-click launcher. Run until closed using the existing Desktop credentials file."""
import os
import argparse
import json
from pathlib import Path
import subprocess
import sys
import time

HERE = Path(__file__).resolve().parent
ROOT = Path(__file__).resolve().parents[3]
# Direct file execution needs the repository root before namespace imports.
if __package__ in (None, ""):
    repository = str(Path(__file__).resolve().parents[3])
    if repository not in sys.path:
        sys.path.insert(0, repository)

from playthrough.automation.common.paths import login_path, HUNTS
from playthrough.automation.common.processes import ChildProcessRunner
from playthrough.automation.common.selection import choose, select_target
from playthrough.automation.common.session_control import prepare_launch
from playthrough.automation.common.status import DIRECTORY, read_status
from playthrough.automation.farming.hunts import key as hunt_key
from playthrough.automation.farming.menu import hunt_menu, hunt_label
from playthrough.automation.farming.profiles import select_monster, Error
from playthrough.automation.common.map_selection import select_map, spawn_sites

runner = ChildProcessRunner(ROOT)
stop = runner.stop
run = runner.run


def wait_for_corner_break(stopping, *, clock=time.monotonic, sleep=time.sleep):
    """Delay replacement before a safe-stop would disarm a boxed defender.

    Status can delay a launch, never authorize a takeover. The shared launcher
    still checks live processes, requests safe-stop and waits for release.
    """
    path = DIRECTORY / 'farm.json'
    try:
        current = read_status(path)
    except (OSError, ValueError):
        return True
    fighting = current.get('guardedCombat', current.get('status') == 'corner-fighting')
    if current['stale'] or not current.get('ownerActive') or not fighting:
        return True
    run = current.get('runId')
    print('Waiting for a break in corner combat before requesting a safe stop…', flush=True)
    deadline = clock() + 75
    while not stopping() and clock() < deadline:
        sleep(.5)
        try:
            state = read_status(path)
        except (OSError, ValueError):
            continue
        if state.get('runId') != run or not state.get('ownerActive'):
            print('Previous hunt changed or stopped. Replacement cancelled.', flush=True)
            return False
        # Older runners only expose decision labels. Newer ones can confirm
        # a seated, escaped or clear position even between decision changes.
        clear = not state['guardedCombat'] if 'guardedCombat' in state else (
            state.get('status') in ('healing', 'seeking-rest', 'no-target'))
        if not state['stale'] and clear:
            return not stopping()
    if not stopping():
        print('No break in corner combat yet. The existing farmer remains in control.', flush=True)
    return False


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--buy-hall-hats",action="store_true",help="Top up to two Magician Hats at 1,800 Eons each and use them at the gate")
    parser.add_argument("--use-hall-hats",action="store_true",help="Allow placing owned Magician Hats on Hall entry switches")
    parser.add_argument('--monster',help='Monster name; omit to choose from the menu')
    parser.add_argument('--map',help='Hunt map name, ID or closest; omit for the interactive map menu')
    parser.add_argument('--catalog',type=Path,default=HUNTS)
    parser.add_argument('--from-map',type=int,help='Optional known start map for offline route preflight')
    parser.add_argument('--snapshot',type=Path,help='Optional scoped live-state snapshot')
    parser.add_argument('--list',action='store_true')
    parser.add_argument('--route-only',action='store_true',help='Reach the selected hunting area and stop before combat')
    args=parser.parse_args()
    if args.list or not args.monster:
        try:
            document=json.loads(args.catalog.read_text())
            args.monster=select_target(args.monster,hunt_menu(document.get('hunts',[document])),'--monster',
                key=lambda entry:hunt_key(entry[0]),label=lambda entry:hunt_label(entry,include_map=False),
                list_only=args.list,chooser=choose)
            if args.list:return 0
        except (ValueError,OSError) as error:parser.error(str(error))
    try:
        document=json.loads(args.catalog.read_text())
        profile=select_monster(document.get('hunts',[document]),args.monster)
        args.map=select_map(args.map,[profile,*profile.get('locations',[])],count=spawn_sites,unit='spawn sites')
    except (ValueError,OSError,Error) as error:parser.error(str(error))
    if (profile.get('mapId') == 666 and profile.get('combatPosition')
            and sys.stdin.isatty() and not (args.buy_hall_hats or args.use_hall_hats)):
        hats = choose(None, [('skip', 'Only enter an open gate'),
                             ('use', 'Use owned Magician Hats'),
                             ('buy', 'Buy missing hats at 1,800 Eons each and use them')],
                      '--use-hall-hats', title='If the Hall gate is closed, two hats may be lost.',
                      prompt='Gate supplies [1]: ', default='skip')
        args.buy_hall_hats = hats == 'buy'
        args.use_hall_hats = hats == 'use'
    selection=['--monster',args.monster,'--catalog',str(args.catalog.resolve()),
               *(['--map',str(args.map)] if args.map is not None else [])]
    print("Endless Online Farming", flush=True)
    if run([sys.executable, str(HERE / "farm.py"), "check",*selection,*(["--from-map",str(args.from_map)] if args.from_map else []),*(["--snapshot",str(args.snapshot)] if args.snapshot else [])]):
        print(
            "\nFarming preflight failed. See the error above for the cause; no game session was started.",
            flush=True,
        )
        return 1
    login = login_path()
    if not login.is_file():
        print("Credentials file missing: configured login file", flush=True)
        return 1
    if not wait_for_corner_break(lambda:runner.stopping):return 130
    if not prepare_launch(lambda:runner.stopping):return 130
    print("Preparing playtest…", flush=True)
    if run(
        [
            str(ROOT / "client/scripts/dotnet-local.sh"),
            "build",
            "tools/playtest/host",
            "--nologo",
            "-v",
            "quiet",
        ]
    ):
        return 1
    print(
        "Watch in Home Hub. Close this Terminal or press Ctrl-C to stop.",
        flush=True,
    )
    awake = subprocess.Popen(["/usr/bin/caffeinate", "-i", "-w", str(os.getpid())])
    try:
        return run(
            [
                sys.executable,
                str(HERE / "farm.py"),
                "run",
                *selection,
                *(["--buy-hall-hats"] if args.buy_hall_hats else []),
                *(["--use-hall-hats"] if args.use_hall_hats else []),
                *(["--route-only"] if args.route_only else []),
                "--minutes",
                "0",
                "--login-file",
                str(login),
            ]
        )
    finally:
        awake.terminate()
        awake.wait()


def entry():
    runner.install_handlers()
    try:
        result = main()
    except KeyboardInterrupt:
        stop()
        result = 130
    except Exception as error:
        stop()
        print("Launcher could not finish:", type(error).__name__)
        result = 1
    finally:
        runner.close()
    if not runner.stopping and sys.stdin.isatty() and '--list' not in sys.argv:
        try:
            input("\nFinished. Press Return to close this launcher. ")
        except (EOFError, KeyboardInterrupt):
            pass
    return result


if __name__ == '__main__':
    sys.exit(entry())

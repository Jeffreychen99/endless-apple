#!/usr/bin/env python3
"""CLI and public entry points for deterministic farming; no model/API dependency."""
import argparse
import fcntl
import json
from pathlib import Path
import sys

# Direct file execution needs the repository root before namespace imports.
if __package__ in (None, ""):
    repository = str(Path(__file__).resolve().parents[3])
    if repository not in sys.path:
        sys.path.insert(0, repository)
from playthrough.automation.common.limits import valid_duration

from playthrough.automation.farming import hunts
from playthrough.automation.farming.material_goals import parse_goal
from playthrough.automation.farming.farmer import Farmer
from playthrough.automation.farming.health import derive_health_policy, health_limits, record_fight_measurement
from playthrough.automation.farming.hunt_manager import HuntManager
from playthrough.automation.farming.outcomes import ActionError, ActionReason, FightKind, FightOutcome, ReconciledMovement
from playthrough.automation.farming.profiles import signature, validated_catalog, compatible_build, monster_groups, validate, hunt_digest, resolve_profile, load_profile, publish_profile, maps_match, check_state, easy_monsters
from playthrough.automation.farming.runtime_support import ROOT, HERE, HUNTS, Error, route, save
from playthrough.automation.farming.session import SessionRunner, run_sessions
from playthrough.automation.farming.retry_policy import retry_delay
from playthrough.automation.common.paths import RUNNER_LOCK
from playthrough.automation.common.session_control import replacement_session

# Stable import surface for existing playthrough controls and offline fixtures.
__all__ = [
    "Farmer",
    "HuntManager",
    "SessionRunner",
    "run_sessions",
    "retry_delay",
    "ActionError",
    "ActionReason",
    "FightKind",
    "FightOutcome",
    "ReconciledMovement",
    "derive_health_policy",
    "health_limits",
    "record_fight_measurement",
    "signature",
    "compatible_build",
    "monster_groups",
    "validate",
    "hunt_digest",
    "resolve_profile",
    "load_profile",
    "publish_profile",
    "maps_match",
    "check_state",
    "easy_monsters",
    "ROOT",
    "HERE",
    "Error",
    "route",
    "save",
]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="command", required=True)
    publish_command = commands.add_parser(
        "publish", help="Validate and atomically publish a playthrough recommendation"
    )
    publish_command.add_argument("candidate", type=Path)
    add_hunt_command = commands.add_parser(
        "add-hunt",
        help="Alias for publish: validate and retain a ranked hunt",
    )
    add_hunt_command.add_argument("candidate", type=Path)
    health_command = commands.add_parser(
        "tune-health",
        help="Derive and publish hunt health thresholds from a completed comparison trial",
    )
    health_command.add_argument("evidence", type=Path)
    health_command.add_argument(
        "--catalog", "--profile", dest="profile", type=Path, default=HUNTS
    )
    check_command = commands.add_parser(
        "check", help="Validate profile and local map hashes without logging in"
    )
    check_command.add_argument(
        "--catalog", "--profile", dest="profile", type=Path, default=HUNTS
    )
    check_command.add_argument("--snapshot",type=Path,help="Optional fresh scoped state for offline equipment checks")
    check_command.add_argument("--from-map",type=int,help="Check destination reachability from this map without logging in")
    run_command = commands.add_parser("run")
    run_command.add_argument("--monster",required=True,help="Exact monster name, definition id or map:monster-id catalog key")
    check_command.add_argument("--monster")
    from playthrough.automation.common.map_selection import map_argument
    check_command.add_argument('--map',type=map_argument,help='Configured map ID or closest')
    run_command.add_argument('--map',type=map_argument,help='Configured map ID or closest')
    run_command.add_argument("--kite", action="store_true",
                             help="Opt-in kiting; prepares an owned supported bow and compatible quiver")
    run_command.add_argument(
        "--minutes",
        type=int,
        default=0,
        help="Optional minutes, or 0 to run until stopped",
    )
    run_command.add_argument(
        "--death-switch-kills",
        type=int,
        default=10,
        help="Try the next eligible hunt after dying with fewer kills this life (default: 10)",
    )
    run_command.add_argument(
        "--catalog", "--profile", dest="profile", type=Path, default=HUNTS
    )
    run_command.add_argument("--login-file", type=Path, required=True)
    run_command.add_argument('--stop-item', action='append', type=parse_goal, default=[],
                             help='Stop when all ITEM_ID:TOTAL_IN_BAG goals are met; repeat for multiple items')
    run_command.add_argument(
        "--assets", type=Path, default=ROOT / ".local/official-0461"
    )
    run_command.add_argument("--port", type=int, default=0, help="Preferred spectator port;0 selects a free port automatically")
    run_command.add_argument(
        "--watch-close",
        action="store_true",
        help="Stop when the farming display closes",
    )
    run_command.add_argument("--buy-hall-hats",action="store_true",help="Top up to two Magician Hats at 1,800 Eons each and use them at the gate")
    run_command.add_argument("--use-hall-hats",action="store_true",help="Allow placing owned Magician Hats on Hall entry switches")
    run_command.add_argument("--route-only",action="store_true",help="Stop after confirming arrival at the hunt position")
    options = parser.parse_args()
    if options.command in ("publish", "add-hunt"):
        publish_profile(json.loads(options.candidate.read_text()))
        print("Farming recommendation published.")
        return 0
    if options.command == 'check':
        from playthrough.automation.common.preflight import inspect_target, read_snapshot
        report,profile=inspect_target('farm',lambda:load_profile(options.profile,getattr(options,'monster',None),getattr(options,'map',None)),maps_match,
            source_map=options.from_map,snapshot=read_snapshot(options.snapshot),route=route.destination_route)
        print(report.text())
        if report.blocked:return 1
        print('Profile and local maps pass; live build is checked at launch.')
        return 0
    profile = load_profile(options.profile,getattr(options,"monster",None),getattr(options,'map',None))
    if options.command == "tune-health":
        evidence = json.loads(options.evidence.read_text())
        trial = next(
            (
                t
                for t in evidence.get("trials", [])
                if t.get("mapId") == profile["mapId"]
            ),
            None,
        )
        if trial is None:
            raise Error("No matching hunt trial in evidence.")
        profile["healthPolicy"] = derive_health_policy(
            profile, trial, str(options.evidence.resolve().relative_to(ROOT))
        )
        publish_profile(profile)
        print(
            "Measured health policy published: " + json.dumps(profile["healthPolicy"])
        )
        return 0
    from playthrough.automation.common.preflight import inspect_target
    report,_=inspect_target('farm',lambda:profile,maps_match)
    if report.blocked:raise Error(report.text())
    if not valid_duration(options.minutes,scale=60,allow_zero=True) or not (options.port==0 or 1024 <= options.port <= 65535):
        raise Error(
            "Duration must be nonnegative and fit the platform timer (0 means until stopped); port must be0 (automatic) or1024–65535."
        )
    if not options.login_file.is_file() or not options.assets.is_dir():
        raise Error("Private login file or asset directory is missing.")
    with replacement_session(RUNNER_LOCK) as session_lock:
        options.release_session_lock = lambda: fcntl.flock(session_lock, fcntl.LOCK_UN)
        from playthrough.automation.farming.run_log import RunLog

        options.run_log = RunLog(ROOT / "playthrough/runs/farming-logs")
        print("Diagnostic log: " + str(options.run_log.path), flush=True)
        options.run_log.record(
            "run-start",
            {"mapId": profile["mapId"], "target": profile["monsterDefinitionId"]},
        )
        from playthrough.automation.farming.watch_display import Status

        options.dashboard = Status(profile["monsterName"])
        previous_emit = route.emit

        def publish_route_event(event):
            options.dashboard.event(event)
            if event.get("status") in ("hall-gate-waiting", "hall-gate-wait-ended"):
                previous_emit(event)

        route.emit = publish_route_event
        try:
            return run_sessions(options, profile)
        finally:
            route.emit = previous_emit
            options.dashboard.close()
            options.run_log.close()


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (Error, OSError, ValueError, KeyError, TypeError) as e:
        print(f"Farm not started/completed: {e}", file=sys.stderr)
        sys.exit(1)

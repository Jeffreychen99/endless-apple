#!/usr/bin/env python3
"""Resource collection with shared recovery and separate tool/ground strategies."""
import argparse
import json
import queue
import subprocess
import threading
import time
from pathlib import Path
import sys

# Direct file execution needs the repository root before namespace imports.
if __package__ in (None, ""):
    repository = str(Path(__file__).resolve().parents[3])
    if repository not in sys.path:
        sys.path.insert(0, repository)

from playthrough.automation.common.reconnect import reconnect_backoff
from playthrough.automation.gathering.runtime import runtime_for
from playthrough.automation.gathering.exchange_state import ExchangeState
from playthrough.automation.routing import router
from playthrough.automation.gathering import resource_profiles
from playthrough.automation.gathering.dashboard import GatherStatus, Display, PAGE
from playthrough.automation.gathering.session import run_attempt, RetryableDisconnect
from playthrough.automation.gathering.mining_shutdown import SafeShutdown

ROOT = Path(__file__).resolve().parents[3]


def supervised_run(args):
    args.stop_event = threading.Event()
    try:
        with SafeShutdown(ROOT,args):
            return supervised_body(args)
    finally:
        compact=getattr(args,'compact_status',None)
        if compact is not None:compact.finish(getattr(compact,'terminal_status','stopped' if args.stop_event.is_set() or args.safe_stop.is_set() else 'ended'),compact.data.get('blocker'))


def supervised_body(args):
    # Tool-free collection measures its requested window on the destination,
    # rather than spending it on startup and inter-map travel.
    on_arrival = args.resource_profile.get('collectionMode') in ('ground','hand')
    runtime=runtime_for(args)
    runtime.deadline = time.monotonic() + args.minutes*60 if args.minutes and not on_arrival else float('inf')
    runtime.last_progress = time.monotonic()
    from playthrough.automation.common.status import CompactStatus
    args.compact_status=CompactStatus('gathering',dict(resource=args.resource_profile['id'],itemId=args.resource_profile['itemId'],goal=args.goal),path=ROOT/'playthrough/state/automation/gathering.json')
    runtime.exchange=ExchangeState(ROOT/'playthrough/state/quest-usage.json')
    status = GatherStatus(args.goal,profile=args.resource_profile,exchange=runtime.exchange)
    status.compact_status=args.compact_status
    display = Display(0, args.safe_stop.set, status.snapshot, page=PAGE,
                      **({'actions':{'redeem':status.request_redemption}} if status.data['redemptionEnabled'] else {}))
    if getattr(args, 'dashboard_url_file', None):
        args.dashboard_url_file.write_text(display.url)
    else:
        subprocess.Popen(['open', display.url], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    print('Mining dashboard: ' + display.url, flush=True)
    reason = 'error'
    try:
        attempt=0
        while not args.stop_event.is_set() and not args.safe_stop.is_set() and time.monotonic()<runtime.deadline:
            status.activity('connecting', status='Connecting', session=attempt+1,
                            reconnects=attempt, ready=False, note='Starting the game session.')
            try:
                reason = run_attempt(args, status)
                return 0
            except RetryableDisconnect:
                if time.monotonic() >= runtime.deadline:
                    reason='time-limit'
                    return 0
                attempt+=1
                status.activity('connecting', status='Reconnecting', ready=False,
                                note=('The harvest could not be confirmed. Reconnecting to verify inventory before gathering again.'
                                      if runtime.uncertain_harvest is not None else
                                      'Reconnecting, then reconciling inventory before any harvest.'))
                if args.stop_event.wait(reconnect_backoff(attempt-1)):
                    reason = 'user'
                    return 0
        reason='user' if args.stop_event.is_set() or args.safe_stop.is_set() else 'time-limit'
        return 0
    except router.RequestCancelled:
        reason = 'user'
        return 0
    except KeyboardInterrupt:
        reason = 'user'
        return 130
    except (router.RouteError, queue.Empty) as error:
        reason = str(error) or 'Timed out waiting for the game session.'
        raise
    finally:
        status.finish(reason)
        args.compact_status.terminal_status='blocked' if reason not in ('user','complete','time-limit') else 'stopped'
        if reason not in ('user','complete','time-limit'):args.compact_status.update(blocker=reason)
        summary = status.snapshot()
        (ROOT/('playthrough/runs/lotus-mining-last-run.json' if args.resource_profile['id']=='grimite' else f"playthrough/runs/resource-{args.resource_profile['id']}-last-run.json")).write_text(json.dumps(summary, indent=2))
        with (ROOT/('playthrough/runs/lotus-mining.jsonl' if args.resource_profile['id']=='grimite' else f"playthrough/runs/resource-{args.resource_profile['id']}.jsonl")).open('a') as log:
            log.write(json.dumps(dict(time=time.time(), status='finished', reason=reason, **{
                key: summary[key] for key in ('have', 'mined', 'seconds', 'activitySeconds', 'reconnects')
            }))+'\n')
        print('Mining finished: %s | Mined %s | Bag %s / %s | Elapsed %.0fs' % (
            reason, summary['mined'], summary['have'], args.goal, summary['seconds']), flush=True)
        for activity, seconds in summary['activitySeconds'].items():
            print('  %s: %.0fs (%.1f%%)' % (activity, seconds, summary['activityPercent'][activity]), flush=True)
        # Give a connected viewer one final update before closing the local server.
        time.sleep(1.1)
        display.shutdown()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--resource',required=True)
    from playthrough.automation.common.map_selection import map_argument
    parser.add_argument('--map',type=map_argument,help='Configured map ID or closest')
    parser.add_argument('--allow-unvalidated',action='store_true',help='Explicitly permit an offline-only profile for a later bounded live validation')
    parser.add_argument('--catalog',type=Path,default=resource_profiles.DEFAULT_CATALOG)
    parser.add_argument('--no-dash',dest='disable_dash',action='store_true',help='Use ordinary walking for this run')
    parser.add_argument('--goal', type=int, default=0)
    parser.add_argument('--minutes', type=int, default=0)
    parser.add_argument('--login-file', type=Path, required=True)
    parser.add_argument('--dashboard-url-file', type=Path, help=argparse.SUPPRESS)
    args = parser.parse_args()
    try:resource_profiles.validate_run_limits(args.goal,args.minutes)
    except ValueError as error:parser.error(str(error))
    try:
        args.resource_profile=resource_profiles.at_map(resource_profiles.select(resource_profiles.catalog(args.catalog),args.resource),args.map)
        args.disable_dash = args.disable_dash or args.resource_profile.get('useDash') is False
        from playthrough.automation.common.preflight import inspect_target
        report,_=inspect_target('gathering',lambda:args.resource_profile,resource_profiles.verify_map,
            access_check=lambda p:resource_profiles.ensure_runnable(p,args.allow_unvalidated))
        if report.blocked:raise router.RouteError(report.text())
        raise SystemExit(supervised_run(args))
    except (router.RouteError, queue.Empty, OSError, ValueError) as error:
        print('Mining stopped: %s' % error, flush=True)
        raise SystemExit(1)


if __name__ == "__main__":
    main()

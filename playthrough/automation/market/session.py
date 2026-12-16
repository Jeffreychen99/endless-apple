#!/usr/bin/env python3
"""Serve reviewed auction requests on an idle session, never replacing a playtest."""
import sys
from pathlib import Path
if __package__ in (None,''):
    sys.path.insert(0,str(Path(__file__).resolve().parents[3]))
import json
import queue
import signal
import threading
import time
from playthrough.automation.common.paths import login_path, ROOT,RUNNER_LOCK,map_assets
from playthrough.automation.common.ports import available_spectator_port
from playthrough.automation.common.processes import host_arguments
from playthrough.automation.common.session_control import available_session,release_host
from playthrough.automation.common.dashboard import Display
from playthrough.automation.farming.auction import AuctionDesk
from playthrough.automation.routing.router import Host
from playthrough.automation.routing.errors import RouteError


def serve(host,port,stop,*,clock=time.monotonic,idle_seconds=300):
    desk=AuctionDesk(ROOT/'playthrough/state/automation/auction-market-intent.json')
    desk.host=host
    last=[clock()]
    def request(payload):
        last[0]=clock()
        return desk.submit(payload)
    display=Display(port,stop.set,lambda:dict(spectatorPort=port,finished=stop.is_set(),activity='market'),page=None,auction=request)
    try:
        while not stop.wait(.1):
            if host.process.poll() is not None or host.terminal_event is not None:break
            desk.tick(host)
            if idle_seconds is not None and clock()-last[0]>=idle_seconds and not desk.lock.locked():break
    finally:
        desk.host=None
        display.shutdown()


def main(*,persistent=False):
    stop=threading.Event()
    for sig in (signal.SIGINT,signal.SIGTERM,signal.SIGHUP):signal.signal(sig,lambda *_:stop.set())
    host=None
    account_in_use=False

    def startup_status(kind, event):
        nonlocal account_in_use
        if kind == 'event' and event.get('status') == 'login-account-in-use':
            account_in_use=True

    try:
        with available_session(RUNNER_LOCK):
            port=available_spectator_port()
            host=Host(host_arguments(ROOT,login_path(),map_assets(),port,0),diagnostic_sink=startup_status,isolate_signals=True)
            deadline=time.monotonic()+60
            try:
                while not stop.is_set() and time.monotonic()<deadline:
                    if host.terminal_event or host.process.poll() is not None:raise RouteError('Market session could not enter the world.')
                    try:event=host.events.get(timeout=.2)
                    except queue.Empty:continue
                    if event.get('status')=='ready':
                        serve(host,port,stop,idle_seconds=None if persistent else 300)
                        return 0
                raise RouteError('Market connection did not become ready.')
            finally:
                release_host(host)
    except (RouteError,OSError,ValueError):
        print(json.dumps(dict(status='unavailable',reason='account-in-use' if account_in_use else 'startup-failed')),flush=True)
        return 1

if __name__=='__main__':
    import argparse
    parser=argparse.ArgumentParser(description='Open an idle playtest with market access.')
    parser.add_argument('--persistent',action='store_true',help='Remain connected until explicitly stopped.')
    sys.exit(main(persistent=parser.parse_args().persistent))

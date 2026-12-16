#!/usr/bin/env python3
"""Public Host/CLI facade for the existing playtest connection.

Launch: python3 playthrough/automation/routing/router.py -- HOST_COMMAND [ARGS...]
Send normal playtest JSON or {"op":"route","steps":[...]}.
Movement, transactions and rewards still require shared-engine confirmation.
"""
from pathlib import Path
import sys
if __package__ in (None, ''):
    repository = str(Path(__file__).resolve().parents[3])
    if repository not in sys.path:
        sys.path.insert(0, repository)
import json
import queue
import subprocess
import threading
import time
from playthrough.automation.routing.errors import (
    RouteError, NoKnownRoute, DerivedRouteBlocked, SessionRefreshRequired, MovementRefreshRequired, HumanVerificationRequired, TravelSupplyError, InsufficientTravelFunds, RequestCancelled, ResponseTimeout, PlayerDied, SafetyRetreat
)
from playthrough.automation.routing.planning import validate, plan_travel, validated_itinerary, plan_journey
from playthrough.automation.routing import planning
from playthrough.automation.routing.session import SessionHost
from playthrough.automation.routing.travel import TravelMixin
from playthrough.automation.routing.transport import TransportMixin
from playthrough.automation.gathering.actions import gather
from playthrough.automation.routing.banking import bank
from playthrough.automation.routing.jobs import validate_job, run_job

def emit(value):
    # Console telemetry is optional. Losing a downstream reader must not abort
    # an otherwise healthy game session; explicit signals/viewer-close still stop
    # through the owning runner's lifecycle. Do not hide serialization/disk errors.
    line = json.dumps(value, separators=(',', ':'))
    try:
        print(line, flush=True)
    except BrokenPipeError:
        pass


def verify_travel_maps(needed, network=None):
    return planning.verify_travel_maps(needed, network, root=Path(__file__).resolve().parents[3])


def destination_route(start_map, destination_map, network_path=None, *, excluded_portals=(), origin=None, history=None, report=emit,context=None):
    return planning.destination_route(start_map, destination_map, network_path,
        excluded_portals=excluded_portals, root=Path(__file__).resolve().parents[3],
        verify=verify_travel_maps, report=report, origin=origin, history=history,context=context)


class Host(TravelMixin, TransportMixin, SessionHost):
    """Stable public host API; implementation lives with each responsibility."""
    def farm(self, command):
        return gather(self,command)

    def bank(self, command):
        return bank(self,command)

    def report(self, value):
        emit(value)

    def plan_destination(self, *args, **kwargs):
        if getattr(self,"route_origin",None) is not None:kwargs.setdefault("origin",self.route_origin)
        if getattr(self,'route_context',None) is not None:kwargs.setdefault('context',self.route_context)
        return destination_route(*args, **kwargs)

    def verify_maps(self, *args, **kwargs):
        return verify_travel_maps(*args, **kwargs)

    def validate_route(self, steps):
        return validate(steps)


def main():
    argv = sys.argv[1:]
    if argv[:1] == ['--']:
        argv = argv[1:]
    if not argv:
        sys.exit(__doc__)
    host = Host(argv)
    commands = queue.Queue()

    def input_reader():
        for line in sys.stdin:
            try:
                command = json.loads(line)
                if not isinstance(command, dict):
                    raise ValueError()
                if command.get('op') == 'stop':
                    host.cancelled.set()
                    host.send({'op': 'stop'})
                commands.put(command)
            except (ValueError, BrokenPipeError):
                emit({'status': 'rejected', 'detail': 'Expected one JSON command object.'})
        commands.put(None)

    threading.Thread(target=input_reader, daemon=True).start()
    try:
        while host.process.poll() is None and not host.cancelled.is_set():
            try:
                command = commands.get(timeout=.2)
            except queue.Empty:
                # Drain idle notifications so errors and the spectator URL remain visible.
                while not host.events.empty():
                    event = host.events.get_nowait()
                    if event.get('status') != 'scene':
                        emit(event)
                continue
            if command is None:
                break
            try:
                if command.get('op') == 'job':
                    run_job(host, command)
                elif command.get('op') == 'route':
                    host.route(command.get('steps'))
                elif command.get('op') in ('farm', 'forage'):
                    host.farm(command)
                elif command.get('op') == 'bank':
                    host.bank(command)
                else:
                    emit(host.request(command))
            except RouteError as error:
                emit({'status': 'route-blocked', 'detail': str(error)})
                # Keep the host online so its existing safety retreat can finish.
    finally:
        if host.process.poll() is None:
            host.send({'op':'safe-stop'})
            from playthrough.automation.common.processes import wait_for_exit
            wait_for_exit(host.process)


if __name__ == '__main__':
    main()

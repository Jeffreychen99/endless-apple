"""Game-session ownership, bounded reconnects, reporting, and result presentation."""

import random
import queue
import signal
import threading
import time
import traceback
import webbrowser

from playthrough.automation.farming.farmer import Farmer, create_job
from playthrough.automation.farming.combat import restore_evidence
from playthrough.automation.farming.health import uses_health_limits, health_limits
from playthrough.automation.farming.hunt_manager import HuntManager
from playthrough.automation.farming.outcomes import ActionError, HealthBudgetExceeded, RunStopped, StopReason, StartupTimeout, SessionRefreshNeeded
from playthrough.automation.farming.profiles import maps_match, signature, supported_runtime_build
from playthrough.automation.farming import reporting
from playthrough.automation.farming.loadout import prepare_kite_weapon, prepare_melee_loadout
from playthrough.automation.farming.reporting import COUNTERS
from playthrough.automation.common.processes import host_arguments
from playthrough.automation.common.session_control import request_safe_stop, finish_host
from playthrough.automation.common.ports import available_spectator_port
from playthrough.automation.common.reconnect import reconnect_backoff
from playthrough.automation.farming.retry_policy import SessionFailure, plan_session_retry, likely_respawn
from playthrough.automation.farming.runtime_support import ROOT, Error, route




class SessionRunner:
    def __init__(self, options, profile, clock=time.monotonic, *, manager=None):
        self.options = options
        self.profile = profile
        self.clock = clock
        self.started = clock()
        self.deadline = (
            self.started + options.minutes * 60 if options.minutes else float("inf")
        )
        self.manager = manager if manager is not None else HuntManager(
            clock=clock, catalog_path=getattr(options, "profile", None)
        )
        if getattr(options,"monster",None):self.manager.lock_to(profile)
        self.dashboard = getattr(options, "dashboard", None)
        self.run_log = getattr(options, "run_log", None)
        self.release_session_lock = getattr(options, "release_session_lock", None)
        self.stop_event = threading.Event()
        self.presentation_done = threading.Event()
        self.stop_reason = None
        self.host = None
        self.display = None
        self.telemetry_display = None
        from playthrough.automation.farming.auction import AuctionDesk
        self.auction = AuctionDesk(ROOT / "playthrough/state/automation/auction-market-intent.json")
        self.timer = None
        self.finished = False
        self.previous_signals = {}
        self.uncertain_pickups = set()
        self.startup_retries = 0
        self.connection_failures = 0
        self.after_world_close = False
        self.disconnected_snapshot = None
        self.disconnect_cause = None
        self.disable_dash = False
        self.spectator_port = options.port
        self.report = dict(
            mapId=profile["mapId"],
            build=profile["build"],
            fightMeasurements={},
            activitySeconds={},
            status="blocked",
            reconnects=0,
            lifeKills=0,
            **dict.fromkeys(COUNTERS, 0),
        )

    def request_stop(self, reason=StopReason.USER, *, dispatch=True):
        if self.finished:
            self.presentation_done.set()
            return
        if self.stop_reason is None:
            self.stop_reason = reason
        if self.dashboard:
            self.dashboard.user_stopped = self.stop_reason == StopReason.USER
        self.stop_event.set()
        if self.host is not None:
            self.host.cancelled.set()
            if dispatch:self.request_safe_shutdown()

    def request_safe_shutdown(self):
        request_safe_stop(self.host)

    def install_stop_handlers(self):
        for signum in (signal.SIGINT, signal.SIGTERM, signal.SIGHUP):
            self.previous_signals[signum] = signal.getsignal(signum)
            signal.signal(signum, lambda *_: self.request_stop(StopReason.USER,dispatch=False))
        if self.options.minutes:
            self.timer = threading.Timer(
                self.options.minutes * 60,
                lambda: self.request_stop(StopReason.DURATION),
            )
            self.timer.daemon = True
            self.timer.start()

    def start_host(self):
        self.spectator_port = available_spectator_port(self.options.port)
        self.host = route.Host(
            host_arguments(ROOT, self.options.login_file, self.options.assets,
                           self.spectator_port, 0) + (["--stop-on-verification"] if getattr(self.options, "stop_on_verification", False) else []),
            diagnostic_sink=self.run_log.enqueue if self.run_log else None,
        )
        self.host.compact_status=None if self.run_log else getattr(self,'compact_status',None)
        if getattr(self,'compact_status',None):self.compact_status.start_heartbeat()
        self.host.disable_dash = self.disable_dash
        if self.run_log:
            self.run_log.record(
                "session-start",
                dict(
                    session=self.report["reconnects"] + 1, mapId=self.profile["mapId"]
                ),
            )
        if uses_health_limits(self.profile) and self.profile.get("build", {}).get("maxHp"):
            self.host.health_floor_map = self.profile["mapId"]
            self.host.health_floor_fraction = (
                health_limits(self.profile)["reserve"] / self.profile["build"]["maxHp"]
            )

    def open_spectator(self):
        if self.dashboard:
            self.dashboard.event(dict(status="viewer-port", port=self.spectator_port))
        if self.display is not None:
            self.display.port = self.spectator_port
        if self.options.watch_close:
            if self.display is None:
                from playthrough.automation.farming.watch_display import Display

                self.display = Display(
                    self.spectator_port,
                    self.request_stop,
                    self.dashboard.snapshot if self.dashboard else None,
                    notify=self.dashboard.event if self.dashboard else None,
                )
                webbrowser.open(self.display.url)
        elif self.dashboard and self.telemetry_display is None:
            from playthrough.automation.common.dashboard import Display

            try:
                self.telemetry_display = Display(
                    self.spectator_port, None, self.dashboard.snapshot, page=None,
                    auction=self.auction.submit
                )
            except OSError:
                print("Home Hub item telemetry is unavailable.", flush=True)

    def await_ready(self):
        until = min(self.deadline, self.clock() + 60)
        while self.clock() < until and not self.stop_event.is_set():
            try:
                event = self.host.events.get(
                    timeout=min(1, max(0.01, until - self.clock()))
                )
            except queue.Empty:
                continue
            status = event.get("status")
            if status == "spectator":
                self.open_spectator()
            if status in (
                "failed",
                "verification-required",
                "host-exited",
                "stopped",
                "login-closed",
                "login-unconfirmed",
                "invalid-initialization",
                "unknown-reply", "out-of-date", "rejected", "layout-mismatch", "challenge-mismatch",
            ):
                terminal_status = (getattr(self.host, "terminal_event", None) or {}).get("status", status)
                raise Error(f"World entry failed ({terminal_status}); no farming action was sent.")
            if status == "ready":
                if self.dashboard:
                    self.dashboard.event(event)
                return event["mapId"]
        if self.stop_reason:
            raise RunStopped(self.stop_reason)
        if not getattr(self.host, "terminal_event", None) and not getattr(
            self.host, "server_notice_seen", False
        ):
            raise StartupTimeout(
                "World readiness timed out; a fresh startup may retry."
            )
        raise Error("Login did not become ready.")

    def prepare_farmer(self, start_map):
        if getattr(self.options,'map',None)=='closest' and not getattr(self,'closest_selected',False):
            from playthrough.automation.common.map_selection import closest_area
            current=self.host.state(start_map,allow_low_health=True)
            selected=closest_area(self.manager.profiles,current)
            if selected is None:raise Error('No supported free route to a configured hunt area.')
            selected={k:v for k,v in selected.items() if k!='locations'}
            self.profile.clear();self.profile.update(selected)
            self.manager.lock_to(self.profile)
            self.closest_selected=True
        elif self.report["reconnects"] == 0:
            selected = self.manager.select_start(self.profile, start_map)
            self.profile.clear()
            self.profile.update(selected)
        maps_match(self.profile)
        kite = getattr(self.options, "kite", False) or self.profile.get("combatMode") == "kite"
        prepared_state = None
        if not kite and self.profile.get('meleeLoadout'):
            prepared_state=prepare_melee_loadout(self.host,
                self.host.state(start_map,allow_low_health=True),self.profile['meleeLoadout'])
        if kite or self.profile.get("combatMode") == "ranged":
            prepared_state = prepare_kite_weapon(
                self.host, self.host.state(start_map, allow_low_health=True),
                **({"preferred": 1123} if (self.profile["mapId"], self.profile["monsterDefinitionId"]) == (666, 888) else {}))
        if self.profile.get("status") == "selected":
            # Runtime seed from authoritative observation, never a fabricated benchmark.
            # Build discovery is read-only. Let Check handle low HP/death,
            # safe resting and retreat before any hunt or travel action.
            build = signature(prepared_state if prepared_state is not None else
                              self.host.state(start_map, allow_low_health=True))
            if not supported_runtime_build(build):
                raise Error("The selected hunt requires a complete observed armed build.")
            self.profile["build"] = build
            self.report["build"] = build
        self.manager.set_build(self.profile, self.profile["build"])
        self.manager.competition.reset()
        self.manager.last_tick = self.clock()
        route.emit(
            dict(
                status="hunt-selected",
                mapId=self.profile["mapId"],
                mapName=self.profile.get("mapName"),
                target=self.profile.get("monsterName", ""),
            )
        )
        farmer = create_job(
            self.host,
            self.profile,
            max(0, self.deadline - self.clock()),
            clock=self.clock, factory=Farmer,
            goals=getattr(self.options,'stop_item',()),
        )
        farmer.life_kills = self.report["lifeKills"]
        farmer.uncertain_pickups = self.uncertain_pickups
        farmer.death_switch_kills = getattr(self.options, "death_switch_kills", 10)
        farmer.hunt_manager = self.manager
        trial = self.manager.trial(self.profile)
        restore_evidence(farmer, trial)
        farmer.kite = kite
        if self.disconnected_snapshot is not None:
            snapshot = farmer.raw_state()
            if likely_respawn(self.disconnected_snapshot, snapshot):
                farmer.reconciliation.begin("player-dead")
                route.emit(dict(status="inferred-respawn", cause=self.disconnect_cause,
                                mapId=snapshot.get("map"), deaths=farmer.deaths))
            self.disconnected_snapshot = None
        if self.dashboard:
            base_counts = {key: self.report.get(key, 0) for key in COUNTERS}
            base_counts["activitySeconds"] = dict(self.report.get("activitySeconds", {}))
            base_counts["killsByEnemy"] = self.report.get("killsByEnemy", [])
            base_counts["collectedMaterials"] = self.report.get("collectedMaterials", [])

            def observe(state, counts):
                totals = reporting.accumulated(base_counts, counts)
                self.dashboard.observe(state, dict(counts, **totals))

            farmer.observer = observe
        return farmer

    def shutdown_host(self):
        """Release the old connection before any next attempt; return forced-close status."""
        if getattr(self, "auction", None) is not None:
            self.auction.host = None
        self.host.cancelled.set()
        if (self.host.terminal_event or {}).get("status")!="verification-required":
            self.request_safe_shutdown()
        def pending():self.report['shutdown']='Waiting for native safe shutdown; session remains owned.'
        finish_host(self.host,pending=pending)
        return False

    def run_attempt(self):
        farmer = None
        ready = False
        ready_at = None
        retry_candidate = False
        failure = None
        startup_retry = False
        refresh_retry = False
        health_budget_stop = False
        travel_supply_stop = False
        try:
            self.host.route_only = getattr(self.options, 'route_only', False)
            self.host.wait_for_hall_gate = not self.host.route_only
            self.host.buy_hall_hats=getattr(self.options,"buy_hall_hats",False)
            self.host.use_hall_hats=self.host.buy_hall_hats or getattr(self.options,"use_hall_hats",False)
            start_map = self.await_ready()
            ready = True
            ready_at = self.clock()
            self.startup_retries = 0
            if getattr(self.options,'route_only',False):
                from playthrough.automation.farming.areas import reach_hunt
                reach_hunt(self.host,self.profile)
                state = self.host.state(self.profile["mapId"])
                player = state["player"]
                arrival = dict(mapId=state["map"], x=player["X"], y=player["Y"])
                goal = self.profile.get("combatPosition")
                if goal and (arrival["x"], arrival["y"]) != (goal["x"], goal["y"]):
                    raise route.RouteError("The hunt position was not confirmed on arrival.")
                self.report["routeArrival"] = arrival
                self.run_log.record("hunt-area-arrived", arrival)
                self.request_stop(StopReason.GOAL)
            else:
                # Market requests use the native session's separate request lane.
                # Attach after login, before any travel or waiting at the hunt gate.
                self.auction.host = self.host
                if self.profile["mapId"]==666 and start_map!=666:
                    from playthrough.automation.farming.areas import reach_hunt
                    reach_hunt(self.host,self.profile)
                    start_map=666
                farmer = self.prepare_farmer(start_map)
                farmer.auction = self.auction
                farmer.run()
                self.request_stop(StopReason.DURATION)
        except (RunStopped, route.RequestCancelled) as error:
            reason = (
                error.reason
                if isinstance(error, RunStopped)
                else self.stop_reason or StopReason.USER
            )
            self.request_stop(reason)
        except StartupTimeout as error:
            failure = str(error)
            startup_retry = True
        except (SessionRefreshNeeded,route.SessionRefreshRequired) as error:
            if isinstance(error,route.MovementRefreshRequired):self.disable_dash=True
            failure = str(error)
            refresh_retry = True
        except HealthBudgetExceeded as error:
            failure = str(error)
            health_budget_stop = True
        except route.TravelSupplyError as error:
            failure = str(error)
            travel_supply_stop = True
        except Error as error:
            if not self.stop_event.is_set() or isinstance(error, ActionError):
                failure = str(error)
                retry_candidate = not ready or self.host.pending_operation is not None
        except Exception as error:
            failure = f"Unexpected {type(error).__name__}; no further actions."
            # Persist code locations only, never exception values or locals:
            # they can contain account data or transaction keys.
            if self.run_log:
                self.run_log.record("failure", dict(failure=type(error).__name__,
                    source=[dict(file=frame.filename,method=frame.name,line=frame.lineno)
                            for frame in traceback.extract_tb(error.__traceback__)]))
            retry_candidate = (
                isinstance(error, OSError) and self.host.pending_operation is not None
            )
        finally:
            if farmer and self.host.pending_operation == "pickup":
                # Preserve the observed identity across a classified disconnect;
                # the old pickup request is never resubmitted by the next host.
                self.uncertain_pickups.update(
                    getattr(farmer, "pickup_in_flight", set())
                )
            self.shutdown_host()
            terminal = self.host.terminal_event or {}
            if terminal.get("status") == "verification-required" and terminal.get("sessionRetryable") is False:
                self.stop_reason = StopReason.VERIFICATION
                if terminal.get("cause") == "verification-requested":
                    failure = "The game requested verification. The farmer stopped before submitting a response."
            shutdown_death = farmer and getattr(self.host, "death_revision", 0) and farmer.reconciliation.reconcile_shutdown_death()
            if shutdown_death:
                self.disconnected_snapshot = None
            if farmer and terminal.get("cause") in ("movement-confirmation-timeout", "combat-confirmation-timeout"):
                if terminal["cause"] == "movement-confirmation-timeout":
                    self.disable_dash = True
                if not shutdown_death:
                    self.disconnect_cause = terminal["cause"]
                    self.disconnected_snapshot = farmer.last_snapshot
            if ready_at is not None and self.clock() - ready_at >= 60:
                self.connection_failures = 0
            if farmer:
                if failure and getattr(farmer, "last_action", None):
                    self.report["failureContext"] = dict(
                        action=farmer.last_action, position=farmer.last_position
                    )
                counts = farmer.summary()
                self.report["lifeKills"] = counts.get(
                    "lifeKills", self.report["lifeKills"]
                )
                self.report.update(reporting.accumulated(self.report, counts))
        if failure:
            self.report["reason"] = failure
        if health_budget_stop or travel_supply_stop or self.stop_reason or self.clock() >= self.deadline:
            return None
        # Only the first replacement host after a live connection loss may
        # repeat initialization. RechargedLogin has not sent credentials yet.
        after_close, self.after_world_close = self.after_world_close, False
        if (after_close and not ready and terminal.get("status") == "unknown-reply"
                and not getattr(self.host, "server_notice_seen", False)
                and self.host.pending_operation is None and not self.stop_event.is_set()
                and self.deadline - self.clock() > 90):
            return 30
        plan = plan_session_retry(
            self.retry_failure(SessionFailure(
                terminal=self.host.terminal_event,
                pending_operation=self.host.pending_operation,
                server_notice=getattr(self.host, "server_notice_seen", False),
                startup_timeout=startup_retry,
                refresh_needed=refresh_retry,
                retry_candidate=retry_candidate,
            )),
            startup_attempts=self.startup_retries,
            reconnects=self.connection_failures,
            remaining=self.deadline - self.clock(),
        )
        if plan.startup and plan.delay is not None:
            self.startup_retries += 1
        if plan.delay is not None and not plan.startup:
            delay = reconnect_backoff(self.connection_failures, self.deadline - self.clock(),
                                      random_fraction=random.random())
            self.after_world_close = (ready and terminal.get("failure") == "WorldConnectionClosed"
                                      and terminal.get("sessionRetryable") is True)
            self.connection_failures += 1
            return delay
        return plan.delay

    def retry_failure(self, failure):
        """Composed activities may reconcile durable operations after reconnect."""
        if failure.pending_operation=='use-heal':
            from playthrough.automation.farming.potions import has_pending
            if has_pending(self.profile.get('healingPotion')):
                from dataclasses import replace
                # Classification permits a fresh observation, not another use.
                # The original host operation and durable pending receipt remain
                # intact; potions.restore refuses replay on unchanged inventory.
                return replace(failure,pending_operation='observe')
        return failure

    def ensure_activity_profile(self):
        """Validate the selected activity before starting a session."""
        return self.manager.ensure_profile(self.profile)

    def run_game_sessions(self):
        while not self.stop_event.is_set() and self.clock() < self.deadline:
            if self.ensure_activity_profile():
                self.report.update(
                    mapId=self.profile["mapId"], build=self.profile["build"]
                )
            self.start_host()
            delay = self.run_attempt()
            if delay is None:
                return
            if self.report.pop("shutdown", None):
                self.report["forcedDisconnects"] = (
                    self.report.get("forcedDisconnects", 0) + 1
                )
            self.report["reconnects"] += 1
            route.emit(
                dict(
                    status="reconnecting",
                    attempt=self.report["reconnects"],
                    maximum=None,
                    delaySeconds=delay,
                )
            )
            if self.stop_event.wait(delay):
                return
            self.report.pop("reason", None)
            self.report.pop("failureContext", None)

    def finish_report(self):
        reporting.finish_report(self)

    def show_results(self):
        if not self.display:
            return
        if self.dashboard and self.stop_reason != StopReason.USER and not getattr(self.options, 'no_open', False):
            print(
                "Run ended. Close the farming window or press Ctrl-C to finish.",
                flush=True,
            )
            while not self.presentation_done.wait(0.5) and self.display.closed is None:
                pass
        self.display.shutdown()

    def run(self):
        from playthrough.automation.common.status import CompactStatus
        self.compact_status=CompactStatus(getattr(self.options,'status_kind','farm'),
            getattr(self.options,'status_target',dict(mapId=self.profile['mapId'],monsterId=self.profile['monsterDefinitionId'])),
            path=getattr(self.options,'status_path',ROOT/'playthrough/state/automation/farm.json'))
        if self.run_log:self.run_log.compact_status=self.compact_status
        self.install_stop_handlers()
        try:
            try:
                self.run_game_sessions()
            except (Error, OSError) as error:
                self.report["reason"] = str(error)
            finally:
                if self.timer:
                    self.timer.cancel()
                self.finished = True
                try:
                    self.finish_report()
                finally:
                    # Results presentation must never retain game-session ownership.
                    if self.release_session_lock:
                        self.release_session_lock()
                        self.release_session_lock = None
            self.show_results()
            return 0 if self.report["status"] in ("duration-complete", "stopped", "complete") else 1
        finally:
            if self.telemetry_display is not None:
                self.telemetry_display.shutdown()
            compact=getattr(self,'compact_status',None)
            if compact is not None:compact.finish(self.report.get('status','blocked'),self.report.get('reason'))
            for signum, previous in self.previous_signals.items():
                signal.signal(signum, previous)


def run_sessions(options, profile):
    return SessionRunner(options, profile).run()

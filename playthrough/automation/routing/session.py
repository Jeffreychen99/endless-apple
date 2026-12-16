"""Serialized actions, correlated market reads and session outcome handling."""
import json
import queue
import subprocess
import threading
import time
from uuid import uuid4
from playthrough.automation.routing.errors import (
    RouteError, SessionRefreshRequired, MovementRefreshRequired, HumanVerificationRequired, RequestCancelled, ResponseTimeout, PlayerDied, SafetyRetreat, LowTravelHealth
)

class SessionHost:
    def __init__(self, argv, *, diagnostic_sink=None, isolate_signals=False):
        self.market_session_id = uuid4().hex
        self.market_started_ns = time.time_ns()
        self.diagnostic_sink = diagnostic_sink
        from .costs import TravelTimes, ROOT
        self.travel_times=TravelTimes()
        self.travel_times.root=ROOT
        self.process = subprocess.Popen(argv, stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                                        text=True, bufsize=1, **({'start_new_session':True} if isolate_signals else {}))
        self.events = queue.Queue()
        self.lock = threading.Lock()
        self.request_lock = threading.Lock()
        self.read_waiters = {}
        self.read_waiters_lock = threading.Lock()
        self.safe_stop_confirmed = threading.Event()
        self.serial = 0
        self.cancelled = threading.Event()
        self.terminal_event = None
        self.pending_operation = None
        self.death_revision = 0
        self.world_ready = False
        self.server_notice_seen = False
        self.reader = threading.Thread(target=self.read, daemon=True)
        self.reader.start()


    def diagnostic(self, kind, value):
        compact=getattr(self,'compact_status',None)
        if compact is not None:
            try:compact.consume(kind,value)
            except Exception as error:
                # Telemetry must never terminate the sole command reader.
                self.diagnostic_error=type(error).__name__
        sink=getattr(self,'diagnostic_sink',None)
        if sink is not None:
            try:sink(kind,value)
            except Exception as error:self.diagnostic_error=type(error).__name__


    def read(self):
        if not hasattr(self, "read_waiters"):
            self.read_waiters = {}
            self.read_waiters_lock = threading.Lock()
        try:
            for line in self.process.stdout:
                try:
                    event = json.loads(line)
                except ValueError:
                    continue  # Never echo arbitrary host diagnostics or credentials.
                if not isinstance(event, dict):
                    continue  # Non-object JSON is not a control event; keep the reader alive.
                if event.get('status') == 'safe-stop-confirmed':
                    confirmed=getattr(self,'safe_stop_confirmed',None)
                    if confirmed is not None:confirmed.set()
                if event.get('status') == 'ready':
                    self.world_ready = True
                if event.get('status') == 'server-notice':
                    self.server_notice_seen = True
                if event.get('status') == 'player-dead':
                    self.death_revision += 1
                if event.get('status') == 'packet-prepared':
                    self.diagnostic('event',event)
                    continue
                if (event.get('status') == 'login-closed' and self.world_ready
                        and self.terminal_event is None and not self.server_notice_seen and not self.cancelled.is_set()):
                    # The login reader also uses login-closed for EOF hours after
                    # world entry. That is a lost session, not a sign-in refusal.
                    event = dict(event, status='failed', sessionRetryable=True,
                                 failure='WorldConnectionClosed')
                if event.get('status') == 'verification-required':
                    self.terminal_event = event
                # Command-scoped refusals/map-change stops are action outcomes,
                # not login refusals or session termination.
                if not (event.get('id') is not None and event.get('status') in ('rejected','stopped')) and event.get('status') in ('failed', 'play-ended', 'stopped', 'login-closed', 'login-unconfirmed', 'selection-timeout', 'invalid-initialization', 'unknown-reply', 'out-of-date', 'rejected', 'layout-mismatch', 'challenge-mismatch'):
                    # Shutdown acknowledgments must not erase the original
                    # classified failure before the owning runner decides whether
                    # to reconnect. Preserve refusal/verification boundaries too.
                    if (self.terminal_event or {}).get('status') not in ('verification-required','failed','unknown-reply','out-of-date','rejected','layout-mismatch','challenge-mismatch'):
                        self.terminal_event = event
                self.diagnostic('event',event)
                if event.get('status') in ('mining-observation','resource-receipt','resource-packet','mining-gather-summary','verification-progress','verification-packet','combat-progress','route-dash','mining-route-progress','retreat-progress','movement-requested'):
                    continue  # Passive telemetry is not a command response.
                with self.read_waiters_lock:
                    waiter = self.read_waiters.get(event.get('id'))
                    if waiter is not None:
                        waiter.put(event)
                        continue
                self.events.put(event)
        except Exception as error:
            self.reader_error=type(error).__name__
            if self.terminal_event is None:
                self.terminal_event=dict(status='failed',failure='HostReaderFailed',sessionRetryable=False)
                self.events.put(self.terminal_event)
        finally:
            if (self.terminal_event is None and self.world_ready and not self.server_notice_seen
                    and not self.cancelled.is_set()):
                # The process vanished after world entry without a deliberate end or
                # server notice. Reconnection still belongs exclusively to its caller.
                self.terminal_event = {'status':'failed','sessionRetryable':True,'failure':'HostExited'}
            self.diagnostic('event',{'status':'host-exited'})
            self.events.put({'status': 'host-exited'})


    def send(self, command, *, read_reply=None):
        with self.lock:
            self.serial += 1
            command = dict(command, id=self.serial)
            if read_reply is not None:
                with self.read_waiters_lock:
                    self.read_waiters[self.serial] = read_reply
            if getattr(self,'disable_dash',False) and command.get('op') in ('walk','mine','gather-ground'):
                command['useDash']=False
            self.diagnostic('command',dict(command,phase=getattr(self,'diagnostic_phase',None)))
            self.process.stdin.write(json.dumps(command) + '\n')
            self.process.stdin.flush()
            return self.serial


    def market_read(self, mode, item=None, timeout=23):
        """Read the market through the correlated, same-session market lane."""
        if mode not in ('browse', 'sell', 'proceeds', 'gifts'):
            raise ValueError('Unsupported market read.')
        return self._market_request(dict(op='market-read', section=mode, target=item), timeout)

    def market_write(self, command, timeout=28):
        if command.get('op') not in ('auction-sell','auction-buy','auction-collect','auction-collect-all','giftbox-claim'):
            raise ValueError('Unsupported reviewed market action.')
        return self._market_request(dict(command, op='market-write', section=command['op']), timeout)

    def _market_request(self, command, timeout):
        replies = queue.Queue()
        ident = None
        try:
            ident = self.send(command, read_reply=replies)
            end = time.monotonic() + timeout
            while time.monotonic() < end:
                if self.cancelled.is_set():
                    raise RequestCancelled('Stopped by user.')
                if self.terminal_event is not None or self.process.poll() is not None:
                    raise RouteError('Session ended during market read.')
                try:
                    return replies.get(timeout=min(.2, max(.01, end-time.monotonic())))
                except queue.Empty:
                    pass
            raise ResponseTimeout('Market read deadline reached; no action replayed.')
        finally:
            with self.read_waiters_lock:
                if ident is not None:
                    self.read_waiters.pop(ident, None)
                else:
                    for key, value in list(self.read_waiters.items()):
                        if value is replies:
                            del self.read_waiters[key]

    def request(self, command, timeout=150):
        # One consumer owns the reply queue. Emergency stop still uses send().
        with getattr(self,'request_lock',threading.Lock()):
            return self._request(command,timeout)

    def _request(self, command, timeout=150):
        if (self.terminal_event or {}).get('status') == 'verification-required':raise HumanVerificationRequired()
        self.pending_operation = command.get('op')
        ident = self.send(command)
        end = time.monotonic() + timeout
        while time.monotonic() < end:
            if self.cancelled.is_set():
                raise RequestCancelled('Stopped by user.')
            try:
                event = self.events.get(timeout=min(1, max(.01, end-time.monotonic())))
            except queue.Empty:
                continue
            status = event.get('status')
            if status == 'verification-required' or (self.terminal_event or {}).get('status') == 'verification-required':raise HumanVerificationRequired()
            # Historical safety notices must not prevent a fresh read of recovery state.
            # Mutating commands retain the existing strict interruption behavior.
            if command.get('op')=='observe' and event.get('id')!=ident and status in ('retreating','retreat-blocked','safe'):
                continue
            # New hosts correlate recovery with the interrupted action. An idle
            # or prior-action notice cannot invalidate the current command's
            # acknowledgement; a real interruption still has its own cancellation.
            if status in ('retreating','retreat-blocked') and 'actionId' in event and event['actionId']!=ident:
                self.report(event)
                continue
            if getattr(self, 'recover_retreats', False) and status == 'player-dead':
                raise PlayerDied('Player death observed; awaiting respawn.', event=event)
            if getattr(self, 'recover_retreats', False) and (status in ('retreating', 'retreat-blocked')
                    or status == 'cancelled' and event.get('detail', '').startswith('Emergency retreat superseded')):
                raise SafetyRetreat('Host retreat in progress; waiting for a safe observation.')
            if status in ('host-exited', 'failed', 'play-ended'):
                self.report(event)
                raise RouteError('Playtest session ended while waiting for a reply; no action replayed.')
            if status in ('retreating', 'retreat-blocked'):
                self.report(event)
                raise RouteError('Safety retreat interrupted the route; no action replayed.')
            if event.get('id') == ident:
                self.pending_operation = None
                if event.get('reasonCode')=='dash-unconfirmed':
                    self.disable_dash=True
                    raise MovementRefreshRequired('Dash position unconfirmed; safely refresh the session before walking.')
                if command.get('op')=='walk' and status=='unconfirmed':
                    raise MovementRefreshRequired('Walk position unconfirmed; safely refresh before further movement.')
                if event.get('reasonCode')=='inventory-unverified':
                    raise SessionRefreshRequired('Inventory is unverified; safely refresh before further actions.')
                return event
            if status in ('ready', 'spectator', 'safe'):
                self.report(event)
        # Read-only silence needs fresh state, not action replay. All owning
        # runners handle this through their safely released refresh lifecycle.
        if command.get('op') == 'observe':
            raise SessionRefreshRequired('Observation deadline reached; safely refresh before further actions.')
        raise ResponseTimeout('Host response deadline reached; no action replayed.')


    def wait_until_safe(self, timeout=1):
        with getattr(self,'request_lock',threading.Lock()):
            return self._wait_until_safe(timeout)

    def _wait_until_safe(self, timeout=1):
        """Consume retreat notices without issuing or replaying game commands."""
        if (self.terminal_event or {}).get('status') == 'verification-required':raise HumanVerificationRequired()
        end = time.monotonic() + timeout
        while time.monotonic() < end:
            if self.cancelled.is_set():
                raise RequestCancelled('Stopped by user.')
            try:
                event = self.events.get(timeout=min(.2, max(.01, end-time.monotonic())))
            except queue.Empty:
                continue
            status = event.get('status')
            if status == 'verification-required' or (self.terminal_event or {}).get('status') == 'verification-required':raise HumanVerificationRequired()
            if status == 'player-dead' and getattr(self, 'recover_retreats', False):
                raise PlayerDied('Player death observed during retreat.')
            if status == 'safe':
                self.pending_operation = None
                return True
            if status in ('failed', 'host-exited', 'play-ended', 'stopped'):
                raise RouteError('Host ended during safety retreat.')
        return False


    def farm_state(self):
        """Read-only raw scene for farmer reconciliation, including death/loading.

        Strict route callers keep state()'s map and health checks.
        """
        result = self.request({'op': 'observe', 'section': 'all'}, timeout=10)
        for _ in range(4):
            if (result.get('status') != 'cancelled'
                    or result.get('detail') != 'Emergency retreat superseded queued input.'):
                break
            if self.cancelled.wait(.25):
                raise RequestCancelled('Stopped during world observation.')
            result = self.request({'op': 'observe', 'section': 'all'}, timeout=10)
        if result.get('status') != 'observed' or not isinstance(result.get('changes'), dict):
            raise RouteError('World observation was not confirmed.')
        return result['changes']


    def state(self, expected, *, allow_low_health=False):
        """Observe a ready map; only recovery callers may bypass travel health checks."""
        end = time.monotonic() + 65
        while time.monotonic() < end:
            result = self.request({'op': 'observe', 'section': 'all'}, timeout=10)
            state = result.get('changes') or {}
            if state.get('ready'):
                if state.get('map') != expected:
                    raise RouteError(f'Expected map {expected}, observed {state.get("map")}.')
                p = state.get('player') or {}
                if not allow_low_health and (p.get('Hp', 0) <= 0 or p.get('Hp', 0) < (getattr(self,'health_floor_fraction',.4) if getattr(self,'health_floor_map',None)==expected else .4)*p.get('MaxHp', 0)):
                    raise LowTravelHealth('Health below route floor.')
                return state
            time.sleep(.2)
        raise RouteError('Scene did not become ready.')



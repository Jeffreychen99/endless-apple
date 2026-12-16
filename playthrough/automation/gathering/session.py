"""One gathering session: startup, readiness, execution, safe release."""
from playthrough.automation.gathering.runtime import runtime_for
from playthrough.automation.gathering.tool_resources import ToolResourceJob
from playthrough.automation.gathering.hand_resources import HandResourceJob
from playthrough.automation.gathering.ground_resources import GroundResourceJob
from pathlib import Path
import queue
import subprocess
import time
from playthrough.automation.common.processes import host_arguments
from playthrough.automation.common.session_control import request_safe_stop, finish_host
from playthrough.automation.common.ports import available_spectator_port
from playthrough.automation.routing import router
from playthrough.automation.gathering.outcomes import InventoryRefreshRequired, RetryableDisconnect
from playthrough.automation.gathering.resource_profiles import DEFAULT_RESOURCE

ROOT=Path(__file__).resolve().parents[3]


def create_job(host,args,dashboard):
    mode=getattr(args,'resource_profile',DEFAULT_RESOURCE).get('collectionMode','tool')
    kinds={'tool':ToolResourceJob,'hand':HandResourceJob,'ground':GroundResourceJob}
    if mode not in kinds:raise router.RouteError('Unsupported collection mode.')
    return kinds[mode](host,args,dashboard)


def await_ready(host, args, clock=time.monotonic):
    """Silence is bounded startup, not a failed command or sign-in refusal."""
    until = min(runtime_for(args).deadline, clock()+60)
    while clock() < until and not args.stop_event.is_set():
        try:
            event = host.events.get(timeout=min(1, max(.01, until-clock())))
        except queue.Empty:
            continue
        status = event.get('status')
        if status == 'verification-required':raise router.HumanVerificationRequired()
        if status == 'ready':
            return True
        if status in ('failed', 'host-exited', 'stopped', 'login-closed',
                      'login-unconfirmed', 'selection-timeout', 'invalid-initialization'):
            terminal = host.terminal_event or event
            if not host.server_notice_seen and (status in ('host-exited','selection-timeout','invalid-initialization') or any(terminal.get(k) is True for k in
                    ('sessionRetryable', 'startupRetryable', 'portRetryable'))):
                raise RetryableDisconnect('Temporary game-session startup failure.')
            raise router.RouteError('Login failed; no retry.')
    if args.stop_event.is_set():
        raise router.RequestCancelled('Stopped by user.')
    if clock() >= runtime_for(args).deadline:
        return False
    if not host.server_notice_seen and not host.terminal_event:
        raise RetryableDisconnect('World readiness timed out; retry a fresh startup.')
    raise router.RouteError('Login did not become ready; no retry.')


def run_attempt(args, dashboard):
    spectator_port=available_spectator_port()
    dashboard.activity('connecting',spectatorPort=spectator_port,ready=False)
    argv = host_arguments(ROOT, args.login_file, ROOT/'.local/official-0459', spectator_port, 0)
    control=getattr(args,'shutdown_control',None)
    if control:
        if args.safe_stop.is_set():return 'user'
        args.host_starting=True
    host = router.Host(argv)
    host.compact_status=getattr(args,'compact_status',None)
    if getattr(args,'compact_status',None):args.compact_status.start_heartbeat()
    host.disable_dash=runtime_for(args).disable_dash
    if control:control.attach(host)
    host.recover_retreats = True
    host.recover_blocked_walks = True
    host.cancelled = args.stop_event
    job = create_job(host,args,dashboard)
    try:
        host.diagnostic_sink = job.diagnostic
        if not await_ready(host, args):
            return 'time-limit'
        result=job.run()
        if control and not args.safe_stop_confirmed.is_set():
            control.request()
            job.await_safe_shutdown()
        return result
    except (InventoryRefreshRequired,router.SessionRefreshRequired) as error:
        if isinstance(error,router.MovementRefreshRequired):
            runtime_for(args).disable_dash=True
            job.report(status='movement-refresh-required',cause='movement-unconfirmed',dashDisabled=True)
        host.send(dict(op='safe-stop'))
        job.await_safe_shutdown()
        if host.process.poll() is None:
            try:host.send(dict(op='stop'))
            except (BrokenPipeError,OSError):pass
        host.process.wait(timeout=10)
        if control:args.active_host=None
        if args.safe_stop.is_set() or args.stop_event.is_set():return 'user'
        args.safe_stop_confirmed.clear()
        raise RetryableDisconnect('Safely closed session; reconcile fresh position and inventory.') from error
    except router.TravelSupplyError:
        raise # Uncertain purchases require intervention.
    except (router.RouteError, queue.Empty) as error:
        terminal = host.terminal_event or {}
        retryable = isinstance(error,RetryableDisconnect) or terminal.get('sessionRetryable')
        verification=terminal.get('status')=='verification-required'
        if verification:
            # The host closes itself on this event. Reap that exact owner before
            # considering another login; never claim a successful safe retreat.
            host.process.wait(timeout=10)
            if control:args.active_host=None
            if args.stop_event.is_set() or control and args.safe_stop.is_set():return 'user'
        if retryable and not host.server_notice_seen and not args.stop_event.is_set() and not (control and args.safe_stop.is_set()):
            # A terminal native failure already closed the world connection.
            # Reap it before retrying; never invent safety or interrupt a live host.
            try:
                if not verification:host.process.wait(timeout=10)
            except subprocess.TimeoutExpired:pass
            else:
                if control:args.active_host=None
                raise RetryableDisconnect('Game session ended; reconnect and reconcile inventory.') from error
        if control and args.safe_stop.is_set():
            return job.await_safe_shutdown()
        terminal = host.terminal_event or {}
        if terminal.get('sessionRetryable') and not host.server_notice_seen and not args.stop_event.is_set():
            raise RetryableDisconnect('Established-session disconnect; reconnect and reconcile inventory.')
        raise
    except BrokenPipeError:
        if control and args.safe_stop_confirmed.is_set():return 'user'
        raise
    finally:
        verification=(host.terminal_event or {}).get('status')=='verification-required'
        if control and not verification and host.process.poll() is None and not args.safe_stop_confirmed.is_set():
            control.request()
            job.await_safe_shutdown()
        if job.snapshot is not None:job.close_cycle(job.snapshot)
        job.save()
        if host.process.poll() is None and (not control or not args.safe_stop_confirmed.is_set()):
            request_safe_stop(host)
        finish_host(host)
        if control:args.active_host=None

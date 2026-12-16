"""Preventable startup failures and known refusals never require blind replay."""

from playthrough.automation.farming import retry_policy
import copy
import io
import json
from pathlib import Path
import queue
import socket
import tempfile
import threading
from types import SimpleNamespace
import unittest
from unittest.mock import Mock, patch

from playthrough.automation.tests.test_farm import f, profile, Host
from playthrough.automation.farming import farm
from playthrough.automation.farming import hunt_manager
from playthrough.automation.farming import profiles
from playthrough.automation.farming import session
from playthrough.automation.farming.outcomes import ActionError, SessionRefreshNeeded, StartupTimeout
from playthrough.automation.tests import test_session
from playthrough.automation.farming.watch_display import Display, Status


class StartupTests(unittest.TestCase):
    def runner(self):
        helper = test_session.Tests()
        self.addCleanup(helper.doCleanups)
        runner = helper.runner()
        runner.deadline = 1000
        runner.host = SimpleNamespace(
            terminal_event=None, server_notice_seen=False, pending_operation=None
        )
        runner.shutdown_host = lambda: None
        return runner

    def test_readiness_timeout_retries_with_capped_backoff_without_attempt_cutoff(self):
        runner = self.runner()
        runner.await_ready = lambda: (_ for _ in ()).throw(
            StartupTimeout("Synthetic timeout")
        )
        self.assertEqual([runner.run_attempt() for _ in range(6)], [5, 15, 30, 60, 60, 60])

    def test_explicit_server_notice_prevents_startup_retry(self):
        runner = self.runner()
        runner.host.server_notice_seen = True
        runner.await_ready = lambda: (_ for _ in ()).throw(
            StartupTimeout("Synthetic timeout")
        )
        self.assertIsNone(runner.run_attempt())

    def test_native_startup_timeout_and_port_race_are_retryable(self):
        for field in ("startupRetryable", "portRetryable"):
            runner = self.runner()
            runner.host.terminal_event = dict(status="failed", **{field: True})
            runner.await_ready = lambda: (_ for _ in ()).throw(f.Error("Host ended"))
            self.assertEqual(runner.run_attempt(), 5)

    def test_unaccepted_initialization_is_retained_and_never_blindly_retried(self):
        for status in ('unknown-reply','out-of-date','rejected','layout-mismatch','challenge-mismatch'):
            with self.subTest(status=status):
                host=self.read_terminal([dict(status=status),dict(status='stopped')])
                self.assertEqual(host.terminal_event['status'],status)
                runner=self.runner();runner.host=host;host.pending_operation=None
                with self.assertRaises(f.Error) as caught:runner.await_ready()
                self.assertIn(status,str(caught.exception))
                runner.await_ready=lambda: (_ for _ in ()).throw(f.Error('Unaccepted initialization'))
                self.assertIsNone(runner.run_attempt())

    def test_unknown_init_after_world_close_gets_one_delayed_handshake(self):
        runner = self.runner()
        runner.host.pending_operation = "fight"
        runner.host.terminal_event = dict(status="failed", failure="WorldConnectionClosed",
                                          sessionRetryable=True, cause="login-connection-closed")
        farmer = SimpleNamespace(run=Mock(side_effect=f.Error("Connection closed")),
                                 summary=lambda: {}, last_action=None)
        runner.await_ready = Mock(return_value=1178)
        runner.prepare_farmer = Mock(return_value=farmer)
        self.assertIsNotNone(runner.run_attempt())
        runner.await_ready = Mock(side_effect=f.Error("World entry failed"))
        runner.host = SimpleNamespace(pending_operation=None, server_notice_seen=False,
                                      terminal_event=dict(status="unknown-reply", startupRetryable=False))
        self.assertEqual(runner.run_attempt(), 30)
        self.assertIsNone(runner.run_attempt())
        for status, notice in [("unknown-reply", True), ("rejected", False),
                               ("out-of-date", False), ("challenge-mismatch", False)]:
            runner.after_world_close = True
            runner.host.server_notice_seen = notice
            runner.host.terminal_event = dict(status=status)
            self.assertIsNone(runner.run_attempt())

    def test_precredential_handshake_failure_retries_until_cancelled_or_deadline(self):
        runner = self.runner()
        runner.host.terminal_event = dict(status="invalid-initialization")
        runner.await_ready = lambda: (_ for _ in ()).throw(f.Error("Invalid handshake"))
        self.assertEqual([runner.run_attempt() for _ in range(6)], [5, 15, 30, 60, 60, 60])
        runner.deadline = 60
        self.assertIsNone(runner.run_attempt())
        runner.deadline = 1000
        runner.host.cancelled = threading.Event()
        runner.request_safe_shutdown = lambda: None
        runner.request_stop()
        self.assertIsNone(runner.run_attempt())

    def test_handshake_failure_with_server_notice_does_not_retry(self):
        runner = self.runner()
        runner.host.terminal_event = dict(status="invalid-initialization")
        runner.host.server_notice_seen = True
        runner.await_ready = lambda: (_ for _ in ()).throw(f.Error("Invalid handshake"))
        self.assertIsNone(runner.run_attempt())

    def test_reader_retains_handshake_failure_for_supervisor_and_reports_cause(self):
        host = self.read_terminal([dict(status="invalid-initialization")])
        self.assertEqual(host.terminal_event["status"], "invalid-initialization")
        runner = self.runner()
        runner.host = host
        with self.assertRaises(f.Error) as caught:
            runner.await_ready()
        self.assertIn("invalid-initialization", str(caught.exception))

    def test_precredential_eof_keeps_cause_and_retries_after_release(self):
        host=self.read_terminal([dict(status="failed",startupRetryable=True,
              failure="StartupConnectionClosed",cause="pre-sign-in-connection-closed"),dict(status="stopped")])
        self.assertEqual(host.terminal_event["failure"],"StartupConnectionClosed")
        runner=self.runner();runner.host=host;host.pending_operation=None
        runner.await_ready=lambda: (_ for _ in ()).throw(f.Error("Host ended before sign-in"))
        self.assertEqual(runner.run_attempt(),5)
        runner=self.runner();runner.host.terminal_event=host.terminal_event
        runner.host.server_notice_seen=True
        runner.await_ready=lambda: (_ for _ in ()).throw(f.Error("Server notice"))
        self.assertIsNone(runner.run_attempt())

    def test_login_refusal_and_deliberate_stop_do_not_retry(self):
        for status in ("login-closed", "login-unconfirmed", "stopped"):
            runner = self.runner()
            runner.host.terminal_event = dict(status=status)
            runner.await_ready = lambda: (_ for _ in ()).throw(f.Error("Host ended"))
            self.assertIsNone(runner.run_attempt())

    def test_handshake_timeout_survives_shutdown_and_retries_without_farming(self):
        runner = self.runner()
        runner.host = self.read_terminal([
            dict(status="failed", startupRetryable=True, failure="StartupTimeout"),
            dict(status="stopped"),
        ])
        runner.host.pending_operation = None
        with patch.object(runner, "prepare_farmer") as prepare:
            self.assertEqual(runner.run_attempt(), 5)
            prepare.assert_not_called()
        self.assertEqual(runner.host.terminal_event["failure"], "StartupTimeout")

    def test_timed_run_is_not_extended_for_startup_retry(self):
        self.assertIsNone(retry_policy.startup_retry_delay(0, 65))

    def test_await_ready_distinguishes_timeout_from_notice(self):
        for notice in (False, True):
            runner = self.runner()
            now = [0]
            runner.clock = lambda: now[0]

            def no_event(**kwargs):
                now[0] = 61
                raise queue.Empty

            runner.host.events = SimpleNamespace(get=no_event)
            runner.host.server_notice_seen = notice
            with self.assertRaises(f.Error) as caught:
                runner.await_ready()
            self.assertEqual(isinstance(caught.exception, StartupTimeout), not notice)

    def test_port_selector_preserves_free_port_and_replaces_busy_port(self):
        with socket.socket() as occupied:
            occupied.bind(("127.0.0.1", 0))
            port = occupied.getsockname()[1]
            selected = session.available_spectator_port(port)
            self.assertNotEqual(port, selected)
            with socket.socket() as probe:
                probe.bind(("127.0.0.1", selected))
        self.assertEqual(session.available_spectator_port(port), port)

    def test_auction_reads_work_while_the_farmer_waits_to_reach_hall(self):
        runner = self.runner()
        runner.profile = {**runner.profile, "mapId": 666}
        runner.host.market_read = Mock(return_value=dict(status="received",
            changes=dict(mapId=665, data=dict(snapshot=dict(Listings=[])))))

        observed = []

        def waiting_at_gate(host, profile):
            observed.append(runner.auction.submit(dict(mode="browse", item=1757)))
            raise session.route.RequestCancelled("Stopped from the gate wait.")

        with patch.object(runner, "await_ready", return_value=665), patch.object(
            runner, "request_stop"
        ), patch("playthrough.automation.farming.areas.reach_hunt", side_effect=waiting_at_gate) as reach:
            runner.run_attempt()
        reach.assert_called_once()
        self.assertEqual([result["status"] for result in observed], ["ready"])
        runner.host.market_read.assert_called_once_with("browse", 1757)

    def test_default_farming_publishes_the_viewer_without_opening_browser(self):
        runner = self.runner()
        runner.options.watch_close = False
        runner.spectator_port = 54321
        events = []
        runner.dashboard = SimpleNamespace(event=events.append, snapshot=lambda: {})
        runner.auction = Mock()
        with patch.object(session.webbrowser, "open") as open_browser, patch(
            "playthrough.automation.common.dashboard.Display"
        ) as display:
            runner.open_spectator()
        open_browser.assert_not_called()
        display.assert_called_once_with(54321, None, runner.dashboard.snapshot,
                                        page=None, auction=runner.auction.submit)
        self.assertEqual(events, [dict(status="viewer-port", port=54321)])

    def test_reconnect_updates_existing_viewer_to_selected_port(self):
        runner = self.runner()
        runner.options.watch_close = True
        runner.spectator_port = 54321
        runner.display = SimpleNamespace(port=8765)
        events = []
        runner.dashboard = SimpleNamespace(event=events.append)
        runner.open_spectator()
        self.assertEqual(runner.display.port, 54321)
        self.assertEqual(events, [dict(status="viewer-port", port=54321)])

    def test_reader_ignores_non_object_json_and_still_records_first_failure(self):
        host = object.__new__(f.route.Host)
        host.process = SimpleNamespace(
            stdout=io.StringIO(
                'null\n[]\n"text"\n{"status":"failed","failure":"FixtureFailure"}\n'
            )
        )
        host.events = queue.Queue()
        host.cancelled = threading.Event()
        host.terminal_event = None
        host.world_ready = host.server_notice_seen = False
        host.death_revision = 0
        records = []
        host.diagnostic_sink = lambda kind, data: records.append(data)
        host.read()
        self.assertEqual(records[0]["failure"], "FixtureFailure")
        self.assertEqual(host.terminal_event["status"], "failed")
        self.assertEqual(host.events.qsize(), 2)

    def read_terminal(self, events, *, cancelled=False):
        host = object.__new__(f.route.Host)
        host.process = SimpleNamespace(
            stdout=io.StringIO("".join(json.dumps(e)+"\n" for e in events))
        )
        host.events = queue.Queue()
        host.cancelled = threading.Event()
        if cancelled:
            host.cancelled.set()
        host.terminal_event = None
        host.world_ready = host.server_notice_seen = False
        host.death_revision = 0
        host.diagnostic_sink = None
        host.read()
        return host

    def test_authenticated_eof_is_retryable_after_world_entry(self):
        host = self.read_terminal([dict(status="ready"), dict(status="login-closed")])
        self.assertEqual(host.terminal_event["failure"], "WorldConnectionClosed")
        self.assertEqual(host.terminal_event["status"], "failed")
        self.assertEqual(retry_policy.retry_delay(host.terminal_event, "walk", 1, 600,
                                            continuous=True), 15)

    def test_login_closure_before_world_entry_still_does_not_retry(self):
        host = self.read_terminal([dict(status="login-closed")])
        self.assertEqual(host.terminal_event["status"], "login-closed")
        self.assertIsNone(retry_policy.retry_delay(host.terminal_event, None, 0, 600,
                                             continuous=True))

    def test_notice_or_cancellation_prevents_eof_reclassification(self):
        for notice, cancelled in ((True, False), (False, True)):
            events = [dict(status="ready")]
            if notice:
                events.append(dict(status="server-notice"))
            events.append(dict(status="login-closed"))
            host = self.read_terminal(events, cancelled=cancelled)
            self.assertEqual(host.terminal_event["status"], "login-closed")
            self.assertIsNone(retry_policy.retry_delay(host.terminal_event, "walk", 0, 600,
                                                 continuous=True))

    def test_explicit_native_stop_then_eof_is_not_reclassified(self):
        host = self.read_terminal([dict(status="ready"), dict(status="stopped"),
                                   dict(status="login-closed")])
        self.assertNotIn("sessionRetryable", host.terminal_event)
        self.assertIsNone(retry_policy.retry_delay(host.terminal_event, "walk", 0, 600,
                                             continuous=True))

    def test_closed_session_during_loot_walk_reaches_reconnect_without_replay(self):
        host = self.read_terminal([dict(status="ready"), dict(status="login-closed")])
        sent = []
        host.send = lambda command: sent.append(command) or 18205
        command = dict(op="walk", mapId=49, x=38, y=28)
        with patch.object(f.route, "emit"), self.assertRaises(f.Error) as caught:
            host.request(command)
        self.assertIn("session ended", str(caught.exception))
        self.assertEqual(sent, [command])
        self.assertEqual(host.pending_operation, "walk")
        self.assertEqual(retry_policy.retry_delay(host.terminal_event, host.pending_operation,
                                            1, 600, continuous=True), 15)
        # The same classified closure cannot authorize replay of a paid journey.
        self.assertIsNone(retry_policy.retry_delay(host.terminal_event, "travel", 1, 600,
                                             continuous=True))


class HuntFallbackTests(unittest.TestCase):
    def manager(self):
        manager = object.__new__(hunt_manager.HuntManager)
        manager.live_builds = {}
        manager.trials = {}
        manager.clock = lambda: 0
        manager.last_tick = 0
        return manager

    def test_expired_current_hunt_uses_another_valid_compatible_record(self):
        current = profile()
        current["expiresAt"] = 1
        alternative = profile()
        alternative["mapId"] = 51
        manager = self.manager()
        with patch.object(
            hunt_manager, "validated_catalog", return_value=[alternative]
        ), patch.object(hunt_manager, "maps_match"), patch.object(f.route, "emit"):
            self.assertTrue(manager.ensure_profile(current))
        self.assertEqual(current["mapId"], 51)
        self.assertEqual(current["expiresAt"], alternative["expiresAt"])

    def test_valid_current_hunt_is_kept_without_catalog_reload(self):
        manager = self.manager()
        current = profile()
        with patch.object(hunt_manager, "maps_match"), patch.object(
            hunt_manager, "validated_catalog"
        ) as catalog:
            self.assertFalse(manager.ensure_profile(current))
        catalog.assert_not_called()

    def test_missing_or_incompatible_alternative_never_fabricates_validation(self):
        current = profile()
        current["expiresAt"] = 1
        before = copy.deepcopy(current)
        incompatible = profile()
        incompatible["build"]["equipment"] = []
        for entries in ([], [incompatible]):
            with patch.object(hunt_manager, "validated_catalog", return_value=entries):
                with self.assertRaises(f.Error):
                    self.manager().ensure_profile(current)
            self.assertEqual(current, before)

    def test_catalog_skips_individually_bad_entries(self):
        valid = profile()
        stale = profile()
        stale["monsterDefinitionId"] = 13
        stale["expiresAt"] = 1
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "catalog.json"
            path.write_text(json.dumps(dict(version=1, hunts=[None, {}, stale, valid])))
            with patch.object(profiles, "maps_match"):
                self.assertEqual(profiles.validated_catalog(path), [valid])

    def test_launcher_check_reads_the_single_catalog(self):
        with patch.object(farm.sys, "argv", ["farm.py", "check"]), patch.object(
            farm, "maps_match"
        ), patch.object(farm, "load_profile", return_value=profile()) as load:
            self.assertEqual(farm.main(), 0)
        load.assert_called_once_with(farm.HUNTS,None,None)


class KnownRefusalTests(unittest.TestCase):
    def farmer(self):
        farmer = f.Farmer(Host(), profile(), 100)
        farmer.host.cancelled.wait = lambda seconds: None
        return farmer

    def refusal(self, reason):
        return ActionError("fight", dict(status="rejected", reasonCode=reason))

    def test_missing_exp_waits_for_observation_instead_of_repeated_fights(self):
        farmer = self.farmer()
        self.assertTrue(
            farmer.reconciliation.action_failed(
                self.refusal("experience-unavailable"), dict(Id=8)
            )
        )
        with patch.object(f.route, "emit"):
            self.assertFalse(farmer.reconciliation.settle(farmer.host.s))
            farmer.host.s["experience"] = dict(Total=0)
            self.assertTrue(farmer.reconciliation.settle(farmer.host.s))
        self.assertFalse(any(c["op"] == "fight" for c in farmer.host.sent))

    def test_inventory_refusal_requests_fresh_session_without_replay(self):
        farmer = self.farmer()
        with self.assertRaises(SessionRefreshNeeded):
            farmer.reconciliation.action_failed(self.refusal("inventory-unverified"))
        self.assertEqual(farmer.host.sent, [])

    def test_stale_health_limits_reobserve_but_unknown_refusal_stays_explicit(self):
        farmer = self.farmer()
        with patch.object(f.route, "emit"):
            self.assertTrue(
                farmer.reconciliation.action_failed(
                    self.refusal("health-policy-invalid")
                )
            )
        self.assertFalse(farmer.reconciliation.action_failed(self.refusal("unknown")))

"""Session termination and ownership are independent of the results viewer."""

from pathlib import Path
from types import SimpleNamespace
import unittest
import tempfile
from unittest.mock import patch

from playthrough.automation.farming import session
from playthrough.automation.farming.outcomes import StopReason, HealthBudgetExceeded
from playthrough.automation.tests.test_farm import profile


class Tests(unittest.TestCase):
    def test_initial_observation_timeout_reconnects_after_safe_release(self):
        for operation, retry in [('observe', True), ('equip', False)]:
            with self.subTest(operation=operation):
                runner = self.runner()
                runner.deadline = 1000
                runner.host = SimpleNamespace(pending_operation=operation,
                    terminal_event=dict(status='stopped'), server_notice_seen=False)
                with patch.object(runner, 'await_ready', return_value=15), \
                     patch.object(runner, 'prepare_farmer', side_effect=(session.route.SessionRefreshRequired('Read deadline') if operation == 'observe' else session.route.ResponseTimeout('Write deadline'))), \
                     patch.object(runner, 'shutdown_host') as shutdown:
                    delay = runner.run_attempt()
                shutdown.assert_called_once()
                self.assertEqual(delay is not None, retry)

    def runner(self):
        self.now = 0
        directory=tempfile.TemporaryDirectory();self.addCleanup(directory.cleanup)
        options = SimpleNamespace(
            status_path=Path(directory.name)/'status.json',
            minutes=1,
            login_file=Path("/synthetic"),
            assets=Path("/synthetic"),
            port=8765,
            watch_close=False,
        )
        return session.SessionRunner(options, profile(), clock=lambda: self.now)

    def report(self, runner):
        writes = []
        with patch.object(
            session.reporting, "save", side_effect=lambda path, value: writes.append(value)
        ), patch.object(session.route, "emit"):
            runner.finish_report()
        return runner.report, writes

    def test_accumulated_counts_preserve_prior_sessions_without_mutating_inputs(self):
        base=dict(kills=3,killsWithoutExp=1,pickups=1,activitySeconds={'fighting':4,'waiting':2})
        current=dict(kills=2,killsWithoutExp=2,activitySeconds={'fighting':5,'healing':3})
        overlord = dict(definitionId=695, name="Bird Overlord", kills=2)
        warchief = dict(definitionId=694, name="Bird Warchief", kills=1)
        base["killsByEnemy"] = [overlord, warchief]
        current["killsByEnemy"] = [dict(warchief, kills=2)]
        result=session.reporting.accumulated(base,current)
        self.assertEqual(result["killsByEnemy"], [overlord, dict(warchief, kills=3)])
        self.assertEqual(warchief["kills"], 1)
        self.assertEqual((result['kills'],result['pickups'],result['killsWithoutExp']), (5,1,3))
        self.assertEqual({k:result['activitySeconds'][k] for k in ('fighting','waiting','healing')},
                         {'fighting':9,'waiting':2,'healing':3})
        self.assertEqual(base['kills'],3)
        self.assertEqual(base['activitySeconds']['fighting'],4)
        self.assertNotIn('healing',base['activitySeconds'])

    def test_dash_timeout_refreshes_and_retains_walking_fallback(self):
        runner=self.runner();runner.deadline=1000
        runner.host=SimpleNamespace(pending_operation=None,terminal_event=None,server_notice_seen=False)
        def failed():raise session.route.MovementRefreshRequired('Dash unconfirmed')
        farmer=SimpleNamespace(run=failed,summary=lambda:{},last_action=None)
        with patch.object(runner,'await_ready',return_value=50),patch.object(runner,'prepare_farmer',return_value=farmer),patch.object(runner,'shutdown_host') as shutdown:
            delay=runner.run_attempt()
        self.assertIsNotNone(delay);self.assertTrue(runner.disable_dash)
        shutdown.assert_called_once()

    def test_engine_movement_timeout_also_retains_walking_fallback(self):
        runner=self.runner()
        runner.deadline=1000
        runner.host=SimpleNamespace(pending_operation='walk',terminal_event=dict(
            status='failed',sessionRetryable=True,cause='movement-confirmation-timeout'))
        def failed():raise session.route.RouteError('Session ended before action receipt.')
        snapshot=dict(map=50,player=dict(Hp=100))
        farmer=SimpleNamespace(run=failed,summary=lambda:{},last_action=None,last_snapshot=snapshot)
        with patch.object(runner,'await_ready',return_value=50),patch.object(runner,'prepare_farmer',return_value=farmer),patch.object(runner,'shutdown_host'):
            self.assertIsNotNone(runner.run_attempt())
        self.assertTrue(runner.disable_dash)
        self.assertIs(runner.disconnected_snapshot,snapshot)

    def test_boxed_combat_refresh_retains_snapshot_without_disabling_dash(self):
        runner = self.runner()
        runner.deadline = 1000
        runner.host = SimpleNamespace(pending_operation="observe", terminal_event=dict(
            status="failed", sessionRetryable=True, cause="combat-confirmation-timeout"))
        def failed():
            raise session.route.RouteError("Session ended before action receipt.")
        snapshot = dict(map=1178, player=dict(Hp=530))
        farmer = SimpleNamespace(run=failed, summary=lambda: {}, last_action=None, last_snapshot=snapshot)
        with patch.object(runner, "await_ready", return_value=50), patch.object(runner, "prepare_farmer", return_value=farmer), patch.object(runner, "shutdown_host") as shutdown:
            self.assertIsNotNone(runner.run_attempt())
        shutdown.assert_called_once()
        self.assertFalse(runner.disable_dash)
        self.assertEqual(runner.disconnect_cause, "combat-confirmation-timeout")
        self.assertIs(runner.disconnected_snapshot, snapshot)

    def test_health_budget_stop_never_reconnects_even_with_a_retryable_terminal(self):
        runner = self.runner()
        runner.host = SimpleNamespace(
            pending_operation="fight",
            terminal_event=dict(status="failed", sessionRetryable=True),
        )
        def stop_for_budget():
            raise HealthBudgetExceeded("No validated alternative fits the unchanged reserve.")
        farmer = SimpleNamespace(run=stop_for_budget, summary=lambda: {}, last_action=None)
        with patch.object(runner, "await_ready", return_value=50), patch.object(
            runner, "prepare_farmer", return_value=farmer
        ), patch.object(runner, "shutdown_host"):
            self.assertIsNone(runner.run_attempt())
        self.assertIn("unchanged reserve", runner.report["reason"])
        self.assertEqual(runner.report["reconnects"], 0)

    def test_ticket_funds_stop_never_reconnects_even_with_retryable_terminal(self):
        runner = self.runner()
        runner.host = SimpleNamespace(pending_operation="buy",terminal_event=dict(status="failed",sessionRetryable=True))
        def stop_for_ticket():raise session.route.InsufficientTravelFunds("Need120Eons, have119.")
        farmer=SimpleNamespace(run=stop_for_ticket,summary=lambda:{},last_action=None)
        with patch.object(runner,"await_ready",return_value=19),patch.object(runner,"prepare_farmer",return_value=farmer),patch.object(runner,"shutdown_host"):
            self.assertIsNone(runner.run_attempt())
        self.assertIn("have119",runner.report["reason"])
        self.assertEqual(runner.report["reconnects"],0)

    def test_timer_requests_duration_completion_not_user_stop(self):
        runner = self.runner()
        callbacks = []

        class Timer:
            daemon = False

            def __init__(self, interval, callback):
                callbacks.append(callback)

            def start(self):
                pass

        with patch.object(session.threading, "Timer", Timer), patch.object(
            session.signal, "signal"
        ):
            runner.install_stop_handlers()
        callbacks[0]()
        self.assertEqual(runner.stop_reason, StopReason.DURATION)

    def test_duration_is_not_reported_as_a_user_stop_or_failed_trial(self):
        runner = self.runner()
        runner.manager.trial(runner.profile)["kills"] = 3
        runner.request_stop(StopReason.DURATION)
        self.now = 60
        report, writes = self.report(runner)
        self.assertEqual(report["status"], "duration-complete")
        self.assertEqual(report["stopReason"], "duration")
        self.assertNotIn("reason", report)
        self.assertEqual(writes[0]["trials"][0]["status"], "completed")

    def test_verification_stop_keeps_counts_and_marks_trial_incomplete(self):
        runner = self.runner()
        runner.stop_reason = StopReason.VERIFICATION
        runner.report.update(kills=356, reason="The game requested verification.")
        report, writes = self.report(runner)
        self.assertEqual((report["status"], report["stopReason"], report["kills"]),
                         ("blocked", "verification-required", 356))
        self.assertTrue(all(t["status"] == "incomplete" for t in writes[0]["trials"]))

    def test_manual_stop_has_its_own_reason(self):
        runner = self.runner()
        runner.request_stop(StopReason.USER)
        report, _ = self.report(runner)
        self.assertEqual(report["status"], "stopped")
        self.assertEqual(report["stopReason"], "user")
        self.assertNotIn("reason", report)

    def test_first_stop_request_wins(self):
        runner = self.runner()
        runner.request_stop(StopReason.USER)
        runner.request_stop(StopReason.DURATION)
        self.assertEqual(runner.stop_reason, StopReason.USER)

    def test_real_failure_is_not_hidden_if_shutdown_crosses_the_deadline(self):
        runner = self.runner()
        runner.report["reason"] = "Unknown inventory result"
        self.now = 61
        report, writes = self.report(runner)
        self.assertEqual(report["status"], "blocked")
        self.assertEqual(report["stopReason"], "failure")
        self.assertTrue(all(t["status"] == "incomplete" for t in writes[0]["trials"]))

    def test_game_lock_is_released_before_result_presentation(self):
        runner = self.runner()
        events = []
        runner.install_stop_handlers = lambda: None
        runner.run_game_sessions = lambda: runner.request_stop(StopReason.DURATION)

        def finish():
            events.append("report")
            runner.report["status"] = "duration-complete"

        runner.finish_report = finish
        runner.release_session_lock = lambda: events.append("unlock")
        runner.show_results = lambda: events.append("viewer")
        self.assertEqual(runner.run(), 0)
        self.assertEqual(events, ["report", "unlock", "viewer"])

    def test_report_failure_still_releases_the_lock(self):
        runner = self.runner()
        released = []
        runner.install_stop_handlers = lambda: None
        runner.run_game_sessions = lambda: None
        runner.release_session_lock = lambda: released.append(True)
        runner.finish_report = lambda: (_ for _ in ()).throw(
            OSError("Synthetic disk failure")
        )
        with self.assertRaises(OSError):
            runner.run()
        self.assertEqual(released, [True])

    def test_closing_finished_viewer_does_not_reclassify_the_run(self):
        runner = self.runner()
        runner.stop_reason = StopReason.DURATION
        runner.finished = True
        runner.request_stop(StopReason.USER)
        self.assertEqual(runner.stop_reason, StopReason.DURATION)
        self.assertTrue(runner.presentation_done.is_set())


if __name__ == "__main__":
    unittest.main()

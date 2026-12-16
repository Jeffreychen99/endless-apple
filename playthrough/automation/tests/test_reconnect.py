from pathlib import Path
import unittest

from playthrough.automation.farming import farm as f
from playthrough.automation.farming import session as session_module


class RetryTests(unittest.TestCase):
    def event(self, error="NetworkDown"):
        return {"status": "failed", "networkRetryable": True, "networkError": error}

    def test_backoff_is_bounded_across_entire_run(self):
        self.assertEqual(
            [f.retry_delay(self.event(), "observe", i, 600) for i in range(4)],
            [5, 15, 30, None],
        )

    def test_server_closures_resets_and_unknown_errors_never_retry(self):
        for error in (
            "ConnectionReset",
            "ConnectionAborted",
            "TimedOut",
            "ConnectionRefused",
            "Unknown",
            None,
        ):
            self.assertIsNone(f.retry_delay(self.event(error), "observe", 0, 600))
        for status in (
            "login-closed",
            "login-unconfirmed",
            "play-ended",
            "stopped",
            "host-exited",
            "captcha",
        ):
            e = self.event()
            e["status"] = status
            self.assertIsNone(f.retry_delay(e, "observe", 0, 600))

    def test_only_explicit_positive_classification(self):
        for event in (
            None,
            {},
            {"status": "failed"},
            {
                "status": "failed",
                "networkError": "NetworkDown",
                "networkRetryable": False,
            },
        ):
            self.assertIsNone(f.retry_delay(event, "observe", 0, 600))

    def test_established_world_failure_recovers_but_not_mutations_or_stop(self):
        event = {
            "status": "failed",
            "sessionRetryable": True,
            "failure": "InvalidDataException",
        }
        for op in (None, "observe", "walk", "fight", "sit", "stand"):
            self.assertEqual(f.retry_delay(event, op, 0, 600), 5)
        for op in ("pickup", "travel", "craft", "unknown"):
            self.assertIsNone(f.retry_delay(event, op, 0, 600))
        self.assertIsNone(f.retry_delay(event, "fight", 0, 600, True))
        self.assertIsNone(f.retry_delay(event, "fight", 3, 600))
        self.assertIsNone(
            f.retry_delay(dict(event, sessionRetryable=False), "fight", 0, 600)
        )
        self.assertIsNone(f.retry_delay(dict(event, status="stopped"), "fight", 0, 600))

    def test_stop_overrides_network_error(self):
        self.assertIsNone(f.retry_delay(self.event(), "observe", 0, 600, True))

    def test_insufficient_remaining_time_never_extends_duration(self):
        self.assertIsNone(f.retry_delay(self.event(), "observe", 0, 65))

    def test_uncertain_item_or_travel_mutations_block_retry(self):
        for op in (
            "pickup",
            "travel",
            "craft",
            "locker-deposit",
            "equip",
            "gather",
            "unknown",
        ):
            self.assertIsNone(f.retry_delay(self.event(), op, 0, 600))

    def test_reachability_errors_eligible(self):
        for error in (
            "NetworkDown",
            "NetworkUnreachable",
            "HostUnreachable",
            "HostNotFound",
            "TryAgain",
        ):
            self.assertEqual(f.retry_delay(self.event(error), "observe", 0, 600), 5)


class SessionTests(unittest.TestCase):
    def test_client_failure_creates_fresh_host_and_preserves_counts(self):
        self.check_recovery(
            {
                "status": "failed",
                "sessionRetryable": True,
                "failure": "InvalidDataException",
            },
            during_fight=True,
        )

    def test_network_recovery_creates_fresh_host_and_preserves_counts(self):
        self.check_recovery(
            {
                "status": "failed",
                "networkRetryable": True,
                "networkError": "NetworkDown",
            }
        )

    def test_until_closed_has_no_timer_and_stops_without_relogin(self):
        self.check_recovery(None, unlimited=True)

    def test_classified_disconnect_between_actions_recovers_without_pending_command(self):
        self.check_recovery(dict(status="failed",sessionRetryable=True,failure="IOException"),
                            during_fight=True,between_actions=True)

    def check_recovery(self, failure, during_fight=False, unlimited=False, between_actions=False):
        from unittest.mock import patch
        from types import SimpleNamespace
        import queue
        import threading

        created = []
        reports = []
        delays = []
        handlers = {}
        real_event = threading.Event

        class StopEvent:
            def __init__(self):
                self.inner = real_event()

            def set(self):
                self.inner.set()

            def is_set(self):
                return self.inner.is_set()

            def wait(self, seconds):
                delays.append(seconds)
                return self.inner.is_set()

        class Timer:
            def __init__(self, *args):
                if unlimited:
                    raise AssertionError("Unlimited run must not create a timer")

            def start(self):
                pass

            def cancel(self):
                pass

        class Host:
            def __init__(self, argv, **kwargs):
                if unlimited:
                    assert argv[-2:] == ["--session-minutes", "0"]
                self.cancelled = real_event()
                self.events = queue.Queue()
                self.pending_operation = None
                self.reader = SimpleNamespace(join=lambda **kw: None)
                self.process = SimpleNamespace(poll=lambda: 1, wait=lambda **kw: 1)
                self.terminal_event = failure if not created else None
                self.events.put(
                    {"status": "ready", "mapId": 50}
                    if during_fight
                    else self.terminal_event or {"status": "ready", "mapId": 50}
                )
                created.append(self)

            def state(self, map_id):
                return {"map": 50}

            def send(self, c):
                pass

        class Farmer:
            def __init__(self, host, *args, **kwargs):
                self.host = host

            def run(self):
                if unlimited:
                    handlers[session_module.signal.SIGINT]()
                    raise session_module.route.RequestCancelled("Stopped by user.")
                if during_fight and len(created) == 1:
                    self.host.pending_operation = None if between_actions else "fight"
                    raise f.Error("Synthetic client disconnect during combat.")

            def summary(self):
                return {"kills": 2, "pickups": 3, "recoverySeconds": 4}

        args = SimpleNamespace(
            minutes=0 if unlimited else 30,
            login_file=Path("/synthetic"),
            assets=Path("/synthetic"),
            port=8765,
            watch_close=False,
        )
        with patch("playthrough.automation.common.status.CompactStatus"), patch.object(session_module.threading, "Event", StopEvent), patch.object(
            session_module.threading, "Timer", Timer
        ), patch.object(
            session_module.signal,
            "signal",
            side_effect=lambda sig, handler: handlers.update({sig: handler}),
        ), patch.object(
            session_module.HuntManager, "ensure_profile", return_value=False
        ), patch.object(
            session_module, "maps_match"
        ), patch.object(
            session_module, "Farmer", Farmer
        ), patch.object(
            f.route, "Host", Host
        ), patch.object(
            f.route, "emit"
        ), patch.object(
            session_module.reporting,
            "save",
            side_effect=lambda path, value: reports.append(dict(value)),
        ):
            self.assertEqual(
                f.run_sessions(
                    args,
                    {
                        "build": {"fixture": True},
                        "mapId": 50,
                        "monsterDefinitionId": 12,
                    },
                ),
                0,
            )
        if unlimited:
            self.assertEqual(len(created), 1)
            self.assertEqual(delays, [])
            self.assertEqual(reports[-1]["status"], "stopped")
            self.assertEqual(reports[-1]["reconnects"], 0)
            return
        self.assertEqual(len(created), 2)
        self.assertEqual(len(delays), 1)
        self.assertGreaterEqual(delays[0], 4)
        self.assertLessEqual(delays[0], 6)
        self.assertEqual(reports[-1]["reconnects"], 1)
        self.assertEqual(reports[-1]["kills"], 4 if during_fight else 2)
        self.assertEqual(reports[-1]["pickups"], 6 if during_fight else 3)
        self.assertTrue(created[0].cancelled.is_set())


if __name__ == "__main__":
    unittest.main()

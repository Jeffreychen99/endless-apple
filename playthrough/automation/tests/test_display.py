from pathlib import Path
import unittest
from unittest.mock import patch


from playthrough.automation.farming import watch_display as m


class StatsTests(unittest.TestCase):
    def setUp(self):
        with patch.object(m.threading.Thread, "start"):
            self.s = m.Status("Snake")

    def test_material_totals_combine_bag_stacks_and_preserve_unknown(self):
        material = dict(itemId=665, name="Airguard Feathers", collected=5)
        inventory = {"items": [{"id": 665, "Amount": 10}, {"id": 665, "Amount": 8}]}
        self.s.observe({"inventory": inventory}, {"collectedMaterials": [material]})
        self.assertEqual(self.s.snapshot()["materials"], [dict(material, inBag=18)])
        self.s.observe({}, {})
        self.assertEqual(self.s.snapshot()["materials"], [dict(material, inBag=None)])

    def test_last_loot_explanation_survives_a_later_activity_note(self):
        loot={'reasonCode':'goal-met','decisionNote':'The requested material total is already in the bag.','skips':[]}
        for phase in ('hunt','check','relocate'):
            self.s.observe({},dict(phase=phase,decisionNote='Continuing work.',lootDecision=loot))
            self.assertEqual(self.s.snapshot()['note'],'Continuing work. Last loot: '+loot['decisionNote'])
        self.s.observe({},dict(decisionNote=loot['decisionNote'],lootDecision=loot))
        self.assertEqual(self.s.snapshot()['note'],loot['decisionNote'])

    def test_unknown_exp_and_confirmed_change_across_relogin(self):
        self.assertIsNone(self.s.snapshot()["expGained"])
        self.s.observe({"experience": {"Total": 1000}}, {"kills": 0})
        self.s.observe({"experience": {"Total": 1100}}, {"kills": 2})
        self.s.event({"status": "reconnecting", "attempt": 1, "delaySeconds": 5})
        self.s.event({"status": "ready", "Name": "Aeven Falls", "mapId": 77})
        self.s.observe({"experience": {"Total": 1150}}, {"kills": 3})
        d = self.s.snapshot()
        self.assertEqual(
            (d["kills"], d["expGained"], d["reconnects"], d["mapName"]),
            (3, 150, 1, "Aeven Falls"),
        )

    def test_local_periodic_counts_cannot_reset_session_totals(self):
        self.s.observe({}, {"kills": 12, "pickups": 5})
        self.s.event({"status": "farming", "kills": 2, "pickups": 1})
        self.assertEqual(self.s.snapshot()["kills"], 12)

    def test_final_time_freezes_and_stop_reason_is_readable(self):
        self.s.event(
            dict(
                status="blocked",
                finishedAt=1,
                seconds=92,
                kills=8,
                pickups=3,
                recoverySeconds=4,
                reconnects=0,
                reason="walk was not confirmed; no replay (blocked): No supported route.",
            )
        )
        with patch.object(m.time, "monotonic", return_value=99999999):
            d = self.s.snapshot()
        self.assertTrue(d["finished"])
        self.assertEqual(d["seconds"], 92)
        self.assertIn("No reachable route", d["note"])

    def test_terminal_finish_prints_reason_once_before_window_closes(self):
        import io
        from contextlib import redirect_stdout

        self.s.event(
            dict(
                status="blocked",
                finishedAt=1,
                seconds=176,
                kills=14,
                pickups=5,
                recoverySeconds=0,
                reconnects=0,
                reason="No supported route",
                failureContext={"action": {"phase": "loot", "x": 5, "y": 6}},
            )
        )
        output = io.StringIO()
        with patch.object(self.s.worker, "join"), redirect_stdout(output):
            self.s.finish_terminal()
            self.s.close()
        text = output.getvalue()
        self.assertEqual(text.count("Stopped — needs attention"), 1)
        self.assertIn("Phase: loot.", text)
        self.assertIn("Destination: (5, 6).", text)
        self.assertIn("00:02:56", text)

    def test_waiting_status_survives_fresh_observations(self):
        self.s.observe({}, {"phase": "check", "waitingSeconds": 12})
        self.assertEqual(self.s.snapshot()["status"], "Checking state and health")
        self.assertEqual(self.s.snapshot()["waitingSeconds"], 12)
        self.s.observe({}, {"phase": "hunt"})
        self.assertEqual(self.s.snapshot()["status"], "Hunting")

    def test_next_level_progress_and_eta(self):
        self.s.started = 0
        self.s.observe({"experience": {"Total": 1000}}, {})
        state = {
            "experience": {"Total": 1100},
            "levelProgress": {
                "Level": 2,
                "Total": 1100,
                "LevelStart": 1000,
                "NextLevel": 2000,
            },
        }
        self.s.observe(state, {})
        with patch.object(m.time, "monotonic", return_value=120):
            d = self.s.snapshot()
        self.assertEqual(
            (d["level"], d["levelPercent"], d["expRemaining"], d["levelEtaSeconds"]),
            (2, 10, 900, 1080),
        )
        with patch.object(m.time, "monotonic", return_value=59):
            self.assertIsNone(self.s.snapshot()["levelEtaSeconds"])
        self.s.finished = True
        self.assertIsNone(self.s.snapshot()["levelEtaSeconds"])

    def test_level_up_loss_and_missing_progress(self):
        self.s.started = 0
        self.s.observe({"experience": {"Total": 1900}}, {})
        self.s.observe(
            {
                "experience": {"Total": 2100},
                "levelProgress": {
                    "Level": 3,
                    "Total": 2100,
                    "LevelStart": 2000,
                    "NextLevel": 4000,
                },
            },
            {},
        )
        self.assertEqual(
            (self.s.snapshot()["level"], self.s.snapshot()["expRemaining"]), (3, 1900)
        )
        self.s.observe(
            {
                "experience": {"Total": 1800},
                "levelProgress": {
                    "Level": 2,
                    "Total": 1800,
                    "LevelStart": 1000,
                    "NextLevel": 2000,
                },
            },
            {},
        )
        with patch.object(m.time, "monotonic", return_value=120):
            self.assertIsNone(self.s.snapshot()["levelEtaSeconds"])
        self.s.observe({"experience": {"Total": 1800}}, {})
        self.assertIsNone(self.s.snapshot()["expRemaining"])

    def test_negative_exp_change_is_not_hidden(self):
        self.s.observe({"experience": {"Total": 1000}}, {})
        self.s.observe({"experience": {"Total": 900}}, {})
        self.assertEqual(self.s.snapshot()["expGained"], -100)


if __name__ == "__main__":
    unittest.main()


class HeadlessTelemetryTests(unittest.TestCase):
    def test_farm_publishes_items_without_opening_a_window(self):
        import json
        import tempfile
        from unittest.mock import Mock
        from urllib.error import HTTPError
        from urllib.request import Request, urlopen
        from playthrough.automation.common.dashboard import Display
        from playthrough.automation.farming.session import SessionRunner

        with tempfile.TemporaryDirectory() as directory:
            runner = SessionRunner.__new__(SessionRunner)
            runner.options = Mock(watch_close=False)
            runner.display = runner.telemetry_display = None
            runner.auction = Mock()
            runner.spectator_port = 54812
            with patch.object(m.threading.Thread, "start"):
                runner.dashboard = m.Status("Test hunt")
            item = dict(itemId=665, name="Airguard Feathers", collected=5)
            runner.dashboard.observe({"inventory": {"items": [{"id": 665, "Amount": 18}]}},
                                     {"collectedMaterials": [item], "pickups": 5})
            with patch("playthrough.automation.common.dashboard.Display",
                       side_effect=lambda *a, **kw: Display(*a, registry_dir=directory, **kw)) as create:
                with patch("playthrough.automation.farming.session.webbrowser.open") as browser:
                    runner.open_spectator()
                    transport = runner.telemetry_display
            try:
                browser.assert_not_called()
                runner.spectator_port = 54813
                with patch("playthrough.automation.common.dashboard.Display") as create:
                    runner.open_spectator()
                    create.assert_not_called()
                with urlopen(transport.url + "/stats", timeout=2) as response:
                    state = json.load(response)
                self.assertEqual(state["spectatorPort"], 54813)
                self.assertEqual(state["materials"], [dict(item, inBag=18)])
                self.assertTrue(transport.registry.is_file())
                for request in (transport.url, Request(transport.url + "/close", method="POST")):
                    with self.assertRaises(HTTPError) as error:
                        urlopen(request, timeout=2)
                    with error.exception as response:
                        self.assertEqual(response.code, 404)
            finally:
                transport.shutdown()
            self.assertFalse(transport.registry.exists())


class ViewerConnectionTests(unittest.TestCase):
    def setUp(self):
        self.now = 0
        self.events = []
        self.display = object.__new__(m.Display)
        self.display.clock = lambda: self.now
        self.display.last = 0
        self.display.closed = None
        self.display.warning_sent = False
        self.display.notify = self.events.append

    def test_missing_heartbeat_warns_once_but_does_not_stop_after_two_minutes(self):
        self.now = 121
        self.assertFalse(self.display.should_stop())
        self.now = 300
        self.assertFalse(self.display.should_stop())
        self.assertEqual(self.events, [dict(status="viewer-connection", missing=True)])

    def test_unresponsive_viewer_never_stops_the_farmer(self):
        self.now = 599
        self.assertFalse(self.display.should_stop())
        for self.now in (600, 3600, 86400):
            self.assertFalse(self.display.should_stop())

    def test_explicit_close_still_stops_after_three_seconds(self):
        self.display.closed = 10
        self.now = 12
        self.assertFalse(self.display.should_stop())
        self.now = 13
        self.assertTrue(self.display.should_stop())

    def test_heartbeat_return_clears_warning_and_resets_grace(self):
        self.now = 500
        self.assertFalse(self.display.should_stop())
        self.display.last = 500
        self.assertFalse(self.display.should_stop())
        self.assertEqual(
            self.events[-1], dict(status="viewer-connection", missing=False)
        )
        self.now = 1099
        self.assertFalse(self.display.should_stop())

    def test_viewer_warning_preserves_gameplay_note_and_restores_it(self):
        with patch.object(m.threading.Thread, "start"):
            status = m.Status("Fixture")
        status.data["note"] = "Target deferred"
        status.event(dict(status="viewer-connection", missing=True))
        self.assertIn("farming continues", status.snapshot()["note"])
        self.assertIn("Target deferred", status.snapshot()["note"])
        status.event(dict(status="viewer-connection", missing=False))
        self.assertEqual(status.snapshot()["note"], "Target deferred")

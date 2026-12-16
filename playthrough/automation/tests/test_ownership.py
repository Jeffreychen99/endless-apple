"""A new farmer takes over without leaving an old reconnect supervisor alive."""

import fcntl
import json
import os
from pathlib import Path
import signal
import tempfile
import unittest
from unittest.mock import patch

from playthrough.automation.tests.test_farm import f
from playthrough.automation.common import session_control as owner


class OwnershipTests(unittest.TestCase):
    def farmer(self, pid=101):
        return owner.Process(pid, 1, f"python3 {owner.ROOT}/playthrough/automation/farming/farm.py run --minutes 0")

    def host(self, pid=102, parent=101):
        return owner.Process(pid, parent, f"dotnet {owner.ROOT}/tools/playtest/host/bin/Debug/net8.0/Endless.Probe.dll --play --official")

    def test_identifies_only_repository_playtest_and_farming_runs(self):
        self.assertTrue(owner.is_farmer(self.farmer()))
        self.assertTrue(owner.is_host(self.host()))
        release = owner.Process(103, 1, f"dotnet {owner.ROOT}/tools/playtest/host/bin/Release/net8.0/Endless.Probe.dll --play")
        legacy = owner.Process(104, 1, f"dotnet {owner.ROOT}/tools/Endless.Probe/bin/Debug/net8.0/Endless.Probe.dll --play")
        self.assertTrue(owner.is_host(release))
        self.assertTrue(owner.is_host(legacy))
        for command in (
            "python3 unrelated.py run",
            f"python3 {owner.ROOT}/playthrough/automation/farming/farm.py check",
            f"python3 {owner.ROOT}/playthrough/automation/farming/launch.py",
            "dotnet /other/project/Endless.Probe.dll --play",
            f"dotnet {owner.ROOT}/tools/playtest/host/bin/Debug/net8.0/Endless.Probe.dll --render-map 15",
        ):
            process = owner.Process(101, 1, command)
            self.assertFalse(owner.is_host(process), command)
            self.assertFalse(owner.is_farmer(process), command)
        wrapped = owner.Process(101, 1, owner.shlex.join(["python3", "-c", "import runpy; runpy.run_path('playthrough/automation/farming/farm.py',run_name='__main__')"]))
        self.assertTrue(owner.is_farmer(wrapped))


    def test_does_not_signal_own_runner(self):
        process = self.farmer(os.getpid())
        self.assertEqual(owner.previous_sessions({process.pid: process}), {})

    def test_no_existing_session_does_not_sleep_or_signal(self):
        with patch.object(owner, "processes", return_value={}), patch.object(owner, "signal_existing") as send:
            owner.stop_previous_sessions(sleep=lambda _: self.fail("unexpected wait"))
        send.assert_not_called()

    def test_supervisor_stops_before_child_to_prevent_reconnect(self):
        farmer, host = self.farmer(), self.host()
        live = {farmer.pid: farmer, host.pid: host}
        sent = []

        def stop(process, signum):
            sent.append((process.pid, signum))
            live.clear()  # Graceful supervisor shutdown releases its child too.

        with patch.object(owner, "processes", side_effect=lambda: dict(live)), patch.object(owner, "signal_existing", side_effect=stop):
            owner.stop_previous_sessions(sleep=lambda _: None)
        self.assertEqual(sent, [(farmer.pid, signal.SIGINT)])

    def test_standalone_host_is_interrupted_and_waited_for(self):
        host = self.host(parent=1)
        live = {host.pid: host}
        sent = []
        now = [0]

        def send(process, signum):
            sent.append(signum)
            if signum == signal.SIGINT:
                live.clear()

        with patch.object(owner, "processes", side_effect=lambda: dict(live)), patch.object(owner, "signal_existing", side_effect=send):
            owner.stop_previous_sessions(clock=lambda: now[0], sleep=lambda _: now.__setitem__(0, now[0]+1))
        self.assertEqual(sent, [signal.SIGINT])
        self.assertLess(now[0],65)

    def test_never_signals_reused_pid(self):
        old = self.host()
        replacement = owner.Process(old.pid, 1, "unrelated-program")
        with patch.object(owner, "processes", return_value={old.pid: replacement}), patch.object(owner.os, "kill") as kill:
            owner.signal_existing(old, signal.SIGTERM)
        kill.assert_not_called()

    def test_takeover_holds_runner_lock_but_releases_launch_lock(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory)/"runner.lock"
            with patch.object(owner, "stop_previous_sessions") as stop, owner.replacement_session(path):
                stop.assert_called_once()
                with path.open("a") as competing:
                    with self.assertRaises(BlockingIOError):
                        fcntl.flock(competing, fcntl.LOCK_EX | fcntl.LOCK_NB)
                with path.with_name("launch.lock").open("a") as launch:
                    fcntl.flock(launch, fcntl.LOCK_EX | fcntl.LOCK_NB)
            with path.open("a") as competing:
                fcntl.flock(competing, fcntl.LOCK_EX | fcntl.LOCK_NB)

    def test_unreleased_session_lock_prevents_replacement_login(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory)/"runner.lock"
            with path.open("a") as existing:
                fcntl.flock(existing, fcntl.LOCK_EX)
                with patch.object(owner, "stop_previous_sessions"), self.assertRaises(f.Error):
                    with owner.replacement_session(path):
                        self.fail("must not start a session while another owner holds the lock")

    def test_mining_supervisors_wait_for_safe_confirmation_without_signals(self):
        with tempfile.TemporaryDirectory() as directory,patch.object(owner,'ROOT',Path(directory)):
            collector=owner.Process(202,201,f"python3 {owner.ROOT}/playthrough/automation/gathering/collect_resources.py --minutes 0")
            host=self.host(pid=203,parent=202)
            live={p.pid:p for p in (collector,host)}
            runtime=owner.ROOT/'playthrough/state/farming-runtime';runtime.mkdir(parents=True)
            record=dict(pid=202,token='fixture-token',closed=False,safe=False)
            control=runtime/'mining-control.json';control.write_text(json.dumps(record))
            def release(_):
                self.assertEqual(json.loads((runtime/'mining-stop-request.json').read_text()),dict(pid=202,token='fixture-token'))
                record.update(closed=True,safe=True);control.write_text(json.dumps(record));live.clear()
            with patch.object(owner,'processes',side_effect=lambda:dict(live)),patch.object(owner,'signal_existing') as signal_existing:
                owner.stop_previous_sessions(sleep=release)
            signal_existing.assert_not_called()

    def test_legacy_miner_is_not_killed_without_a_safe_shutdown_channel(self):
        with tempfile.TemporaryDirectory() as directory,patch.object(owner,'ROOT',Path(directory)):
            collector=owner.Process(202,1,f"python3 {owner.ROOT}/playthrough/automation/gathering/collect_resources.py")
            with patch.object(owner,'processes',return_value={202:collector}),patch.object(owner,'signal_existing') as send:
                with self.assertRaisesRegex(f.Error,'left running'):owner.stop_previous_sessions()
            send.assert_not_called()

    def test_stalled_safe_shutdown_never_escalates_to_killing_the_miner(self):
        with tempfile.TemporaryDirectory() as directory,patch.object(owner,'ROOT',Path(directory)):
            collector=owner.Process(202,1,f"python3 {owner.ROOT}/playthrough/automation/gathering/collect_resources.py")
            runtime=owner.ROOT/'playthrough/state/farming-runtime';runtime.mkdir(parents=True)
            (runtime/'mining-control.json').write_text(json.dumps(dict(pid=202,token='fixture')))
            now=[0]
            def sleep(_):now[0]+=30
            with patch.object(owner,'processes',return_value={202:collector}),patch.object(owner,'signal_existing') as send:
                with self.assertRaisesRegex(f.Error,'left in control'):
                    owner.stop_previous_sessions(clock=lambda:now[0],sleep=sleep)
            send.assert_not_called()

    def test_exit_without_safe_proof_refuses_a_replacement(self):
        with tempfile.TemporaryDirectory() as directory,patch.object(owner,'ROOT',Path(directory)):
            collector=owner.Process(202,1,f"python3 {owner.ROOT}/playthrough/automation/gathering/collect_resources.py")
            runtime=owner.ROOT/'playthrough/state/farming-runtime';runtime.mkdir(parents=True)
            (runtime/'mining-control.json').write_text(json.dumps(dict(pid=202,token='fixture',closed=True,safe=False)))
            with patch.object(owner,'processes',side_effect=[{202:collector},{}]),patch.object(owner,'signal_existing') as send:
                with self.assertRaisesRegex(f.Error,'without confirmed safety'):owner.stop_previous_sessions()
            send.assert_not_called()

    def test_unrelated_miner_and_current_launcher_are_excluded(self):
        unrelated=owner.Process(201,1,'python3 /other/checkout/playthrough/automation/gathering/collect_resources.py')
        current=owner.Process(os.getpid(),1,f"python3 {owner.ROOT}/playthrough/automation/gathering/launch_mining.py")
        self.assertFalse(owner.is_miner(unrelated))
        self.assertEqual(owner.previous_sessions({current.pid:current,unrelated.pid:unrelated}),{})

    def test_empty_shutdown_explicitly_reports_no_existing_runs(self):
        import contextlib
        import io
        output=io.StringIO()
        with patch.object(owner,'processes',return_value={}),contextlib.redirect_stdout(output):
            owner.stop_previous_sessions()
        self.assertIn('No existing playtests or automation were running.',output.getvalue())

    def test_shutdown_reports_host_and_supervisor_counts_after_exit(self):
        import contextlib
        import io
        farmer,host=self.farmer(),self.host();live={p.pid:p for p in (farmer,host)}
        output=io.StringIO()
        def stop(*_):live.clear()
        with patch.object(owner,'processes',side_effect=lambda:dict(live)),patch.object(owner,'signal_existing',side_effect=stop),contextlib.redirect_stdout(output):
            owner.stop_previous_sessions(sleep=lambda _:None)
        self.assertIn('Stopped existing runs: 1 playtest(s), 1 automation process(es).',output.getvalue())

    def test_failed_miner_shutdown_never_reports_stopped(self):
        import contextlib
        import io
        miner=owner.Process(202,1,f'python3 {owner.ROOT}/playthrough/automation/gathering/collect_resources.py')
        output=io.StringIO()
        with patch.object(owner,'processes',return_value={202:miner}),patch.object(owner,'stop_miner_cooperatively',side_effect=owner.Error('Pending safety')),contextlib.redirect_stdout(output),self.assertRaises(owner.Error):
            owner.stop_previous_sessions()
        self.assertNotIn('Stopped existing runs:',output.getvalue())

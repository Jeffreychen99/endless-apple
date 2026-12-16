"""Child-process ownership and host command construction shared by local jobs."""
from pathlib import Path
import signal
import subprocess


def host_arguments(root, login_file, assets, port, minutes):
    root = Path(root)
    return [str(root / 'client/scripts/dotnet-local.sh'),
            str(root / 'tools/playtest/host/bin/Debug/net8.0/Endless.Probe.dll'),
            '--play', '--official', '--login-file', str(Path(login_file).resolve()),
            '--assets', str(Path(assets).resolve()), '--spectator', str(port),
            '--session-minutes', str(minutes)]


def wait_for_exit(process,*,interval=60,pending=None):
    """A reporting deadline never permits force-closing a live game session."""
    while True:
        try:return process.wait(timeout=interval)
        except subprocess.TimeoutExpired:
            if pending is not None:pending()


class ChildProcessRunner:
    def __init__(self, root):
        self.root = root
        self.child = None
        self.stopping = False
        self.handlers = {}

    def stop(self, *_):
        self.stopping = True
        if self.child is not None and self.child.poll() is None:
            self.child.send_signal(signal.SIGINT)

    def start(self, argv):
        if self.stopping:
            return None
        self.child = subprocess.Popen(argv, cwd=self.root, start_new_session=True)
        return self.child

    def run(self, argv):
        child = self.start(argv)
        return 130 if child is None else child.wait()

    def install_handlers(self):
        for sig in (signal.SIGHUP, signal.SIGTERM, signal.SIGINT):
            self.handlers[sig] = signal.signal(sig, self.stop)

    def close(self):
        if self.child is not None and self.child.poll() is None:
            self.stop()
            self.child.wait()
        for sig, handler in self.handlers.items():
            signal.signal(sig, handler)
        self.handlers.clear()

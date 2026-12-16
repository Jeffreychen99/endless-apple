#!/usr/bin/env python3
"""Serialize builds sharing an SDK output tree; runtime/test execution stays separate."""
import fcntl
import signal
import subprocess
import sys
from pathlib import Path


def main(argv):
    if len(argv) < 2:
        raise SystemExit("Expected a lock path and build command.")
    path = Path(argv[0])
    path.parent.mkdir(parents=True, exist_ok=True)
    with path.open("a") as lock:
        try:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError:
            print("Waiting for another build using this SDK to finish…", flush=True)
            fcntl.flock(lock, fcntl.LOCK_EX)
        # Do not inherit the lock into long-lived compiler/build servers.
        with subprocess.Popen(argv[1:], close_fds=True) as child:
            try:
                return child.wait()
            except KeyboardInterrupt:
                child.send_signal(signal.SIGINT)
                try:
                    child.wait(timeout=15)
                except subprocess.TimeoutExpired:
                    child.kill()
                    child.wait()
                return 130


if __name__ == "__main__":
    raise SystemExit(main(sys.argv[1:]))

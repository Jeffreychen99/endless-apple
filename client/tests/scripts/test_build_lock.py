import subprocess
import select
import time
import sys
import tempfile
import unittest
from pathlib import Path

HELPER = Path(__file__).resolve().parents[2] / "scripts/run-build-locked.py"


class BuildLockTests(unittest.TestCase):
    def test_concurrent_builds_cannot_write_together(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            args = [sys.executable, str(HELPER), str(root / "build.lock"), sys.executable, "-c"]
            first_code = ("from pathlib import Path; import sys,time\n"
                          "root=Path(sys.argv[1]); (root/'first').touch()\n"
                          "while not (root/'release').exists(): time.sleep(.005)\n")
            first = subprocess.Popen([*args, first_code, folder])
            second = None
            try:
                deadline = time.monotonic() + 30
                while not (root / "first").exists() and time.monotonic() < deadline:
                    time.sleep(.005)
                self.assertTrue((root / "first").exists(), "first process entered its build")
                second = subprocess.Popen([*args, "from pathlib import Path; import sys; Path(sys.argv[1]).touch()", str(root / "second")], stdout=subprocess.PIPE, text=True)
                self.assertTrue(select.select([second.stdout], [], [], 30)[0], "second process reached lock contention")
                self.assertIn("Waiting for another build", second.stdout.readline())
                self.assertFalse((root / "second").exists(), "second writer must remain blocked")
                (root / "release").touch()
                self.assertEqual(first.wait(timeout=30), 0)
                self.assertEqual(second.wait(timeout=30), 0)
                self.assertTrue((root / "second").exists())
            finally:
                (root / "release").touch()
                for child in (first, second):
                    if child is not None:
                        if child.poll() is None:
                            child.kill()
                            child.wait()
                        if child.stdout is not None:
                            child.stdout.close()

    def test_failed_build_releases_lock_and_keeps_exit_code(self):
        with tempfile.TemporaryDirectory() as folder:
            args = [sys.executable, str(HELPER), str(Path(folder) / "build.lock"), sys.executable, "-c"]
            self.assertEqual(subprocess.run([*args, "raise SystemExit(7)"], timeout=30).returncode, 7)
            self.assertEqual(subprocess.run([*args, "pass"], timeout=30).returncode, 0)


if __name__ == "__main__":
    unittest.main()

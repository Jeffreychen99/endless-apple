"""Stage cost reports retain the actual command outcome and complete logs."""
import importlib.util
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[3]

class StageTests(unittest.TestCase):
    def test_stage_timing_categories_failure_and_full_log(self):
        with tempfile.TemporaryDirectory() as directory:
            report = Path(directory) / "stages.json"
            script = ROOT / "client/scripts/validation-stage.py"
            for name, code in (("build", 0), ("simulator", 7)):
                result = subprocess.run([sys.executable, str(script), str(report), name, "compilation" if code == 0 else "startup", sys.executable, "-c", f"print('retained detail'); raise SystemExit({code})"], capture_output=True, text=True)
                self.assertEqual(result.returncode, code)
                rows = json.loads(report.read_text())
                row = rows[-1]
                self.assertEqual(row["passed"], code == 0)
                self.assertGreater(row["elapsedMilliseconds"], 0)
                self.assertEqual(Path(row["log"]).read_text(), "retained detail\n")
                self.assertEqual("retained detail" in result.stdout, code != 0)
            self.assertEqual([r["category"] for r in rows], ["compilation", "startup"])

if __name__ == "__main__":
    unittest.main()

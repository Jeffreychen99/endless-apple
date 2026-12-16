#!/usr/bin/env python3
"""Time one offline validation stage and retain complete output."""
import json
from pathlib import Path
import subprocess
import sys
import time


def main(args):
    report, name, category, *command = args
    report = Path(report)
    report.parent.mkdir(parents=True, exist_ok=True)
    log = report.parent / (report.stem + "-" + name + ".log")
    started = time.perf_counter()
    with log.open("w") as output:
        result = subprocess.run(command, stdout=output, stderr=subprocess.STDOUT)
    elapsed = (time.perf_counter() - started) * 1000
    rows = json.loads(report.read_text()) if report.exists() else []
    rows.append(dict(name=name, category=category, passed=result.returncode == 0,
                     elapsedMilliseconds=elapsed, log=str(log.resolve())))
    report.write_text(json.dumps(rows, indent=2))
    print(f"{'PASS' if result.returncode == 0 else 'FAIL'} {name} ({elapsed / 1000:.2f}s). Log: {log}", flush=True)
    if result.returncode:
        print("\n".join(log.read_text(errors="replace").splitlines()[-50:]), flush=True)
    return result.returncode


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))

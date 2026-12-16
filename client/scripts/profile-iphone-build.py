#!/usr/bin/env python3
"""Profile a normal incremental build without installing or changing signing assets."""
import argparse
import json
import os
from pathlib import Path
import re
import subprocess
import time

ROOT = Path(__file__).resolve().parents[2]


def summary_rows(output):
    section = None
    rows = []
    for line in output.splitlines():
        if line.strip() in ('Target Performance Summary:', 'Task Performance Summary:'):
            section = line.strip().split()[0].lower()
            continue
        match = re.match(r'^\s*(\d+) ms\s+(.+?)\s+(\d+) calls?\s*$', line)
        if section and match:
            rows.append(dict(kind=section, name=match[2], milliseconds=int(match[1]), calls=int(match[3])))
    return rows


def build_elapsed(output):
    match = re.search(r'Time Elapsed (\d+):(\d+):(\d+(?:\.\d+)?)', output)
    return round(int(match[1])*3600+int(match[2])*60+float(match[3]), 3) if match else None


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--runtime', choices=('iossimulator-arm64', 'ios-arm64'), default='iossimulator-arm64')
    parser.add_argument('--runs', type=int, choices=(1, 2), default=2)
    args = parser.parse_args()
    folder = ROOT / '.local/artifacts' / f'iphone-build-profile-{time.time_ns()}'
    folder.mkdir(parents=True)
    command = [str(ROOT / 'client/scripts/dotnet-apple.sh'), 'build', 'Endless.iOS.csproj', '-r', args.runtime,
               '-clp:PerformanceSummary;Summary']
    if args.runtime == 'ios-arm64':
        for variable, prop in [('ENDLESS_SIGNING_IDENTITY', 'CodesignKey'), ('ENDLESS_PROVISIONING_PROFILE', 'CodesignProvision')]:
            value = os.environ.get(variable)
            if not value:
                parser.error(f'{variable} must contain existing signing settings for a device build')
            command.append(f'-p:{prop}={value}')
    runs = []
    for index in range(args.runs):
        started = time.perf_counter()
        log = folder / f'build-{index + 1}.log'
        print(f'Profiling build {index + 1}/{args.runs}…', flush=True)
        with log.open('w') as stream:
            result = subprocess.run(command, stdout=stream, stderr=subprocess.STDOUT)
        elapsed = time.perf_counter() - started
        output = log.read_text(errors='replace')
        rows = summary_rows(output)
        runs.append(dict(run=index+1, runtime=args.runtime, seconds=round(elapsed, 3), passed=result.returncode == 0,
                         timings=rows, log=str(log), msbuildSeconds=build_elapsed(output),
                         waitedForBuildLock='Waiting for another build' in output))
        (folder / 'timings.json').write_text(json.dumps(runs, indent=2))
        print(f'Build {index+1}: {elapsed:.2f}s. Details: {log}', flush=True)
        for row in sorted((r for r in rows if r['kind']=='target'), key=lambda r:r['milliseconds'], reverse=True)[:8]:
            print(f"  {row['milliseconds']/1000:.3f}s {row['name']}")
        if result.returncode:
            print('\n'.join(log.read_text(errors='replace').splitlines()[-30:]))
            return result.returncode
    print(f'Report: {folder / "timings.json"}. Target timings overlap; do not sum them.', flush=True)
    return 0


if __name__ == '__main__':
    raise SystemExit(main())

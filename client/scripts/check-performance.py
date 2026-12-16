#!/usr/bin/env python3
"""Offline deterministic work/allocation budgets; elapsed times are intentionally not gated."""
import argparse
import json
import math
from pathlib import Path

def verify(report,budgets):
    if budgets.get('schema')!=1 or report.get('schema')!=1:raise ValueError('Unsupported performance schema')
    profile=budgets['profile'];rows=report['reports'];expected=budgets['scenarios']
    names=[row['scenario'] for row in rows]
    if len(set(names))!=len(names) or set(names)!=set(expected):raise ValueError('Missing, duplicate or unexpected scenarios')
    messages=[]
    def number(value):
        if isinstance(value,bool) or not isinstance(value,(int,float)) or not math.isfinite(value) or value<0:raise ValueError('Invalid performance measurement')
        return value
    for row in rows:
        name=row['scenario']
        if row['width']!=profile['width'] or row['height']!=profile['height'] or number(row['samples'])<profile['minimumSamples'] or number(row['warmup'])<profile['minimumWarmup']:
            raise ValueError('Incompatible workload: '+name)
        for key,limit in expected[name].items():
            value=number(row[key]);maximum=number(limit['maximum'])
            if value>maximum:raise ValueError(f'{name} {key}: {value} exceeds {maximum} bytes/frame (baseline {limit["baseline"]})')
            messages.append(f'{name} {key}: {value} <= {maximum}')
    for key,maximum in budgets['counters'].items():
        if number(report['counters'][key])>number(maximum):raise ValueError('Unnecessary work regressed: '+key)
    return messages

def main():
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('report',type=Path)
    parser.add_argument('--budgets',type=Path,default=Path(__file__).resolve().parents[1]/'tests/performance/budgets.json');args=parser.parse_args()
    try:
        for line in verify(json.loads(args.report.read_text()),json.loads(args.budgets.read_text())):print(line)
        print('PASS allocation and unchanged-render budgets; timings are informational')
    except (OSError,ValueError,KeyError,TypeError) as error:parser.exit(1,str(error)+'\n')
if __name__=='__main__':main()

#!/usr/bin/env python3
"""Read-only, bounded mining benchmark. Longer windows use --seconds."""
import argparse
import json
import time
import urllib.request
from pathlib import Path
from urllib.parse import urlsplit
import sys
if __package__ in (None,''):
    sys.path.insert(0,str(Path(__file__).resolve().parents[3]))
from playthrough.automation.gathering.mining_metrics import summarize_window, compare_windows


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--url',required=True)
    parser.add_argument('--seconds',type=float,default=300)
    parser.add_argument('--label',required=True)
    parser.add_argument('--baseline',type=Path)
    args=parser.parse_args()
    if urlsplit(args.url).hostname not in ('localhost','127.0.0.1') or args.seconds<=0:parser.error('Use a local dashboard and positive duration.')
    if Path(args.label).name!=args.label:parser.error('Label must be a filename.')
    root=Path(__file__).resolve().parents[3]
    output=root/'playthrough/runs'/args.label
    paths=[output.with_suffix(s) for s in ('.samples.jsonl','.events.json','.summary.json')]
    if any(p.exists() for p in paths):parser.error('Evidence already exists; choose a new label.')
    journal=root/'playthrough/runs/lotus-mining.jsonl'
    offset=journal.stat().st_size if journal.exists() else 0
    start=time.monotonic();samples=[];errors=0;last_report=-30
    with paths[0].open('x') as stream:
        while True:
            elapsed=time.monotonic()-start
            try:
                state=json.load(urllib.request.urlopen(args.url.rstrip('/')+'/stats',timeout=3))
                row={k:state.get(k) for k in ('seconds','status','activity','have','mined','hp','maxHp','node','note','finished','activitySeconds','reconnects')}
                if type(row['have']) is not int or not isinstance(row['activitySeconds'],dict):raise ValueError('Incomplete observation')
                row.update(time=time.time(),windowSeconds=round(elapsed,3));samples.append(row)
                stream.write(json.dumps(row)+'\n');stream.flush()
                if elapsed-last_report>=30:
                    print(json.dumps(row),flush=True);last_report=elapsed
            except Exception as error:
                errors+=1;stream.write(json.dumps(dict(windowSeconds=elapsed,observationError=type(error).__name__))+'\n');stream.flush()
            if elapsed>=args.seconds:break
            time.sleep(max(0,min(1,args.seconds-(time.monotonic()-start))))
    events=[]
    if journal.exists():
        with journal.open('rb') as source:
            source.seek(offset)
            for line in source:
                try:events.append(json.loads(line))
                except ValueError:pass
    paths[1].write_text(json.dumps(events))
    summary=summarize_window(samples,events)
    summary.update(observationErrors=errors,finished=bool(samples[-1].get('finished')),reconnects=samples[-1].get('reconnects'))
    if args.baseline:summary['comparison']=compare_windows(json.loads(args.baseline.read_text()),summary)
    paths[2].write_text(json.dumps(summary,indent=2));print(json.dumps(summary),flush=True)


if __name__=='__main__':main()

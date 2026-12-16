#!/usr/bin/env python3
"""Offline inspector checks, using the already-built diagnostic (no account)."""
import json,subprocess,tempfile
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
program=ROOT/'tools/diagnostics/map-inspector/bin/Debug/net8.0/MapInspector.dll'
with tempfile.TemporaryDirectory() as tmp:
    tmp=Path(tmp);output=tmp/'map.html'
    def run(extra=(),ok=True):
        result=subprocess.run([str(ROOT/'client/scripts/dotnet-local.sh'),str(program),'--demo','--output',str(output),'--from','2,2','--to','13,3',*extra],capture_output=True,text=True,timeout=30)
        if (result.returncode==0)!=ok:raise AssertionError(result.stdout+result.stderr)
        return json.loads(output.with_suffix('.json').read_text()) if ok else None
    data=run();path=data['path'];cells={(c['x'],c['y']):c for c in data['cells']}
    assert path[0]==[2,2] and path[-1]==[13,3] and len(path)==21
    for a,b in zip(path,path[1:]):
        assert abs(a[0]-b[0])+abs(a[1]-b[1])==1 and cells[tuple(b)]['walk']
    snapshot=tmp/'snapshot.json';snapshot.write_text(json.dumps(dict(mapId=1,width=16,height=12,openDoors=[],occupied=[[8,7]])))
    blocked=run(['--snapshot',str(snapshot)]);assert blocked['path']!=path and all(p!=[8,7] for p in blocked['path'])
    history=tmp/'history.json';bits=bytearray(24);bits[0]=8
    history.write_text(json.dumps(dict(pursuitMaps={'1:42':dict(width=16,height=12,bits=bits.hex())})))
    learned=run(['--history',str(history),'--definition','42']);assert sum(c['learned'] for c in learned['cells'])==1 and learned['cells'][3]['learned']
    history.write_text(json.dumps(dict(pursuitMaps={'1:42':dict(width=15,height=12,bits=bits.hex())})))
    run(['--history',str(history),'--definition','42'],False)
    run(['--from','-1,0'],False)
    snapshot.write_text(json.dumps(dict(mapId=2,width=16,height=12,openDoors=[],occupied=[])))
    run(['--snapshot',str(snapshot)],False)
print('PASS: shared route, detour, supplied occupancy, exact learned bit, stale dimensions and snapshot identity rejection')

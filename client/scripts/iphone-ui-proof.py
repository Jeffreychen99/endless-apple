#!/usr/bin/env python3
"""Reject reuse when reviewed sources, build outputs or simulator identity changed."""
import hashlib
import json
from pathlib import Path
import sys

ROOT=Path(__file__).resolve().parents[2]
def inputs(root):
    digest=hashlib.sha256()
    paths=[]
    for relative in ['client/apps','client/engine','client/tests/iphone-ui','client/tests/support']:
        for path in (root/relative).rglob('*'):
            if path.is_file() and not any(part in {'bin','obj'} for part in path.parts) and path.suffix in {'.cs','.csproj','.projitems','.props','.targets','.swift','.json','.plist','.pbxproj','.xcprivacy'}:paths.append(path)
    paths.extend(path for path in (root/'client/scripts').glob('iphone-ui-*.py'))
    launcher=root/'client/scripts/test-iphone-ui.sh'
    if launcher.exists():paths.append(launcher)
    for path in sorted(paths):digest.update(str(path.relative_to(root)).encode());digest.update(path.read_bytes())
    return digest.hexdigest()
def outputs(root,derived):
    root=root.resolve();derived=derived.resolve()
    paths=[root/'client/apps/iphone/bin/Debug/net10.0-ios/iossimulator-arm64/Endless.iOS.app/Endless.iOS',derived/'Build/Products/Debug-iphonesimulator/EndlessUITests-Runner.app/PlugIns/EndlessUITests.xctest/EndlessUITests']
    return [(str(p),p.stat().st_size,p.stat().st_mtime_ns) for p in paths]
def state(root,derived,device):return {'sources':inputs(root),'outputs':outputs(root,derived),'simulator':device}
def record(root,derived,device):
    captured=json.loads((derived/'.endless-ui-inputs.json').read_text())
    current=state(root,derived,device)
    if captured!={'sources':current['sources'],'simulator':device}:raise ValueError('Sources changed during build/test; rebuild required')
    path=derived/'Build/Products/.endless-ui-proof.json';path.parent.mkdir(parents=True,exist_ok=True);path.write_text(json.dumps(current))
def main():
    mode,folder,device=sys.argv[1:];derived=Path(folder);path=derived/'Build/Products/.endless-ui-proof.json'
    try:
        if mode=='begin':
            derived.mkdir(parents=True,exist_ok=True)
            (derived/'.endless-ui-inputs.json').write_text(json.dumps({'sources':inputs(ROOT),'simulator':device}));return
        current=state(ROOT,derived,device)
        if mode=='record':record(ROOT,derived,device)
        elif mode!='check' or json.loads(path.read_text())!=json.loads(json.dumps(current)):raise ValueError('stale proof')
    except (OSError,ValueError):raise SystemExit('UI build is missing or stale. Run without --reuse-build to rebuild and install current sources.')
if __name__=='__main__':main()

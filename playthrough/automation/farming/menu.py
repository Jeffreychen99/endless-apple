"""Presentation-only hunt order; never changes catalog ranking or admission."""
import csv
from pathlib import Path
from playthrough.automation.farming.runtime_support import ROOT


def hunt_menu(hunts, reference=ROOT/'playthrough/guide/data/monsters.csv'):
    levels={}
    try:
        with Path(reference).open(newline='') as source:
            for row in csv.DictReader(source):
                try:level=int(row.get('level',''))
                except (TypeError,ValueError):continue
                name=row.get('name','').strip().casefold()
                if name and level>=0:levels.setdefault(name,set()).add(level)
    except OSError:pass  # Missing reference data must not prevent target selection.
    entries=[]
    for hunt in hunts:
        names=[monster.get('name','') for monster in hunt.get('primaryMonsters',[])] or [hunt.get('monsterName','')]
        known=sorted({level for name in names for level in levels.get(name.casefold(),())})
        entries.append((hunt,known))
    # Stable ties preserve the configured order. Unknown levels come last.
    return sorted(entries,key=lambda entry:entry[1][-1] if entry[1] else -1,reverse=True)


def hunt_label(entry, *, include_map=True):
    hunt,levels=entry
    level=('Lv '+str(levels[0])+('–'+str(levels[-1]) if levels[-1]!=levels[0] else '')) if levels else 'level unknown'
    return hunt.get('monsterName','Monster')+' ('+level+')'+(' / '+hunt.get('mapName','automatic area') if include_map else '')

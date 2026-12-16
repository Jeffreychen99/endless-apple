"""Shared map menu; recommendations describe configured capacity, not live stock."""
import sys
from pathlib import Path
from playthrough.automation.common.selection import choose
from playthrough.automation.common.paths import ROOT, map_assets
from playthrough.automation.routing.topology import Reader, parse, TopologyError, header_shift
from playthrough.automation.routing import router


def map_argument(value):
    return 'closest' if str(value).casefold()=='closest' else int(value)


def closest_area(areas,state,*,excluded_portals=()):
    """Rank supported free routes from a fresh character position."""
    player=state.get('player') or {}
    origin=(player['X'],player['Y']) if 'X' in player and 'Y' in player else None
    ranked=[]
    for area in areas:
        if area['mapId']==state['map']:return area
        reports=[]
        try:router.destination_route(state['map'],area['mapId'],origin=origin,excluded_portals=excluded_portals,report=reports.append)
        except (router.RouteError,OSError,ValueError):continue
        if len(reports)==1 and not reports[0]['estimatedFeesEons']:
            ranked.append((reports[0]['expectedSeconds'],area['mapId'],area))
    return min(ranked,key=lambda row:row[:2])[2] if ranked else None


def select_map(query, areas, *, count, unit, interactive=True, input_fn=input):
    rows=[(area,count(area)) for area in areas]
    if not rows:raise ValueError('No configured maps for this target.')
    if len({a['mapId'] for a,_ in rows})!=len(rows):raise ValueError('Duplicate target maps.')
    recommended=max(rows,key=lambda row:row[1] if row[1] is not None else -1)[0]['mapId']
    def resolve(value):
        if str(value).casefold() in ('closest','closest to character'):return 'closest'
        matches=[a for a,_ in rows if str(value).casefold() in (str(a['mapId']),a['mapName'].casefold())]
        if len(matches)!=1:raise ValueError('Unknown or ambiguous map: '+str(value))
        return matches[0]['mapId']
    if query is not None:return resolve(query)
    if not interactive or not sys.stdin.isatty():return None
    choices=[]
    rows.sort(key=lambda row:row[0]['mapId']!=recommended)
    for area,total in rows:
        label=area['mapName']+' / '+(str(total)+' '+unit if total is not None else unit+' unknown')
        if area['mapId']==recommended:label+=' — recommended (most '+unit+')' if total is not None else ' — default'
        choices.append((str(area['mapId']),label))
    choices.insert(1,('closest','Closest to character / determined after login'))
    answer=choose(None,choices,'--map',input_fn,title='Choose a map:',
                  prompt='Map name or number [Enter for recommended]: ',default=str(recommended))
    return resolve(answer)


def spawn_sites(area, root=ROOT):
    """Count matching primary NPC spawn records, not variants or currently alive NPCs."""
    ids={m['id'] for m in area.get('primaryMonsters',[])} or {area['monsterDefinitionId']}
    paths=[map_assets(root)/f'{folder}/maps/{area["mapId"]:05}.emf' for folder in ('cache','data')]
    try:
        path=next(p for p in paths if p.is_file())
        data=path.read_bytes();parse(data) # Validate the current metadata format first.
        reader=Reader(data,134 + header_shift(data))
        for _ in range(reader.number()):
            reader.number();reader.skip(reader.number()*2)
        total=0
        for _ in range(reader.number()):
            record=Reader(data,reader.offset+2)
            total+=record.number(2) in ids
            reader.skip(18 + header_shift(data))
        return total
    except (OSError,StopIteration,ValueError,TopologyError):return None

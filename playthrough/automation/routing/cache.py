"""Small immutable topology cache, invalidated by catalog and effective map changes."""
from copy import deepcopy
from functools import lru_cache
import json
from pathlib import Path
from playthrough.automation.common.paths import map_assets


def map_revision(root):
    rows=[]
    for directory in ('data','cache'):
        for path in sorted((map_assets(root)/directory/'maps').glob('*.emf')):
            try:
                stat=path.stat();rows.append((str(path),stat.st_mtime_ns,stat.st_ctime_ns,stat.st_size))
            except FileNotFoundError:continue
    return tuple(rows)

@lru_cache(maxsize=8)
def _snapshot(root,catalog,revision,excluded,start):
    from .topology import expand_network
    return expand_network(root,json.loads(catalog),start,start,excluded,all_portals=True)


def expanded_network(root,network,excluded=(), *, start=1):
    # Callers may adjust their own plan, never the shared cached value. Final
    # effective-file hashes are still verified before returning every journey.
    expanded = deepcopy(_snapshot(str(Path(root).resolve()),json.dumps(network,sort_keys=True),
                              map_revision(root),tuple(sorted(excluded)),start))
    # Reuse the verified, directional seat transfers from the local navigator.
    # Their arrival floor is a new position in the same world-map search.
    from .local_travel import verified_links
    from .topology import effective_file
    for link in verified_links():
        mid=link['mapId']
        path=effective_file(Path(root),mid)
        if path is None or expanded['mapFiles'].get(str(path.relative_to(root))) != link['fingerprint']:
            continue
        x,y=link['clearance']
        step=dict(op='walk',mapId=mid,arrivalMap=mid,x=x,y=y,localSeatApproach=link['approach'])
        expanded['itineraries'].append(dict(startMap=mid,destinationMap=mid,steps=[step]))
    return expanded


def invalidate_planning():
    """Rebuild topology and terrain together after an unavailable cached route."""
    from .topology import load_metadata
    from .costs import distance, distances_from
    _snapshot.cache_clear()
    load_metadata.cache_clear()
    distance.cache_clear()
    distances_from.cache_clear()

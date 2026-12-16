"""Offline ordinary-portal discovery across available local maps.

Read only the bounded, uncompressed EMF metadata prefix. Graphics are never
expanded. Collision predicates mirror WorldTileRules; live walking remains the
shared engine's authority. Derived topology is not claimed as a live traversal.
"""
from collections import deque
from dataclasses import dataclass
import hashlib
from pathlib import Path
from playthrough.automation.common.paths import map_assets
from functools import lru_cache


class TopologyError(ValueError):
    pass


class Reader:
    def __init__(self, data, offset=0):
        self.data, self.offset = data, offset

    def skip(self, size):
        if size < 0 or self.offset + size > len(self.data):
            raise TopologyError('Truncated map metadata.')
        self.offset += size

    def number(self, size=1):
        start = self.offset
        self.skip(size)
        result, scale, padding = 0, 1, False
        for value in self.data[start:self.offset]:
            if value in (0, 255) or padding and value != 254:
                raise TopologyError('Invalid EO map number.')
            if value == 254:
                padding = True
            else:
                result += (value - 1) * scale
            scale *= 253
        return result

    def array(self, size):
        count = self.number()
        self.skip(count * size)


def occupiable(kind):
    # client/engine/world/WorldTileRules.cs (current special-tile semantics).
    solid = 1 <= kind <= 10 or kind in (56, 57, 61, 62)
    interactive = (40 <= kind <= 48 or 60 <= kind <= 62 or kind in (64, 67, 80, 82, 88)
                   or 69 <= kind <= 77)
    return kind in (2, 3, 5, 6) or not solid and (not interactive or kind == 48)


def can_cross(source, target, direction):
    if not occupiable(target):
        return False
    return not ((source in (2, 5) and direction == 0) or (source in (3, 6) and direction == 3)
                or (target in (2, 5) and direction == 2) or (target in (3, 6) and direction == 1))


@dataclass(frozen=True)
class Portal:
    x: int
    y: int
    kind: int
    key: int
    level: int
    destination: int
    arrival_x: int
    arrival_y: int
    flags: int


@dataclass
class Metadata:
    width: int
    height: int
    tiles: dict
    portals: list
    pvp: bool
    trap_tiles: frozenset | None = frozenset()

    def inside(self, x, y):
        return 0 <= x < self.width and 0 <= y < self.height

    def clearance(self, x, y):
        """Small legal exit from a declared arrival; never cross another portal."""
        if not self.inside(x, y) or self.pvp:
            return None
        portals = {(p.x, p.y) for p in self.portals}
        pending = deque([(x, y, 0)])
        seen = {(x, y)}
        while pending:
            a, b, distance = pending.popleft()
            if ((a, b) not in portals and occupiable(self.tiles.get((a, b), 0))
                    # A diagonal tile still touches the doorway/stair apron.
                    # Prefer a full tile of separation on at least one axis.
                    and all(max(abs(a-u), abs(b-v)) >= 2 for u, v in portals)):
                return a, b
            if distance >= 6:
                continue
            for dx, dy, direction in ((0, 1, 0), (-1, 0, 1), (0, -1, 2), (1, 0, 3)):
                c, d = a + dx, b + dy
                if (c, d) in seen or not self.inside(c, d) or (c, d) in portals:
                    continue
                source = 0 if (a, b) in portals else self.tiles.get((a, b), 0)
                if can_cross(source, self.tiles.get((c, d), 0), direction):
                    seen.add((c, d))
                    pending.append((c, d, distance + 1))
        return None


def header_shift(data):
    return 1 if len(data) > 9 and data[9] == 62 else 0


def parse(data):
    shift = header_shift(data)
    if (len(data) < 135 + shift or data[:3] != b'EMF' or data[7:9] != bytes((1, 5))
            or data[132 + shift] not in (1, 2, 3)):
        raise TopologyError('Unsupported current EMF header.')
    width, height = Reader(data, 11).number() + 1, Reader(data, 12).number() + 1
    if width > 250 or height > 250:
        raise TopologyError('Unsupported map dimensions.')
    r = Reader(data, 134 + shift)
    tiles, portals = {}, []
    rows = r.number()
    if rows > height:
        raise TopologyError('Invalid collision rows.')
    for _ in range(rows):
        y, count = r.number(), r.number()
        if y >= height or count > width:
            raise TopologyError('Invalid collision row.')
        for _ in range(count):
            x, kind = r.number(), r.number()
            if x >= width:
                raise TopologyError('Invalid collision coordinate.')
            tiles[x, y] = kind
    r.array(18 + shift)  # NPC spawns
    r.array(8)
    rows = r.number()
    if rows > height:
        raise TopologyError('Invalid portal rows.')
    for _ in range(rows):
        y, count = r.number(), r.number()
        if y >= height or count > width:
            raise TopologyError('Invalid portal row.')
        for _ in range(count):
            x, kind = r.number(), r.number()
            r.skip(1); key = r.number(2); r.skip(1); level = r.number(); r.skip(1)
            destination, ax, ay, flags = r.number(2), r.number(), r.number(), r.number()
            r.skip(5)
            if x >= width:
                raise TopologyError('Invalid portal coordinate.')
            portals.append(Portal(x, y, kind, key, level, destination, ax, ay, flags))
    # Current map objects follow portals: thirteen-byte mechanisms, then
    # sparse four-byte trap rows. A prefix-only fixture cannot prove no traps.
    traps=None
    if r.offset<len(data):
        try:
            r.array(13)
            traps=set()
            rows=r.number()
            if rows>height:raise TopologyError('Invalid trap rows.')
            for _ in range(rows):
                y,count=r.number(),r.number()
                if y>=height or count>width:raise TopologyError('Invalid trap row.')
                for _ in range(count):
                    x=r.number();r.number();r.number();r.number()
                    if x>=width:raise TopologyError('Invalid trap coordinate.')
                    traps.add((x,y))
            traps=frozenset(traps)
        except TopologyError:
            traps=None  # Ordinary routing remains prefix-based; defensive movement refuses unknown traps.
    return Metadata(width, height, tiles, portals, Reader(data, 104 + shift).number() == 3,traps)


def effective_file(root, mid):
    for directory in ('cache', 'data'):
        path = map_assets(root) / f'{directory}/maps/{mid:05}.emf'
        if path.is_file():
            return path
    return None


@lru_cache(maxsize=2048)
def load_metadata(path, modified, size):
    # Cache key includes file identity/version; never cache an assumed path forever.
    data = Path(path).read_bytes()
    return parse(data), hashlib.sha256(data).hexdigest()


def transport_legs(network):
    """Extract ONLY complete published boarding/deck/arrival legs.

    Never expose an edge starting from the middle of a destination-dependent ship.
    Ordinary walks can be discovered; an existing complete transport remains fact.
    """
    entries = network.get('itineraries', [])
    transit = {s['arrivalMap'] for e in entries for s in e['steps'] if s['op'] == 'ferry'}
    pairs = {(e['startMap'], e['destinationMap']) for e in entries}
    result = []
    for entry in entries:
        steps = entry['steps']
        for i, step in enumerate(steps):
            if step['op'] != 'ferry' or step['mapId'] in transit:
                continue
            first = i
            while first and steps[first-1]['op'] == 'walk' and steps[first-1]['mapId'] == step['mapId'] and steps[first-1]['arrivalMap'] == step['mapId']:
                first -= 1
            last = i + 1
            while last < len(steps):
                following = steps[last]
                if following['op'] != 'walk':
                    break
                last += 1
                if following['arrivalMap'] not in transit and following['arrivalMap'] != following['mapId']:
                    target = following['arrivalMap']
                    # Retain published arrival-clearance moves as part of the leg.
                    while last < len(steps) and steps[last]['op'] == 'walk' and steps[last]['mapId'] == target and steps[last]['arrivalMap'] == target:
                        last += 1
                    pair = step['mapId'], target
                    if pair not in pairs:
                        result.append(dict(startMap=pair[0], destinationMap=pair[1], steps=steps[first:last],
                                           evidence='complete transport leg from published itinerary'))
                        pairs.add(pair)
                    break
    return result


def matches_approved_navigation(root, mid, metadata, hashes):
    """Accept a replacement only against an intact, approved map's navigation."""
    for name, expected in hashes.items():
        path = root / name
        if path.suffix != '.emf' or path.stem != f'{mid:05}' or not path.is_file():
            continue
        try:
            stat = path.stat()
            approved, digest = load_metadata(str(path), stat.st_mtime_ns, stat.st_size)
        except (TopologyError, OSError):
            continue
        if digest == expected and approved == metadata:
            return True
    return False


def expand_network(root, network, start, destination, excluded=(), *, all_portals=False):
    """Discover ordinary connections across available maps, not per-map routes.

    Existing approved hashes stay strict. New map facts are fingerprinted from the
    effective local file and remain derived until confirmed by live transitions.
    No gate, same-map teleport, PvP entry or ship exit is inferred.
    A PvP starting map may supply outward exits only; it is never a transit map.
    """
    if any(type(v) is not int or v <= 0 for v in (start, destination)):
        raise TopologyError('Positive current/destination map IDs required.')
    root = Path(root)
    hashes = dict(network.get('mapFiles') or {})
    admitted = {int(Path(name).stem) for name in hashes if Path(name).suffix == '.emf' and Path(name).stem.isdigit()}
    paths = {}
    for directory in ('data', 'cache'):
        folder = map_assets(root) / directory / 'maps'
        for path in sorted(folder.glob('*.emf')):
            if path.stem.isdigit() and 0 < int(path.stem) <= 64008:
                paths[int(path.stem)] = path
    maps = {}
    for mid, path in paths.items():
        name = str(path.relative_to(root))
        try:
            stat = path.stat()
            metadata, digest = load_metadata(str(path), stat.st_mtime_ns, stat.st_size)
        except (TopologyError, OSError):
            continue
        if (mid in admitted and hashes.get(name) != digest
                and not matches_approved_navigation(root, mid, metadata, hashes)):
            continue  # Changed navigation still requires explicit review.
        if metadata.pvp and mid != start:
            continue
        maps[mid] = metadata
        hashes[name] = digest
    def supported(steps):
        return all(step[k] in maps for step in steps for k in ('mapId','arrivalMap')) and not any(
            maps[step['arrivalMap']].pvp for step in steps) and not any(
            step['op']=='walk' and (step['mapId'],step['x'],step['y'],step['arrivalMap']) in excluded for step in steps)
    links=[s for s in network.get('links',[]) if supported([s])]
    published=[e for e in network.get('itineraries',[]) if supported(e['steps'])]
    accepted=dict(network,links=links,itineraries=published)
    legs = transport_legs(accepted)
    entries = [*published, *legs]
    pairs = {(e['startMap'], e['destinationMap']) for e in entries}
    pairs.update((e['mapId'], e['arrivalMap']) for e in links)
    transit={s['arrivalMap'] for e in network.get('itineraries',[]) for s in e['steps'] if s['op']=='ferry'}
    derived = []
    for source, metadata in maps.items():
        if source in transit:continue
        for portal in metadata.portals:
            target = portal.destination
            if ((not all_portals and (source, target) in pairs) or target in transit or target not in maps
                    or portal.kind not in (0, 3) or portal.key or portal.level or portal.flags
                    or (source, portal.x, portal.y, target) in excluded):
                continue
            clear = maps[target].clearance(portal.arrival_x, portal.arrival_y)
            if clear is None:
                continue
            steps = [dict(op='walk', mapId=source, x=portal.x, y=portal.y, arrivalMap=target,
                          derivedArrival=[portal.arrival_x, portal.arrival_y]),
                     dict(op='walk', mapId=target, x=clear[0], y=clear[1], arrivalMap=target)]
            if target==source:steps[0]['expectTransition']=True
            derived.append(dict(startMap=source, destinationMap=target, steps=steps,
                                evidence='local-map-derived; live transition confirmation required'))
            pairs.add((source, target))
    return dict(network, links=links,mapFiles=hashes, itineraries=[*entries, *derived])

"""Persistent mining evidence, scoped to origin area and cardinal approach."""
from dataclasses import dataclass
from playthrough.automation.common.persistence import atomic_json
import json


def approach_key(player, x, y, direction):
    # Area identity avoids treating every one-tile recovery variation as a new route.
    return f"{player['X']//16},{player['Y']//16}:{x},{y},{direction}"


def empty_metric():
    return dict(attempts=0, ore=0, seconds=0, damage=0, approachDamage=0)


@dataclass
class MiningCycle:
    node: int
    began: float
    before: int
    hp: int
    approach: str
    deferred: bool = False


class MiningHistory:
    def __init__(self, path, clock):
        self.path, self.clock = path, clock
        self.pursuit_revision = 0
        self.dirty = False
        self.critical = False
        self.last_saved = clock()
        saved = json.loads(path.read_text()) if path.exists() else {}
        self.nodes = saved.get('nodes', {})
        self.pursuit_maps = saved.get('pursuitMaps', {})
        self.guarded_nodes=set(saved.get('guardianBlockedNodes',[]))
        self.healing_seconds = saved.get('healingSeconds', 0)
        self.healing_hp = saved.get('healingHp', 0)
        self.largest_hit = saved.get('largestHit', 0)
        self.guardian_contact_distance = saved.get('guardianContactDistance', 0)

    def pursuit_grid(self, map_id, definition, width, height):
        """One bit per tile: observed loss of pursuit, scoped to map and NPC type."""
        if type(map_id) is not int or map_id<=0 or not isinstance(definition, int) or not (0 < width <= 256 and 0 < height <= 256):
            return None
        key = f'{map_id}:{definition}'
        grid = self.pursuit_maps.get(key)
        if not grid or grid['width'] != width or grid['height'] != height:
            grid = dict(width=width, height=height, bits=bytes((width*height+7)//8).hex())
            self.pursuit_maps[key] = grid
            self.pursuit_revision += 1
            self.mark_dirty()
        return grid

    def pursuit_tile(self, map_id, definition, width, height, x, y, blocked):
        grid = self.pursuit_grid(map_id, definition, width, height)
        if grid is None or not (0 <= x < width and 0 <= y < height):
            return
        bits = bytearray.fromhex(grid['bits'])
        index = y*width+x
        if blocked:
            bits[index//8] |= 1 << (index%8)
        else:
            bits[index//8] &= ~(1 << (index%8))
        encoded = bits.hex()
        changed = encoded != grid['bits']
        grid['bits'] = encoded
        if changed:
            self.pursuit_revision += 1
            self.mark_dirty(critical=blocked)
        return changed

    def pursuit_avoid(self, map_id, definition):
        grid = self.pursuit_maps.get(f'{map_id}:{definition}')
        if grid is None:
            return []
        width, height = grid['width'], grid['height']
        bits = bytes.fromhex(grid['bits'])
        return [[i%width, i//width] for i in range(width*height) if bits[i//8] & (1 << (i%8))]

    @property
    def recovery_seconds_per_hp(self):
        return self.healing_seconds/self.healing_hp if self.healing_hp else 0

    def node(self, ident):
        return self.nodes.setdefault(str(ident), empty_metric())

    def route(self, cycle):
        return self.node(cycle.node).setdefault('approaches', {}).setdefault(cycle.approach, empty_metric())

    def record_approach(self, cycle, hp):
        if cycle:
            loss = max(0, cycle.hp-hp)
            for metric in (self.node(cycle.node), self.route(cycle)):
                if loss > metric.get('approachDamage', 0):
                    metric['approachDamage'] = loss
                    self.mark_dirty()

    def record_damage(self, cycle, hp):
        if cycle:
            loss = max(0, cycle.hp-hp)
            for metric in (self.node(cycle.node), self.route(cycle)):
                if loss > metric.get('damage', 0):
                    metric['damage'] = loss
                    self.mark_dirty()

    def close_cycle(self, cycle, have, hp, now):
        self.mark_dirty()
        self.record_damage(cycle, hp)
        for metric in (self.node(cycle.node), self.route(cycle)):
            metric['attempts'] = metric.get('attempts', 0)+1
            metric['ore'] = metric.get('ore', 0)+max(0, have-cycle.before)
            metric['seconds'] = metric.get('seconds', 0)+now-cycle.began

    def set_guarded(self, node, guarded):
        if (node in self.guarded_nodes) == guarded:
            return
        if guarded:
            self.guarded_nodes.add(node)
        else:
            self.guarded_nodes.discard(node)
        self.mark_dirty(critical=guarded)

    def record_contact_distance(self, distance):
        if distance > self.guardian_contact_distance:
            self.guardian_contact_distance = distance
            self.mark_dirty(critical=True)

    def mark_dirty(self, *, critical=False):
        self.dirty = True
        self.critical |= critical

    def save(self, largest_hit, *, force=True):
        # Routine telemetry is coalesced; explicit safety/cycle/shutdown saves bypass it.
        if largest_hit != self.largest_hit:
            force = True
            self.dirty = True
        self.largest_hit = largest_hit
        if not force and not self.critical and (not self.dirty or self.clock()-self.last_saved < 5):
            return False
        # Legacy retry timers are deliberately neither loaded nor saved.
        value = dict(version=4, nodes=self.nodes, pursuitMaps=self.pursuit_maps,
                     guardianBlockedNodes=sorted(self.guarded_nodes),
                     healingSeconds=self.healing_seconds, healingHp=self.healing_hp,
                     largestHit=largest_hit, guardianContactDistance=self.guardian_contact_distance)
        atomic_json(self.path,value,durable=force or self.critical)
        self.dirty = False
        self.critical = False
        self.last_saved = self.clock()
        return True

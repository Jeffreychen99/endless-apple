"""Learn pursuit boundaries from passive snapshots during every mining activity."""

class MiningPursuit:
    def __init__(self, history, map_id=368):
        self.map_id=map_id
        self.history = history
        self.scene = None
        self.previous = {}
        self.player_tile = None
        self.stationary_since = 0

    def observe(self, sample):
        scene = (sample.get('map'), sample.get('scene'))
        now = sample['observedMs']
        if scene != self.scene:
            self.scene, self.previous = scene, {}
            self.player_tile = None
        player = sample.get('player') or {}
        if scene[0] != self.map_id or player.get('Hp', 0) <= 0:
            self.previous.clear()
            return False
        tile=(player['X'],player['Y'])
        if tile!=self.player_tile or not sample.get('settled'):
            self.stationary_since=now
        self.player_tile=tile
        width, height = sample['width'], sample['height']
        changed = False
        current = {}
        for npc in sample.get('guardians', []):
            ident, definition = npc['Id'], npc['DefinitionId']
            changed = bool(self.history.pursuit_tile(self.map_id, definition, width, height, npc['X'], npc['Y'], False)) or changed
            old = self.previous.get(ident)
            track = dict(npc=npc, time=now, followed=None, stalled=None, endpoint=None)
            distance = lambda g: abs(g['X']-player['X'])+abs(g['Y']-player['Y'])
            attack_age=npc.get('attackAgeMs')
            reached_by_attack=(npc.get('targetId')==player.get('Id') and npc.get('targetKind')==1
                               and attack_age is not None and 0<=attack_age<=1000 and sample.get('settled')
                               and now-attack_age>=self.stationary_since)
            if reached_by_attack:
                changed=bool(self.history.pursuit_tile(self.map_id,definition,width,height,player['X'],player['Y'],False)) or changed
            if old and old['npc']['DefinitionId'] == definition and 0 < now-old['time'] <= 2500:
                track.update(followed=old['followed'], stalled=old['stalled'], endpoint=old['endpoint'])
                closing = distance(npc) < distance(old['npc'])
                # A stationary melee attacker, recent hit, or another target is
                # not evidence that this NPC cannot enter the player's tile.
                attack_age = npc.get('attackAgeMs')
                fighting = (distance(npc) <= 2 or sample.get('damageAgeMs', 0) < 4000
                            or attack_age is not None and attack_age < 4000)
                other_target = npc.get('targetId') is not None and npc['targetId'] != player.get('Id')
                if closing and not other_target:
                    track.update(followed=now, stalled=None, endpoint=None)
                    # Closing alone cannot contradict a blocked endpoint.
                elif fighting or other_target or (npc['X'],npc['Y']) != (old['npc']['X'],old['npc']['Y']):
                    track.update(stalled=None, endpoint=None)
                elif sample.get('settled') and track['followed'] is not None and now-track['followed'] <= 12000:
                    if track['stalled'] is None:
                        track.update(stalled=now, endpoint=(player['X'],player['Y']))
                    elif now-track['stalled'] >= 4000:
                        changed = bool(self.history.pursuit_tile(self.map_id, definition, width, height, *track['endpoint'], True)) or changed
                        track.update(followed=None, stalled=None, endpoint=None)
            current[ident] = track
        self.previous = current
        return changed

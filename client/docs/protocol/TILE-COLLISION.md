# Current tile collision audit

Source: official Windows 0.4.58 map loader `0x45f70f..0x45fbc0`, movement predicate `0x4678a0..0x467aa6`, and portal loader `0x46087e..0x4608d0`. This documents ordinary player movement, not permission to bypass server gates. The shared `WorldTileRules` and `WorldMap.CanStep` serve iPhone and headless sessions.

The old implementation treated every special tile except a few entrance types as a wall. That incorrectly blocked floor effects and other traversable metadata. A special-tile record alone does not imply collision.

## Complete special-type decisions

IDs below are decoded numeric values, not encoded file bytes. All 0–252 values are covered by offline parser/entry/exit tests.

| Types | Player movement |
| --- | --- |
| 1, 4, 7–10, 56–57 | Block entry on every edge. |
| 2, 5 | Block entry moving up (direction 2), and exit moving down (0). Other edges permit crossing. |
| 3, 6 | Block entry moving left (1), and exit moving right (3). Other edges permit crossing. |
| 40–47, 60–62, 64, 67, 69–77, 80, 82, 88 | Block entry through the interactive-object collision flag. |
| 0, 11–39, 48–55, 58–59, 63, 65–66, 68, 78–79, 81, 83–87, 89–252 | No player movement collision in this client’s loader/predicate. Other gameplay effects and server validation still apply. |

Notable distinctions: 12 and 55 normalize their display type to 8 without setting solid collision. Type 48 sets an interaction flag but is explicitly exempted by the movement predicate. Types 89–93 register effects without setting either collision flag; Shadow Island’s skull entrance uses 91. Types 20–24 are rejected by a separate click-target predicate, not this movement predicate. Do not reuse mouse targeting or projectile obstruction as player walkability.

Unhandled IDs leave the loader’s zero-initialized collision flags clear. This describes the inspected version’s behavior; it does not claim to know the gameplay meaning of every unused ID. Values outside the encoded range remain invalid.

## Portals and dynamic constraints

Portal records clear the underlying solid/interactive flags. Their own state then controls entry: types 3–8 start closed; every other valid encoded type starts open (`0x783041..0x78305f`). An explicit server closure overrides the initial state. A route may plan opening an ordinary type-3 door with no key/level requirement, but the session cannot walk through until opening is confirmed. Never infer a successful warp or its arrival coordinates from cached destination metadata.

`CanWalk` answers whether a tile can be occupied, including current portal state. `CanStep` additionally checks source and destination edges. Pathfinding must call the latter for every explored edge, not use the original player position for an entire route. Actor occupancy is still a separate live constraint.

## Reuse and verification

MonoGame’s `EOLib/Domain/Character/WalkValidationActions.cs` provides the useful separation of tiles, doors, actors and server restrictions. Its classic enum values and whitelist differ from the current official format, so copying that numeric table would reintroduce wrong collision.

Tests cover every special ID, all four source/destination directions, detours around directional barriers, invalid coordinates, every portal ID’s initial/closed/open states, and portal overlays. An actor can leave a portal that closes underneath them. Live traversal of the type-91 skull approach succeeded before the full table expansion. Exhaustive tests establish agreement with the audited table; they do not claim live traversal of every tile or implementation of every special interaction.

The shipped 0.4.58 asset audit covered 465 maps and found 55 distinct special types. The numeric decision table also covers unused values, avoiding another entrance-only whitelist.

## Quest-opened scenery

Current raw14/family78 (domain15/57), official5915c9..59180a, carries X/Y chars. The official handler clears both collision flags and object4/wall8/wall9 graphics at that coordinate. The graphic mapping follows map-loader463618/46415c/464462. The shared handler accepts the two-char payload and the live-observed variant with two unused trailing bytes outside map transitions. Each host replaces only its scene map with an immutable clone; original cached assets, neighboring walls, ground, portal metadata and other layers remain unchanged. Repeated clears are idempotent. A new loaded map starts from its unchanged asset geometry. This implements an explicit server opening; quest text alone never authorizes collision changes.

## Desktop ghost walking in 0.4.59

Ordinary walking uses raw16/34. The walk controller selects raw46/34
(`4e6ff5–4e7032` → `4fd4f0`) in player ghost mode, with the same
direction/X/Y payload and no timestamp. Current raw20/34, exactly one
numeric char, sets the runtime player-ghost flag only for value 1
(`50ec13–50eccc`). The EMF byte79 bit2 independently enables the mode
(`45d530`, `471588`), and the map-change loader resets the runtime
flag (`46fc84`). Normal player occupancy is skipped in this mode.
Terrain and NPC blocking still apply.

The NPC occupancy routine (`63c488`) independently reads the high bits
of decoded ENF numeric33 (`683610–68363a`). Mode 1 permits passage even
with Ghostable NPCs off. The optional preference also permits ordinary
type 1/2 NPCs, except explicit mode 2 blockers. The Mac keeps the shipped
default off. Walking dispatch, route planning and the walk cursor share
the occupancy policy. Chairs, Dash and other non-walking checks retain
their own occupancy checks. Native movement still awaits authoritative
position and fences speculative chains across a ghost step.

The same raw20/34 receipt sets the runtime flag read by invitation policy
(`470970/470984`). The policy also requires EMF byte78 bit1 (`45d530`).
When both are present, the three player-menu invitation actions take
dialog 172 at `4ae089`, `4ae5e3` and `4aeb60`. The Mac applies the
restriction at admission and dispatch, independently of the local
Incoming interactions setting. Leaving a party, member updates and
already-sent trade/party confirmations remain independent.

EMF byte78 bit2 sets the separate ground-drop restriction (`45e318`).
The Windows inventory release path checks it at `45adfe` through
`4709a8` and shows dialog 173 before sending a drop. The Mac checks the
same map policy when opening a Drop review and immediately before writing
the request. The inventory button shows the original restriction text.
A rejected or invalidated local action leaves the bag and
ground items unchanged. Five maps in the current distribution set the bit.

### Chair sides and walking audio in 0.4.59

EMF byte 80 bit 0 is decoded into map field `+0x2cdd48` at
`0x45e417–0x45e4e7`. With the flag set, the chair handler bypasses
the side table at `0x4e9f20` and proceeds to the usual chair packet at
`0x4ea164`. The Mac object approach uses the same chair eligibility
as the packet dispatch and retains its adjacent interaction rule.
EMF byte 79 bit 1 feeds `0x4709d8`, which suppresses local movement
cues at `0x5acfad`. This affects the hop cue without changing motion,
NPC audio, or the map's ambient sound.

The Windows local movement handler checks destination tile types 33, 34
and 35 at `0x4e6d8b–0x4e6e2b`, selecting client sounds 32, 88 and 110
at `0x5ad014`, `0x5ad071` and `0x5ad0ce`. The remote handler reads
both endpoints and applies these modes in ascending order
(`0x50dc06–0x50dd20`), leaving the last applicable mode in the actor
state. Mac remote cues use the client sound bank and captured listener
distance. The audio changes do not affect movement cadence.

Destination tile type 30 uses attached effect 9 plus independent client
sound 33. The local branch is `0x4e6e38–0x4e6e9e`; the remote branch
is `0x50dd28–0x50dd8f`. This path is separate from the map's muted
terrain modes and can coexist with a remote cue for the previous tile.
The Mac reuses the original effect metadata and the actor's bounded
attachment list.

After its special-tile checks, local walking selects ground graphic
1598 for `sfx/fstep/sfx002.wav` or 1599–1607 except 1604 for
`sfx/fstep/sfx001.wav` (`0x4e6ec1–0x4e6f33`). The path builder at
`0x426284` uses the separate fstep bank. Windows varies the first clip's
frequency in 100 Hz increments (`0x430b4c`). The Mac uses the shipped
clips and an indexed map lookup on accepted local steps.

EMF byte 77 is the map-wide movement presentation selector
(`0x45dfaa–0x45dfb5`). Values 1–3 return synthetic tile types 33–35
before the tile lookup at `0x46e680`; other values fall through to
the tile table. The Mac uses this selector for its hop presentation
and sound rules, independently of collision.

### Ground footprints

Both player step enqueue routines (`0x5b67f0` and `0x5b6918`) call
`0x46caa4` with the previous coordinates. Raw tile type 97 sets actor
trail type 2 and a four-step counter. Each active step decrements that
counter, plays fstep clip 3 with captured distance, and records the
previous coordinates, direction and trail type. The map's separate
trail-type grid at `+0x2721cc` also supplies stationary terrain types.
The ground pass at `0x40d0e8–0x40d1ee` draws one matching record.
`0x4b6c34` selects a 13×17 source rectangle at
`x=13*direction+49*(type-1), y=11`; placement adds (24,6) to
the ground diamond's upper-left. Type 1 uses opacity values 50, 30,
and 12 as it ages past ticks 80 and 90; type 2 uses 200. Both expire
at tick 100. The map update
is called every 100 main ticks, at 5 ms each (`0x40bd71–0x40bd91`).
The atlas is GFX003/13, the same surface read at `0x4b63dc`.
Four graphic/type records at bytes 64–75 and the map-wide type at byte
76 supply ground types; the graphics are tested against layer 0.
The Mac draws types 1 and 2 and expires them on presentation deadlines.
Type 3 uses the ground sprite's frames instead of the footprint atlas.
`0x46c564` starts at frame 0 on entry, and `0x46f50e` advances one
frame per 500 ms tick up to frame 3. Departure changes the state at
`0x46cba8`; `0x46f53b` steps the frame down on every eighth tick.
`0x40cf9b–0x40cff5` selects that frame in the ground pass.
The Mac schedules these changes as deadlines. Five shipped maps carry
type-3 graphic rules. The Mac caches the idle ground pass, keeping
pressure tiles at frame zero. While a pressure tile has a nonzero
frame, it uses the direct terrain pass so dynamic pixels do not enter
the idle cache.

NPC walking uses `0x63c6cb` for the source tile's ordinary ground
mark and `0x63c727` for the destination's pressure animation. NPCs
do not use the player's four-step trail counter. The Mac applies both
rules only to known NPCs changing coordinates.

The Windows help in `data/help/commands.ehf` describes clicking off a chair or bush to stand. The chair exit branch at `0x4e58d4` sends raw action/family 16/36 with EO char mode 2 via `0x4ff99c`. On Mac, an off-seat world click consumes the click and queues the existing chair stand request. A separate click can route after authoritative posture confirmation.

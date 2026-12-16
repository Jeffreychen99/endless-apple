# EO diagnostics

The protocol/map scripts below operate offline. The compiled probe has separate explicit network/login modes. Reports use the shared current-format decoder and routing rules; they do not send commands, prove live safety, or reveal resource availability.

## Standalone compiled probes

`tools/diagnostics/probe` owns the compatibility CLI and bounded combat, harvest, portal, shop and quest-acknowledgement probes. It references the shared client engines; it does not reference or compile the live playtest host/controller. The host remains under `tools/playtest/host` and retains its existing assembly name for automation compatibility.

```sh
client/scripts/dotnet-local.sh build tools/diagnostics/probe
client/scripts/dotnet-local.sh tools/diagnostics/probe/bin/Debug/net8.0/Endless.Diagnostics.dll --help
```

`--help` and `--render-map ID --assets PATH --world-preview PATH` are offline. `--official` sends an initialization request; supplying `--login-file` enables the documented account diagnostics and requires an available authorized session. Never use these modes to validate a refactor or compete with an active farmer/miner/phone session. Diagnostic options are no longer accepted by the session host without `--play`.

## Protocol comparisons

`python3 tools/diagnostics/protocol-reference.py` verifies the pinned source manifest and synthetic fixture against actual Python SDK helpers. The optional upstream trees must already exist under ignored `.local/reference/reuse-audit-20261020`; the command does not download or install them. It covers canonical numbers, actual Windows-1252 reader behavior versus current Latin-1, classic encoded strings, malformed-number policy differences and classic EDF byte transforms. Only regenerate fixtures with `--write-fixture PATH` after reviewing changes.

After that check, run the actual pinned .NET NumberEncoder against Python vectors and 10,000 seeded current-adapter comparisons:

```
client/scripts/dotnet-local.sh run --project tools/diagnostics/protocol-differential -- client/tests/protocol/fixtures/protocol-reference-vectors.json
```

The current adapter deliberately rejects malformed numbers tolerated by the classic SDK and retains its current text encoding. Classic packet classes are not a substitute for the current server protocol. Pinned MIT license/source provenance remains in `client/docs/references/upstream-sources.json` and the existing third-party notices.

## Generated current packet fields

`client/engine/protocol/schemas/shop-trade-0458.json` describes only the already-supported current buy/sell reply fields, including exact lengths and opaque reserved sell spans. `python3 tools/diagnostics/generate-packet-layouts.py` updates its checked-in C# parser. `--check` detects drift without writing and runs during normal client validation. Generated parsing does not apply inventory changes; existing identity, inventory and transaction owners remain authoritative. Tests use independent field values, explicit reserved bytes, truncation and malformed data.

## Text/EDF boundaries

`classic_edf.py` is a diagnostic, strict Latin-1 line codec: it preserves leading/trailing spaces and extended bytes, rejects embedded line separators and unrepresentable characters, and never writes assets or checksums. It intentionally avoids the upstream batch decoder's `.strip()` behavior. Current dialog assets are EDS, not classic EDF; current EDS decoding remains unchanged and has synthetic extended-character, whitespace and exhaustive truncation tests. No unverified checksum algorithm is introduced.

## Map and routing inspector

Build once:

```
client/scripts/dotnet-local.sh build tools/diagnostics/map-inspector
```

Generate a portable HTML report with adjacent JSON, then open the HTML locally:

```
client/scripts/dotnet-local.sh tools/diagnostics/map-inspector/bin/Debug/net8.0/MapInspector.dll --map .local/official-0458/data/maps/00368.emf --map-id 368 --output /tmp/underworld.html --from 44,40 --to 40,40
```

Choose valid coordinates for the map you inspect; the example does not assert current player position or route reachability. A synthetic demonstration uses `--demo` instead of `--map` and `--map-id`.

Optional `--history PATH --definition ID` reads the existing mining history `pursuitMaps["mapId:definition"]` bitmap, validating dimensions and bit count. Set bits mean observed loss of pursuit; clear bits remain unknown and never establish safety. No history file is modified. Optional `--snapshot PATH` supplies `{ "mapId":368, "width":100, "height":100, "openDoors":[[1,2]], "occupied":[[3,4]] }`; replace dimensions with actual map dimensions. Snapshot identity/dimensions must match. Without one, only static/default door geometry is available. Occupancy is supplied evidence, not a live feed. No NPC coordinates or availability are invented.

Routes use `WorldPathfinder` and `WorldMap.CanStep`, including directional collision, current door rules, supplied occupancy and portal transit exclusions. Complete path reconstruction uses one shared A* search and bounded predecessor storage (at most250×250tiles), rather than rerunning A* for each step. Ordinary live first-step queries retain their existing allocation/replanning behavior. Rendering is limited to roughly 2,048 pixels per axis. Toggle collision edges, learned boundaries and the route; point at a tile for coordinates/type/resource/portal metadata. Gold marks resources, not ore availability. This tool is separate from the live spectator and does not add panning back to it.

Offline route/bitmap checks after building:

```
python3 tools/diagnostics/check-map-inspector.py
```

## Visibility work suppression

Native rendering rejects stale/hidden inputs before buffer rental and again before presentation. Existing scene suspension and single-worker ownership remain. Hidden spectator tabs skip frame/stats/caption requests and bitmap drawing; visible tabs resume the next scheduled refresh. The shared server's existing five-second viewer expiry then pauses rendering/PNG work when all viewers stop requesting frames. Mining/farming dashboards skip hidden UI refreshes but retain owner heartbeats and close handling. Hidden presentation never cancels the game owner.

`node playthrough/automation/tests/test_spectator_frames.cjs` and `node playthrough/automation/tests/test_dashboard_visibility.cjs` exercise hidden/resumed views and heartbeat separation. They also run through `test_library_tools.py` when Node is available. The pure `render-visibility` client suite proves 1,000 ineligible requests never reach rendering or buffer rental; this is an avoided-work check, not a measured gameplay FPS gain.


## Activity and skill request diagnostics

Read-only `observe` section `skill-diagnostics` returns the latest Dash and owned-skill refresh attempts. Each record separates queued, socket-write start/completion, response waiting and frozen terminal outcomes. It contains map/scene/skill IDs and at most32raw header/length/count groups, never packet bytes, text, credentials or verification data. Timeouts, malformed replies, explicit refusals and connection-end interruptions emit one passive diagnostic in the host and Debug iPhone client. An unrelated incoming packet is not confirmation; request writes are not successful casts. Response windows start after successful writes. Missing Dash confirmation retains its uncertainty/movement lock and never authorizes a replay.

# Playthrough item lookup

Server-first item research for local playthroughs. The same lookup is available in the iPhone client through `#item`. From the repository:

```sh
python3 playthrough/automation/lookup/item_lookup.py "Dagger"
python3 playthrough/automation/lookup/item_lookup.py 960 --json
python3 playthrough/automation/lookup/item_lookup.py "Ocean" --search
python3 playthrough/automation/lookup/item_lookup.py "Dagger" --offline
python3 playthrough/automation/lookup/item_lookup.py --range
```

The normal command requests current official-server acquisition details. `--search`
only searches local item names; ambiguous names list candidates and exit2 without
logging in. Specify an exact name or ID to select one. `--json` returns structured
facts for other playthrough scripts. The CLI works from another working directory
when invoked by its absolute path. It builds its small tools executable when a catalog
cache must be generated or a standalone lookup needs it.

Defaults: current `.local/official-0458` assets and the same private
`.local/credentials.txt` login file used by the mining launcher. Override with
`--assets DIR` and `--login-file PATH`. No credentials are printed or cached.
The script first attaches to the active playtest's private Unix socket. Lookups are
queued through the existing world session's reader/writer, alongside automation;
they never take over the controller's action or its stdin/stdout command stream.
The mailbox accepts only item lookups and coordinate snapshots, uses a random
token in a mode0600 discovery file, and bounds requests/replies. The spectator
remains read-only. No second game login is used when attachment succeeds.

**The script never stops or replaces a miner, farmer, or playtest.** If no compatible
host is available it may open a bounded standalone session under the usual session
ownership lock. A busy older host remains running; it needs the updated host on its
next normal restart. Official desktop/iPhone sessions are outside the local lock;
keep those logged out for standalone login. Attachment requires no login file.

Modern hosts record the exact publication fingerprint. Older attachment-capable
hosts without that field are accepted only for the same asset root with publication
files older than the discovery file; a missing hash is not treated as a mismatch.
Item requests retain that older host's strict request schema. Actual hash mismatches
or modified publications are still rejected before contacting the host.

`--range` reads an active host's current coordinate list and never logs in. It
lists known players, living NPCs and ground items; it does not reveal unseen map
entities. Hosts advertise this capability; older hosts gain it on their next normal
restart. In the iPhone Chat panel, type `#range` for the same list with Refresh;
`#item`, `#item Dagger` or `#item 960` opens the searchable item dialog.

Standalone lookup performs normal entry/synchronization/keepalive messages and
one lookup, then disconnects. No movement, harvesting, chat, purchases or quest
choices. Verification-required standalone sessions disconnect without replay.

## Sources and freshness

Output separates `official-server` acquisition facts from `Local publication base
stats` and local names. Recipes, their ingredient quantities/currency costs, Found,
Drop and Shared NPC percentages, ingredient-for items, seller/quest names and the
server's gathering map/spot/chest totals come from the lookup reply. These totals
are **not map IDs or coordinates**. The lookup is not a full acquisition route,
quest-access proof, enhancement-roll calculator, or current inventory query.

Parsed successful replies are saved in ignored
`playthrough/state/item-lookups/<publication SHA256>/<item ID>.json`, with a UTC
receipt time and exact item metadata. Raw session traffic is never saved. The
publication fingerprint prevents reuse across different local catalogs; it does
not prove that a local catalog is the latest server revision. Keep the official
asset cache current for reliable name/ID resolution.

`--offline` never logs in. It explicitly reports `cached-official-server` and the
original receipt time, or `local-publication-only` when no matching reply exists.
A failed live lookup never silently falls back to cached data. Malformed, truncated
or extended replies fail rather than publishing guessed/partial facts.

The parsed local name/base-stat catalog is separately cached under ignored
`.local/item-lookup-catalog/<publication SHA256>.json`. Warm searches, offline
lookups and attached lookups reuse it without building or starting the .NET bridge.
Its schema, fingerprint and record IDs are checked before reuse; corrupt caches
regenerate, and cache-write failures do not block lookup. A publication change
during catalog generation rejects the result rather than caching mixed IDs.

## Current protocol evidence

The official [lookup documentation](https://www.endless-online.com/deep/techinfo.html)
explains why lookup commands use IDs rather than sending chat lines. Its old
Communications48/Get9 allocation is **not** the current wire format. The official
[0.4.45 devpost](https://www.endless-online.com/devpost/0445.html) documents the item
browser and item-lookup capability.

The locally cached official0.4.58 `Endless.exe`, SHA256
`1713a9c142735377a0f27c26249d2446c4b583f18b990c29647a690354aa22e6`,
resolves `#item NAME` at `0x489347..0x4893b3` and calls builder
`0x5075f8..0x5076ac`: current **action17/family22**, type1 char plus item ID short.
Current incoming **action3/family22**, type1, is decoded at
`0x55b61d..0x55d64a`. It has three char-counted NPC-ID/rate-short lists;
char-counted recipes with char-length shop names, two three-byte prices,
char-counted short-ID/three-byte-quantity ingredients; ingredient-for shorts;
length-prefixed seller and quest names; then three short gathering totals.
The percentage formatter at `0x5a5da4` divides rates by100.
The reply has no item ID/correlation token. The shared owner permits one outstanding lookup, and an uncertain sent request blocks further lookups on that connection so a late reply cannot be attributed to another item.

The bridge now references the shared protocol/world projects normally. Shared lookup
dispatch and strict structured parsing serve both attached tools and native iPhone
presentation. The Unix mailbox, discovery, CLI and standalone session remain tools;
neither Apple app depends on them. There is no duplicated authentication code or
second socket reader.

## Validation

```sh
client/scripts/dotnet-local.sh build tools/playtest/item-lookup
client/scripts/dotnet-local.sh tools/playtest/item-lookup/bin/Debug/net8.0/Endless.ItemLookup.dll --self-test
client/scripts/dotnet-local.sh build tools/diagnostics/probe
client/scripts/dotnet-local.sh tools/diagnostics/probe/bin/Debug/net8.0/Endless.Diagnostics.dll --lookup-mailbox-test
python3 -m unittest discover -s playthrough/automation/tests -p test_item_lookup.py -v
```

Offline fixtures cover every truncation, invalid fields, request serialization,
timeout/late-reply isolation, private mailbox authorization, ambiguity, provenance
and older host compatibility. Native simulator coverage checks search, candidate
selection, scrolling details, #range, refresh and adjacent chat behavior.

Live Dagger lookup succeeded through the already-running playtest at
2026-10-27T16:57:40Z: server sellers Wade Weapon Shop, Snowlandia Weapons and Aeven
Shop Weapons; ingredient-for Broadsword962 and Ice Force Dagger998. The miner was
neither restarted nor replaced. Native presentation is simulator-verified; this is
not a physical-device or logged-in iPhone UI test.

Lookup cleanup validation (2026-10-27): mailbox lifecycle checks cover repeated
shutdown, socket cleanup and preserving a replacement owner’s discovery file.
Measured offline CLI startup was 1.99 seconds before caching and 0.11–0.19 seconds
with a warm catalog (cold cache generation: 4.68 seconds in this run). These are
local command timings, not game/server latency measurements. No live session was
restarted for this cleanup.

# Running gameplay automation

This is the operational reference for launching, selecting targets, stopping, and reading status. Implementation contracts remain in [farming](farming/README.md), [resource profiles](gathering/RESOURCE-PROFILES.md), and [native controls](../../tools/docs/PLAYTEST.md).

## Launch and select

Run from the repository root, or double-click the corresponding personal launcher:

| Launcher | Purpose | Noninteractive example |
|---|---|---|
| `playthrough/scripts/autofarm.command` | Farm a selected monster | `playthrough/scripts/autofarm.command --monster 'Sky Fox'` |
| `playthrough/scripts/automine.command` | Mine or gather a selected resource | `playthrough/scripts/automine.command --resource grimite` |
| `playthrough/scripts/dailies.command` | Run configured daily tasks | `playthrough/scripts/dailies.command --list` |
| `playthrough/scripts/kill_playtests.command` | Safely stop this checkout’s runs | Double-click |

The Finder launchers select a working Python 3.10 or later, including a native uv installation on an Apple Silicon Mac. Set `ENDLESS_PYTHON` to an executable path to choose a specific interpreter.

Double-click presents readable target names; choose by name or menu number. `--list` prints available targets without connecting. Coordinates, map IDs and internal routing keys are not needed. Domain catalogs retain locations and constraints: `playthrough/scripts/hunts.json`, `playthrough/scripts/gathers.json`.

The hunt menu lists higher monster levels first, using the local reference table `playthrough/guide/data/monsters.csv`; grouped targets show a range and missing levels appear last. This is display order only, not a change to hunt ranking, live admission or farming decisions. Reference levels are not live measurements.

There is no implicit target. Farmer/miner launchers use configured area/routing policies and existing live admission checks; a selected location is not proof of optimal throughput. Ask for gear/material planning in chat; there is no acquisition planner or orchestrator.

## Session ownership and stopping

Shared lifecycle code lives in `common/session_control.py`: all launchers and the stop command use its process discovery, safe replacement and launch mutex. Host cleanup uses the same native safe-stop helpers; gathering retains its cooperative retreat and confirmation policy.

Use one authorized account session. A live farmer/miner launch may safely replace an existing local run from this checkout; it must release the previous owner before connecting. Offline listing/checks never replace sessions. Do not start a run while a phone or unrelated client owns the account.

Farmer runs continue until stopped. Miner defaults are `--goal 0 --minutes 0` (continuous); positive values request a finite total-in-bag goal or time budget. Material completion goals and hunt loot filters are different: reaching a configured `lootTargets` bag total stops collecting that material, but does not by itself stop combat.

When replacing a farmer reported in corner combat, the farming launcher waits up to 75 seconds for recovery or a spawn wait before asking for safe shutdown. This keeps the defender able to fight if the exit is blocked. A timeout or a changed run cancels the replacement. An explicit stop still takes effect immediately.

Close the farming/mining display or its Terminal, or press Control-C, to request shutdown. Wait for acknowledged native safe-stop and released ownership before starting another client. Hiding a tab or switching apps does not request shutdown. Temporary disconnections, empty nodes and routine recovery remain inside the owning runner; never blindly replay an uncertain inventory mutation.

## Status and skipped loot

The dashboard shows confirmed kills, pickup operations, EXP, bag weight and current activity. The pearl collector also shows the current Ancient Coins in bag and coins redeemed this run separately. Resource-in-bag balances refresh from confirmed inventory, including deductions during redemption; collected-this-run remains a collection counter. Unknown inventory displays as unknown rather than stale stock. Pickups count confirmed collections, not the number of items obtained. Kills do not guarantee drops.

The farmer's persistent **Last loot** note explains its latest post-kill decision: no visible drops, material goal met, unwanted material, pre-existing/out-of-scope drop, bag capacity, danger, low health, unreachable route, or an uncertain pickup awaiting reconciliation. Skipped-drop categories and counts also appear as `loot` diagnostics in the private run log. They describe observations and existing guards; they do not prove ownership, disappearance, or a successful pickup.

```sh
python3 -m playthrough.automation.common.status all
```

Compact private status lives in `playthrough/state/automation/{farm,gathering}.json`. Check freshness before relying on it. These reports are not session locks or server-authoritative inventory. Narrow diagnostics are under `playthrough/runs/farming-logs/` and resource-specific run files; preserve uncertain transaction ledgers and historical evidence.

## Offline preflight and checks

```sh
python3 playthrough/automation/farming/farm.py check --monster 'Sky Fox'
python3 playthrough/automation/gathering/launch_mining.py --resource grimite --check
python3 -m unittest discover -s playthrough/automation/tests
```

Preflight reports independent local blockers together. `needs-live-check` means a fact remains unknown, not that the character is cleared for combat. Advanced checks may supply `--from-map ID` or `--snapshot PATH`; normal target selection does not require them. A live-build snapshot needs recent, settled, scoped observations; never put credentials or opaque inventory keys in a fixture. Offline tests do not establish live gameplay behavior.

## How a run works

Both runners have two active states: **check** and **act**. Check observes the
situation and chooses useful work. Act performs the next activity step, then
returns to check. Stopping belongs to session lifecycle. Recovery, travel and
waiting are activities, not additional top-level states.

```mermaid
flowchart LR
    A[Observe] --> B[Choose next activity]
    B --> C[Do one step]
    C --> A
```

| Owner | Responsibility | Small internal flow |
|---|---|---|
| `gathering/session.py` | One connection and safe release | Connect → wait for readiness → run → release safely |
| `gathering/runner.py` | Shared `GatherJob` | Check → act → check |
| `gathering/runtime.py` | Mutable state across reconnects | Retain active area, deadline and uncertain transactions |
| `tool_resources.py`, `hand_resources.py`, `ground_resources.py` | Choose mode-specific collection work | Observe availability → choose target → approach → collect → confirm |
| `gathering/locations.py` | Select/adopt eligible gathering areas | Compare → travel → confirm arrival → adopt |
| `gathering/recovery.py` | Shared recovery activity | Reach safety → rest → observe readiness |
| `gathering/exchange_state.py` | Run-owned button requests and quota evidence | Queue once → worker handles → record confirmed use |
| `gathering/quest_exchange.py` | Shared exchange safeguards | Validate checkpoint → open fresh conversation → reconcile confirmed state |
| `shell_redemption.py`, `pearl_redemption.py` | Quest-specific offers and reward acknowledgments | Travel → get offer → persist intent → submit once → verify |
| `farming/reporting.py` | Session totals and final evidence | Accumulate → classify result → persist → publish |
| `farming/flow.py` | Hunt coordination | Check → act (fight or relocation) → check |

Hand and ground jobs inherit the generic gathering runner, not tool-mining
behavior. Goal/progress checks and on-arrival collection timers are shared.
Changing areas uses an explicit strategy callback, not probing for another
strategy's fields. Launch options remain inputs; `GatherRuntime` carries mutable
run state across reconnects. Dashboards receive observations/progress and queue
button intent through a shared exchange control; gameplay stays on the owning worker.
Confirmed quest uses belong to that control, and the starting inventory belongs
to run state. Neither accounting nor worker decisions read dashboard snapshots.

Exchange checkpoint filenames and schemas are unchanged. Neither quest inherits
the other. Quest-specific reward pages remain explicit: similar plumbing does not
make different server acknowledgment sequences interchangeable. Unknown outcomes
remain unknown, and a saved hand-in is never sent again during reconciliation.

## Moving between locations

A selected resource or monster stays selected. Eligible locations share the same
session, confirmed bag goals, recovery and redemption controls. The shared policy
is `common/locations.py`; gather jobs and the hunt manager only supply candidates
and let their existing work/relocation handlers execute travel.

```mermaid
flowchart TD
    A[Observe current area] --> B{Useful local work?}
    B -->|Yes| C[Use existing gather or combat flow]
    C --> A
    B -->|No or repeatedly blocked| D{Eligible round trip cheaper than time spent waiting?}
    D -->|No| E[Rest safely and observe again]
    E --> A
    D -->|Yes| F[Travel, confirm arrival, adopt location]
    F --> A
```

Travel estimates include both directions. Spawn-wait detours never buy transport
or assume off-map nodes/enemies are ready. Unknown locations are costed exploratory
visits; fruitless visits progressively increase the wait before revisiting. Confirmed
productive work resets that area's penalty. If no eligible alternative exists, keep
waiting rather than stop or reconnect. Live travel revalidates the route and existing
health, access and session protections still apply.

Gather `locations` lists map-specific nodes, hashes and return strategies; common
item/tool identity cannot vary. The root map is the preferred starting area; an
already occupied eligible area is retained. Tool, hand and ground collection share
the selector. Node histories and uncertain transactions remain scoped to maps.
The current catalogs include pearls409/392, Jute15/14/17/18/57/70/77 and eggs15/69;
Grimite and Rare Shell currently have one verified source each. Eggs remain
experimental under the existing admission policy. These source identities are
verified offline; multi-map throughput is not inferred from node counts.

Hunt `locations` contains additional independently validated hunt entries (including
their own evidence references and health policies). They must have exactly the same
primary monster group. The preferred hunt's immutable evidence does not validate
an alternate. Explicit selection locks the monster group, while its eligible maps
may change; no unmeasured alternative has been added to the live hunt catalog.

Ground gathers enter the shared return activity before collection, including safe escape and healing when started injured on another map; startup must not bypass that activity with a direct route. Collection-duration timing begins at the first ready collection-map observation. Collection startup and shell exchanges use the live travel planner, including current origin, ticket stock, quest prerequisites and refused-portal alternatives. An unavailable startup route remains a cancellable waiting state on the same owner. Automatic map discovery covers ordinary walking passages; NPC transport services still require verified destination/fare/arrival facts. Published service itineraries can also preserve a keyed entrance and delayed `seat-travel` bed warp as one leg, so disconnected rooms sharing a map ID cannot substitute for the required room. Bed dispatch is journaled before sending; an uncertain outcome survives reconnect and cannot be retried until the expected arrival is observed. Quest travel may require an active quest rather than a completed quest, bind a fresh NPC definition, and acknowledge fresh choice-free pages from that exact quest once each. An explicitly verified `refreshAfterArrival` handoff requests normal session reconciliation only after authoritative destination readiness; it never replays the travel choice or unlocks scene input locally. Transport steps may supply `npcDefinitionId` to resolve one living service NPC within two tiles at the verified boarding approach. This binds the fresh instance rather than reusing a historical session ID; missing or ambiguous identities refuse interaction. Exact destination, fare, ticket and arrival checks remain unchanged. Aeven Boatman94 was verified with live instance69 on November2.

Travel from a resting character first confirms standing and reads the fresh posture before walking. An uncertain stand prevents movement; it is never treated as an arrived or retried walk.

Port of Shadows return uses the live-verified Retired Captain service: approach360(28,70), unique free “Aeven Port” offer, SeaLiner112, exit14,15 to19(43,58). This complete directed leg composes with ordinary Underworld exits and the existing Josand/Atlantis connection. The ship’s static portal destination coordinates are not authoritative for its selected destination; normal arrival confirmation remains required.

A saved shell hand-in may outlive travel expenses or further gathering. Require the exact fresh Shelldon reward page before recording a new pre-acknowledgment wallet/EXP baseline; persist that baseline and acknowledgment intent before dispatch. Confirm the400Eon/5400EXP reward against it, without giving shells again. An uncertain acknowledgment is never replayed; a confirmed server daily refusal permits a later fresh reward check. If unresolved, retain the exact pending intent and continue independent gathering. Redeem can request reconciliation even below ten shells when a reward is pending. No further shell batch is submitted until that intent resolves.

Shell and pearl rewards share durable pre-acknowledgment accounting in QuestExchange. A fresh quest-specific reward page permits a current balance baseline; unrelated travel, collection or coin holdings do not invalidate it. Startup reconciliation claims only the saved reward and returns to collection, without handing in new batches. A separate Redeem request authorizes additional hand-ins. Offline regression covers changed wallet/coin/EXP balances, no duplicate acknowledgment after disconnect, and startup recovery without additional spending.

Hand gathers can enable the existing baiting option. They use the same mining lure geometry, pursuit history, evasive walking and quarter-health emergency reserve. A fresh native-validated hand approach is required before the lure schedules collect instead of mine; no attack or tool equip is added. Confirmed depletion prevents luring. Interrupted collection intent remains live in memory as well as on disk, and an unchanged pre-attempt positive quantity cannot count as a new refill. Refused hand approaches use the existing60-second refused-path convention. Shared location selection charges the observed duration of failed visits against future revisit budgets, resetting that penalty only after productive work.


Node gathers share `gathering/respawns.py`: server-confirmed depletion and refill
receipts learn separate timing windows for each map/node identity. Batch updates
produce bounded intervals, not invented exact respawn times. Snapshot gaps and
reconnects invalidate stock continuity while retaining learned samples. Unknown
nodes stay unknown. The worker wakes on resource receipts, compares predicted
work time with travel, and can position at a reachable depleted node before its
estimated refill. Tool and hand collection retain their existing health guards;
estimates never authorize a harvest. The dashboard exposes availability,
countdowns, uncertainty windows and sample counts under Node availability.

Hand collection ranks approach travel, route risk and threat exposure together,
using the same exposure weight as tool gathering. It prefers observed stocked
nodes and a native-validated direct
approach with an explicit health reserve. It falls back to the shared mining lure
only when direct approaches are unavailable. Safe waiting positions retain the
stricter threat clearance. A retreat interrupting error reconciliation returns to
recovery inside the same owning FSM instead of terminating the collector.

Hand collection cancels on the first actual HP loss, even with an explicit travel
reserve: unlike ore strikes, the server's collection challenge wait must not hold
the player still through a second burst. Confirmed exhausted hand nodes use the
same immediate departure rule as mining when a guardian is closing. A confirmed
inventory delta in the native action receipt is reconciled before any follow-up
observation, so immediate escape cannot lose the confirmed gain or quarantine it.

Native recovery rejects rest destinations within four tiles of a damage location
for fifteen seconds in the same map/scene. This applies even when the attacker is
absent from the current NPC snapshot, preventing adjacent-tile oscillation during
recent damage. It restricts rest targets, not legal escape paths. An unconfirmed
ordinary walk requires a safe session refresh just as an unconfirmed dash does;
the driver does not repeatedly replay the same unresolved walk in one session.

Hand node arrival is rechecked against terrain-based guardian attack steps: six
steps are required to start the two-second server challenge, and a guardian within
two attack steps cancels a pending challenge before contact. Planning exposes
this clearance through the existing valid approach field, allowing the shared
mining lure to create an opening. A refusal before collection dispatch is rejected
rather than uncertain; an interrupted dispatched challenge stays quarantined.


Gather strategy boundaries are explicit: `planning_section` and
`observation_fields(section)` select the native observation contract;
`respawn_approaches()` filters mode-owned eligibility; `position_step(state)`
executes mode-owned waiting movement. `GatherJob` coordinates forecasting and the
FSM without reading hand quarantine/cooldown fields or ground visited identities.
The shared activity dispatcher delegates positioning to the active strategy.
At startup, a gather keeps an eligible current area; otherwise it compares
configured, map-verified areas by estimated route time from the observed player
position. Catalog order and the preferred area's location do not override
proximity. Paid, unavailable and disabled experimental alternatives do not win.
The interactive autominer/autofarmer launchers first select a target, then a map.
The map menu marks the most configured resource nodes or matching primary NPC
spawn sites as recommended; Enter accepts that recommendation. These are static
capacity counts, not live availability or measured yield. An explicit map choice
restricts the run to that configured area, including after reconnect; it is not
overridden by proximity or idle location switching. `--map` accepts a map name or
ID at either launcher. Existing noninteractive invocations without `--map`
retain automatic location behavior. Map menus include only configured areas;
they do not invent access or validation for additional maps.
The second map-menu option is **Closest to character** (`--map closest`). It
resolves from the fresh character position after login using the same free-route
time comparison for both runners, then binds that selected area for the run.
Tool and hand strategies retain their distinct native safety contracts. Ground
pickup does not position at node coordinates. No additional mode registry or
parallel orchestration loop is required.

Tool and hand gathers share `gathering/collection_attempts.py` for durable
per-node collection intents. An unanswered tool harvest holds that node while
independent nodes remain eligible, instead of forcing a login refresh. An
unchanged positive quantity does not release the hold: it requires an observed
depletion/refill, a newly known positive quantity after an unknown starting stock,
or reconciled fresh-session inventory. A late inventory increase alone never
confirms another node's pending attempt. Broken connections and inconsistent
confirmation/inventory still use the owning runner's refresh policy.

## Stop all playtests

Double-click `playthrough/scripts/kill_playtests.command`, or run
`python3 playthrough/automation/common/session_control.py stop` from the repository root.
This uses the shared launch/shutdown controls, stops this checkout’s local
playtest hosts and farming/mining/daily supervisors, and never starts a login
or build. It leaves unrelated clients and other checkouts alone. Repeated
runs are harmless when nothing is running. Shutdown can take up to 75 seconds
while the character retreats; a failed or unconfirmed stop is reported, without
force-killing the character’s session. The Terminal window waits for Return
so the result remains visible. Agents should use this same entry point when
asked to stop playtests rather than rediscovering processes manually.

Startup and stop-all report whether no existing runs were found or how many playtest/automation processes were stopped. A pending or failed stop never reports success. Dailies execute enabled tasks in their JSON array order; appending a supported task runs it last.


During startup or reconnect, dashboards hide the stale spectator frame and show the current connection status and explanation. Once the owning session confirms readiness, they restore the spectator, including when its port changes. Inventory totals remain last-confirmed values during reconciliation.


## Quest automation

Use `playthrough/scripts/autoquest.command` to select a configured kill quest
and one-cycle or repeat mode. `--quest grotto-cleanup --once` selects one cycle;
`--repeat` continues while the server and configured eligibility allow it.
`--list` and `--check` are offline configuration views. The catalog prints its
unverified assumptions before a live launch. See the [quest contract](quests/README.md)
for composition, progress and durable transaction semantics; validation work is
tracked only in [the playthrough backlog](../TODO.md).

The three user-facing automation launchers are `autofarm.command`,
`automine.command` and `autoquest.command`, all under `playthrough/scripts/`.

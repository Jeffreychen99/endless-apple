# Gathering profiles and explicit targets

The gathering engine uses `playthrough/scripts/gathers.json`, alongside `playthrough/scripts/hunts.json`. Profiles are read once at launch; changing a file does not retarget a running session.

From the repository root:

```sh
./playthrough/scripts/automine.command --list
./playthrough/scripts/automine.command --resource grimite
./playthrough/scripts/autofarm.command --list
./playthrough/scripts/autofarm.command --monster Frog
```

Double-clicking either command asks which target to farm. Noninteractive launches require an explicit selection. Unknown or ambiguous targets fail before replacing the current session. `--catalog PATH` selects another catalog. Monster names and definition IDs are accepted; use the unique `map:definition-id[,definition-id...]` key shown by `--list` when a name matches more than one hunt. A selected monster stays selected through competition, death and reconnect; it is never silently replaced with another monster. Existing per-hunt validation and health checks still apply.

Validate a resource without starting a session:

```sh
python3 playthrough/automation/gathering/launch_mining.py --resource grimite --check
```

Keep one active resource profile per output `itemId`, using the preferred supported collection location. Replace the previous location when a better one is selected; preserve comparisons in run records rather than duplicate menu entries. Multiple verified nodes within the selected location remain part of that one profile.

## Resource fields

The JSON root has `version: 1` and a `resources` array. Catalog loading rejects duplicate `itemId` outputs even when entry names/IDs differ. Each entry contains:

| Field | Meaning |
| --- | --- |
| `id`, `name`, `aliases` | Unique stable selection key, display name and optional alternative names |
| `itemId` | Server-confirmed inventory item to count; e.g. Wood Log498, Iron Ore536, Grimite Ore563 |
| `toolItemId`, `toolName` | Owned tool to equip; e.g. Wood Axe1066 or Rusty Diggy1071 |
| `yieldWeight` | Capacity required for one harvested item, from verified item evidence |
| `mapId`, `mapName`, `mapSha256` | Selected location and SHA256 of its current cached/data EMF; changed or missing maps fail preflight |
| `resourceTypes` | Native tool resource types: mining3/4, woodcutting5/6 |
| `nodes` | Verified node records `{ "id": 7, "x": 51, "y": 8, "type": 5 }`; IDs are map-local server IDs, never renumbered |
| `baiting` | `true` for dynamic threat baiting; `false` for simple gathering |
| `returnStrategy` | `router` for ordinary validated routes; `grimite-corridor` retains the proven Grimite return/ferry handling |

Add another resource by supplying its verified map, exact node IDs/coordinates/types, output item, tool and weight. A node's type alone does not identify its output item, so the engine does not guess that every ore or tree on a map yields the chosen material. Grimite has a live-supported tool profile. Rare Shell has a live-validated ground profile for Atlantis Big Ocean392/item865, with shared routing from Aeven through Josand and post-unlock Captain Scuba travel. Wood and iron behavior is supported and tested with synthetic profiles; their real locations must be verified before adding runnable entries. Do not label synthetic fixtures or inferred yields as live validation.

`baiting: false` removes the lure workflow, not threat protection. Unexpected aggressive creatures still block unsafe approaches and trigger native escape. Gathering completion is reconciled against the selected inventory item before another attempt; uncertain harvests are never replayed. Generic return travel uses the shared verified route catalog and reports unsupported routes rather than guessing transitions. The existing Grimite profile retains its return behavior.

History, pursuit masks, yield and cycle measurements are isolated per resource profile. Grimite retains its existing `playthrough/runs/lotus-mining-state.json`; other IDs use `resource-ID-state.json`, with matching per-resource journal/last-run files. Resource counts, selected tool, node geometry, map, route destination, dashboard labels and bait policy all follow the selected profile. There is no default ore goal or time limit.

## Latest movement changes

A blocked retained bait target yields to a verified ready node within seven walking steps. Lost pursuit checks for that opportunity before repeating acquisition, while retaining reacquisition when no alternative is available. This adds no retry cooldown.

Mining escape prioritizes currently safe learned no-pursuit squares within twelve extra walking steps of the nearest safe destination, favoring the interior of learned areas. New destinations need extra separation; an existing destination stays selected while it still satisfies the live resting predicate and remains reachable. Routes avoid close contact and add a soft cost near threats, allowing lateral detours instead of requiring exposure to decrease every step. Bitmap evidence never establishes safety by itself. Emergency escape remains the fallback.

A healthy miner may hand control back to fresh planning after a quiet, settled half-second with all threats at least five terrain-legal steps from attack range and independent escape routes. The entry/recovery HP target remains separate from active mining cancellation. Active budgeted mining exits only after actual HP crosses its quarter-health reserve; it does not predict the next hit. Explicit healing and safe shutdown cannot use this shortcut. Shutdown retains strict native-confirmed separation.

Checking now reads inventory, player state, threats, resources and approach routes in one native snapshot. Timing diagnostics distinguish the overall check, request latency and native planning time. The planner groups approaches once per check; no retry penalty, cooldown or inactivity deadline is added.

After confirmed harvesting, a known exhausted node with a threat within three terrain-legal steps triggers immediate escape. Nodes with remaining or unknown resources retain their normal handoff. This removes the idle pause in the verified exhausted-and-threatened case; it cannot cancel a hit already queued by the server.

Measured five-minute follow-up: 5 resources, 0 sampled damage, 0 deaths, 37.33 seconds retreating; preceding sample: 4 resources, 116 sampled damage, 0 deaths, 162.025 seconds retreating. Conditions varied. Checking rose from 6.005 to 32.389 seconds because a retained bait focus repeatedly selected an unavailable lure maneuver. Median measured check was approximately 133 ms. Releasing an unexecutable bait preference is the next identified improvement, not included in this deployment. Evidence: `playthrough/runs/mining-bitmap-rest-optimization-20261021.json`.

## Bait feasibility and retained targets

Before committing to bait, the runner asks the native planner for an executable first move using the selected guardian's learned pursuit exclusions. If no move exists, it releases that node's retained preference and replans. An unavailable bait node is excluded only from bait selection during that one decision; its live-safe mining approaches remain eligible. Other ready nodes may be selected at any distance. Each candidate node is probed at most once per decision, and later checks evaluate it afresh. There is no persisted failure penalty, retry cooldown or new time limit.

Execution still observes again before moving. If geometry becomes unavailable after selection, the retained preference is released; a nearby immediate threat still takes the existing native recovery path. Planning and execution share the same observation and threat-mask resolution helpers so feasibility does not use a different set of pursuit exclusions.

Bait escapes now explicitly request `recoveryIntent: "work"` with the current mining-entry threshold. Native recovery may return to planning only when its existing healthy, quiet, settled threat-separation and escape-room checks pass. Ordinary `recover` (or `recoveryIntent: "heal"`) still seeks a safe resting site. Shutdown remains strict. Recovery policy no longer depends on matching a diagnostic reason string. Invalid work thresholds are rejected before escape begins.

Five-minute follow-up after work-recovery change: 7 resources, 0 deaths, 62.038 seconds retreating, 170 sampled damage. Preceding trial: 3 resources, 152.568 seconds retreating. Conditions varied; the new explicit work-escape request was integration-tested but did not occur naturally during this window. Evidence: `playthrough/runs/mining-retained-bait-and-work-recovery-20261021.json`.

Mining-only emergency fallback routing assigns extra soft cost to immediate melee and two-tile contact. It keeps the original exposure route as a fallback, so the preference cannot remove the original escape option. Ordinary approach, bait, harvest and health eligibility are unchanged. In a five-minute comparison, output stayed at 5 resources while sampled damage changed from 187 to 107 HP. Retreat time changed from 89.936 to 36.348 seconds; trial seated healing was 31.564 seconds. Both windows had no deaths. This small comparison has varying NPC/resource conditions. Evidence: `playthrough/runs/mining-damage-escape-comparison-20261021.json`.

## Refused movement reconciliation

Mining travel and approach observations consult the same directed refused-edge memory as hunting. When shared-engine movement has settled at the original position after the bounded reconciliation window, the controller records that exact attempted edge even when nearby enemies prevent a safe external movement handoff. Both travel and emergency routing avoid the edge while its existing temporary exclusion is active. A correction to another tile or an unresolved pending action does not create obstruction evidence. Map changes clear the session memory. This is collision evidence, not a node retry penalty or a no-ore deadline.

The native `mining-route-refused` diagnostic records the actual origin and attempted destination for later audits. If the native host exits during requested shutdown after its terminal notice was already consumed, the supervisor reports the unconfirmed shutdown instead of looping forever; it never invents a safe-stop confirmation.

## Mining state and measurement

Mining tasks use closed dataclass records; bait maneuvers validate approach, draw, circle and verify transitions. Changing guardian focus clears old follow evidence. Travel and emergency recovery share directed refused-edge memory and the same settled-origin refusal predicate. Health reserves and native emergency recovery remain independent of ordinary planning.

Pursuit confirmation happens while taking short legal pacing steps within the selected guardian's chase range. There is no fixed follow wait or 90-second target expiry. A close pursuer takes priority over ordinary planning, and defensive draws avoid steps that reduce existing separation. An unchanged NPC snapshot does not mark a square as unreachable; passive pursuit evidence owns bitmap learning.

Native `mining-damage` records contain observed HP loss, phase, and recent candidate attackers; candidates are not confirmed damage attribution. The Python ledger deduplicates native sequence/scene identities. Sampling can miss simultaneous healing and damage, so compare equivalent sampled totals across older and newer builds.

Read-only, bounded comparison from the repository root:

```sh
python3 playthrough/automation/gathering/observe_mining.py --url DASHBOARD_URL --label unique-baseline --seconds 300
python3 playthrough/automation/gathering/observe_mining.py --url DASHBOARD_URL --label unique-candidate --seconds 300 --baseline playthrough/runs/unique-baseline.summary.json
```

Labels must be new. Evidence is written under ignored `playthrough/runs/`: samples, events, and summary. Use a larger `--seconds` for longer measurements; this tool never stops or controls the miner. The default comparison tolerates small differences, flags substantial output/damage regressions or increased deaths, and requires manual inspection for stalls and incomplete observations. Short windows remain sensitive to guardian position and node availability.

The 2026-10-21 refactor comparison measured baseline2ore/253sampledHPdamage and candidate5ore/51sampledHPdamage over300seconds each, zero deaths in both. Candidate had zero reconnects/observation errors and skipped30pursuit-wait geometry checks.555Python tests and240native checks passed. This is a short-window acceptance result, not evidence of sustained unattended safety.

### Disconnect versus deliberate shutdown

A classified retryable native session failure is distinct from a requested replacement. The supervisor reaps the failed native process before reconnecting and reconciles inventory on the new connection. It does not mark a disconnected session as having safely escaped. If the native process remains alive, normal cooperative escape is still required; explicit stop requests and server notices cannot become reconnect attempts. Structured terminal evidence (failure type, cause and source location, without arbitrary exception text) is retained in the mining journal. Regression tests cover the terminal-event/process-exit race that previously changed a retryable disconnect into a missing-safe-stop error.

### Node-side selection

Guardian clearance is measured at each cardinal standing tile, rather than once at the node. The planner prioritizes terrain-legal attack reach, then standing-tile clearance, then trip cost among eligible sides. Within eight tiles of the node, the native approach rechecks at most twice per second while movement is settled. It may switch to a safer reachable side only when the remaining route is no longer; occupied tiles, portals, refused edges and melee-crossing routes remain excluded. Side changes emit `mining-side-updated` with before/after reach, clearance and route length. Once gathering begins the side is stable.

Per the user's actual-HP rule, an active budgeted mine continues at exactly25percent and stops below25percent (or below a higher explicitly requested reserve). Historical largest-hit size no longer cancels that harvest or its mining approach. Ordinary non-budgeted gathering, initial recovery targets and independent escape routing retain their separate policies.

### Movement without artificial pauses

A blocked walking route returns immediately to replanning/escape; it does not wait for an assumed NPC obstruction to clear. Native movement/attack cadence, unresolved server actions, scene readiness and safe shutdown remain governed by their real protocol/safety conditions. Healing and genuine resource-unavailable states remain observational waits rather than movement cooldowns.

Retreat first seeks the shortest local legal route to separation when any pursuer is within four tiles. Candidates require independent exits. When one observed largest hit would still leave at least25% HP, a local escape may cross one square adjacent to one pursuer; occupied squares, multiple adjacent attackers and a second adjacent square remain excluded. Equally short paths prefer no adjacent contact, then greater separation. Lower-health escapes retain their existing clearance. Healthy travel to rest permits two-tile clearance, uses shortest routes without broad proximity penalties and limits learned-destination preference to two extra steps. If a short escape cannot be established, the prior emergency router remains the fallback. Distant rest/bitmap preferences apply after this immediate escape. Healthy work handoff has no extra half-second hold, and ordinary verified rest has no extra one-second hold; explicit shutdown retains its safety confirmation requirement.

Once the chosen mining side is reached, a guardian approaching during turning or before the first swing does not cancel the active mine by proximity alone. Actual health crossing the requested threshold still ends it. Temporary route failures retain the interrupted node; stale focus on an unrelated node cannot override that identity.

Healthy availability-wait recovery uses `recoveryIntent: "resources"` with the configured resource types and entry HP target. Native recovery observes resource updates while moving and can hand off once a node is available and work separation is safe; reaching a distant resting destination is not a prerequisite. Explicit healing and shutdown do not use this shortcut. Native coverage includes an empty-to-available resource transition followed by authoritative movement settlement and handoff.

Learned rest tiles no longer inherit the high-HP burst requirement used on unknown nearby ground. They require valid masks for every current threat definition, live separation beyond the observed idle danger radius, independent exits, settled posture/movement and the existing damage-quiet check. Closing NPCs invalidate the rest site immediately; native evasion runs independently of the supervisor's healing observations. Candidate selection may use a qualifying learned square without the old fourteen-tile destination gate. Explicit shutdown excludes this local learned-rest shortcut.



## Ground resources

`collect_resources.py` is the resource collection command. The existing automine launcher uses the general command and still requires an explicit resource selection. Tool harvesting retains its planner, lure policy and resource history. Ground collection reuses the same session ownership, Check/Work/Rest lifecycle, retreat/recovery, dashboard, inventory accounting and per-resource history through `ground_resources.py`.

Ground profiles set `collectionMode: "ground"`, null `toolItemId`, empty `nodes`/`resourceTypes`, `baiting: false`, `minimumHpFraction: 0.95`, and `threatRadius: 8` (8–20 supported). All resources default to continuous collection (`--goal 0`, `--minutes 0`). Profile batch sizes and quest hand-in quantities never impose a collection goal. Use an explicit positive `--goal` to stop at that total in the bag. No tool equip, attacks or baiting. Native `ground-resource-check` returns item-definition-filtered ground identities, opaque scene-bound keys and terrain/occupancy/portal/threat-checked approaches and exploration points. `gather-ground` takes the observed key, ground `target`, item definition `index`, approach `x,y` and threat radius; it reuses walk→pickup without an idle gap. Threat changes and damage stop it; it never treats a pickup request as acquired inventory. Eight tiles is a conservative configured exclusion, not a proven Devil Fish aggro range. Ground collection uses only published verified routes, including Atlantis Substation391↔BigOcean392 with arrival clearance. Atlantis unlock quests are not run by the collector.

Uncertain identities are quarantined before dispatch in `resource-ID-uncertain-pickups.json`, retained across reconnect/manual restart, and not retried automatically. A confirmed matching pickup plus inventory gain releases its identity so a later respawn can be collected. Unknown outcomes never become cash or resources. Inaccessible targets are skipped in favor of safe reachable ones; grid exploration retains visited viewpoints until a full reachable sweep finishes, retaining current threat checks every movement step.

`validationStatus: "offline-only"` prevents a normal launch before session replacement or login. `--check` validates configuration/map hash only; it is not a live-safety assertion. An explicitly authorized later bounded validation can use `--allow-unvalidated --minutes 2 --goal 10` while already on map392. **Do not run this as part of the current offline setup.**

Rare Shell's `turnIn.enabled:true` enables the **Redeem shells** dashboard button. There is no automatic quantity threshold: collection stays continuous until a user requests redemption. A click queues one trip after the current action finishes; further clicks are rejected while queued/active. The collector follows the verified392→391 itinerary, observes Shelldon and fresh quest235 choices, redeems all complete10shell batches, then follows391→392 and resumes collection. Leftovers remain in the bag. Each batch requires the shell deduction plus400Eons and5400EXP; the server grants the reward only after acknowledging the choice-free “Thanks a lot for the shells” page. The dashboard counts batches/Eons and time redeeming; collection totals count confirmed pickups independently of hand-ins.

Before each hand-in, `rare-shell-redemption.json` records quantities and phase without dialogue keys. On reconnect the collector reconciles an outstanding transaction and, when the server still offers its verified reward page, acknowledges that fresh page; it never replays the uncertain shell submission. Unsupported dialogue or unconfirmed reward stops with a visible reason and retained checkpoint, rather than retrying indefinitely. Return-phase checkpoints resume the return instead of starting another redemption trip. The button is hidden for other resources. The local token-protected POST endpoint only queues intent; gameplay stays on the existing session owner.


## Resource evidence and mining work

Raw `amount` remains the server/display value. The native resource snapshot also emits
`depleted`: an initial zero in an entry snapshot does not prove a tool node is empty.
An explicit zero resource delta does establish depletion; a positive snapshot or delta
clears it. Travel to a new map clears this evidence. Older hosts without `depleted`
retain their previous amount-based admission in the Python planner. Hand collection also permits unknown quantities and unproven entry zeros, but never explicitly depleted nodes; guarded movement and a fresh pre-dispatch check still apply.

Tool swings keep the existing 1500ms controller cadence and the shared one-second
initial request/two-second challenge reply. Resource evidence does not change timing.
Rewards still require a parsed server reward and a reconciled inventory increase.
Gather summaries retain transmitted strikes and raw remaining amounts, and now
identify safety interruptions and confirmed depletion separately. Window summaries
classify each attempt as confirmed, interrupted, depleted or unconfirmed; accumulated
strikes across interrupted attempts are observations, not a proved server requirement.
The recorded zero-yield/low-health window remains a live verification task.

CHECK, WORK and REST remain the mining FSM states. WORK dispatches to separate harvest,
equip, return and recovery executors; baiting retains its existing phase machine.
Each work payload has required fields appropriate to that action, while mapping access
remains available to the existing baiting/ground-collection consumers. Planning rows
are immutable change keys: unchanged decisions reuse dashboard diagnostics and retain
the thirty-second report heartbeat without repeatedly serializing a comparison JSON.

## Hand-collected nodes

Ancient Pearl is selectable as `ancient-pearl`, `pearls`, or `676` in
`playthrough/scripts/automine.command`. It uses Big Ocean392 nodes3/4/5 at77,52;
9,91;38,98. These match the current cached map and the public item database's
pearl locations; nodes0/1/2 are not pearl targets. No pickaxe is equipped.
The profile is reference-configured, not a sustained live measurement. The
collector retains conservative hand-collection threat/health checks and waits
for refill when all selected nodes are unavailable.

The **Redeem pearls** dashboard button requests Ancient Exchange3208 at Ancient
Collector on the same map. It requires level32 and10pearls, approaches through
guarded walking, checks the current offered quest/choice, and attempts at most
two exchanges per click. A server allowance refusal returns to collection;
no reset time is guessed. Each reward requires the ten-pearl deduction, one
Ancient Coin828, unchanged cash and at least2000additionalEXP. Pending submissions
are recorded before sending in `playthrough/runs/ancient-pearl-redemption.json`;
reconnect or another click observes/reconciles that give instead of repeating it.
Unexpected dialogue is shown in the dashboard and leaves collection running.
Reference acceptance wording is supported; the exact hand-in choice still needs
live confirmation, and a different offered choice is never guessed.
Two BigOcean392 node3 harvests are live-confirmed: inventory0→1, then automatic refill and1→2 during an uninterrupted15-minute destination run. That run had0damage/deaths/reconnects and native-confirmed safe shutdown. Nodes were mostly depleted; longer-term yield and Ancient Exchange hand-in remain unverified. A preceding guarded KelpFish kill took13seconds with0damage; the later harvest does not establish that the kill caused the spawn.
References: [item locations](https://endless-online.info/items/676),
[quest and reward](https://www.eo-guides.com/post/ancient-exchange-daily).

`collectionMode: hand` uses the same collector, launcher, account ownership,
Check/Work/Rest loop, dashboard and safe shutdown as ore and ground pickups.
It requires `toolItemId: null`, `baiting: false`, `returnStrategy: router`,
explicit resource types0–2 and verified map-local nodes. The selected item is
counted from inventory; a type or graphic alone does not establish its output.
It chooses the nearest safe reachable approach among configured available nodes. Hand planning and guarded movement use the same strict threat-radius boundary and route exclusions. It
waits for refills without a tool or attacks, faces and rechecks the live node
after travel, then uses the shared `collect` action. A vanished resource sends
no collection. Unconfirmed collections save an intent beside the profile's run
state and quarantine that node while other eligible work continues. A fresh session with settled unchanged inventory can reconcile a prior no-gain attempt; a fresh positive availability update can supply another opportunity. Changed inventory retains the uncertain record. Pending harvests are observed without overlap; uncertain requests are never silently replayed.

The Egg profile covers all four Aeven Market nests, not a fixed camping tile.
It is initially `offline-only`; `--allow-unvalidated --goal 10 --minutes 30`
permits the explicitly requested bounded live validation. Two additional matching
nests in Farm Basement69 were observed empty; their output is not yet validated
and they are not silently added to the selected map profile. Pokeys Secret67
also has matching assets but is not an established profitable egg route.


### Automatic local ports

Resource collection chooses an available loopback spectator port for each session, including reconnects. The dashboard has its own OS-assigned port and receives the actual spectator port in its status updates. The launcher waits for its own dashboard to report readiness; an unrelated service on8765 neither blocks startup nor counts as a ready playtest. Existing services are left running. A rare bind race uses the existing classified pre-login retry path and a fresh selection.


### Atlantis startup travel

The shared router composes complete verified itineraries with ordinary map links, so NorthEntrance14, Aeven15, Port19 and the Josand approach maps can reach BigOcean392. Ferry legs remain indivisible to preserve destination-dependent ship exits. Missing Boat Tickets are purchased through the existing verified port-shop flow (120Eons each); insufficient funds still stop clearly. CaptainScuba307 offers quest225 “Take me there” after DeepDive188 is complete; the router verifies completed access, uses the fresh offered choice/key once, then confirms391arrival before continuing. It does not rerun unlock quests or replay an uncertain travel reply. Arrival-clearance moves prevent portal bouncing in Josand and Atlantis. The explicit collection timer still starts only after arrival on392. Current Aeven Halloween map fingerprint was refreshed after a full-health live crossing.

Confirmed settled walk refusals may immediately replan from the observed position, at most twice per route step. Pending movement, unconfirmed outcomes and transport replies are never replayed. This covers the live JosandHub288 refusal at14,36 without adding a fixed idle delay.


### Unconfirmed Dash recovery

`dash-unconfirmed` is a typed movement refresh, not a generic same-session retry. The owner confirms safety, closes/reaps the old host and reconnects before reading fresh position/inventory. The original dash is never replayed. Dash is disabled for the remaining run after this failure; explicit `--no-dash` starts resource collection with ordinary walking. Farming uses the same classified refresh and keeps its walking fallback across reconnects. Missing confirmations do not clear the native movement lock or fabricate an arrived tile. Route dash diagnostics now retain origin/target evidence. October23 live stalled bag756 recovered and confirmed further pickups at fullHP480.

### Deferred Rare Shell rewards

A fresh server quest-limit refusal after Shelldon's reward acknowledgment preserves the pending batch and confirmed deduction, returns to the ocean, and resumes continuous collection. Startup retains that deferral. The Redeem shells button explicitly retries the outstanding reward after reset before any further shell submission. Newly collected shells do not invalidate the saved deduction evidence. Unknown reward failures still retain the checkpoint without replaying a hand-in. The server reset time is not inferred from the local clock.


## Shared preflight and status

`launch_mining.py --check --resource TARGET --from-map ID` uses the [shared preflight](../README.md#preflight-and-compact-status). Profile/map, routing and supplied tool/build facts are checked independently; unknown live facts stay deferred. Offline-only profiles still need explicit validation permission and are not silently made ready. Continuous collection publishes compact `playthrough/state/automation/gathering.json` without relying on browser polling. Session ownership, native safe-stop and uncertain-harvest reconciliation remain unchanged.

### Shared quest-usage evidence

Redemption dashboards show confirmed uses for the selected quest over the last24hours, all tracked daily-quest uses, the configured per-quest daily ceiling (when known), and server refusal text. Usage is persisted in ignored `playthrough/state/quest-usage.json`, keyed by write-ahead transaction identity, before clearing the confirmed hand-in. Pearl and Rare Shell flows share this tracking; Rare Shell does not inherit the pearl daily ceiling. Only server-confirmed rewards count. Refusals, clicks and pending submissions do not. This is a rolling observation window, **not** the server day: server reset time, earlier untracked hand-ins and other-client completions remain unknown. These counters never control whether a redemption is allowed.

### Multiple locations

Every bundled gather now has a `locations` list. Each entry supplies `mapId`, `mapName`, `mapSha256`, `nodes` and `returnStrategy`; output item, tool, goals and turn-in identity remain shared. Single-location entries keep their existing behavior. Map adoption happens only after confirmed arrival and revalidation. See the [shared decision flow](../OPERATIONS.md#moving-between-locations).

A fresh connection with verified inventory and no pending harvest reconciles old
collection attempts against the current bag baseline, even if purchases or
redemptions changed the count. Changed counts remain unattributed in the durable
audit and are never added to gathered-this-run totals. Same-session attempts,
unverified inventory and pending harvests retain their holds.

## Optional node clearing

Hand gathers may supply `clearing` with explicit `mapIds`, creature-definition
`monsters`, required `equipment` (`Weapon` and `Shield`), `minimumBuild`
(`MinDamage`, `Accuracy`, `Armor`, `Evade`, `MaxHp`), measured `measuredLossHp`,
`largestHitHp`, and an evidence path. Omission leaves the gather noncombat.
Cotton enables this only on Josand290 for the three individually tested species,
with Saw Blade/Royal Protector already equipped. The collector does not buy or
silently replace gear.

The main flow remains **Check → Work → Rest**. Safe collection takes priority.
When no usable safe approach remains, Check can choose one approved, uninjured
blocker beside a non-depleted configured node. `strategy: isolated-melee` (the
default) requires other known creatures to remain outside the threat radius
around both player and target; the native fighter rechecks this every tick.
Cotton uses `strategy: farmer-melee`, allowing clustered blockers through the
existing farmer fighter and its measured health admission.
The coherent planning snapshot includes the already-known creature roster,
without an additional server request. The arrival check repeats before harvest. Work asks the farmer's existing
native target selector to verify the same identity and uses the same bounded
`fight`/`approachOnly` controls with the farmer’s immediate confirmed-kill handoff. It then returns to Check for fresh resource,
health and threat observations. It never substitutes an unrelated target or
clears a quarantined harvest merely because a monster died.

Isolated clearing starts at at least95% HP and retains the native70% benchmark
reserve plus observed loss and largest-hit margin. Farmer clearing uses the
shared selected-hunt `health_limits` entry/reserve thresholds independently of
the gather’s collection threshold, and retains the worst loss
and hit from all earlier clearing contexts, including failed pack encounters. Exact weapon/shield and minimum measured build must match. Worse
per-build and admission-context fight measurements persist in `resource-ID-clearing.json` through the
shared farmer measurement helper. An unanswered interrupted fight remains
pending and disables further clearing, while ordinary eligible gathering can
continue; no fight replay is inferred from process restart. Failed targets are
excluded for the session; a changed isolation condition may be reconsidered
after fresh observations. Earlier multi-creature benchmark measurements remain
stored under their original context and are not erased by the isolated policy. The dashboard reports combat separately as Fighting.

# Gameplay automation

Reusable code lives here; personal configuration, credentials locations, observations and run reports belong in ignored `playthrough/`.

| Folder | Entry point | Responsibility |
|---|---|---|
| scripts/ | `.command` launchers and their JSON settings | All user entry points together; personal JSON/launchers remain ignored |
| routing/ | [router.py](routing/router.py) | Map discovery, journey planning, transport and travel execution |
| routing/routes/ | [validated-map-links.json](routing/routes/validated-map-links.json) | Verified directed transitions and explicit route examples |
| gathering/ | [collect_resources.py](gathering/collect_resources.py) · [profiles](gathering/RESOURCE-PROFILES.md) | Shared gathering runner, tool/hand/ground strategies, recovery and quest exchanges |
| farming/ | [farm.py](farming/farm.py) · [instructions](farming/README.md) | Generic farming, publication, launcher support and display |
| quests/ | [run.py](quests/run.py) · [contract](quests/README.md) | Quest acceptance, server-journal objectives and reward reconciliation; delegates combat/travel to the farmer/router |
| planning/ | [planner.py](planning/planner.py) · [compare.py](planning/compare.py) | Offline whole-trip comparisons and research queries |
| common/ | Shared modules | Loopback dashboard transport/CSS, exclusive timing, child-process signals, host command construction and guarded composed jobs |
| tests/ | unittest discovery | Offline automation regression checks |

See [Operations](OPERATIONS.md) for launchers, target menus, stopping, status, skipped loot, and offline preflight. This README indexes implementation ownership and capability contracts.

`planning/build_research.py` regenerates personal research tables from existing ignored local source datasets; it requires those datasets and does not download them. The host/controller remain under `tools/playtest/` and reuse the client engine.

Read-only item research: [server-first item lookup](lookup/README.md), with explicit local search/offline modes and receipt timestamps.

## Capabilities and validation

Use this index to find the contract for the operation at hand. Each tool’s documentation owns its behavior and verification limits; update that document when capabilities change rather than copying status tables into leveling guides.

| Work | Contract and evidence |
|---|---|
| Unattended monster farming, publication and recovery | [Farming README](farming/README.md), including [validation evidence](farming/README.md#evidence-to-record-during-hunt-validation). Do not infer banking, purchases or quest orchestration from farming success. |
| Targeted Chicken Feather collection | [Material collector](farming/README.md#locations-and-checks); starts on map 48, stops at a confirmed bag total, and leaves the ranked EXP hunt unchanged. |
| Route planning and resource gathering | [Destination travel](../../tools/docs/PLAYTEST.md#destination-based-travel), [bounded gathering](../../tools/docs/PLAYTEST.md#resource-gathering) and operation-specific run records. |
| Bank transfers | [Physical locker controls](../../tools/docs/PLAYTEST.md#banking-at-a-physical-locker); distinguish verified transfers from an unattended full banking circuit. |
| Composed route/gather/bank jobs | [Job contract](../../tools/docs/PLAYTEST.md#single-dispatch-route--farm--bank-jobs), including supported steps, journal semantics, lack of automatic resume and pending complete live-job validation. The `farm` job step is resource gathering, not the monster farmer. |
| Offline comparisons | [Comparison interface](../../tools/docs/PLAYTEST.md#offline-route-comparison); supplied timing/evidence determines validity. Synthetic examples are not measured character performance. |

Before dispatch, check the selected operation’s documented limits and relevant evidence; inspect code if documentation conflicts. A past live run supports only its recorded build/scenario. New recovery branches need their own verification. Personal evidence may be absent in a fresh clone; absence means unverified, not successful.

Farming and mining keep their own decisions, status models and reconnect policies.
Both consume `common.dashboard`, `common.metrics` and `common.processes`; the shared
modules do not import either job. Farming supplies its default page and activity labels
through small adapters. Mining supplies its own page and labels directly. Dashboard
CSS is a shared asset rather than extracted from another job's HTML. The child runner
owns signal forwarding, stop-before-start handling, cleanup and restoration of handlers;
job-specific readiness checks remain in their launchers.

Directly invoked commands establish the repository namespace at their entrypoint and
use package-qualified imports. Ordinary shared modules never mutate `sys.path`;
imports of shared infrastructure are qualified as
`playthrough.automation.common`. Small root adapters remain at executable boundaries so
absolute script paths work from an unrelated working directory without `PYTHONPATH`.


Routing internals: `planning.py` owns graph/schema/hash checks; `topology.py` derives ordinary portals; `travel.py` executes journeys; `transport.py` verifies tickets/offers; `session.py` serializes host requests; `errors.py` defines shared outcomes. `router.py` remains the public Host/CLI facade. `gathering/actions.py` owns bounded gathering, `routing/banking.py` owns verified physical locker transfers, and `routing/jobs.py` owns composed-job validation/journaling. The public Host delegates to these actions explicitly rather than inheriting a combined gathering/banking mixin. Gathering commands live only in `gathering/`; routing contains no duplicate command entry points.

## Routing and observations

Operational checks and status interpretation are documented in [Operations](OPERATIONS.md#offline-preflight-and-checks). Travel uses terrain-distance estimates and map-version/origin-matched completed timings, with fees as a tie-breaker. See [destination travel](../../tools/docs/PLAYTEST.md#destination-based-travel).

## Shared state and persistence

`common/inventory.py` validates complete bag observations and sums split stacks.
Farmer material goals and gathering/exchange controllers share its distinction
between a known empty bag and unknown or malformed inventory. Exchange verification
indexes one fresh observation once; it does not cache stock across server updates.

`common/persistence.py` replaces JSON through uniquely named temporary files in the
destination directory. Transaction intents, exchange ledgers, quarantine records
and shutdown ownership flush before replacement; routine telemetry can omit the
flush. Failed serialization or writes preserve the old file and clean up temporary
files. These writes replace the separate farmer/miner implementations. Ownership
still comes from the existing process lock and native safe-stop protocol, not JSON.

Mining approach scoring uses the native exposure field when supplied and scans
nearby threats only as a fallback. Farmer routing imports the shared router module
rather than loading a second copy through a file loader.

Composed routes and mixed jobs have no fixed action-count ceiling. Planning terminates through finite graph traversal/cycle detection, including same-map arrival-clearance steps. The optimizer retains a complete supported incumbent when its cost-search budget is exhausted. Relocation failures are emitted once per changed reason to Terminal as well as the private log/dashboard.

## Work limits

Autonomous work has no implicit item-count or hour ceiling. Gathering goals use
0 for continuous collection and otherwise respect the inventory integer range;
durations use0 for until stopped and otherwise must fit the platform timer.
The farmer supervisor owns its requested duration; it starts its native child
without a second, shorter session timer. Legacy explicit gather macros accept
positive caller durations and nonempty validated node lists, without demo-size
ceilings. Loot-goal lists have no fixed item-count limit.

Portal recovery proceeds while each refusal excludes a new confirmed-blocked
portal. A planner returning an already rejected portal is stopped before another
dispatch. Config imports use iterative traversal rather than a depth ceiling,
retaining cycle/duplicate/conflict validation. Memory-retention and optimization
budgets, native contract limits, verified transaction-flow guards and quarantine
protection are distinct from arbitrary ceilings on requested work.

## Reliability and routing contracts

Automation source and tests are tracked here; personal launchers/configuration/state/reports remain ignored siblings. Native hosting and game controls remain under `tools/playtest`. Both phone and Mac apps remain independent of Python automation.

One request owns the response queue. Diagnostic failures cannot kill the reader; reader I/O failures wake waiters with structured failure, and passive progress stays outside the reply queue. Farmer and miner logging share a separate writer, coalescing only passive telemetry and retaining action/safety records. Mining telemetry retains its freshest sample and exposes coalescing counts. Damage deduplication uses monotonic scene/sequence identities rather than periodically forgetting past events. Durable write-ahead JSON syncs both file and renamed directory entry.

Stop/replacement requests preserve native escape ownership. Shutdown deadlines report pending safety; they never authorize force-killing a game connection. The native host routes Ctrl-C and input EOF through its existing safe-stop control and removes its signal handler on exit. Launch preparation is coordinated before building, excludes the current process and its ancestors, and cancels other identified preparation-stage launchers cooperatively. Farmer signal handlers only set cancellation flags; safe-stop writes occur outside the interrupted stdin lock.

Route search removes stale or excluded published edges before comparing alternatives. Settled ordinary blocked portals can be excluded whether published or discovered; uncertain transport/movement is never replayed. Occupied exits clear through verified geometry before reentry. Legacy256-step walk chunks continue only on fresh settled progress, with repeated positions refused. Service fares/ticket units/supply maps live in route data; live plans use owned stock and known completed quest prerequisites. Tickets are consumed across the complete planned journey, not reset at every edge. Execution still verifies fresh actual offers/prices and server outcomes. Missing fare/access facts remain unsupported or explicitly unverified, never invented as free/eligible.

Immutable topology snapshots are cached across calls, keyed by catalog and data/cache map revisions. Final effective-file hashes are checked for every returned route. Cold/warm benchmark of Port19(52,24)→Skywonder154 measured6.85s/0.39s in the audit repair run; this is one offline planning case, not a live travel measurement.

Directed round-trip coverage, including return-arrival connectivity to a specified origin position, is available offline:

```sh
python3 -m playthrough.automation.routing.audit --origin 408:22:8 --destination 154
```

This reports composable map-derived paths and explicit unsupported legs; it never logs in, reverses a ferry by assumption or establishes live hazard safety. The feather collector compatibility command now delegates to the standard farmer's material-goal flow. Native candidate selection considers complete definition/exclusion/item sets; ground-resource planning shares one map-bounded reachability field instead of repeating searches or discarding candidates before reachability. Transaction/dialogue/quarantine protections and per-tick safety budgets remain deliberate safeguards.

Paths are defined in `common/paths.py`. Runtime state and logs remain in `playthrough/state/` and `playthrough/runs/`. Old top-level command/config links are removed; use `scripts/`. Movement implementation and routing data remain in place.

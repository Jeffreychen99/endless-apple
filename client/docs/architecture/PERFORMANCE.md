# Rendering and presentation performance

The CPU renderer remains the reference for original artwork, depth, animation and picking. Measurements below use offline fixtures and the development Mac; they do not establish phone FPS, energy use or live compatibility.

This document describes implemented behavior and reproducible measurements. Unfinished implementation and device validation are tracked in [TODO.md](../../TODO.md). Completed test results belong in scoped evidence and test artifacts.

## Ownership

- `WorldFrameInput` captures session-thread data. `SceneSnapshotCache` reuses entity arrays until immutable record identities change. Live dictionaries never cross the rendering worker boundary.
- `WorldFrameRenderer` owns interpolation, artwork and speech scratch storage. A new scene resets interpolation. `WorldRenderCoordinator` serializes rendering, replaces obsolete pending work, and rejects completed frames from old scenes, map views or inactive presentation.
- `FrameBufferPool` permits at most three outstanding/available frame buffers. Rendering fills the complete target. If native presentation retains all buffers, the coordinator drops an obsolete frame rather than growing the pool.
- `NativeWorldImage` pins a leased buffer and transfers its release to the `CGDataProvider` callback. Retained native images keep the buffer leased. Disposing a C# image wrapper alone does not authorize overwriting its pixels. Failed/canceled/discarded renders return untransferred leases.
- Picking alternates separate buffers so displayed identities are never overwritten by the next worker pass.
- `WorldAssetStore` shares frozen catalogs and source archive bytes while archive owners are alive. Weak file references avoid retaining large archives after the last owner disappears. Decoded caches/aliases remain worker-local; UIKit views share a main-thread archive owner and independently own their native images. The UI owner is removed at world teardown.

## Main-thread work

`WorldHudPresenter` gates durable inventory, equipment, roster, history, chat, class, attribute and experience presentation with typed values. Action readiness and event notices still reconcile on every callback: suppressing those solely because the actor is unchanged can leave controls disabled or lose notifications.

Closed maps retain latest inputs without rebuilding markers/accessibility. Reopening reconciles current data. Static object/exit markers and grid/restricted-tile paths are prepared once per map; camera and entity/resource changes remain dynamic. Visible unchanged inputs reuse the prepared presentation.

D-pad repeats use one due-time timer, including the turn-only window and step cadence. Readiness callbacks may schedule a timer, but never dispatch a step synchronously. Release cancels the timer. Route cadence/progress deadlines use monotonic elapsed time.

The tools spectator requires a frame request within the preceding five seconds to capture/render/encode. Viewer presence never owns, logs in, reconnects or mutates the game session. Returning viewers receive a fresh session capture on the next tick.

## Reproduction

From the repository root:

```sh
client/scripts/dotnet-local.sh run --project client/tests/protocol -- --performance-pipeline-only --assets .local/official-0458
client/scripts/dotnet-local.sh run --project client/tests/protocol -- --frame-pipeline-benchmark --assets .local/official-0458 --benchmark-output .local/artifacts/frame-pipeline-benchmark.json
```

The benchmark alternates100 unpooled/pooled pairs after warmup with Aeven,24 players and a640×700 viewport. One development-Mac run measured1,796,736→4,808 managed bytes/frame (99.7% less); medians14.96→15.53ms and p95 26.64→24.07ms did not establish a consistent CPU median improvement. An independent previous-renderer comparison still matched288 complete RGBA frames and755,136 sampled picking results; the raster-only pooled path measured2,589 bytes/frame in that comparison.

Debug simulator launch `--frame-pipeline-preview` runs the actual coordinator and native retained-image checks using synthetic local data. The world accessibility value reports frame count, render time, native image-assignment time and render-worker allocations. It never connects to an account. `testFramePipelineRetainsImagesAcrossMapAndLifecycle` and `testFrameProfileRetainsImagesAcrossMapAndLifecycle` exercise Map, Home/resume and logout with instrumentation disabled/enabled. Stage measurements include renderer bookkeeping; the benchmark includes pool lease allocation. These are not process RSS measurements.

## Offline scenario profiling

`WorldRenderMetrics` optionally measures scene setup, terrain, picking/entity preparation, world drawing, feedback and lighting. `WorldFrameRenderer` adds motion/camera setup time. The collector is worker-owned and reused; normal frame requests leave stage collection disabled. Instrumentation is checked against exact reference pixels and picking.

The standalone offline profiler shares `WorldFrameScenario` with the native preview. Its scenarios are idle, walking,24 equipped players and24 attacking players with attached original effects. It requires local assets and never creates a game session. Input capture and render-worker allocations are reported separately; pool construction and reporting are outside steady render samples.

```sh
client/scripts/dotnet-local.sh run --project client/tests/performance -- --assets .local/official-0458 --scenario all --samples 120 --output .local/artifacts/frame-scenarios.json
```

One instrumented development-Mac run at390×700 after30 warmup frames and60 samples per scenario measured:

| Scenario | Median render | p95 render | Render bytes/frame |
| --- | ---: | ---: | ---: |
| Idle |6.93ms |7.26ms |1,192 |
| Walking |6.82ms |7.16ms |5,631 |
|24 equipped players |9.64ms |10.35ms |4,592 |
|24 attacking players/effects |16.25ms |17.24ms |9,200 |

Median terrain time was about3.8ms in these scenes; world drawing was about3.1/3.0/5.8/12.4ms respectively. Background development activity was not controlled, so these values are diagnostic observations rather than performance budgets. They are not a before/after speedup, phone FPS or evidence of phone energy behavior. The complete run is retained locally in `.local/artifacts/frame-scenarios-20261019.json`.

## Native preview recorder

The Debug preview accepts optional profiling arguments, for example on an already installed simulator build:

```sh
xcrun simctl launch booted dev.endlessapple.client --frame-pipeline-preview --frame-profile --profile-scenario Effects
```

Scenarios are `Idle`, `Walking`, `Crowded` and `Effects`. Ten-second JSONL windows are written under the app's local `FrameProfiles` directory; its exact path is printed as `FRAME_PROFILE_PATH`. Each window includes CPU render-stage distributions, image-assignment time, assignment intervals, main-run-loop display-callback intervals, assignment-to-next-callback delay, queue totals, managed allocations/heap, available process working-set/CPU counters and thermal/low-power state. Sample lists are bounded and reused. Resign/activate notifications reset partial measurement windows and report a lifecycle-reset count, so suspension gaps are not reported as active frame hitches. Process CPU uses Darwin `getrusage`; resident memory uses self-task `MACH_TASK_BASIC_INFO`. Both native layouts were checked against the installed device/simulator SDK headers. JSON serialization uses generated metadata for AOT compatibility.

All four scenarios emitted validated simulator reports with native resident-memory/CPU counters. The two lifecycle UI checks passed; the saved profiling report confirmed two lifecycle resets and bounded sample counts. Fresh Map/resume screenshots were inspected. Evidence is retained locally under `.local/artifacts/frame-profile-*`.

A display callback is an opportunity to display an assigned image; it does not prove that image reached the screen. Image assignment is not GPU completion. Unsupported process counters are null; thermal state is not an energy measurement. The first window includes warmup. The initial simulator observations used Debug; optimized physical-device measurements are recorded below. Display timing and energy limits also apply to the device reports.

## Measurement limits

A GPU renderer has not been adopted. The earlier desktop measurements establish allocation reduction and local CPU costs only. The physical-device results below establish costs for the synthetic scenarios on one phone, with the stated measurement limits; they do not establish a rendering-backend migration benefit. Validation work is tracked separately in [TODO.md](../../TODO.md#faster-targeted-validation).


## Offline validation

The runner uses a registry of executable suites with named groups. Planning expands every requested group before execution, deduplicates shared suites and validates required assets. It preserves all 83 legacy focused selectors. An extraction audit retained all 523 original assertion source lines; the quest-catalog count fixture was subsequently pinned to inspected 0.4.57/0.4.58 snapshot hashes (228/232 entries), preserving exact counts rather than accepting either count blindly. Composite item/world suites expose disjoint component callbacks so combining focused/default groups does not replay them. Default preserves the former broad set; full additionally includes original-asset routes previously available only through separate selectors.

`client/scripts/test.sh` builds once, executes the selected plan and captures complete output in ignored artifacts. Per-suite wall times and failure/unrun data are saved separately from compilation/Python stage timings. Simulator selection accepts exact method names and explicit unchanged-build reuse. See [setup](../setup.md#offline-validation) for executable commands.

One warm development-Mac quick run completed six suites and 5,582 checks in 0.877s, excluding compilation; the driver measured 44.93s for its build and 1.09s for test-process startup/execution. A broad default run passed all 69 suites in 433.203s (14,882 checks in that run). These are different coverage selections, not a like-for-like speedup. Individual suites still include real waits: party controls 40.8s, text items 22.1s and online players 20.3s in the same validation batch. Remaining timing and virtual-clock work is tracked only in [TODO.md](../../TODO.md#faster-targeted-validation).

The focused dialogue/history plan runs three unique suites, shares the quest-model checks once and passed 202 checks in 21.392s. Six driver/preflight regressions verify one build, default/focused collection selection, retained failure logs, relative paths and invalid UI names; the complete script collection passes 22 tests. Six real-CLI smoke cases cover unknown/empty selections, required-asset preflight, full/feature planning and benchmark/test separation. At that checkpoint the full plan contained 96 executable suites; the complete asset-dependent full profile was not run for this driver change.

Exact-method simulator selection with `--reuse-build` passed both pending-dialogue held movement and rendered Pacy-device tapping in 57.226s, after installing the current app on the simulator. This reuse check is separate from the two fresh screenshot-review passes for those UI changes. No account login or physical-phone update was used. Complete logs/JSON/results remain under ignored `.local/artifacts/`.

An initial current-asset quest run exposed the old fixture's 0.4.57-only count. Independent raw-table inspection found 232 current entries versus 228 in the older table, with the tested names/rewards unchanged. The failure report retained the failed suite and listed picking as unrun; no passing asset result is inferred from that attempt. The reviewed fixture now selects the exact count by the known table hash and rejects unrecognized snapshots.

After that fixture correction, quick plus the focused current quest/picking asset checks passed all eight selected suites (5,597 checks), with a 16.50s rebuild and 1.48s protocol stage. The expensive all-map asset suite remains outside this focused verification.


## Deadline fixtures, change selection and local review budgets

`RechargedWorldState` accepts an optional per-instance `TimeProvider`. Its default preserves `Environment.TickCount64` and normal `Task.Delay` behavior. Fixture injection controls both the monotonic clock and scheduled session/movement/transition/pickup wakeups; production deadlines are unchanged. The manual timer queue advances exactly to due times, supports periodic/canceled timers and supplies an explicit rearm barrier so async continuations cannot race later advancement.

Skills, party request/leave and party-acceptance timeout/malformed-response cases advance through just-before and at-expiry boundaries. Prepared self-use cancellation cases advance through the preparation boundary and beyond the canceled dispatch; the successful300ms case retains real scheduling. Refusal, malformed/stale inputs, replacement, interruption, uncertain writes, reconciliation and no-replay checks remain. All four suites emit named scenario costs with `real`/`virtual` clock labels in suite timing JSON. These52 session scenarios are separate from cheap metadata/parameter comparisons.

Comparable summed suite times for Skills + party controls + prepared self-use were57.159s before conversion (168/116/1590 checks) and0.789s afterward (169/118/1601 checks, before subsequent casting checks). The baseline runner total was57.189s; the post-conversion four-suite run, including party acceptance, totaled0.841s. Party acceptance additionally passed in0.025s. No production timeout was shortened. Evidence: ignored `deadline-before-virtual-time.json` and `deadline-after-virtual-time.json`. The shared-clock full regression passed96/96 suites,37,570 checks in467.2s, including465 maps and8,790 scenery resources. This full run preceded final casting additions; the subsequent targeted skill/render checks cover those additions separately.

`validate.py --changed-path PATH` (repeatable) and `--changed-from REF` provide conservative protocol-suite inference. Only reviewed test-local areas narrow to their suite plus runner regressions. Shared engine, scheduler, app/UI, unknown/deleted paths and empty changes choose full. Git selection includes both rename endpoints and untracked files; current repository restructuring consequently selects full. Explicit suite/profile/full choices take precedence. This infers protocol coverage only; UI changes still require their relevant simulator methods. The complete Python driver/preflight collection passes27 tests.

Stage JSON categorizes compilation, protocol and Python execution. UI stage JSON separates app compilation, installation, simulator startup and simulator tests, retaining complete logs for every command. `ENDLESS_UI_DERIVED_DATA` allows an independent simulator test-build directory. Suite timing includes process-internal execution; driver protocol timing additionally includes process startup. Asset/model suites remain individually visible: the full current asset-render check took5.582s, while named scenario costs attribute real request/preparation waits independently.

Initial local review budgets below are generous investigation thresholds, not CI gates or guarantees. Compare the same coverage, asset snapshot and build mode; do not compare the old default against full or infer speedup from assertion counts. Cold SDK/asset preparation is outside these warm-development observations. Concurrent development was not controlled, so crossing a threshold calls for attribution before changing coverage.

| Change/check | Observed cost | Initial review budget |
| --- | --- | --- |
| Small Skills test edit, build plus inferred runner/Skills |3.20s build +2.49s process (0.353s suites) |10s total warm |
| Shared clock change, full current-asset protocol coverage |11.15s build +467.83s process |600s warm; retain full coverage |
| UI, optimized app already installed, one Map/Home/logout method |1.54s simulator startup +69.73s test command |90s reuse; report app build/install separately |
| UI, final Debug build/install plus the same lifecycle method |55.17s build +3.66s install +0.85s startup +53.77s test command |150s warm total |

These budgets describe local feedback cost, not app runtime. The old57.159s deadline subset exceeded the small-edit budget by itself; the converted subset no longer dominates it. Remaining slow suites are individually attributed in the full report (board writes30.96s, remaining-world27.94s, fight25.44s and session flow25.11s); no scenarios/assertions were removed to reduce totals.

## Optimized offline profiling builds

Build the same synthetic preview with `-c Release -p:EnableFrameProfiling=true` for the desired iOS runtime. `FRAME_PROFILE` retains the recorder and offline preview under trimming/AOT; this build always opens offline before any remembered-account/diagnostic sign-in. It accepts `--profile-scenario Idle|Walking|Crowded|Effects`. Ordinary Release builds omit these diagnostic paths. Signed device builds reuse existing signing assets and never create profiles/certificates.

Both Release simulator and signed ios-arm64 builds passed with0warnings/0errors; the latter completed native AOT/signing. The optimized simulator Effects run produced bounded JSONL windows with valid process counters, and Map/Home/resume/logout passed in a retained simulator test. Fresh Map/resume screenshots were separately reviewed. Ten post-warmup windows had median-of-window render medians6.568ms and image-assignment medians0.233ms; background builds/tests were concurrent. These are optimized simulator observations, not a controlled Debug/Release comparison, real delivered FPS or phone energy measurements. Reports/builds are retained under ignored `.local/artifacts/optimized-profile-*` and `.local/frame-profile-release-20261019.app`.

## Physical iPhone results — October 19, 2026

Explicitly authorized installation and launch succeeded over Wi-Fi on an iPhone17Pro running iOS26.6.2. USB is not required for a reachable Xcode-paired phone. These measurements use the signed Release/AOT offline profiling build, original local artwork and synthetic actors. No account login was made. Low Power Mode was enabled throughout and was not changed. There is no matched pre-optimization phone baseline, so these results establish current costs, not a measured phone speedup.

Each of Idle, Walking and Crowded ran for60seconds; Effects ran for320seconds. The table excludes the first warmup window and partial windows. Render and image values are medians of complete ten-second-window medians; the tail column is the largest window p95, not a pooled p95. CPU is percent of one core.

| Scenario | Complete windows | Render median | Largest window render p95 | Image assignment median | CPU median | RSS range |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Idle |4 |4.075ms |4.341ms |0.244ms |16.1% |390.1–390.3MiB |
| Walking |4 |3.999ms |4.422ms |0.250ms |15.9% |391.8–392.6MiB |
| Crowded,24 actors |4 |6.459ms |7.123ms |0.210ms |22.6% |447.4–448.2MiB |
| Effects,24 attacking actors |30 |10.211ms |12.963ms |0.191ms |33.5% |148.2–466.2MiB |

Every recorded window reported nominal thermal state. All four final queue totals had zero replaced requests, pool drops and discarded frames. Image-assignment intervals had typical medians34.33–34.37ms; display callback medians were16.669ms. The largest Effects window p95 assignment interval was40.12ms, while its display callback p95 stayed at or below16.714ms. These are assignment/callback observations, not proof of delivered FPS or GPU completion.

Effects contributed300.51seconds of complete active measurement windows. Its lifecycle-reset count changed from0 to2 during capture; the recorder discarded partial windows around lifecycle changes. RSS dropped from466.2MiB to168.2MiB around that change and later to148.2MiB. The run therefore does not establish uninterrupted foreground operation, a memory-leak result or long-duration thermal equilibrium. Typical Effects stage medians were1.982ms terrain and8.075ms world drawing. Render allocations were about19.0KB/frame, versus2.2KB idle,2.2KB walking and16.1KB crowded; these are render-thread managed allocations, not total app allocations.

Apple Power Profiler attached to the Effects process for240seconds. Its save operation exited with signal5. Importing the retained raw `trace-data.atrc` with the same template recovered a242.327second trace; its thermal table confirms nominal state for the entire capture. However, system-power, process subsystem-impact and raw power-metric exports contain zero rows. Energy consumption is **unavailable**, not zero. Instrumentation overlaps the Effects samples, and background device activity was uncontrolled; the figures are not an isolated battery benchmark. The energy-measurement and conditional GPU backlog items were retired at the user’s request; this does not establish an energy result or GPU benefit.

Current CPU timing leaves substantial room within the approximately34ms assignment cadence, with no observed render-queue pressure. That evidence does not establish a useful GPU migration bottleneck, so the conditional MonoGame prototype is not triggered. Energy benefit remains unknown. The CPU reference and its parity tests remain authoritative; no GPU benefit or migration has been claimed.

Profiling previews temporarily disable only the app's idle timer, restore the prior setting on disposal, and automatically cancel after ten minutes. Manual locking/backgrounding still suspends presentation; user Auto-Lock and Low Power Mode preferences are unchanged. Each run file is created immediately so empty/suspended runs cannot be confused with prior reports. Bounded captures stop on insufficient active samples instead of continuing a relaunch loop. The final Effects process was explicitly terminated successfully after capture; no automation is still reopening the app. The installed app remains the offline profiling build.

The keep-awake/empty-file changes passed signed Release device and Debug simulator builds with0warnings/0errors. Map/manual Home/resume/logout passed in53.10s (startup0.80s); separate fresh screenshots were reviewed. The complete Python device/validation script collection passes27 tests. Evidence is retained locally under `.local/artifacts/phone-profile-20261019/`: `release-verified/*.jsonl`, `release-verified/summary.json`, successful `release-verified/stop.log`, build/UI logs, the original and recovered trace, table exports and recovery logs. Diagnostic archives remain ignored because they can contain device/system metadata.


### Guarded reuse and session fairness (October19)

Opt-in `--reuse-build-if-current` stores a content fingerprint after successful compilation with stable inputs. It covers shared engine/controller/test inputs, ancestor SDK/build/NuGet configuration, generated restore imports/assets, managed SDK launcher/identity and build-related environment, and all runner output files. Changed/missing proof or outputs cause a build. Source edits during compilation leave no reusable proof. This reduces redundant compilation without removing assertions or reusing test results; explicit `--no-build` retains its caller responsibility. External SDK/package changes outside those covered inputs still warrant an ordinary build.

One focused unchanged runner/flood-regression invocation took0.23s for the test process and skipped its preceding10.83s compilation. The same117-check dialogue suite measured11.037s before and0.764s after replacing silent/mismatched/malformed/walking timeout fixtures with a controlled clock. These are local warm development observations, not phone performance or guaranteed timings. The timeout duration, dialogue grace, packet handling and assertion count are unchanged. A separate silent abandonment fixture also uses that clock. Both P0/P1 bundles deduplicate shared suites; complete reports remain under ignored artifacts.

The shared session loop rotates among ready socket input, queued commands and movement/transition/pickup/tick deadlines. Queue readiness is checked without pre-consuming an input, so a channel continuation awaiting a background thread cannot hide already-queued controls. The bounded queue retains the old effective two-command capacity (formerly one prefetched plus one queued); movement-generation reservation still permits only one current unsent step. Scene replacement drains queued work and rearms stale readiness. One reader/single writer, server-authoritative position and recovery deadlines remain unchanged. A fragmented encrypted fixture buffers1000 updates and requires movement dispatch within six received updates; ready-work rotation is also checked independently. This establishes the scheduling mechanism, not the cause of the historical long-session stall.


On the final validation-driver guard, an unchanged runner/scheduler/NPC-attack plan reused compilation and completed843 checks in0.30s of test-process time. Fourteen driver regressions cover content/output invalidation, lowercase NuGet configuration, build environment, missing managed launcher/output, edited inputs during compilation and failed-build proof removal. A full offline checkpoint passed72 suites/21,135 checks in384.20s of process time plus the three Python collections; later localized NPC/target/transition refinements were checked with their focused suites. This broad run is a regression check, not an iteration profile or a current-server playtest. A simulator run also spent over200s in launch/idleness for one passing test; smaller focused checks should not be described as eliminating platform startup/quiescence costs.


## iPhone update payload and stage timing — October20

The local updater's unchanged signed build measured6.20s, and a read-only successful physical-device check measured3.20s. These do not measure the reported two-minute installation. The original signed Debug app occupied499MiB, including393.8MiB of original EGF artwork.

`PackedGraphics.targets` replaces only iPhone-bundled EGF transport files with cached gzip copies under the same resource names. `pack-iphone-graphics.py` hashes inputs and cached outputs, atomically replaces changed files and verifies complete decompressed equality before caching. All30 bundled archives total30.6MiB compressed instead of393.8MiB. The signed phone app occupies136MiB (about73% smaller); build/cache files and source graphics remain outside the bundle. No artwork is removed or resampled.

`EgfArchive` recognizes packed files at load time and inflates into one bounded original byte array. The shared `WorldAssetStore` retains the existing weak archive ownership and owner-local decoded sprite caches. It accepts ordinary raw desktop archives as before; steady rendering uses the same decoded bytes/pixels and does not inflate every frame. Inflation is bounded to128MiB per archive; malformed sizes and truncated streams fail. Warm memory use is not reduced, and cold inflation has a CPU cost.

`iphone-device.py update` owns preflight/build/install/launch stages in one process, prints heartbeat progress every10s, and saves timing-only JSON even on failure. A check at most15s old can cover a short build, avoiding duplicate discovery; long builds and explicit4016 recovery recheck. Existing bounded retries, uncertain-install stops and separate launch-failure reporting remain. The double-click shell entrypoint still loads existing local signing settings and never creates/revokes signing assets.

Physical installation timing remains unmeasured for this change; no phone update was performed during optimization. The smaller bundle is a measured payload reduction, not a claimed end-to-end wireless speedup.

### iPhone maintenance profile and bounded packaging — October20

Two successful signed incremental device builds (no installation), with no SDK
lock wait, took11.545s and6.842s wall time; MSBuild reported10.93s and6.14s.
In the second run, graphics cache verification took1.798s, Spotlight notification
1.499s, managed assembly computation0.669s, SDK discovery0.634s and signing0.114s.
These are overlapping target timings, not additive phases. Earlier wall samples
29.48s/45.42s included shared-build-lock waiting and do not measure compilation
regression. No phone-transfer or live gameplay latency measurement is implied.

Warm graphics verification now streams SHA256 in1MiB chunks, instead of allocating
whole original/packed archives. Source and packed hashes are both still checked;
changed or corrupt archives repack through the same lossless verification path.
A local whole-manifest comparison of the former warm algorithm against the new
script measured maximum resident memory227,938,304→35,639,296bytes
(217.4→34.0MiB, about84% lower). Individual elapsed samples3.39s and1.44s are
indicative only; earlier concurrent samples varied, so there is no established
end-to-end update speedup beyond the previously measured package-size reduction.

Evidence: `.local/artifacts/iphone-build-profile-1792538766355470000/`, including
per-target/task JSON, full build logs, cache-memory samples and regression output.
The profiler records lock contention separately from MSBuild elapsed time.
The unified regression entry point is documented in [setup](../setup.md#iphone-maintenance-regression-pass).

## Bounded terrain reuse and strict codec allocations — October20

`TerrainFrameCache` retains at most one8MiB terrain image per rendering worker. It captures only after an identical viewport repeats, avoiding a pixel copy on every moving-camera miss. Its key includes map/archive identities, exact camera, dimensions, zoom and animation phase. Travel/resize releases the old map image; oversized views release the cache. Time-varying scenery distortion bypasses it. Cache bytes are private and copied into the normal frame before dynamic scenery, actors, feedback, lighting and picking. Returned frame mutation cannot corrupt the cache. This adapts EndlessClient's ground render-target idea without a full-map bitmap or MonoGame dependency.

Original-map comparisons cover maps1/15/1331, three scales and three animation phases, repeated hit/miss frames, fractional camera moves/resizes, animated distortion, moving actors and sampled picking. These establish exact current CPU-render behavior preservation. The paired stationary-frame timings are printed by `terrain-cache`; moving cameras retain normal rasterization. Measurements are development-Mac diagnostics, not phone FPS, battery measurements or a guarantee for every scene.

`EoWire.WriteNumber` writes into caller-provided spans without allocating. Array-returning encoding now allocates only its requested output, and `Frame` builds the prefix/body in one allocation. Existing session packet and stat-vector builders use the bounded writer. An independent100,000-call two-byte encoding comparison measured3,200,000allocated bytes versus6,400,000before this change; a width-adapted upstream SDK also allocated6,400,000. Malformed-input rejection and zeroing of sensitive session buffers remain unchanged. The codec boundary tests and pinned Python vectors run offline.

Reproduce focused checks with `client/scripts/test.sh --suite reuse-boundaries,wire-faults,terrain-cache --assets .local/official-0458`. `SyntheticPeerStream` replaces duplicated Skills/scheduler peers and exercises fragmented/coalesced frames, EOF, reset and cancellation; existing virtual-clock movement deadline/correction fixtures remain the authoritative session tests.


October 20 integration probes: 100,000 two-byte number encodes allocated 3.2 MB
versus 6.4 MB for the prior width adapter. On a synthetic open 100×100 map,
the shared fixed-target A* route used 394 traversability checks versus 9,999
for the prior BFS, retaining a 198-step optimal route. A paired stationary Mac
full-frame sample measured about 4.22 ms without terrain caching and 1.23 ms
with it. These are diagnostic workload measurements, not phone FPS or battery claims.
Evidence: `.local/artifacts/upstream-integration-20261020/`.


## Retreat search snapshot — October 21

`PlaytestRetreat.Direction` reuses `WorldMap.PortalAt` and its existing immutable-map
metadata index instead of rescanning portal lists or building a second index.
Exposure is stored alongside visited-node costs, with no separate cache dictionary.
These exposure values are discarded after the search; changing threats are visible
on the next call. Occupancy, refused edges and door/terrain checks remain authoritative.
A legal adjacent zero-exposure tile returns immediately: its cost of one is already
the minimum possible escape cost. Other multi-goal escape selection is retained.

A retained offline comparison matched the previous first direction on 150 synthetic
20×20 maps with obstacles, portals and a refused edge. A paired Release probe on
a fully explored 50×50 map with 40 portals and 16 synthetic threat calculations
measured median 8.0471 → 5.5112 ms (10 measured searches after two warmups per version),
1,388,021 → 222,501 allocated bytes/search, and 12,101 → 2,460 exposure calls/search.
This is about 32% less search time, 84% fewer allocated bytes and 80% fewer exposure
evaluations for that workload, not a measurement of normal farming throughput.
The test-only previous implementation and probe are retained under ignored
`.local/artifacts/refactor-20261021/`.

A short adjacent-exit probe, measured in 1,000-search batches with two warmup
batches and ten measured batches per version, improved from 0.0045264 to
0.0021766 ms/search and 1,616 to 520 allocated bytes/search. These microsecond
measurements are workload-specific and do not establish farming EXP/hour.
Earlier eager-index prototypes regressed short searches and were discarded.


## Packet output and bounded hunt searches — October 21

`RechargedSession.Packet` writes the frame prefix, identifiers, sequence and payload
into the final output array, then transforms the body in place. Failed construction
clears the output; login retains its existing encoded credential/payload cleanup.
Movement, ghost movement, attacks and facing use stack-backed scalar payloads.
The public transformation helper remains available for decoding and diagnostics.
Production walking and attack calls each allocate32bytes (the returned small array)
after warmup, measured over100,000calls using the current managed Debug engine.
The independent oracle matched1,000current walk payloads, frame lengths and sequence
rollovers. Existing golden-byte suites cover both supported dialects and other requests.
This reduces allocation/copy work, not server pacing or damage limits.

Exploration now ends its distance field at the same24step horizon already used by
destination filtering.250synthetic obstacle/directed-edge scenarios matched the prior
32step search. On the open100×100 fixture after100warmups,1,000searches per version
measured0.2150→0.1256ms/call,388,212→242,392allocated bytes/call, and2,112→1,200
traversability checks. These are development-Mac workload samples, approximately42%
less time,38%less allocation and43%fewer checks; they are not phone FPS or EXP/hour.

Secondary-detour selection shares one two-step distance field for all approaches
from the current player position. The previous policy accepted only approaches
shorter than three steps. Candidate order, strict improvement and onward primary-route
checks remain unchanged. Longer idle secondary hunting still uses its existing route
search. No overall throughput gain is claimed for this change.

Reproduction source, exact production hashes and measurement metadata are retained
under ignored `.local/artifacts/performance-consolidation-20261021/`. The engine
assembly is under `bin/sdk-8.0.204/Debug/net8.0`; older unscoped output is not a valid
benchmark of current code. No live session or physical-device installation was used.


## Shared nearest/preferred selection — October 21

`WorldPathfinder.NearestGoalRoutes` resolves the nearest goal and an optional preferred
goal in one BFS. It preserves cardinal traversal order, minimum ID on shared goal tiles,
independent preferred identity on those shared tiles, and directed traversability.
Ordinary `NearestGoal` delegates to this implementation without a preference and still
returns at its first reached goal. Hunt selection reuses capped definition/exclusion
sets and materializes candidates only when a committed target cannot be retained.
A selected secondary identity goes directly to the final attack-position A* rather
than another selection BFS. That final A* remains necessary to preserve its tie policy.

A comparison against the retained previous implementation matched nearest and preferred
results across 300 synthetic cases with walls, directed edges, overlapping goal tiles
and absent preferences. On an open 50×50 map with two distant goals, 500 Release calls
after 100 warmups measured 0.2658→0.1042 ms, 11,216→4,984 allocated bytes, and
4,834→2,497 edge checks per selection. These are approximately 61% less time,
56% less allocation and 48% fewer checks for that workload, not measured EXP/hour
or phone battery improvements. Concurrent development was not controlled.
Reproduction sources and metadata are retained under ignored
`.local/artifacts/consolidation-finish-20261021/`.

Dashboard transport, unchanged CSS, exclusive activity timing and launcher child/signal
ownership are shared under `playthrough/automation/common`. Job-specific status pages,
readiness and reconnect/stop decisions remain separate. Both resulting dashboard HTML
strings are byte-identical to the pre-extraction versions; no visual redesign or
additional polling is introduced. Chest request identity/sent/deadline state now uses
the same `PendingWorldAction` helper as bank and locker while preserving its distinct
shared-content and uncertain-transfer semantics.


## Position scoring and mining orchestration — October 21

Hunt positioning now selects coarse-area representatives and adjacent attack tiles
with single-pass comparisons, retaining distance/X/Y tie order, last positive sighting
per identity, and the existing 24-source/15-candidate bounds. Directed distance fields
remain independent per candidate. Against the retained previous implementation,
500 comparisons across randomized directed obstacles, duplicate sightings, weights
and visited areas returned identical results.

A synthetic open 50×50 Release workload (20 warmups, 300 measured decisions) measured
exploration at 132,934→70,113 allocated bytes and 0.0786→0.0635 ms per decision.
Cluster selection measured 2,303,081→2,140,993 bytes and 2.0938→2.1293 ms; its CPU
result does not establish a speedup. Allocation fell about 47% and 7% respectively.
These development-Mac samples do not measure gameplay throughput or phone FPS.

Mining memory synchronization uses pursuit revisions rather than serializing the
bitmap dictionary to detect changes. Only accepted synchronization acknowledges a
revision. Routine telemetry/healing writes coalesce over five seconds; new pursuit
blocks, guarded-node/contact evidence, larger hits, completed cycles, explicit safety
saves and shutdown bypass the routine interval. Atomic replacement is retained and
failed writes retain pending evidence. Baiting and return-route execution are separate
modules; CHECK/WORK/REST remain the only FSM states. No policy or dashboard redesign
is intended.

Offline validation passed 513 Python automation tests, the spectator frame test, and
four C# suites/10,308 checks (positioning, reuse boundaries, fight, playtest routing).
Evidence and comparison sources: `.local/artifacts/positioning-mining-cleanup-20261021/`;
C# logs: `.local/artifacts/validation-1792612327246213000/`.
No game session or physical-device installation was used.


## Dynamic scene culling and mining decisions — October 22

The renderer rejects invisible bodies, props, effects and ranged-trace tiles before
scene sorting. Bounds use cached DIB dimensions, current actor pose, interpolated
position, elevation, scale and the same rounded viewport transform as the blitter.
NPC bounds cover all forty frames plus quest/sleep markers. Actors already anchored
inside the viewport skip extra bounds preparation. Mounted actors and owners with
attached effects remain conservatively included. Idle animation, feedback, lighting
and effect-emission updates still see the full scene; culling never removes actors
from gameplay state. Worker-owned list capacity follows the previous visible count.

The original MonoGame client keeps per-entity renderers/draw areas. This adaptation
uses our existing software compositor and original artwork rather than importing a
second renderer or classic protocol handler. Current resource-adapter fixtures also
cover ambiguous entry zeros separately from explicit depletion updates.

A warm Debug test-harness sample on the development Mac, with original artwork,
200 synthetic actors and 200 NPCs in a 320×320 viewport, measured:

| Workload | Before | After |
| --- | --- | --- |
| Sparse scene CPU median | 2.780 ms | 2.571 ms |
| Sparse scene allocation/frame | 443,832 bytes | 424,248 bytes |
| Sparse scene entities sorted | 400 | 93 |
| Crowded scene CPU median | 11.265 ms | 11.066 ms |
| Crowded scene allocation/frame | 443,832 bytes | 443,832 bytes |

Each renderer sample uses ten warmups and fifty measured frames. The sparse fixture
shows about8%less CPU and4%less allocation; the crowded result does not establish a
meaningful CPU change. These are workload measurements, not phone FPS or EXP/hour,
and concurrent host activity was uncontrolled. Reproduce through the existing
`--map-render-benchmark --assets .local/official-0458` test executable mode.

Mining plan reporting compares immutable planner rows and a copied focus key, reuses
unchanged diagnostics for the dashboard, and keeps the thirty-second log heartbeat.
A twenty-row unchanged-decision workload, including fresh row construction, measured
0.14020→0.08587 ms/check (five samples of1,000checks), about39%less elapsed time.
The no-change path performs no diagnostic JSON serialization. Required-field work
payloads and separate harvest/equip/return/recovery executors preserve CHECK/WORK/REST.
All hunt-launch inputs now resolve/validate/normalize through one function; duplicate
initial map hashing is removed while later live-entry revalidation remains.

Pixel/picking comparisons include motion, attack/casting/chair poses, oversized NPCs,
items, traces, scaled views, attached effects, shake and distortion. A terrain fixture
now uses one presentation timestamp for both images, finite local-prop fixtures render
within their declared lifetime, and dynamic distortion bypasses static terrain caching.
Evidence and reproduction sources: `.local/artifacts/oct22-performance-refactor/`.

## Action latency and deterministic timeout checks (October24)

Debug iPhone launches may enable `--action-latency`; the tools host accepts the same explicit option. Normal sessions leave `RechargedWorldState.ActionLatency` null. The diagnostic keeps at most32samples containing action kind, scene revision, monotonic input/dispatch/write-completion/server-confirmation/presentation timestamps and lifecycle outcome. It records no credentials, chat, packet payloads or inventory. Tools can read `observe` section `action-latency`; `recovery` exposes typed session requirements separately.

Frame inputs capture confirmed movement/attack sample IDs. Only the presentation callback marks those IDs, so discarded or superseded render work cannot claim presentation. The timestamp means the first presented frame carrying that captured confirmed state; it does not prove that an offscreen target's damage pixels were visible. Current replies contain no input ID: tracing correlates only one outstanding sent action of the matching kind/scene and leaves ambiguous outcomes unpaired. Scene replacement marks unsent samples canceled and unresolved sent samples uncertain. This instrumentation never authorizes a retry, changes cadence, predicts damage or owns the session.

Timeout scenarios in text-item, online-player and locker fixtures now use the existing injected `TimeProvider`, retaining packet, stale-scene, no-replay and inventory assertions. The same seven focused executable suites retained901checks; one development-Mac comparison fell from21.115s to0.810s of suite execution, excluding compilation. That reduction removes deliberate test sleeps; it is not a claim about phone FPS, network speed or farming throughput. Real-time integration bounds remain in place as a harness failure safeguard.


## Hidden views — October24

The render coordinator now checks eligibility before renting a frame buffer/rendering as well as before presenting. A synthetic 1,000-request ineligible-view test proves no renderer invocation, presentation or pool drop. Native scene suspension already prevents normal hidden queues. Spectator JavaScript now suppresses requests and bitmap presentation in a hidden tab; 120 scheduled hidden refresh iterations generate zero requests/draws, with normal refresh restored afterward. Server render/PNG work uses the existing five-second viewer expiry, so it may finish outstanding work before pausing. Mining/farming dashboards each skip 60 hidden updates in the browser harness while retaining all 61 startup/periodic owner heartbeats. These are deterministic avoided-work counts, not live frame-rate or ore-rate measurements. No private per-viewer camera or drag-to-pan is reintroduced.


## Timeout fixture and route cleanup — October24

The same ClassReset, BoardWrite, TrainerLifecycle and SessionFlow suites totaled 95,548.288 ms in the prior default run (`validation-1792872486065479000`) and 168.130 ms after virtual-time conversion (`validation-1792873832574816000`). This excludes compilation and keeps every fixture mode; assertion totals can vary with callback counts and are not scenario counts. The separate GlobalChat silence/close flow is virtualized too. Three duplicate byte-stream peers were replaced by the existing fragmented synthetic peer. Real movement/cadence integration coverage remains; no gameplay timer is shortened for tests.

Complete inspector paths now use one A* search. Across 200 seeded directed/weighted cases, full-path callback counts equal a single ordinary route query, with matching first direction/cost and legal ancestry. This is a bounded offline planning improvement, not a live routing throughput claim.

Slow-write regressions delay the actual session transport 4,500 ms, then check every 100 ms virtual tick up to the unchanged 7,000 ms Dash or 10,000 ms roster response deadline. The full response budget starts at write completion. Missing responses expire once, preserve uncertainty/previous roster, and send exactly one request. Dashboard transport regressions cover overlapping updates, request abortion/recovery, hidden heartbeats, same-port session changes, changed ports, terminal/resumed frames and explicit close.

Item-use fixtures now share a tick-by-tick virtual session pump and the existing synthetic stream. All ten item-use suites retain their transaction/effect assertions and complete in 0.29 seconds in the focused run (`validation-1792885779739227000`), excluding build and packet-layout validation. The pump advances only after the next session timer is installed and waits for each tick; a bounded virtual duration and real harness cancellation catch fixture stalls. Production item-use timing is unchanged.


## Client scrolling, effect grouping and route allocations — October 24

The native/shared renderer now reuses worker-owned scene/motion scratch collections and a local-player presentation view; attached-effect grouping rebuilds only when snapshot contents/order change. Optional artwork misses are cached by resolved raw identity with a 4,096-entry cap. A* retains a bounded, exception-safe workspace per thread and isolates callback re-entry. Scrolling ground uses an 8 MiB canonical chunk cache in addition to the existing stationary-frame cache; zoom, distortion, numerically ambiguous projection boundaries and viewports whose chunk coverage exceeds the budget use the original path. Dynamic layers remain outside cached ground. See ENGINE-REUSE for ownership/invalidation and exact-pixel boundary correction.

Reproduce the offline workload with `client/scripts/test.sh --suite engine-performance --assets .local/official-0458`. It constructs the same 80-actor / 20-effect synthetic input at 390×480, warms ten frames and records eighty samples, including input allocations and scrolling chunk misses. One before run and three final after runs on this development Mac measured:

| Workload | Before | After |
| --- | ---: | ---: |
| Scrolling full-frame median | 5.8442 ms | 3.6014–3.9930 ms |
| Scrolling workload allocation | 16,546 bytes/frame | 10,703 bytes/frame |
| Repeated A* allocation after warmup | 291,064 bytes/search | 0 bytes/search |
| Repeated A* median | 0.2281 ms | 0.2117–0.2904 ms |

The scrolling sample uses about 32–38% less elapsed time and 35% less allocation. Route CPU measurements do not establish a consistent improvement; the measured benefit is avoided allocation. Compilation is excluded; background host activity was uncontrolled. These are synthetic Mac CPU/allocation measurements, not iPhone FPS, process RSS, energy, network latency or live farming throughput. First-use cache construction and retained cache memory remain tradeoffs. Compact logs/data: `.local/artifacts/engine-perf-20261024/verification.json`.

The new regression suite compares 160 whole frames over five original maps, randomized/fractional/edge cameras, all four animation phases and odd/even viewport sizes. Existing terrain checks cover scales, distortion, dynamic actor picking, caller buffer mutation and cache invalidation. Effect groups cover equal copied snapshots, in-place collection changes, removals/re-additions and ordering. Search checks cover alternating dimensions, deterministic ties, nested callbacks, callback exceptions and concurrent callers. These assertions complement native simulator Map/Home/resume checks with profiling disabled/enabled; they are not a live server test.


## Animation-aware idle work and lighting spans — October 24

The native presentation owner now skips unchanged static frames after interpolation settles. Continuous motion/combat/effects keep the smooth cadence; ground/scenery phases, NPC idle and animated wall clocks use their own deadlines. Camera/navigation/release/resume wake immediately, and known door/speech expiry wakes independently of network traffic. Networking, action readiness and navigation timers remain independent of presentation eligibility. Dynamic effect liveness uses actual metadata duration rather than the retained history list's count.

A deterministic fixture issues 10,001 unchanged polling opportunities over ten synthetic seconds: only 26 initial settlement frames are eligible, followed by no raster work during the next ten seconds. That is a scheduling invariant, not a measured battery/energy or FPS saving. The actual presentation-owner fixture confirms that 1,000 subsequent unchanged requests enqueue zero additional frames, while invalidation resumes presentation and cancellation/disposal remain usable. Shared scene capture removes separate actor/NPC snapshot scans by the presenter and map overview within the same callback; it does not establish a standalone end-to-end speedup.

Lighting now computes row spans and corrects boundary inclusion against the previous predicate, avoiding per-pixel ellipse divisions. The fixture compares every output byte in 160 randomized clipped/overlapping/fractionally scaled cases, then alternates 30 measured pairs after four warmup pairs on a 390×700 image with 24 lights. Earlier development-Mac samples measured 7.7920–8.6887 ms for the original loop and 3.0451–3.5532 ms for spans; final paired logs are retained under `.local/artifacts/client-cadence-20261024`. Input raster construction is outside timing, compilation is excluded, and background host activity is uncontrolled. This is lighting-stage CPU time, not total frame time or physical-phone FPS.

The renderer facade and world-session extraction are organizational refactors with stable APIs; no independent performance gain is claimed for moving methods. The simulator preview uses the same presentation owner for idle/effects/lifecycle and delayed-reply walking checks. No account login or physical-phone installation is required.

Three final paired runs after native builds measured 7.5641 / 8.3504 / 7.5967 ms for the old lighting loop and 3.1657 / 3.3754 / 3.1703 ms for spans, about 58–60% less lighting CPU time in this fixture. The final total-frame scrolling benchmark remained 3.6405 ms with 10,743 managed bytes/operation; no new before/after whole-frame claim is inferred from the lighting-stage result.

## HUD status updates and terrain-buffer recycling — October25

Server-derived HP/TP/stamina fill updates now run at the start of the Apple session change callback, before sound/panel/snapshot work. `HudStatusBars` changes only its own fill geometry, without interpolation, a scene-render dependency, or a full HUD layout request. Exact duplicate values return before native property writes. Normal resize/safe-area layout remains separate. `--hud-profile` enables the bounded timing recorder described below; its decode origin excludes socket queue/network/server time and is not compositor scanout latency. The offline `--world-feedback-preview --feedback-vitals` fixture measures the same setter with synthetic values and exposes duplicate-work/root-layout counters independently from renderer metadata.

Skill rows retain typed child references and only refresh while visible. Hidden cooldown ticks update quick-cast presentation only when its assignment/readiness/countdown/reason changes. Stat formatting and party rows gate stable inputs while training/trade/action predicates remain live. Markers gate native geometry/accessibility writes. Status bars and the quick-cast control own their child lifetimes; preference storage is a separate character-scoped adapter.

The 390×700 offline four-scenario profiler (30 warmup,120 measured frames) exposed terrain-cache eviction allocating replacement 128KiB buffers while walking. Eviction now reuses its detached raster, fully overwriting its pixels, with the same8MiB cache cap. Walking render-worker allocations fell from219,404 to3,096 bytes/frame (98.6%). Idle/crowded allocations stayed857/1,593 bytes/frame; effects were7,201/7,156. Local reports: `.local/artifacts/hud-refactor-frame-scenarios.json` and `hud-refactor-frame-scenarios-recycled.json`. Timing runs overlapped builds/simulator/system load and are not a controlled CPU comparison; no frame-rate, battery or physical-phone latency improvement is inferred. Terrain churn and reference-pixel regressions cover recycling, cache bounds and existing projection fallbacks.

## Target, modal, speech and timing follow-up — October26

Unchanged target review updates now preserve labels/layout and emit selection changes only when the selection or its eligibility changes. The simulator checks100 unchanged updates on a selected target with no extra target layout or selection events. Eligibility checks remain live. Speech-cache pruning performs linear reference-set membership checks and reuses its scratch collections; a synthetic player/NPC churn fixture forces pruning and verifies active native images remain retained.

The worker no longer constructs selector/concatenation iterators for movement coordinates or copies NPC arrays in normal non-cutscene frames. Equal speech placements share immutable read-only snapshots; changed placements allocate a new snapshot. Compared with the preceding buffer-recycling report,120-sample/30-warmup synthetic render allocations were857→737bytes/frame idle,3,096→2,976 walking,1,593→1,473 crowded and7,156→6,968 effects. `.local/artifacts/next-refactor-frame-scenarios.json` retains the final run. CPU timing overlaps simulator/build/system load and is not a controlled speed comparison; no phone FPS claim is inferred.

`VitalsPresentationProfiler` is opt-in (`--hud-profile`, Debug or FRAME_PROFILE builds), session-owned and capped at128 records. Records under app-local `HudProfiles/` contain decode-to-fill, fill-to-next-display-callback and decode-to-next-display-callback milliseconds. The display link pauses between samples; suspension/resume discards pending samples so background time is excluded. Disposal removes native callbacks. JSON uses generated metadata for AOT/trimming; storage errors disable recording without failing gameplay. Records contain timings only, with no account or packet contents. Offline synthetic tests exercise the same setter and callback recorder, including Home/resume, but are not actual network/phone latency measurements. A display callback is a presentation opportunity, not physical screen scanout. After explicit user approval, the signed Debug build was installed on an iPhone17Pro for20 automatic offline samples: fill-update median0.5666ms/max1.5222ms, synthetic decode-marker-to-next-display-callback median7.0432ms/max14.6639ms. Reports are retained in `.local/artifacts/iphone-hud-latency-20261026/`. This measures the offline physical-device UI path, not live server/network latency or physical scanout. The diagnostic app was closed afterward; the updated build remains installed.

## Session extraction and receive-stage measurement — October26

Apple sessions now delegate cue draining/player lifetimes to `WorldSessionAudio`, route/approach advancement to UI-independent `WorldNavigationController`, and displayed native image/camera/picking ownership to `WorldFramePresenter`. These preserve existing ordering and movement cadences. World entry no longer renders/retains an unused hidden terrain raster; visible frames continue through the existing snapshot/render pipeline. HUD teardown stops input/review controls before disposing the views they can access. Renderer draining stays in a `finally` when the animation task faults; host lifecycle callbacks and profiler subscriptions detach on exit.

`--session-vitals-preview` (Debug) bypasses remembered sign-in and uses only an in-memory framed peer. Its20 synthetic recovery messages traverse the real session reader, decoder, state reducer, immediate HP setter, normal HUD projection and renderer. No socket/account is created. `FrameReceived` marks completed-frame dispatch immediately before transformation, rather than first socket-byte arrival. Timings add receive-to-decode/fill/next-display-callback fields; network/server time, OS receive backlog and physical scanout remain outside this measurement. The foreground idle timer is held only until20 samples complete and its previous app value is restored; disposal also restores it.

On the authorized iPhone17Pro signed Debug update,20 samples completed: receive-to-decode median0.0098ms/max0.0143ms; receive-to-fill median1.0234ms/max2.1791ms; receive-to-next-display-callback median14.1833ms/max15.3249ms. `.local/artifacts/iphone-session-vitals-20261026/summary.json` retains the scope and distributions. These are end-to-end synthetic session-path timings, not a controlled before/after speedup against the earlier setter-only fixture. The diagnostic was closed after collection; no account login occurred.

Native UI groups (`hud-feedback`, `lifecycle`, `session`) fail fast on invalid selectors and deduplicate methods. `--reuse-build` requires a successful run's source fingerprint, app/runner output signatures and simulator identity. Source edits during build/test invalidate proof. This reduces focused rerun cost without silently accepting old app binaries; it does not skip selected tests.

A second physical run on the final bounded-diagnostic build also completed20 samples: receive-to-fill median1.0225ms/max2.2170ms and receive-to-next-display-callback median13.0176ms/max15.0773ms. Final reports: `.local/artifacts/iphone-session-vitals-final-20261026/`. These repeats are comparable; their callback difference is not attributed to a code speedup. The final diagnostic was closed afterward. Valid native build reuse was exercised successfully with `testHudTeardownWithActiveSkillReview`: startup1.19s, keyboard0.44s, tests50.60s, no compilation/install stages. Those UI times include simulator launch/idleness and system load, not gameplay performance.

## HUD actions, feature extraction and regression budgets — October26

Equipment action refresh formerly requested full HUD layout on every session callback, including unchanged input. It now evaluates live eligibility, publishes only changed button state and requests layout only for visibility changes. Drop visibility has its own geometry invalidation. The native regression performs100 unchanged action updates with zero extra presentations/root layouts, then changes eligibility without changing item identity and verifies immediate disable/recovery. Paperdoll appearance uses typed context plus a retained equipment-value snapshot instead of rebuilding a slash/comma string key;100 position/HP-only updates preserve appearance, while in-place equipment edits and ownership changes invalidate it. Equipment-slot rules return shared immutable lists, removing repeated tiny array/wrapper allocation from readiness checks.

`sh client/scripts/test-performance.sh [LOCAL-ASSETS]` runs the120-sample/30-warmup four-scenario offline profiler, stores a JSON report, then applies reviewed `client/tests/performance/budgets.json`. Budgets cover capture/render bytes per frame and zero redundant frames for1000 unchanged settled ticks. Dimensions, sample/warmup minima, scenario completeness/uniqueness, schema and finite nonnegative measurements are checked. CPU timings remain informational. Stable idle/walking/crowded allocations allow16bytes/frame above baseline, catching even the extra32-byte actor enumeration found during implementation. Effects use10% plus128bytes for clock-dependent warmed sprite/cache variation. Rebaseline only after reviewing a justified workload/runtime change. Native action/vitals tests separately enforce zero redundant root layouts. Negative checker tests prove allocation/work regressions and incomplete/incompatible reports fail.

Before/after render allocations stayed737bytes/frame idle,2,976 walking,1,473 crowded and7,081 effects (capture360/592/360/6,776). Initial Dash enumeration added32bytes per ordinary frame; folding it into the existing actor pass restored baseline. The12 original trail layer commands are reused, and expired/non-Dash actors do not allocate trail work. Retained reports: `.local/artifacts/client-cleanup-before-20261026.json` and `performance-20261026-053113-7411.json`. CPU runs overlapped other validation and are not a controlled speedup/FPS or battery comparison.

The final source-fidelity pass also routes Dash and the existing original beam overlay through the already verified256-denominator effect blender (`4b592c`), rather than ordinary255-denominator alpha blending. This changes only transient original-art compositing. Dash origin-crop tests independently calculate the desktop channel formula, and neither overlay writes picking. A single-midpoint native test supports focused future artwork review without three cold app launches.

Final guard evidence: `performance-20261026-054323-8811.json` passes the tightened stable-scene budgets and unchanged-render counter. The native runner's final smoke (`ui-tests-20261026-060413-10976.xcresult`) validates `ONLY_ACTIVE_ARCH=YES`; the emitted test binary is arm64-only for the selected Apple Silicon simulator. Launcher/build-flag edits participate in freshness proof. This removes unnecessary Intel compilation rather than asserting a controlled wall-clock speedup; simulator launch and host load still dominate some runs.

### October 26 map-marker refresh allocation comparison

A DEBUG-only native fixture runs the previous and current accessibility-target
refresh loops against the same visible map after ten warmups. First measurement:
100 refreshes, 10 visible markers, 320,000 managed bytes for the former loop and
0 for the reusable-buffer/changed-label loop (3,200 versus 0 bytes per refresh).
Elapsed totals were 27.73 versus 2.02 ms on this simulator; these are informational
fixture timings, not phone FPS, battery, or end-to-end gameplay claims.

The retained cost is two small lists, a key set and label-field references per
map view, bounded by the marker population encountered. Geometry is still checked
on every refresh and marker selection/hit ordering is unchanged. Typed inspection
content comparisons also avoid rebuilding formatted signatures for unchanged rows.
No global spatial index or cross-scene cache was introduced. Existing world-frame
allocation budgets continue to pass; this optimization targets map accessibility
refreshes rather than ordinary scene rendering. Native test selector:
`testMapMarkerRefreshAllocations`.

The final five-flow native run reproduced the 320,000-to-zero allocation result;
its elapsed totals were 29.21 versus 2.09 ms for 100 refreshes. Source, marker count
and warmup were fixed within the paired comparison; host load and UIKit timing
remain reasons not to extrapolate these numbers to gameplay frame rate.

### October 26 display/network refresh work

A synthetic dirty-latch test submits 100 refresh requests and publishes the latest
state with one flush; unchanged callbacks do no work, reentrant invalidation is
retained, and teardown cancels pending work. The native burst fixture drives the
real decoder/state/vitals/HUD paths, while durable panels refresh at a display
opportunity. This is burst-work reduction, not a claim of 100x gameplay speed.
Ordinary world-frame submission, HP publication, input dispatch and event notice
draining remain immediate.

The reviewed allocation guard report
`.local/artifacts/performance-20261026-162221-47132.json` passes all four scenarios
and reports zero redundant renders over 1000 unchanged settled ticks. Render bytes
remain 737 idle, 2976 walking, 1473 crowded and 7081 effects. The optional pipeline
sample ID adds 8 bytes to each captured frame input (capture totals 368/600/368/6784),
within the existing budgets; no timing ring is allocated unless profiling is enabled.
CPU timings taken alongside builds are informational, not a controlled phone result.

A warmed paired native color-space experiment did not establish a benefit: one
100-frame sample measured 84800 managed bytes/1.2725 ms for the existing path and
102200 bytes/1.6751 ms for reuse. UIKit/native lifetime effects and host load limit
interpretation of this short timing comparison. The reuse candidate was removed;
no renderer speedup is claimed. The raw opt-in experiment is retained only under
`.local/artifacts/display-pipeline-measurements/`, not as unused runtime/cache code.

`--pipeline-profile` in DEBUG records completed-frame receipt, decode start/end,
state application, complete processing/notification, changed HP fill, the winning
panel refresh, and native image presentation. The 128-sample ring exports once at
session end to private app storage. Missing presentation stages are null when a
packet is superseded, has no visual effect, or teardown cancels pending work.
Timing IDs do not invalidate settled frames. Action samples remain separately
bounded at 32 and use monotonic milliseconds; pipeline stamps use the report's
TimestampFrequency. Never subtract values across these two clock representations.

Receipt means managed assembly of the complete TCP frame, not first-byte arrival
or a kernel timestamp. Native frame presentation means image/overlay assignment;
the HP profiler separately records a CADisplayLink opportunity, not physical scanout.
Offline peers validate attribution and ordering but do not measure server RTT.
Framing now avoids UI-context capture during byte reads while the session owner
still applies packets in order; no protocol pacing, retries or packet bytes change.


## Sustained movement and zoom measurement

Use the offline `--session-motion-preview` with the real protocol state, decoder,
serial writer, native D-pad and presentation pipeline. Its synthetic peer models
serialized360ms service as well as100ms or550ms reply delays; fixed latency alone
missed sustained queue buildup in earlier mocked previews. It uses no credentials
or live socket. Hold for26seconds, reverse at13seconds and cast Dash at5 and19.
Compare displayed positions in four steady windows:3–6,9–12,16–19 and23–26seconds.
See [test support](../../tests/support/README.md) for the regression entry points.

October28 physical Debug results: normal zoom produced810frames, median13.825ms
render time, two completed Dash casts and zero stationary pairs in all four windows
(89/89/89/90samples). At minimum zoom with640px detail:765frames, median25.220ms,
p95 26.814ms, window counts83/84/83/84 and zero stationary pairs. Both casts completed
and peak pending movement was one. Rare66–68ms presentation gaps remain; the traces
lack an independent native callback/worker-ready timeline and cannot attribute them
to the server, GC or a specific UI task. Follow-up remains in [TODO](../../TODO.md).
Artifacts and computed summaries: `.local/artifacts/movement-20261028/summary.json`.

The earlier unoptimized640px run had window counts64/83/84/44 and maximum101ms gaps;
the final run's maximum was67ms. CPU medians were mixed, so this is not evidence of
a uniform whole-frame speedup. A packed-lighting-only comparison reduced that stage
from7.421 to4.363ms median, with identical pixels. Scaled-blitter reference tests
compare complete pixels and picking across fractional scales, clipping, flips and
blending; resolution and gameplay timing must not change for a rendering optimization.

## Allocation baseline discrepancy

The October28 four-scenario run reports capture384/616/384/6800 and
render769/~7347/1505/7113bytes per frame for idle/walking/crowded/effects. Older budgets
are capture360/592/360/6776 and render737/2976/1473/7081. Indexed Dash preparation
adds no allocation compared with disabling that preparation entirely. These newer
results supersede older claims above that the current allocation guard passes;
they do not establish whether workload changes or a regression explain the mismatch.
Reconcile the workload before changing budgets. Reports:
`performance-20261028-102354-87066.json` and `motion-performance-without-handoff.json`
under `.local/artifacts/`. Investigation is tracked in [TODO](../../TODO.md).

### Independent walking trace clocks

Offline walking display traces include native display timestamp/target, actual callback Stopwatch ticks, worker completion ticks and the main-thread continuation ticks before the presentation boundary. The tick columns share the exported Stopwatch frequency; native display seconds are a separate clock. Zero worker stamps mean no instrumented assignment yet. The optional coordinator observer is unset during ordinary play and never changes cadence, prediction or eligibility. Collect a naturally recurring phone stall before attributing it to rendering or main-thread delay; instrumentation is not evidence that the reported gap is fixed.


## November 6 Mac performance verification

Scenery uses a conservative index of consecutive depth-ordered blocks of32 sprites.
The index includes active resource artwork, retains drawing order and retains the
existing sprite clipping. Cutscene distortion uses the original traversal. Tests
compare every RGBA pixel and all picking results across four original maps,
four scales and fractional camera positions. This does not cull server state.

Alternating120-sample warmed comparisons measured map15 at0.262→0.176ms median
and map392 at0.450→0.415ms. Maps166/391 were essentially unchanged. These are
scene-specific CPU improvements, not a uniform FPS gain. Reference toggles remain
internal test controls. Private evidence: validation-1793996423527712000/protocol.log.

The bounded socket read-ahead pump rents buffers directly instead of allocating
and copying each socket read. Its eight-entry queue, byte order, writes and state
owner are unchanged. Buffers are zeroed before returning to the pool. An8,388,625-byte
fragmented-read fixture used81,920bytes of receive buffers instead of8,396,817bytes
of payload/scratch allocations (about99%less). This measures receive buffers only,
not total process allocation. EOF, cancellation, failure and early asynchronous
disposal are covered. Cached map file reads and map parsing run off the owner
context; download requests and state publication retain their original owner.

Thirteen targeted suites passed107,540 checks, including exact output, movement,
Dash, map loading, queue bounds and display coalescing. Many are pixel comparisons,
not independent gameplay scenarios. CPU benchmark captures use fixed presentation
timestamps so animation cannot invalidate an instrumentation comparison.

A native Debug Walking fixture ran for about three minutes without credentials.
A steady window measured5.965ms median rendering,0.284ms image assignment,
33.327ms frame-assignment intervals and zero frame-pool drops. This is synthetic
pipeline timing, not server latency or physical screen scanout, and lacks a paired
native pre-change baseline. Evidence: Walking-20261106-203222-603.jsonl in the
private Mac frame-profile directory; validation-1793996596162693000/protocol.log.

Existing latest-frame replacement, static-frame suppression, immutable shared
assets, bounded terrain caching, coalesced UI refresh, background pause and
constant movement cadence were retained. None required a second replacement
implementation. The accepted controls, packet pacing and transaction rules were
not retuned for these optimizations.


### Subsequent ambient and attached-emission checks

The recovered map-light kernel's cached runs matched400 literal reference fields.
An eight-emitter warmed comparison measured1.021ms→0.170ms median. This is a
kernel-only result; activation and native integration remain in the desktop backlog.
The existing attached-glow renderer separately caches unit-scale radial geometry
in an eight-entry cache (at most4MB of doubles). Other scales retain the original
path.243 complete image comparisons preserved pixels across sizes, clipping,
animation times and fractional scales. A paired80-sample comparison measured
1.7993ms→1.6416ms median for a large emission. This is not a whole-frame claim.
Evidence: `.local/artifacts/validation-1793998814141042000/protocol.log`.

The ambient selector passed a synthetic session test through the actual wire
normalizer and decoder; no credentials or live server were used. The Release Mac
package rebuilt and signature verification passed with the existing single
UIButton.ContentEdgeInsets deprecation warning. Build log:
`/tmp/mac-ambient-package.log`.


### State-only map updates — November 6

The depth-sorted geometry plan is keyed by the immutable layer and resource collections, rather than the outer map record. Server lighting, ambient-selector and mechanism-state updates can replace that record without re-sorting unchanged scenery. Replacing either geometry collection still builds a distinct plan; weak keys retain the prior lifetime bound. No mutable per-frame state is cached in the plan.

A paired160-copy map15 measurement (20 warm-up pairs excluded) measured1.0402ms median for rebuilding versus0.0001ms for reuse. This is preparation work on state changes, not a whole-frame or FPS improvement.328 checks cover identity separation, exact depth-order entries and complete pixel equality across all four light phases; the96 viewport/picking comparisons and310 original-art mechanism comparisons also pass.

Physical lever/dial scenery no longer cycles as ordinary animation. Server-timed resets run through the existing session tick, with a minimum-deadline fast path that does no collection scan or allocation before expiry. A synthetic peer and virtual clock confirm the displayed state resets without further packets; no additional timer or transport owner was introduced.


### Prepared scenery across map-state snapshots — November 6

`WorldArtwork` retains one latest prepared map and reuses its scenery only while layers, resources, tile types, portals, chests, signs, numeric-switch definitions and physical-mechanism definitions retain their exact collection identities. Real geometry replacement still rebuilds; older maps retain weak-cache behavior. Visibility indices are keyed by the prepared array rather than transient map-state records. This avoids repeating asset lookup and spatial-index construction when only lighting or confirmed mechanism state changes.

A paired120-iteration map15 preparation check, discarding20 warmups, measured median0.4743ms/mean222,876allocated bytes for rebuilding versus below0.0001ms/zero allocated bytes for reuse. The measurements exclude rendering and map-record allocation: they are not a total FPS claim. Every preparation preserved ordered entries; independent fresh-cache rendering matched full RGBA output for four lighting phases at0.5×,1× and1.5× zoom. Geometry-dependency invalidation, original mechanism art/anchors and conservative viewport checks pass701 comparisons across four suites. Reproduce with `PreparedSceneryCacheTests.Run` and the official0.4.59 assets.


### Terrain reuse and presentation continuity — November 6

Ground-frame and canonical-chunk caches now key terrain ownership by the exact
ground-tile collection, map dimensions and fill tile, rather than an outer map
record that is replaced by environment updates. Archive, camera, zoom and phase
validation remain unchanged. Replacing ground definitions, dimensions or fill
still invalidates; lighting and switches are composed after the cached ground.

`TerrainCacheTests.Run` compares alternating uncached/cached renders through24
environment snapshots, excluding four warmups. On this Mac, ground-only medians
were2.7527ms without caching and0.0627ms with reuse;22 frames hit the cache.
This isolates ground composition and is not a whole-client FPS improvement or
a claim about live packet frequency. Full RGBA comparisons, panning reuse and
definition invalidation pass. Combined terrain/prepared-geometry verification:
16,189 checks across three suites, artifact`validation-1794003931245184000`.

The same record-identity audit found Mac casting and occasional NPC-idle clocks
resetting on environment snapshots. They now retain phase while the loaded layer
definitions are unchanged, and clear on a new map load. The casting regression
failed before the fix; casting, idle and scene-effect suites pass695 checks.
No account or server interaction was used.


### November6 native map effects and lighting capture

The post-lighting glow, pre-terrain transparent-ground composition, phase gates
and stored-player proximity tracker reuse worker-owned state. Prepared glow,
accented-glow, light-field and player-tile ticks allocate nothing in their isolated
hot checks. Immutable geometry masks remain bounded; one62,500-byte scratch
plane serves all modified glow masks. Transparent terrain retains the same
chunk reuse and separately keys its frame/chunk entries, keeping effects outside
cached ground. Existing cache/viewport comparisons cover camera movement and
opaque/transparent switches.

Resolving the lighting tuple once at frame entry also keeps the nullable tuple
out of the nested render closure. The existing100-pair offline640×700 pipeline
benchmark measures pooled allocations1888→1880bytes/frame (unpooled1793816→
1793808). Separate-run CPU medians5.787→6.094ms were noisy and do not establish
a speedup; this is an8-byte allocation reduction and simpler lighting ownership,
not an FPS claim. Measurements are`.local/artifacts/mac-light-range-{before,after}.json`.
Afterward three original-art lighting/terrain suites pass17,424 comparisons
(`validation-1794016603435304000`). The preceding broad offline run passes194
suites/409,221 comparisons in302.61seconds (`validation-1794016068453674000`);
its counts include many pixel/value comparisons, not that many distinct scenarios.
No game account, live server or physical phone was used.


### Immutable map lookups across environment updates

The coordinate and resource-ID indexes are keyed by the immutable map
definitions they index, rather than the environment snapshot that owns them.
A lighting/switch-only copy reuses all warmed indexes; replacing definitions
builds a new index for just that list. Duplicate coordinates/IDs still use
the first published entry. A 1,000-update fixture alternated lighting phases
and queried all five indexes. Mean managed allocation was 3,157 B per update
before and 272 B after, equal to the cost of the map copy alone. The checks
also preserve map lookups, pixel output and render ordering. This measures
avoided allocation in the fixture; it does not establish a frame-rate gain.


### November 7 platform split and frame consistency

Platform-only host/presentation sources now live under the respective app directories.
The shared presentation boundary completes ready frames during its UI display callback,
removing an additional queued continuation. The cadence regression asserts presentation
before the callback returns. This is scheduling verification; physical 66–68ms stalls
still require a new native trace.

Terrain chunk eviction reuses its entry and raster and scans the concrete dictionary
without a boxed LINQ enumerator. Render-plan hits avoid constructing a captured
factory closure. In identical 120-sample/30-warmup mobile CPU workloads, render
allocations changed from 815 to 785 bytes/frame idle, 4967 to 4772 walking,
1551 to 1521 crowded, and 4688 to 4657 effects. Timing medians were mixed and are
not evidence of a uniform speedup. Four suites passed 20,321 checks, including terrain
output equivalence and display cadence. Evidence: validation-1794057561478110000.

The historical allocation gate still fails on capture (792 bytes/frame idle versus
a 376-byte limit). Current capture includes two immutable frame copies with expanded
metadata; old capture budgets and current renderer warmup require separate reconciliation.
Limits were retained. Reports are performance-20261107-051641-76530.json (before)
and performance-20261107-051923-77064.json (after) under .local/artifacts.

### NPC idle animation dispatch allocation

The renderer passes artwork and motion directly into the NPC idle clock.
It avoids allocating two capturing callbacks and prevents the containing
composition state from being lifted into those callbacks. The public
fixture API and its animation decisions are unchanged. Across 120 warmed
original-map samples per scenario, allocated render bytes per frame fell
from 785 to 505 idle, 4,772 to 4,492 walking, 1,521 to 1,241 crowded,
and 4,657 to 4,377 effects. CPU medians were mixed. These measurements
use the development host and isolate allocations during rendering.

Terrain composition now requests canonical tiles directly when a chunk
is absent. The existing synthetic chunk generator remains injectable for
cache fixtures. The same warmed samples measured 448 idle, 4,339 walking,
1,184 crowded and 4,320 effects render bytes per frame after this change.
Viewport fixtures compare cached and uncached pixels, including
fractional camera boundaries.

A subsequent frame pass resolves the local actor once, uses indexed motion
records for Dash presentation, and checks spell targets without captured
predicates. The same fixture measured 320 idle, 4,211 walking, 1,056 crowded
and 4,192 effects bytes per render. Timing differences were small and mixed.

### Mac quest journal and history

Identical journal snapshots no longer republish UIKit title, status or
availability state during ordinary world updates. History and the new offer
tabs share a reusable native table on Mac. In an offline preview with 2,048
completed records and the standard client window, four rows were visible.
This checks view reuse rather than a frame-rate or total allocation estimate.
Quest item eligibility uses the catalog's existing indexed record lookup.

The indexed motion pass and single interpolated position per culling check
reduced the warmed 100-pair development Mac frame benchmark from 1,360 to
1,312 allocated bytes per pooled 640×700 frame. The pooled median was
5.75 ms before and 5.71 ms after. Those timings are a single offline
comparison. Dash and scene-culling checks passed against original assets.

### Closed exchange windows

The native `--hud-preview --exchange-benchmark` alternates two
preallocated inventory snapshots through 2,000 closed trade and merchant
updates. The paired runs reduced managed allocation on the UI thread
from 9,263,800 bytes to zero. The sampled loop fell from 442.34 ms to
10.60 ms. The changes skip hidden panel work and compare an allocation-free
trade revision key. These figures measure those panel updates only.

### Merchant selection

The native Debug benchmark activated alternating existing rows in a
64-offer listing 100 times after a 10-activation warmup. Keeping the
rows and refreshing selection reduced main-thread managed allocations
from 29,892,120 to 130,400 bytes and elapsed activation time from
2,650.49 to 31.59 ms. The fixture verifies the resulting offer,
quantity, limit and row count. These are synthetic button-activation
costs, separate from rendering and server response time.

### Frame scheduling allocations

The warmed cadence fixture schedules 10,000 forced frames with one
player and 24 idle NPCs. Checking speech expiry in the existing actor
and NPC loops and removing captured predicates reduced managed
allocations from 5,920,000 bytes to zero and elapsed CPU time from
15.05 to 8.46 ms in that fixture. This measures frame scheduling only.
The same offline checks retain speech and effect expiry, movement
and Dash deadlines, and static-frame suppression.

### Inactive notice board and experience lookup

The native closed-exchange fixture also sent 2,000 updates with no active
notice board. Skipping native refresh work once the board is hidden and
empty reduced the sampled UI-thread loop from 108.97 ms to 5.34 ms.
The native board proof still opens the list, reads a matching post, and
returns with Escape.

The shared level lookup computes 902 thresholds once and uses binary search.
A standalone Release benchmark compared 270,000 lookups at and around the
900 level boundaries. The previous loop took 1,275.09 ms and the cached
lookup took 42.97 ms, with identical results. The regular offline suite
also checks every exact threshold, the point immediately below each one,
and values above the last supported level.

### Chat history and closed log

A Release benchmark appended 100,000 entries to a full 200-entry history
using preallocated entries. Copying the retained suffix directly reduced
managed allocations from 412.8 MB to 162.4 MB and sampled CPU time from
525.22 ms to 8.93 ms. The bounded chronological snapshot is preserved.

In the native Debug closed-chat fixture, 30 history revisions with 200
entries each dropped from 3,321,400 to 14,400 managed bytes and from
124.16 to 0.30 ms. The closed panel keeps the latest state and builds its
attributed log when opened. The fixture verifies the newest line is then
present. This measures synthetic revisions of a closed chat panel.

### Bag quantity refresh

The native 64-stack fixture alternates 30 confirmed quantity snapshots
with the same ordered item descriptors. Reusing native cells and the
desktop slot layout reduced main-thread managed allocations from
11,297,496 to 301,200 bytes and elapsed update time from 891.12 ms to
58.16 ms. The fixture confirms the selected stack reports the current
quantity and retains its native button. Changes to item identities or
order still use the full reconciliation path.

The native Mac stats fixture alternated 2,000 warmed inventory snapshots
that changed stack quantities while preserving displayed weight. Caching
the displayed weight separately and skipping unchanged native training
review writes reduced the measured projection from 86.73 ms and 2,544,000
managed bytes to 36.90 ms and zero managed bytes. The fixture also
confirmed that changed authoritative weight appears and that unconfirmed
weight shows a dash. Readiness delegates still run on each refresh.

### Beam and empty effect snapshots

An offline fixture captured the same scene 100,000 times with one active
beam and empty player/NPC effects. It retained the same frame snapshot on
all three runs. The initial path took 84.61 ms and allocated 61.6 MB.
Reusing the immutable beam collection reduced this to 71.47 ms and
48.8 MB. Returning immediately for empty attached effect lists reduced
it further to 45.58 ms and 15.2 MB. These are managed scene-capture
measurements, outside the renderer and display pipeline. Expiry,
transition clearing, and echo deduplication at capacity passed.


### Actor appearance decoding

Actor appearance reads the record directly from its packet span and decodes
the shared flags once per actor. It avoids the record copy, captured delegate
and LINQ equipment projection while retaining the actor and equipment ownership
boundaries. Seven Apple silicon .NET 10 Release samples of 10,000 synthetic
32-actor snapshots took a median of 71.20 ms before and 34.85 ms after.
Steady allocated bytes per sample fell from 213,440,000 to 121,280,000.
The benchmark checks an unchanged decoded result and measures parsing alone.

### Nearby appearance admission

The ordinary roster/NPC snapshot path now uses the incoming record count as
a safe upper bound. Exact existing-ID and distinct-ID scans only run when
that bound could exceed the 1,024-actor limit. Overflow and refreshes at the
limit still use the existing checks.

Apple silicon Release .NET 10 with tiered compilation disabled, seven
samples of 10,000 paired applications of 32-player and 32-NPC snapshots.
Median time fell from 102.49 ms to 85.65 ms (16.4%). Managed allocations
fell from 365,600,000 to 350,880,000 bytes per sample (4.0%). Each paired
trial reported the same NPC receipt count and player HP checksum. This
measures local snapshot application, independent of network latency.

Desktop cast and fishing clocks now use the underlying immutable actor snapshot for invalidation, even when the local prediction wrapper is reused. Removing a cast clears its wake deadline. Cast pruning replaces per-pose captured LINQ with one scan and reusable membership storage, and the default fishing RNG no longer constructs a delegate for each random choice.

Desktop map emitters are indexed by paint pass on map load. Each pass preserves the original record order and uses the same per-row lists for row emitters. Lighting no longer scans graphical emitters. An Apple silicon Release microbenchmark on the original 200-emitter Nostalgia Dragon Path records ran four alternating processes, each measuring five batches of 40,000 dispatch cycles. All emitters were disabled by the same condition to isolate traversal from rasterization. Baseline process medians were 502.03 and 501.41 ms. Indexed medians were 140.85 and 139.47 ms, about 72% less dispatch time. Checksums matched. Asset-backed composition tests separately cover active pixels and pass order. This is a dispatch benchmark, not a frame-rate measurement.


### Consecutive desktop glow masks

The renderer keeps the most recently used immutable radial mask per viewport.
Matching diameter and strength skip the shared cache lock. Different masks
still use the bounded global cache. In an Apple silicon Release microbenchmark
of 400,000 repeated small-glow draws, alternating process medians were
101.60/97.04 ms before and 83.99/83.64 ms after. All four runs used
SDK 10 Release assemblies with the same runtime and returned checksum 49,932
with zero measured hot-path allocations. This isolates repeated small masks
and measures their draw time directly.


### Desktop weather resize

The weather view retains up to 20 cropped textures for its lifetime.
Resizing reconfigures trajectories and placement without re-encoding or
decoding the same atlas regions. Rain splash layers and their keyframes
are reused within a rain layout and do not invalidate the world bitmap.


### Guild Master roster

Member-only receipts update existing labels and preserve the native row
views and scroll position. The layout measures content when the width or
displayed text changes. The 500-member native fixture changed one rank
and one activity value in place with 224 managed bytes, then confirmed
that scrolling reused the previous height. Closed Guild Master windows
skip their panel refresh.

### Atlantis water-light pass

Apple silicon Release, 150 passes at each size after 25 warmups, using the
official EL2 texture and rotating through its animated phases. Factoring
the address calculation into viewport column offsets and scanline bases
reduced 1280×720 shading from about 4.2 ms to 1.7 ms per frame. Both
versions allocated zero managed bytes in the timed loops after initial
scratch allocation. The rendered Atlantis fixture PNG had the same SHA-1
in both implementations. The pass runs only on Mac maps with authored
weather kind 5.

### One-shot audio callback lifetime (November 18, 2026)

Physical-iPhone console capture identified an `ObjectDisposedException` from
`InternalAVAudioPlayerDelegate.FinishedPlaying`: disposing its player inside
the completion event invalidated the object before the native callback returned.
All tracked-player teardown (completion, pruning, eviction and Stop) now queues
to the main callback queue; session-lease release follows native teardown.

The corrected physical build was
installed and independently verified with two successful `--sound-lifetime-check`
runs: eight native completions, overlapping/evicted sounds, Stop and repeated
Dispose, each exiting zero. No new crash reports appeared, and the user confirmed
repeated attacks with effects enabled no longer crash. The subsequent reported
recurrence before installation used the original executable UUID, not the fix.

# Farming

Use `playthrough/scripts/autofarm.command --monster TARGET`; double-click shows the menu and `--list` lists targets. Names, definition IDs and unique `map:id[,id...]` keys are accepted. `farm.py run` requires explicit selection, locked through contention, death and reconnect. Run/check/tune use the same catalog; `--catalog PATH` overrides it (`--profile` is an alias). Changes apply on the next launch. Watch new runs in Home Hub. Closing the launcher Terminal or pressing Ctrl-C stops the run. The farmer publishes item, bag and XP totals to Home Hub through a read-only local endpoint. Direct CLI users can opt in to a separate browser display with `--watch-close`.

## Combat modes and passive farm exception

`combatMode:kite` uses the supported owned bow/arrows, maximum-range shots (Frost Bow and Broken Bow two tiles, Lotus Longbow three), separation and safe kiting-position selection. No available safe position means wait/skip; never silently fall back to close-range fighting. `combatMode:ranged` uses the same supported bows and their equipped attack range, allows adjacent shots and ordinary target approaches, and does not require escape room or take steps just to maintain separation. Both retain contested-target, health, retreat and transaction guards. Legacy `melee` mode remains a supported engine capability.

Current user policy: Farmlet Rooster309 primary/Chicken3 secondary use `ranged`; Bogoman838, Banshee886 and PuppetMaster888 have explicitly authorized selected `melee` profiles using owned Saw Blade/Air Guard Shield; other published hunts use `kite`. Do not generalize the passive exception to other creatures or add an automatic kite-to-ranged fallback. Changed modes require new immutable selected evidence; do not reuse a melee/kite safety benchmark for a different strategy. An explicit `--kite` launch override still requests kiting; the current resumed Farmlet run omits it.

## Room recovery

A hunt may set `roomRecovery: {"mapId":1171,"retreatPercent":75,"resumePercent":95}`. This is an explicit adjacent open/ordinary doorway destination, never a guessed teleport or an HP-based reconnect. The configured retreat percentage raises the live combat reserve; measured damage can raise it further. Check requests native exit recovery only at/below the health entry threshold. A high-HP tactical retreat alone does not request the doorway; after safe separation it may resume above the normal entry HP without demanding the outside full-heal target. Native retains ownership until it crosses the selected doorway and finds safe rest terrain on the destination map; it does not yield back to hunting inside. Source-scene pending moves/transactions settle before the request, and queued exit intent does not replay them. The route excludes unrelated portals and scores fresh crowd exposure; blocked exits remain visible while native escape buys separation and retries the same doorway. Once safely outside, the farmer heals to the configured resume target before the existing shared router returns to the hunt. Death, unexpected maps, explicit stop and uncertain transactions retain their normal guards.

Bogoman838 uses50%retreat/100%resume with1178→1171; both ordinary doorway directions and map fingerprints were checked offline. Doorway traversal and safe healing still require live acceptance on the next authorized launch. No potion policy change is implied.

## Explicit melee supplies

`meleeLoadout` binds owned `Weapon` and `Shield` item IDs. Startup and reconnect equip each missing slot through the normal confirmed swap operation, refreshing inventory before the next slot; missing items never cause a bow substitution. Other equipment is retained.

Optional `healingPotion: {"itemId":143,"restoreHp":200}` enables the live-verified Small Health Potion only during safe recovery, after native retreat has completed. It does not drink during combat or interrupt recovery movement. Native health reserves and measured damage remain unchanged. A dose is used only when the missing HP covers its configured healing amount and HP is below the recovery target. Empty stock falls back to ordinary resting, without buying supplies. `restoreHp` must come from verified item evidence, not an estimate.

For Banshee and Puppet Master farming, `combatPotionStock` sets the pre-entry Small Health Potion target (currently 1,000). The farmer tops up at the Aeven merchant to the amount it can afford and carry, leaving one weight unit free and 1,800 Eons per missing entrance hat (up to two). A route-only check skips shopping. A run resumed inside Deep Storage or the Hall uses its existing stock. These profiles reserve potions for confirmed attacks on their selected living enemy, between melee batches, when at least 200 HP is missing. The controller rechecks the enemy, distance and spike tile before sending the use. Ordinary recovery uses rest.

The Bogoman hunt uses Saw Blade and Air Guard Shield at the northern one-opening hold (31,9). During safe recovery on the hunt map it can use one owned Small Health Potion at or below 50% HP (`restPotionMaxHealthPercent`), provided the full 200 HP heal fits. The 600-second `restPotionCooldownSeconds` interval starts at confirmed consumption and survives restarts. Empty or unknown stock, an unresolved dose, or an active cooldown leaves seated healing available. This hunt never restocks or doses in combat or transit. A tactical interruption can resume at the 85% pull threshold. An emergency retreat at the 50% floor (or higher measured danger floor) still requires full HP. After a kill on surveyed trap-free terrain, `postKillRestSeconds` reserves a seated recovery opportunity while separated from all visible threats. A fresh eligible target interrupts empty-room scouting waits. Ordinary scouting uses (32,19) and starts after a three-second spawn check. A visible target can be pulled within 25 tiles with a guarded return. A rejected outward step refreshes the scene and delays the next scout attempt for 20 seconds. On return, the farmer can pause up to 1.5 seconds per tile for an isolated pursuer to catch up. A displaced start above pull health can take the same guarded return inside the connected, trap-free room. During melee recovery, the controller can retain a clear rest destination while the route stays open. An emergency kill hands eligible drops to the farmer above its health floor. If danger persists after the loot check, the farmer explicitly returns control to escape.

At the fixed, trap-free one-opening hold, a reachable primary within six approach steps may interrupt optional healing when sitting is unsafe. Stationary defense requires at least 70% HP, with enough HP above the retreat floor to exceed both the worst recorded fight loss and two peak hits. From 75% HP, the peak-hit requirement drops to strictly more than 1.5 hits for one isolated primary with measured damage history. A single additional primary is allowed under that narrower rule only if it is at least 12 tiles away, explicitly neither following nor targeting the player, and the selected enemy is following the player. For exactly one confirmed pursuer at 75% HP or higher, the farmer can also defend when one peak hit fits above the fight start floor and both the worst fight loss and 1.5 peak hits fit above the actual retreat reserve. This last rule excludes even a distant second enemy. The farmer rechecks the target and hold before fighting. These rules never authorize an outbound pull below 85%.

At the hold, optional rest checks incoming enemies every 250 ms plus observation time from 70% HP. With more than one peak hit above the retreat floor the farmer can request a stationary rest check while distant enemies are visible. The controller still requires safe terrain, a single approach and no pursuing or targeting enemy, with every visible threat on the emergency melee list and at least ten tiles away. An isolated target approaching during the three seconds after a kill is rechecked while the recent hit settles instead of being excluded for five seconds. Stationary melee hunt attacks follow the client’s 500 ms readiness interval. During an emergency melee escape, the session wakes the controller at the next legal walking time, measured from the last actual send. It checks the current route and occupants again before requesting another step. The movement interval, pending-step rules and manual controls are unchanged. Emergency recovery still requires full health. An own confirmed kill at the hold, including an adjacent emergency kill handed back for loot above reserve, can clear the local 15-second damage exclusion only when the defeated NPC accounts for the last loss on the same tile and scene. A consecutive absolute HP update can preserve an already established source when it follows the same NPC hit within 50 ms on the same tile and scene. The observed additional loss must be between a quarter of the hit and a quarter plus one HP, inclusive. This is an empirical check for paired updates. The absolute HP and accumulated loss remain authoritative. Mixed attackers, unrelated updates and ambiguous damage retain the exclusion. The three-second quiet period and terrain checks still apply.

During optional pull recovery on surveyed trap-free terrain, a player already seated on a previously cleared tile can finish one regeneration tick if a distant idle primary appears. Every nearby hostile must be a primary at least 11 tiles away with explicit negative pursuit and targeting observations. The farmer checks every 250 ms plus observation time for up to 18 seconds. Any HP or location change ends the allowance. It grants no new sit, potion or attack permission.

During local melee recovery above half HP, after three quiet seconds, the controller scores seats by how many terrain-legal steps an enemy needs to reach melee range. It plans for at least 14 steps, prefers 17 within four extra walking steps and retains a route down to 13. The arrival check requires 12. With a rest destination already selected and enemies at least three tiles away, the controller rechecks the entire route before allowing it to override a short escape. Every route tile must keep at least three tiles of separation. Closer threats, blocked routes, recent damage and room exits retain immediate escape priority. These are planning margins. Every movement and sit still requires current server state.


At a closed Hall gate, a normal Banshee or Puppet Master run keeps ownership and checks every 15 seconds for an open doorway or enough owned hats when their use is enabled. It resumes the same route after a verified change. A route-only check returns the blocker immediately. When theatre purchases are enabled, the router visits the shop for the confirmed shortage after inspecting the switches.

A durable intent records the pre-use item count before dispatch. Confirmation requires the native receipt and exactly one consumed potion. An uncertain use is retained across reconnects: unchanged or ambiguous counts never authorize another use. Exact fresh consumption reconciles the old intent. The session may reconnect for this supported reconciliation without resubmitting the use; sign-in refusal, verification and explicit stop still prevent retry. Private `potion-confirmed` diagnostics record confirmed uses without item keys.

## Ranked validated hunts

Kiting startup prefers an owned Frost Bow over Lotus Longbow or Broken Bow. Frost Bow uses a two-tile firing range. Otherwise startup retains an equipped supported bow, or equips the owned supported bow with the longest range. It prefers an owned Ice Quiver, replacing another equipped quiver when Ice is available in the bag. If Ice is unavailable it retains working arrows; when arrows are missing it falls back to owned Poison Quiver, then another compatible owned quiver. The farmer sends the explicit requested slot index and verifies that slot after every swap. The shared equipment operation uses one equip transaction and returns displaced gear to the bag only from its matching server receipt. Required owned equipment may be prepared below the generic action HP floor while alive; ordinary hunt/travel recovery still runs before work. Incoming damage, death, ownership and pending-transaction guards remain active. After each swap the farmer verifies the equipped slot and checks that the bow can attack before travelling or fighting. An unconfirmed swap releases the session and reconnects. Startup then reconciles fresh equipped slots and inventory, using a newly observed bag key only if the desired item still needs equipping. An unconfirmed swap is never blindly replayed.

`playthrough/scripts/hunts.json` owns the active targets; `playthrough/state/farming-validation/` owns immutable validation records. Each entry supplies map identity, grouped `primaryMonsters`, explicit `secondaryMonsters`, health policy, optional `combatMode`/loot filters and matching `validationRecord`. Primary variants form one target group. Empty secondary list means none; do not infer species from a global catalog. Live server aggression and damage observations override config labels.

Keep one active target entry per primary enemy definition. A target may include `locations` containing independently validated alternatives for the same primary group; see [shared location selection](../OPERATIONS.md#moving-between-locations). Catalog loading/publication reject duplicates, including partially overlapping groups. Secondary targets may overlap a dedicated primary hunt. Keep historical locations/evidence outside the active catalog; alternatives for different primary enemies remain eligible.

`status:selected` permits an explicit candidate with conservative checks; it does not claim sustainable benchmarking. `ready` requires matching evidence. Expired evidence/map changes invalidate a hunt; never renew records automatically. A fully observed armed build change rechecks health, retains damage reserves and separates measurements by build. Incomplete/unarmed/pending gear waits for verified state. Raw attribute points are not part of build compatibility.

An unconfirmed sit/stand result requests a safely released session refresh. Returning to the same healing loop would reset its watchdog while retaining stale posture; the failed posture is never replayed before fresh login reconciliation.

The host recognizes both its startup deadline and the shorter login handshake deadline as transient startup timeouts when no intentional stop or server notice occurred. The inner login timer must not be mislabeled as a user stop.

Read-only observation deadlines are classified by the shared host as requiring a session refresh. Farmers and gatherers release the old host through their existing safe shutdown lifecycle, then reconcile fresh state. Mutating command deadlines remain uncertain outcomes; this rule never replays an action or clears an uncertain reward.

During emergency melee, a trapped farmer that takes damage and receives no HP or hit feedback from the same blocker for at least 12 seconds and 12 accepted attack requests reports `combat-confirmation-timeout`. An available escape step still wins. Confirmed combat continues and the timeout never credits a kill. When required rest has no route, two settled movement refusals from the same tile and scene within 15 seconds also allow a fresh session, even on a quiet respawn map. Under threat a single settled refusal remains sufficient. Both checks wait for pending actions to settle.

Classified recoverable connection failures are handled inside the owning runner, including failures between commands when no action is pending. Preserve the original failure through native shutdown, release the old connection before reconnecting, and retain the selected hunt and accumulated counts. An explicit stop, server refusal or unsupported uncertain mutation still prevents retry. This recovery does not depend on an external scheduled monitor. Console JSON status is optional telemetry: a closed output pipe does not end the owning game run. Explicit stop signals and viewer-close still use the normal shutdown lifecycle; durable diagnostics remain separate.

Selected hunts without a benchmark have unknown ranking yield and cannot outrank a measured hunt by invented performance. Explicit target locks bypass death-driven target ranking and retain the user's hunt through respawn. Unexpected Python failures record code locations without exception values or local variables, so a future recovery defect can be located without logging account data.

## Playthrough updates

Screen candidates mathematically before travel: complete travel/setup/search/competition/fight/loot/healing time, rewards/material value, current-build survival and expected run duration. Use measured rates when available; distinguish predictions, short trials and sustained runs. Do not rewrite an unchanged recommendation merely to record a checkpoint. Retain the incumbent while an inconclusive replacement remains unproven and safe.

Publish from a temporary candidate outside managed state:

```sh
python3 playthrough/automation/farming/farm.py publish /tmp/new-hunt.json
python3 playthrough/automation/farming/farm.py check --monster TARGET --from-map MAP_ID
```

Publication validates first, writes immutable evidence, then atomically updates the sole catalog. Changed hunt content cannot reuse an unrelated validation record; never copy validation fields manually into catalog entries. Replacing the same target/location is an upsert; a competing location for the same primary enemy is rejected until the inferior entry is deliberately removed. A blocked publication records a concrete reason without erasing unrelated targets.

### Reachability checks for every added hunt

Hunts provide `mapId`, never routes. Verified transport legs live in the shared route catalog. On a settled unreachable path, routing may clear only explicitly cataloged destructible NPC obstacles on the terrain path to that exit. It uses a map-wide known-NPC observation, preserves unrelated NPC occupancy, and re-observes position/occupancy before replanning. These zero-EXP obstacles are not hunt kills or reward proof. Use the [automatic shared router](../../../tools/docs/PLAYTEST.md#destination-based-travel) to check current and intended common/respawn origins with `--from-map`. Ordinary passages/unlocked doors are discovered across available local maps. Only unsupported transport/gated access needs explicit reusable service facts; do not author a journey for every map pair or infer reverse links. Offline reachability, live traversal and combat validation are separate results. Missing maps/access remain explicit blockers, not successful handoffs.

When cached planning reports no route, the shared router rebuilds topology, parsed map metadata and terrain-distance caches once and replans with the same origin, access context and excluded portals. A genuinely unavailable route still enters the existing waiting flow; cache recovery never relaxes access or replays a game action.

Compare locations for the same material enemy by spawn supply/respawn, terrain, hazards, competition and full-cycle throughput. A successful kill or larger population alone does not prove optimality. Preserve one preferred active location and save comparison evidence under `playthrough/runs/`.

## Measured health policy

`healthPolicy` stores recovery `startPercent`, `resumePercent`, `reserveHp`, `measuredLossHp`, `sampleKills`, `evidence`, `measurementMethod` and per-monster evidence. Current derivation is `observed-fight-damage-v1`: sum observed HP decreases during the fight; healing does not erase damage. Maximum HP minus minimum observed HP is not fight damage. Unknown diagnostics remain unknown.

Per definition retain attempts, confirmed kills, worst damage, largest hit, total/max duration; include approach and any benchmark post-kill quiet time. Continuous hunts finish immediately on an authoritative own killing blow or own-target death plus EXP, then offer kill loot a bounded pickup handoff before native escape, until health falls below the combat reserve or looting ends. A disappeared target without matching reward remains unconfirmed and disengages immediately when threatened; it never holds the character still for a quiet sample. Interrupted fights contribute worst damage/time but never kills. Exclude preflight rejections/opportunity yields. Keep player HP changes due to equipment separate from incoming damage. `fightLargestHit` is per fight; retained `largestHit` is session evidence.

Admission/resume must cover the applicable worst-fight damage and reserve, including the native largest-hit margin. For selected hunts, the full observed fight loss already includes its largest hit; admission covers the larger of those bounds rather than charging the hit twice. Start/resume percentages alone cannot establish safety. Runtime evidence is scoped to observed builds and retained across reconnects. Relaunches also inherit matching map/build damage bounds from the previous run’s health receipt, without inheriting old kills or elapsed time; never reset a failed budget simply to resume. Impossible budgets follow the stopping audit below. New policies prefer50% resume while preserving measured damage reserves; old explicit policies remain readable.

### Evidence to record during hunt validation

Initial handoff screen:1–2minutes and at least3confirmed kills, recovery/pickup behavior checked, no deaths, ≤35% recovery. Stop earlier on danger. This screen does not establish overnight safety or global optimality.

Record build/equipment/maxHP; effective map hashes; target IDs; absolute EXP delta; total elapsed/search/competition/fight/loot/healing/travel; attempts/kills; worst damage/largest hit; deaths; pickup confirmations; health policy; contention and unresolved limits. Exclude inferred/unconfirmed rewards. Keep interrupted attempts and safety incidents. Health calibration currently requires a completed matching-build trial with at least120seconds and3kills, plus full `fightMeasurements` aggregates for every counted kill. Do not shorten that separate calibration requirement to the initial screening minimum. Existing pickup evidence may carry across species, but target drop rate and survival cannot. Use the source `health.py` formulas rather than duplicating a second formula in prose.

Normal runs save `playthrough/runs/farming-health-*.json`; `farming-last-run.json` links it as `healthEvidence`. Clean user/duration stops qualify only without deaths or mixed builds. Calibrate with `farm.py tune-health EVIDENCE`, then `check`; this republishes matching immutable evidence and never changes an already-running hunt. Verify species coverage manually: map/build matching alone does not prove every configured primary/secondary was tested.

## Check and act flow

| State | Responsibility |
| --- | --- |
| Check | Observe/reconcile state, enforce safety and goals, choose a fight, relocation or safe wait. |
| Act | Execute the chosen fight or relocation activity, then return to Check. |

The [shared overview](../OPERATIONS.md#how-a-run-works) shows the human-facing
observe → choose → act loop. Combat, healing and travel keep their own small
activity flows; they are not extra top-level states.

Session lifecycle is preflight→login→FSM→shutdown/report. Reconnect releases the old host before returning to login. Session lifecycle is not another combat FSM. Healing has one implementation in `resting.py`/farmer entry points; pending/death bookkeeping does not implement healing or travel.

## Decisions, efficiency and inactivity

Follow current server-known creature positions, not fixed spawn patrols. For kiting hunts with configured secondaries, Check reuses one primary-prioritized native selection for hunt choice and fallback instead of requesting the primary search twice. Combat still revalidates state before dispatch. Reachable primary targets take priority. When none are available, configured kiting secondaries take priority over exploration and use the same safe firing-position checks as primary targets. A secondary fight yields at a settled step when a primary becomes reachable again. Contested targets are excluded unless a recent server attack targets the farmer or repeated NPC steps close on the farmer without also closing on another nearby player. A wounded primary remains eligible with that evidence or with observed own hits and no conflicting attacker. A fight that reaches the attack batch limit with recent confirmed damage yields for a fresh selection. Identity disappearance or unsupported health never proves a kill. Retain a fight target during appropriate movement/reconciliation; defer stalled targets instead of oscillating among approaches.

Use shared target/path eligibility, portal/occupancy/threat checks, activity/history exploration and bounded failed-edge exclusions. Settled refused steps cool down60seconds; temporary occupancy3seconds. Do not shorten a refusal exclusion with later occupancy data. Normal spawn waiting sits safely, even at full HP; absence of targets alone never triggers reconnect. Stand only when acting.

Dashboard reasons and exclusive activity counters distinguish fighting, checking, moving, looting, healing, waiting and pause. Recent EXP needs warm-up/staleness handling; neither lifetime EXP nor a short burst proves a sustained rate. Inactivity reassessment may choose a valid compatible reachable alternative; otherwise continue safe waiting. Explicit target selection remains locked.

## Automatic hunt selection and competition

Compare only eligible ready evidence with compatible supported live build, effective map hashes, supported route, usable health budget and competition cooldown. Include travel overhead in selection. Candidate/selected profiles do not silently become ranked ready alternatives. Switching waits for pending actions and appropriate recovery, and adopts only after arrival. Different primary enemies may remain ranked alternatives; duplicate locations for one enemy are not menu choices.

## Action outcomes and pickup reconciliation

Branch on stable `reasonCode` and typed outcomes, not human-readable error text. Confirm a kill through an explicit server lethal hit attributed to this player, or the existing death/own-hit plus absolute EXP-gain evidence. Disappearance, rounded zero health, and a nonlethal prior hit alone do not prove a kill. Kill totals and kill loot handoff do not depend on EXP being awarded; zero-EXP own lethal hits have a separate `killsWithoutExp` counter. EXP and pickups remain actual observed rewards. Collect all permitted fresh kill-local drop types by default, including Eons and incidental materials. Material run goals (`--stop-item`) stop collection runs independently; do not add a `lootTargets` whitelist merely because a hunt targets a material. Add a pickup whitelist only when the user explicitly requests one. Optional `lootTargets` caps count total confirmed bag ownership, not predicted collection. Full bags/unsupported ground-item schema skip loot while otherwise verified hunting continues. No automatic dropping, selling or banking.

Eligible own-kill drops are collected before selecting another fight, including an approach near enemies while HP covers the combat reserve. Native movement health reserves remain enforced. Remember visible own-kill drops deferred by danger and revisit them after recovery before selecting another fight. After a confirmed kill, nearby enemies and incoming hits do not interrupt looting while HP covers the combat reserve. The farmer explicitly ends the loot phase before selecting another fight.

An unavailable/unconfirmed pickup is never credited or resent. Re-observe inventory/pending state and quarantine the observed identity/coordinates/amount until it disappears. Preserve exclusions across reconnect; map changes clear map-local exclusions. At128quarantined visible identities, pause loot instead of evicting evidence for replay. Unknown refusals/unresolved mutations retain failure handling.

## Recovery and stopping audit

Safety notifications can be consumed while reading observations. A farmer waiting for native recovery also verifies a fresh ready/alive snapshot, explicit native Idle, no pending actions, no immediate danger and a matching safe rest-site observation. That settled proof releases the wait even if the earlier `safe` notification is no longer queued; unknown or unsafe state never does. The next Check performs normal healing/return decisions without replaying interrupted input.

| Condition | Required behavior |
| --- | --- |
| Low HP/threat/interrupted fight | Native retreat then verified safe healing; retain attacking passive targets as threats. No unsupported escape or unsafe loot chase. |
| Healthy native escape loop | Request guarded hunt handoff only at configured resume HP, without immediate danger or pending actions. Native verifies quiet separation and escape room; confirmed handoff forces fresh observation/target selection. Refusal retains native recovery. Explicit stop/manual ownership and required rest cannot yield this way. |
| Rest tile unsuitable | Recheck for3seconds, then request native heal recovery and yield until safe. Never sit on unsafe ground or wait indefinitely under a healing label; pending ownership is reconciled before requesting recovery. |
| Healing stalls | Renew posture after120seconds without HP progress; keep cancellation/deadline and threat guards. |
| Death | Wait authoritative respawn/readiness, heal, route from observed map. With fewer than10kills that life consider another eligible hunt; otherwise retain. Explicit selection stays locked; no eligible alternative retains the hunt. Life kills survive reconnects. No invented revival. |
| Unavailable/blocked return route | Reobserve and retry planning every15seconds; expose actual error during backoff. Unknown transport access is never guessed. |
| Unusable health budget | Retain failed evidence; fully heal and evaluate supported alternatives. A reserve≥maxHP cannot authorize travel; no usable alternative/safe travel means a concrete stop. |
| Ground schema unavailable | Skip loot; verified combat may continue. |
| Combat schema unavailable | Observe15seconds, then refresh only a settled supported session. Scene/challenge input locks remain observation-only. |
| Missing EXP or stale health policy | Wait/reobserve, preserving verified zero versus unknown. |
| Inventory unverified / Dash unconfirmed | Safely release/reap old host and refresh. No action replay; disable Dash for rest of run after uncertainty. |
| Engine busy/pending ownership | Reconcile;150second recovery deadline then safe refresh, never duplicate dispatch. |
| Settled movement failure | After≥2failed walks and60seconds without map/position/kill/pickup progress, refresh only when no action pending and not sitting. Ordinary spawn waits do not qualify. |
| Classified network/startup/readiness/port failure | Release old host; retry with capped backoff and original deadline/cancellation. No attempt-count cutoff. |
| Login/server refusal, notice, unclassified closure, unknown result/error, essential file/ownership failure | Stop with actual cause; never turn an unknown failure into a retry or success. Log-write failure alone is nonfatal. |
| User stop/terminal close/signal or finite duration | Shutdown/report; release account lock before leaving a finished results viewer open. |

Startup backoff is5/15/30/60seconds, capped at60; post-readiness reconnect backoff follows `retry_policy.py`: exponential5/10/20/40seconds then60cap, ±20% jitter below cap; a connection≥1minute resets consecutive failure count. Total statistics remain cumulative. EOF after ready is retryable only without deliberate stop, server notice or cancellation. Pre-world EOF is retryable only when native login explicitly confirms the connection closed before credentials were sent and no server notice occurred. The host emits `failed`, `startupRetryable:true`, `failure:StartupConnectionClosed` and a typed pre-sign-in cause; the existing release/backoff loop handles it. Generic/unclassified `login-closed`, sign-in uncertainty, explicit refusal and account-in-use remain non-retryable. Movement-timeout arrival on a different map with positiveHP≤25% is logged as inferred respawn, not a confirmed death packet.

After a retryable WorldConnectionClosed during live play, an unknown initialization reply on the first replacement host allows one fresh handshake after 30 seconds if there is no server notice or pending command. A second unknown reply stops the run. Initial launches and explicit refusals remain unchanged.

The shared host reader retains the first classified failure through subsequent stopped/exit acknowledgments. A clean shutdown after a network failure does not turn that failure into a deliberate user stop; refusal and verification failures still cannot be promoted to retryable ones.

### Retaliation and retained safety incidents

Interrupted passive attackers remain danger. Cancel unsent fight/facing intent before retreat; retain worst-hit reserve. Prefer reachable clear ground, then lower exposure or a known exit. Unattributed recent damage still prevents declaring safety. Safe means settled separation and3seconds without damage; `retreat-blocked` is not safe.

Private `.incidents.jsonl` retains retreat/death evidence and preceding120sanitized records outside rotating routine logs. No credentials, raw packets, player names or inventory keys. Cleanup only on deliberate user request.

### Movement timeout recovery

Allow2seconds for normal step reply, then a read-only appearance refresh and2seconds reconciliation. Confirmed arrival/correction resumes planning; confirmed unchanged origin permits only one still-valid step retry. Newer input/cancellation prohibits retry. A second unchanged-origin reply returns to blocked-edge replanning; silence disconnects. Pickup requests never replay through movement recovery.

### Waiting and short exploration

The farmer uses the native `safety.immediateDanger` observation for idle danger,
including the controller's threat identity/range and recent damage. Merely seeing
an aggressive creature does not force the full-health loop into reconciliation.
Older hosts retain conservative visible-threat handling. Native retreat, safe-rest
checks, damage detection and combat health reserves remain authoritative.
Ranged target admission tests a reachable maximum-range firing position using the
same terrain, portal, escape-room and third-party-threat checks as combat. A
Guardian near the enemy does not exclude a safe firing position on the far side.
Ranged third-party avoidance uses a two-tile warning margin; terrain, occupancy,
health reserves, recent damage and native emergency escape remain enforced.
When a committed target closes the gap, kite mode never falls back to adjacent shots or a melee finishing approach. If no guarded firing route remains, it disengages and lets recovery/target selection replan. Ordinary non-kite bow combat retains adjacent firing. Reserve and third-party-threat checks
still precede each attack. Losing an unattacked target without immediate danger
returns to selection instead of fleeing distant creatures.
Visible but rejected targets are reported as waiting for an opening, with the
selection reason, rather than as missing spawns.
Exploration accepts safe destinations closer than eight steps, including cramped
arrival areas; the local search horizon and threat/terrain checks are unchanged.

### Automatic CAPTCHA handling

Supported native challenges remain in the same connection and require server acceptance; duplicate/replacement handling belongs to the shared engine. Never expose/log answers. Decode/acceptance failure closes with nonretryable `captcha-unconfirmed`. Stop and uncertain-transaction guards retain precedence; do not guess unsupported responses.

### Session boundary and stopping points

Explicit viewer close stops after3second navigation/reload grace. Missing dashboard heartbeat warns after2minutes but does not stop; returning heartbeat clears the warning. Viewer liveness is not game connectivity. Automatic ports and startup readiness belong to the current child, never an unrelated listener. A finished viewer cannot cancel a later session.

Pauses remain connected and observe; terminal outcomes disconnect. An unsupported respawn may wait indefinitely until supported state, user stop or deadline. Never claim paused means safely disconnected.

## Attribute points

The farmer neither chooses nor spends points. Deliberate guided `train-stat` is separate; no validated automatic allocation formula exists. See [playtest controls](../../../tools/docs/PLAYTEST.md#guided-stat-allocation).

Shared [preflight/status](../README.md#preflight-and-compact-status) is the first diagnostic entry: `farm.json` contains current run progress and last confirmed action without parsing the full log. `farm.py check` reports all independent available blockers and explicit live-check deferrals. It never starts a host.

## Diagnostic logging

Read compact run status/report first, then the relevant JSONL interval and incidents on failure. Keep raw evidence under ignored `playthrough/runs/`; do not append routine histories to policy docs. Reports distinguish user/goal/duration/failure and observed outcomes from attempts. [Historical implementation/validation notes](archive/README-20261024.md) are reference-only; unresolved live checks are in [tools TODO](../../TODO.md).

## Locations and checks

Public entry: `farm.py`; session/ownership: `session.py`, `ownership.py`; session totals and final evidence: `reporting.py`; FSM: `flow.py`; policy: `profiles.py`, `health.py`, `hunts.py`; actions: combat/movement/loot/resting/recovery/dispatch; telemetry/logging: `telemetry.py`, `run_log.py`; shared travel: `../routing/router.py`; gathering: `../gathering/`. Chicken Feather goals use the standard farmer with `--monster 48:3,184 --stop-item 618:QUANTITY`.

Offline suite: `python3 -m unittest discover -s playthrough/automation/tests`. Native controls build with `client/scripts/dotnet-local.sh build tools/playtest/host`. Offline success does not establish sustained live safety or UI parity.


### Currency and the bag reserve

The ordinary-item bag reserve does not apply to Eons (canonical item1, weight0).
A near-full or full bag can still collect eligible currency stacks. Currency
continues to require a fresh confirmed-kill scope, safe approach, supported ground
state and server-confirmed pickup; it cannot bypass uncertain-pickup exclusions
or opt-in loot filters. Ordinary items retain the reserve until item-specific
weight admission is available. Old visible piles are not automatically treated
as the current kill's drops.

Shared quest travel approaches the fresh observed NPC through terrain-checked native walking. Unconfirmed arrival requests a session refresh before replanning. Refreshed map files retain routing eligibility only when navigation matches an intact approved baseline; changed collision, portals or PvP remain excluded.

Delayed bed travel retains its durable pending intent across reconnects. Arrival is confirmed only on the destination map. If recovery has stood up beside the original bed, routing explicitly confirms standing and a fresh source-map scene before recording the old transition as interrupted; it never labels this as successful travel. The bed wait allows up to 120 seconds before refresh. Native movement-confirmation timeouts retain the ordinary-walking fallback across replacement sessions, including failures before a correlated Dash reply.


### Defensive melee corners

An explicit melee profile may opt into `cornerMelee: true`. The farmer searches up to 48 confirmed ordinary steps for a reachable one/two-opening position, rejecting candidates within four tiles of another aggressive creature before preferring one opening, then retaining a still-safe existing anchor, fewer enemies within eight tiles and travel. It avoids portal aprons, hazardous/special route tiles and occupied squares, and approaches through confirmed adjacent `directStep` movements. Once positioned it uses native `holdPosition` combat; it never chases a target out of the corner. After confirming that a defensive anchor is reachable, an idle target gets a committed bait approach before any retreat toward that anchor. This prevents walking out of visibility, losing the actor and resting at full HP. The bait approach is bounded to 12 adjacent steps and returns to the anchor only after observed pursuit or close contact. Within six tiles it pauses up to three seconds to observe pursuit before stepping closer. The bait path uses the same terrain, occupancy, threat and portal-apron checks as corner positioning, so a forbidden shortest-path step causes a safe detour instead of a repeated refused shortcut. Fresh native pursuit evidence distinguishes an approaching enemy from one that needs bait; stationary combat can wait for a known approaching target beyond the ordinary 12-tile fight-entry range (bounded to 48), with the normal progress/health/ownership guards retained. Missing corners yield to ordinary recovery/repositioning rather than an exposed charge. Fresh actor coordinates are bound by instance/definition, not assumed to exist on a target-selection result. Navigation failures get a bounded exclusion and map changes reset positioning intent.

The Banshee profile enables `fixedCornerPull`. It returns to the configured hold, rechecks the route one tile at a time when scouting back, and only baits at recovery HP on an isolated pull within the configured scouting distance. An injured Banshee runner completes recovery before accepting a handoff from the native retreat controller. After a southern escape in the lower Hall, it returns via the west aisle before selecting another target.

For Banshee, `cornerStride: true` lets the farmer request two straight, already-checked tiles on its return to the preferred one-opening corner. The player must face both tiles. If either tile brings the player closer to an aggressive NPC already within four tiles, the farmer takes a single guarded step. The final step into the corner is always guarded. The native movement controller chooses whether to walk or dash.

This strategy preserves gear preparation, potion policy, measured damage/reserves, target ownership and the normal confirmed-kill loot handoff. Loot movement may leave the corner; subsequent combat rechecks terrain. A single open neighboring tile does not guarantee one attacker because NPCs may stack. Bogoman838 and Banshee886 are opted in. A held continuous fight that has sent no attacks can rebind to an eligible adjacent creature of the same definition when it blocks the selected distant pursuer. This preserves the anchor, health budget and command identity; it cannot switch after attacking or change primary species. Another threat closing within four tiles from a different approach causes an early escape before the second exit fills. A true one-opening hold does not acquire another attack approach merely because a queued enemy turns behind the wall; it retains ordinary HP/ownership limits, and this does not promise one attacker because monsters may stack. An overrun excludes the hold and its adjacent fallback squares for60seconds, including zero-damage refusals, before damage evidence/recovery proceeds. Farmer escape now shares the collector’s acute melee-exposure scoring instead of using only the broad distance gradient; collision, portal, refused-step and health guards remain. Same-ray queues behind the selected enemy do not alone trigger this overrun guard. Sustained Banshee safety has not been measured.


## Auction access during farming

Home Hub market reads use the same owner's bounded `market-read` lane and may complete during combat without taking over the action. Buy/sell/collect confirmations remain queued for a safe rest site; their consent, durable intents and uncertainty reconciliation are unchanged. Read replies are correlated separately from the normal action queue. No second login or direct process-input injection is used. December2 read-only Bogoman acceptance returned My Listings and15 browse listings during native `fight`; the run continued to1kill/+720EXP and was safely stopped. Evidence: `playthrough/runs/auction-concurrent-20261202.json`. Concurrent Gift Box/proceeds views remain separately live-unverified.

### Boxed-in melee recovery

`emergencyMelee: true` is an explicit melee-only option requiring a configured owned weapon and shield. Bogoman838 enables it with SawBlade1004/AirGuardShield1158. Every baiting/positioning step now checks at least two clear neighboring escape squares when multiple aggressive creatures are within eight tiles; the native dispatcher rechecks the live step before sending it. This supplements final-corner selection and does not prohibit an isolated one-approach hold.

When native recovery finds no escape route, it may face and attack an adjacent permitted primary blocker with the configured gear. It never chases, equips, uses a bow or steals a contested creature unless existing retaliation rules permit it. It keeps the shared engine's attack cadence, pending-write, verification, scene and explicit-stop guards. Emergency swings intentionally remain possible below the combat reserve; escape is retried before every subsequent swing. Any available escape route takes priority, even if the attacked creature is still alive. While boxed, the same eligible adjacent blocker remains preferred until it dies or becomes unavailable; no death is inferred and no target is chased. Explicit stop and forced scene/life changes retain their guards. Server-marked own killing blows enter a bounded observable recovery-kill ledger and are counted once by the farmer; attempts, disappearance and EXP alone do not count. New own-kill drops are remembered with their observed identity; above the reserve the existing native loot handoff permits immediate collection, while low-HP recovery retains those drops for later reconciliation. No uncertain pickup is replayed. Native loopback tests verify a boxed20%HPactor killing an adjacent blocker and refusal with mismatched gear; survival on the official server is not guaranteed.

Recovery requests are acknowledged even while a prior retreat owns the controller. Explicit recovery may supply the same allowed emergency melee definitions and verified loadout as a walk/fight, so a boxed startup can arm fight-back without waiting for ordinary hunting to resume. Unknown intents are rejected. Manual-control hosts reject automatic recovery rather than entering a mode in which emergency fight-back is disabled. Ordinary farmer resting measures terrain-legal attack separation for nearby coordinates in disconnected rooms; pending actions, recent damage, hazard memory and mining-specific rest calibration remain separate guards.

### Selected defensive areas

An optional `combatPosition:{x,y}` selects a fixed one-entry hold; `stagingPosition:{x,y}` selects safe setup ground in that same area. When the hold is in another disconnected room of the map, the shared local transport planner uses only fingerprint-matching, evidenced entries in `routing/routes/verified-local-transports.json`; it never guesses reverse bed links. The farmer heals before transport, confirms its one seat request, checks exact same-map arrival, stands immediately and heals at staging before entering combat. Pending transfer intents survive reconnects. Source-map identity alone never confirms same-map arrival. Both routing planners use the same map-specific list of explicitly reviewed fingerprints. Nightmare Hub versions 0460 and 0461 share the verified bed links after comparison of terrain, portals, hazards, seats and arrival clearances.

Ordinary transport walks use explicit `travelOnly` with the hunt HP budget, keeping travel topology separate from combat approach rules. A confirmed warp bed has a bounded120second wait only while still in the same chair above its HP reserve; explicit stop, displacement, scene change and reserve breach end it. A planned final `defensivePosition` step may enter a verified one-opening hold with emergency melee armed; the ordinary two-exit pack guard remains on other approach steps.

For a guarded, non-dashing walk back to a defensive position, the controller checks live enemy positions within three tiles of the player while retaining stable distant route costs. It avoids entering melee or walking between two enemies within two tiles. The final verified one-opening destination keeps its exception. A blocked destination under pressure yields to recovery. A return also budgets the largest observed controller hit above reserve and rechecks movement when the client is ready. A healthy, displaced fixed-corner hunt at least 12 tiles from the hold can request this route after losing its corner path, even inside its pull radius. This requires trap-free surveyed terrain, no active recovery latch and no immediate danger.

At the selected hold, the farmer waits for reachable enemies rather than wandering to activity hints. A healthy confirmed held kill gets a1.5second same-scene/same-tile/above-reserve handoff for loot and the next fight; it does not trigger an immediate broad-radius retreat. All ordinary HP, ownership and uncertainty guards remain. One opening does not guarantee one attacker: December2 stationary server observations showed two Bogomen sharing a normal entrance tile for about12seconds and both attacking a seated player.

`roomRecovery.localFallback:true` applies only when terrain proves the configured ordinary outside exit belongs to another disconnected room. Combat still stops at the retreat threshold, native escape seeks safe separation locally, and healing still targets the configured resume HP. This prevents waiting indefinitely for an impossible ordinary walk through an interactive bed. It does not assume a reverse transfer is safe or replay an uncertain bed use.

A configured `scoutPosition` permits bounded ordinary scouting only at resume HP when no live aggressive creatures are in view. Once an eligible target appears, normal pursuit/baiting returns it to the held position. Empty scouting pauses briefly, then returns to the hold rather than exploring the whole map. Empty-view checks may request the shared F12 world refresh at most once per minute, only at quiet full health; a socket write is reported as attempted, and the next check waits for authoritative rebuilt actors before moving.

Low-health room recovery remains latched through tactical interruptions until resume HP is actually observed. Clearing a heal is tied to confirmed health, not a consumed safety notice or rising above the combat-entry floor. Initial area setup also heals fully on reconnect, and a completed heal schedules one return to the selected hold without undoing an in-progress bait approach. Emergency policy is acknowledged before any hunt-map work through `recover recoveryIntent:"policy"`; this configures allowed definitions/gear without sending gameplay input.

A configured fixed melee hold is retained only for an enemy within two tiles or fresh observed pursuit. A visible distant idle enemy uses the existing bounded, terrain/threat-guarded bait approach before returning to the same anchor. Merely being within twelve tiles is not pursuit evidence; December3 observations found repeated zero-attack holds caused by that shortcut.

### Local recovery without a verified outside exit

`roomRecovery:{localOnly:true,retreatPercent:50,resumePercent:100}` uses the existing health reserve and latched full-health recovery inside the current area. It never requests an outside doorway; `mapId` and `localFallback` cannot be combined with this explicit mode. Native escape must still establish a safe rest site, and owned healing potions remain restricted to confirmed safe recovery. Measured damage can raise the departure floor; neither the percentage nor a corner guarantees survival.

Banshee886 and PuppetMaster888 selected profiles on HallOfPain666 use this mode with SawBlade1004/AirGuardShield1158, emergency primary-blocker melee and separate authored hold/staging/scout candidates. Sparse trap objects are parsed separately from collision tiles and excluded from defensive positioning, baiting and scouting. Missing/malformed trap data is unknown, never an empty hazard set; ordinary routing retains its existing prefix metadata behavior while defensive movement refuses unknown hazard coverage. The actual map has168authored trap placements. Static checks establish candidate geometry/path eligibility only. Shuffled/gated inbound access and sustained combat/caster pursuit remain live-unverified; do not advertise these candidates as AFK-ready.

Scouting waypoints use exact arrival (`stop_distance=0`) through the same guarded path search; NPC baiting retains its two-tile standoff. Do not reuse an interaction-distance goal for a location that must enter server visibility. Productive inactivity is measured separately from movement freshness: coordinate changes still reconcile locomotion, but only confirmed kill/pickup counters or absolute EXP changes reset the productive watchdog. Travel, healing and pending-operation guards remain, and inactivity alone does not reconnect or replay any action. December3 postmortem: eight kills in37902s,0inactivity rechecks and repeated26,29↔30,28scouting despite configured32,28. Short combat acceptance did not establish long-run progress.

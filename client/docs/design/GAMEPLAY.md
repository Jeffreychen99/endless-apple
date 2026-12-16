# iPhone gameplay behavior

Target contract for the native iPhone client on the current official Endless Online server. This guide describes intended behavior, not a claim that it is implemented. Read [TODO](../../TODO.md) for completion, [shared style](UI-STYLE.md) and [HUD](HUD-STYLE.md) for presentation. Mac is deferred.

## Evidence and design intent

The user requests smooth four-direction isometric movement, X-shaped controls, tap routing, held attack, real NPCs/mobs and world interactions. The saved desktop captures establish the visual presentation of entities, inventories, speech and dialogs. The [short-video observation log](../references/VIDEO-NOTES.md) adds a traversal/HUD reference; it does not verify today's official-server timings, collision exceptions, combat rules or packet formats. Treat the rules below as the requested mobile contract unless explicitly labeled observed. Verify mechanics against current-server behavior and recovered client logic before coding guesses.

## Session and world entry

Login → character selection → explicit character Login → loading → playable world. Opt-in remembered credentials stop at character selection. Loading must not briefly show another character's map or accept movement before world state is ready.

Apply the authoritative map, position, identity and available entity snapshot coherently. Missing optional art/data should have a bounded fallback and tracked diagnostic, not silently fabricate stats or declare complete rendering. A failed entry returns to a usable retry/selection state. Unrelated server updates during selection must not be treated as its result; wait for the actual welcome under a bounded deadline. Allow a new connection immediately after the previous attempt ends, with one attempt active at a time and no arbitrary minute-long client cooldown. Never expose raw protocol details in ordinary play.

On disconnect/background/exit, cancel held controls, paths and pending interaction intent. Re-entry must establish a fresh valid world state; no replay of stale attack or movement commands. The live game is not paused merely because a menu is open.

Optional map resource records outside the map bounds must not block entry. The shipped map 1331 is 55×55 but contains resource nodes beyond those bounds; skip those nodes after consuming their complete records. Preserve original sequential resource IDs for valid nodes, and continue rejecting truncated data and invalid collision/graphics sections. This is a current-asset compatibility case absent from the classic MonoGame resource format. Live entry and a server-confirmed step/return passed on this map after the correction.

Scripted NPC dialogue appears in the existing speaker-anchored speech bubbles. Only speakerless narration and actionable scene errors use a caption panel; do not duplicate spoken lines or routine playback status at the bottom. Scene presentation and speech never change authoritative NPC coordinates or input eligibility.

A server-authoritative NPC hit can arrive during a local cutscene. On positive damage to the local player, hide the scene overlay and restore gameplay input immediately so the player can move or defend. Continue the script internally and send its normal completion acknowledgement only when it naturally ends; do not grant quest progress or suppress authoritative damage locally. This exception does not weaken input locks for ordinary scenes or incomplete map entry.

## Movement, facing and camera

The Aeven North Entrance cave corridor uses current special tile type 15 at rows 9–10 before the plain portals at row 5. Those approach tiles are walkable, like entrance type 14; do not classify every special tile as a wall. The official loader (0x45fea4–0x460358) leaves type 15 collision flags clear. MonoGame's tile-spec classification supports distinguishing traversable special tiles, but its classic numeric IDs cannot be copied. A bounded live before/after check confirmed that allowing type 15 restores routing from (24,12), entry to map 13, and movement after arrival. Walls and gated portals retain their restrictions.

- Four logical directions project onto the two diagonal screen axes. D-pad artwork, hit regions, tile picking, facing and animation must share that mapping; verify all four directions against a known map.
- A short D-pad tap in a direction different from current facing turns without taking a step. Holding turns first, then starts walking after a 180 ms turn-only window; a tap in the current facing direction may step. Facing and movement remain separate commands.
- Press/hold starts a continuous sequence of permitted steps. Releasing cancels unsent steps and pending door-entry intent; a sent in-flight step finishes at its existing walking pace, without accelerating on release. While traversing a rendered segment, body and equipment face that segment; finish the old axis before rounding a corner. Allow at most one unsent step; reserve in-flight movement before an asynchronous socket write. Server readiness callbacks must not initiate repeats: the main-thread display input sampler owns held input. Local travel uses a constant360ms per tile of remaining cardinal path, including joined segments. Do not stretch local animation to match packet/input jitter or accumulate presentation slack. The engine alone owns the360ms dispatch guard, including confirmed-position headless control when presentation prediction is disabled; the display input sampler reads held state and engine eligibility without a second repeat interval. A real dispatch/confirmation gap may pause travel at the sent destination; it must not invent another tile or slow every following step. Remote jitter buffering remains separate.
- Keep travel, footfall animation and equipment frames coordinated. Consecutive steps should join smoothly without returning to idle each tile. Local foot frames follow distance traveled (two frames per tile, four-frame cycle), retaining phase across joined segments and release. Waiting at a destination freezes the feet before bounded idle recovery. Use measured timing and monotonic animation time, not frame-rate-dependent increments or guessed video speed.
- Entering or leaving a current hopping tile (type33) uses Ethan's stepping-stone presentation: one held walking pose and a small rise/fall reaching16 original sprite pixels. Sample the actual traversed ground edge, including a retained corner, so acknowledgements and release do not restart the arc. Body, equipment, attached effects, feedback anchors and picking rise together; camera and map markers remain ground-based. Sitting, death, casting and attacking retain their pose priority. This is automatic presentation of an ordinary permitted adjacent step, with no jump button, water/wall exception or additional movement request. Raised graphic layers alone do not trigger hopping.
- Direction input requests facing even if forward travel is blocked. Send only legal turn/step commands; a blocked turn must not locally move the character through the obstacle.
- Server position and occupancy are authoritative. Prediction, if used, is bounded and reconciled; avoid oscillation, teleport-like corrections and unlimited retry loops. A missing walk acknowledgement triggers a bounded own-position query. A reconciled original tile settles the old request without resending it: held input and automation choose their next step from fresh coordinates and occupancy. The confirmation budget starts at dispatch, including time spent writing. Terrain, doors and dynamic entity occupancy must be distinct checks. Do not assume every server has identical player-collision exceptions.
- Camera follows the rendered player smoothly at a stable scale and projection unless the user drags to inspect the map. One-finger dragging anchors a fixed inspection camera at the displayed map position, independent of player movement. Clamp its center to the actual map rectangle, with no player-relative radius; attack resets it to centered follow in both normal gameplay and Map, preserving zoom. Both modes use the same 0.25×–2.5× limits; Map has no Fit action. Pinching and opening drawers retain the offset. Closing the Map overlay carries its inspected position and zoom into normal gameplay; it does not restore an older camera or recenter automatically. Frame changes from opening inventory/chat must never refit the map or shift the player. Preserve genuine map-edge voids rather than invent scenery.

## Tap destinations and interaction intent

One active intent at a time. A new tile tap replaces the old route; manual D-pad input or attack cancels it. Record the destination in map coordinates so the subtle bracket marker follows camera motion correctly. Clear it on arrival, cancellation, transition or unreachable outcome.

Resolve taps in this order: active UI/modal hit regions; a selectable visible entity or interactable footprint; walkable terrain. Use actual sprite/footprint rules rather than selecting a hidden object behind a panel or an arbitrary bounding rectangle. When targets overlap ambiguously, provide a restrained disambiguation rather than triggering several actions.

| Target | Intended result |
| --- | --- |
| Walkable ground | While seated on ground or a chair, consume the tap only to request standing and clear any route/approach; do not queue walking after the posture reply. A subsequent tap while standing routes to the chosen tile, re-evaluates dynamic obstacles after progress and stops with concise feedback if unreachable. Entity/object and active spell targeting retain their earlier priority. |
| Friendly NPC | Request dialogue immediately on tap without auto-approaching; respect server acceptance/rejection |
| Hostile mob | Resolve target/facing feedback; attacking remains an explicit attack action unless a later user decision adds tap-to-attack |
| Chest / billboard / resource | Approach valid range and perform the verified object-specific interaction; never treat the occupied object tile as a walk destination |
| Door / portal | Walking into a door requests opening; confirmed open state permits entry onto its portal tile. Tapping doors is deferred. Transition into/out of the building only from confirmed server state |
| Ground item | Tapping its square while adjacent requests pickup by ground-item identity; the server decides drop protection/eligibility. Preserve bag and ground state until confirmed updates; explain rejection without erasing the item |

Interaction intent has a target identity, map and valid range. Cancel it if the target disappears, the map changes, manual controls take over or progress times out. Approach should issue one interaction when eligible, not one every animation frame. Chest opening, harvest, dialogue and pickup are separate behaviors; there is no assumed universal action packet.

## Combat and actor life cycle

- Hold the attack control to repeat permitted basic attacks; release, cancellation, a modal, backgrounding, death or leaving the world stops repetition. Keep movement/attack coordination explicit and avoid queued bursts after latency.
- A locally displayed swing communicates attempted action. Only server outcomes establish hit/miss, damage, HP change, death, rewards or drops. Show compact world-anchored feedback when those events are decoded; no invented damage numbers.
- Render original directional body/equipment attack poses. Separate melee, ranged and special effects when verified rather than reusing a sword swing for everything. Frame timing must be measured from source/live behavior, not inferred from an edited guide clip.
- Maintain separate player and NPC identities, positions, facing, appearance and animation state. Create, update, remove and respawn entities from validated state. Removal clears collision/targeting; new entities must not inherit a removed entity's animation or health.
- Player, NPC and monster logical ground anchors use the projected tile center. Player feet do not receive an extra floor half-height. NPC artwork additionally uses its original per-graphic X/Y metadata: mirrored X and16−Y, with verified contact-frame offsets during attacks. Do not substitute a blanket16px shift or infer a baseline from transparent bounds. Body, attached feedback and picking share the artwork placement; collision and map markers retain the logical tile anchor.
- Large mobs retain their silhouette and world anchoring. Depth-sort scenery and actors using verified ground anchors/layers, so tall sprites can occlude appropriately without changing their collision footprint to their whole image rectangle.
- Death and recovery follow verified server flows. Do not autonomously spend resources, revive or dismiss a meaningful choice during tests.

## Inventory, equipment and character state

Inventory items use real identity, quantity, appearance and supported footprint metadata. Selection reveals relevant actions without implying unsupported operations. Equipping/unequipping updates bag, paperdoll, world appearance and stats only when confirmed; handle rejection without duplicates or disappearing items. Destructive drop/junk operations require a deliberate choice and suitable confirmation, never test them merely to check button styling.

HP, TP, SP and experience/TNL share one authoritative character state. Unknown differs from zero. Verify whether each decoded field is current, maximum, remaining or cumulative before deriving a fill. Update world and HUD atomically enough to avoid a new level paired with stale progress. Do not infer stamina drain, regeneration or EXP formulas from visual bars.

## Chat, menus and interruptions

Switching apps, returning Home, locking the screen and temporary interruptions must not deliberately log out. The single game connection belongs to the application lifetime, including scene detachment/reconnection. On inactivity, stop held movement/attacks, unsent route steps and gathering intent; retain authoritative state and the existing socket reader. Suspend drawing until the scene becomes active. Returning must not replay held input, start another login or create a second connection. On iPhone, leaving the world closes its connection and reopens character selection through a fresh sign-in using credentials retained in memory for that sign-in lifetime. Account logout from character selection clears those credentials. Quitting the app ends its connection.

On the first inactive callback of an active connection, request one finite UIKit background execution allowance before stopping presentation/audio. Repeated inactive/background callbacks must not allocate duplicate allowances. Release it on foreground return, connection completion, explicit logout or system expiration. Expiration releases only the allowance: it must not cancel the connection, clear the character or renew itself. A subsequent foreground/inactive cycle may request a new allowance. This supports brief lock/unlock and pending network work without a silent-audio or other false background mode.

iOS can suspend or terminate a background app, and the game server may then time out its connection. Preserve an existing connection where possible, but do not claim indefinite online execution or disguise a closed connection as a playable session. A detected connection failure returns to sign-in with clear feedback. See Apple's [scene lifecycle](https://developer.apple.com/documentation/uikit/managing-your-app-s-life-cycle).

Opening a menu keeps the world and controls spatially stable. Inventory begins minimized. Chat text focus prevents gameplay input from interpreting typing/taps as attacks or movement. Closing the keyboard restores input deliberately, without resuming a previous hold.

A modal NPC/shop/chest dialog captures input and stops held actions; it does not pause the online world. Keep context visible and permit dismissal. Normal drawer opening does not silently create a new move/attack intent. World speech balloons and the compact chat log serve different roles; anchor balloons to speakers and bound their lifetime without permanent clutter.

On iPhone, tapping the exact tile of a crafting station opens its shop when no visible interaction target is hit. Use the live station instance and preserve existing target priority. Nearby ground taps remain movement input.

Local world speech is attached only to an actor already in the current snapshot. An own queued message produces no balloon until its write completes; its matching echo confirms the log without restarting balloon expiry. Facing, walking and an ordinary appearance refresh preserve the same speech object. Removal/map transition clears it, and a later appearance never replays a previously unknown speaker's message. Use monotonic expiry adapted from desktop ChatBubble, capped at ten seconds, with at most32 player/NPC speakers combined. Speech text is excluded from actor diagnostics/serialization; the bounded chat log remains the complete message source. Party speech requires verified membership; NPC speech uses the current batch/single layouts, known living NPC identity, optional local log and character token expansion. Player and NPC balloons share one32-speaker bound and separate identity namespaces.

## Verification scenarios

Track unfinished implementation and validation work in [TODO.md](../../TODO.md). A screenshot or successful connection alone cannot check these outcomes:

- Enter the chosen character/map; disconnect and re-enter without stale entities, controls or another account's state.
- Hold each direction for several tiles, release midway, turn against walls/NPCs/players; compare footfall and travel cadence under latency.
- Route around static and moving obstacles; replace/cancel a route; verify marker alignment and unreachable handling.
- Open/close every drawer and chat keyboard while stationary and moving; compare identical world coordinates and projection.
- Hold/release attack, change facing, receive real hit/miss/damage, observe removal/respawn; distinguish send success from combat success.
- Enter a supported door/portal; verify map/state replacement and cancelled old intent. Repeated taps must not trigger duplicate entries.
- Tap NPCs without automatic approach; approach/interact with chest, sign and resource through each verified flow; ensure modal input cannot leak into movement/attack.
- Verify inventory/equip updates and actual HP/TP/SP/TNL values against the same live character. Use non-destructive checks first.

Open questions requiring official-server evidence: exact cadence and animation timing, collision exceptions, interaction ranges and object-specific packets, resource cooldowns, portal flows, full combat/death events, and SP/EXP semantics. The source clip does not resolve them.

### Desktop-source animation reuse

Front melee strikes require the weapon frame 17 above the body as well as frame 14 behind it. Back equipment uses attack sprites 3/4. Ranged subtype 1/2 uses body sheet 7, weapon 18/19, armor 21/22 and a standing recovery pose; do not send it through melee selection. These rules are adapted from desktop `CharacterSpriteCalculator` and the property renderers, with current asset-layout adaptations. Visual pose checks do not establish projectile or damage protocol support. Consult [engine reuse](../architecture/ENGINE-REUSE.md) before extending duplicated systems.

### Missing weapon-pose resources

Old Choppy (1065; weapon graphic 11) has nonempty standing/wind-up resources but empty 1014/1016/1017 strike resources in both gender archives. Keep a nonempty wind-up, falling back to standing only if necessary, when every part of the requested weapon pose is empty. Do not replace an individually empty rear layer when its foreground part is valid. This prevents disappearing equipment; it is an explicit visual fallback until exact throwing/projectile behavior is verified. Original-asset regression: `client/scripts/dotnet-local.sh run --project client/tests/protocol -- --weapon-assets .local/official`. This suite reports pose availability, not live combat or projectile parity. Weapons without any mapped standing artwork remain unsupported rather than invented.

### Portal scene boundaries

Ordinary cached-map portals now use the verified server handshake and revision/length validation. Cancel holds, routes, destination markers and camera pan at the transition boundary; discard render work from the old scene and reset interpolation. Preserve destination appearances arriving before map confirmation, and require both before enabling movement. Ordinary unlocked doors open only on server confirmation, close with the desktop timer, and support D-pad approach and tap routing. Gates without a destination remain on the same map; players can leave a gate that closes underneath them. Missing/stale maps download before entry/warp acceptance and are validated before atomic cache replacement; see [map download evidence](../protocol/MAP-DOWNLOADS-CURRENT-PROTOCOL.md). Key/quest gates and minimum-level passages use shared eligibility checks; special portal flags/effects remain in TODO. The dressup shop’s internal same-map warp and movement afterward were live-verified with explicit missing-player appearance recovery. Never infer the player's arrival tile from static portal metadata.

### Pickup source reference

Ethan Moffat's `EOLib/Domain/Map/MapActions.cs` sends `ItemGetClientPacket` with the map item's unique ID after `ItemPickupValidator` checks distance, owner/drop-protection time and weight. The classic validator allows protection to expire; it does not permanently prohibit other players' drops. Adapt the behavior with verified current-server packets and timing, rather than copying classic constants or trusting a local eligibility check as final authorization.

### Quest dialogue and rewards

Tapping a visible quest NPC immediately requests conversation without automatic approach. Filter by the current desktop NPC type; tapping creatures must not request or open dialogue. Display server refusals as transient HUD notices, without confusing a timeout with confirmed absence of dialogue. Once an opening is dispatched, match its response to the captured NPC definition even if that NPC leaves visibility or its instance ID is reused; movement/visibility changes alone must not discard the conversation. Dismissal and map transitions still invalidate it. Render offered choices from server data; acceptance and completion never grant local predicted rewards. The active journal refreshes after replies and relevant server updates. Item/gold awards update the confirmed bag; EXP updates assign the server's five-byte total. See [current protocol evidence and verification limits](../protocol/QUESTS-CURRENT-PROTOCOL.md).

Current resource updates: official `0x52153d` handles action 22/family 237 as a single ID/amount pair, reading the first two body bytes; action 14 uses pairs in a batch (`0x521b46`). Do not interpret action 22 suffixes as additional nodes or terminate the world session because they make the length odd. Unrecognized odd batch layouts retain prior values and sanitized action/length diagnostics. Rewards remain separately validated. A live Aeven door reproduction exposed this independent session-ending bug.

Aeven door approaches: current map special tile **14** is traversable by players (official movement branch `0x4e5738` bypasses the player-blocking branch and continues to NPC collision checks at `0x4e57f2`). Treating every special tile as a wall isolated the witch-house entrance `(73,57)` behind `(74,57)` and magic-shop entrance `(20,75)` behind `(20,76)`. Keep closed portal tiles restricted until the door acknowledgement; only the approach tile becomes ordinary player-walkable. MonoGame's `WalkValidationActions.IsTileSpecWalkable` likewise distinguishes walkable special tiles, but its enum numbers belong to the classic format and cannot be copied directly.

A movement request into a closed supported door retains one short-lived step. Complete it only after the matching server open confirmation, with the player still at the original position/facing. New directional/action input, transition, or expiry prevents stale continuation. An unrelated door opening must not consume the pending step. This avoids requiring a second press merely because the first press was released while opening was in flight.

Live verification after the type-14 correction: Creepy Witch House (54) and Aeven Magic Shop (32) both received door-open confirmation, transitioned from Aeven (15) into the requested destination, and allowed movement inside. Witch-house exit back onto `(74,57)` also passed. The physical iPhone has not yet received this build.

Area loading remains visible and gameplay input stays disabled until map confirmation **and** the local player’s destination appearance arrive. If the first destination batch omits the player, request that appearance explicitly once. Preserve the last confirmed HP/TP display while waiting, without rendering the old actor as a destination actor. Allow up to 60 seconds each for map preparation and the server’s completion/appearance; a failed transition remains a recoverable connection error, never permission to resume in an incomplete scene.

A missed movement acknowledgement triggers one own-player appearance request after five seconds. Keep authoritative coordinates and the input lock; the presentation may already be at the single sent destination. Do not replay the move. A valid snapshot resumes play; five more seconds without recovery produces a bounded connection error.

Remote walking interpolation smooths consecutive confirmed-step intervals instead of copying each latest interval directly. A small steady-state buffer (~40 ms) absorbs ordinary confirmation jitter inside the confirmed tile; it never predicts the next tile. Keep the continuous gait phase, snap non-adjacent corrections, and settle to idle after release. MonoGame’s `RenderOffsetCalculator` establishes the shared isometric offset axes; its discrete walk offsets are not a substitute for mobile frame-time interpolation. Alternating 250/280 ms confirmation tests cover monotonic travel, no steady-state stops, terminal clamping and idle recovery. Physical-phone feel under real latency remains a separate check.

### Local step presentation and phone release recording

The [October 13 phone recording](../references/phone-dpad-release-2026-10-13.mp4), retained locally and ignored by Git, shows the D-pad unhighlighting around 7.4 seconds, a pause, then another visible movement segment around 7.8–7.9 seconds. Similar delayed segments recur after later releases. This establishes visible post-release movement; a video alone does not establish packet timing. The previous renderer only began a step after position confirmation, so a reply arriving after release could start a new visible step.

Local presentation starts when a legal walk is sent. The iPhone adapter now also permits another legal sent step at its360ms local cadence without waiting for the first reply, up to two unconfirmed steps. This adapts the official0.4.58 local movement progression (`5a8b14..5a8b9c`), rather than treating a server reply as the animation clock. The two-step bound is native policy;360ms pacing is measured from current-server receipts, not verified original-client constants. `WorldActor` and gameplay outcomes stay server-authoritative; only the displayed local player and subsequent walking origin use the short sent path. Matching replies remove its confirmed prefix without replaying or rewinding animation. Unexpected positions clear prediction, queued input and held controls, and snap to the returned tile.

Walls, occupants and directional edges are checked before each send. Doors, portals and other special tiles fence prediction; reverse paths wait for confirmation so coordinate-only replies remain unambiguous. Release drops unsent input while already sent steps finish. Death, posture and map changes clear prediction. Missing replies retain a two-second deadline tied to the oldest step, then request one authoritative appearance refresh; another timeout ends the session without replaying movement. Attacks and interactions retain their confirmation gates. Headless callers keep strict single-flight movement unless they explicitly opt in with a map prediction policy. Reusable real-session movement fixtures are documented in [test support](../../tests/support/README.md), with physical measurements in [performance](../architecture/PERFORMANCE.md#sustained-movement-and-zoom-measurement).

### Incoming NPC combat (current protocol)

Current `35/220` is separate from player-to-NPC `46/220`. Current v0.4.58 handler `0x514a4e..0x5151dd` reads repeated 13-byte records: attacker short, direction char, target-kind char (1 player / 2 NPC), target short, health-percent char, animate char, damage four bytes, flags char. Validate the complete numeric batch before mutation. Valid target kinds other than1/2 skip target effects, matching `514f5b`/`51503b`; they do not invalidate independent known hits. The official handler subtracts damage from local HP (`0x515002..0x515033`); the percentage is overhead feedback, not an absolute HP value. Remote players receive feedback without changing local HP. NPC-to-NPC zero health starts the existing death fade. Missing attacker art must not suppress known-target damage. NPC instance keys are opaque and can be zero; player identities must be positive. Only animation value1 starts the pose; other valid encoded values still carry the confirmed outcome. The observed Underworld variant is not diagnosed by this layout; its investigation is tracked in [TODO.md](../../TODO.md#p0--reliable-core-gameplay).

This adapts MonoGame `NPCPlayerHandler` semantics to the current wire layout. NPC attack resources use front offsets 12/13 and rear 14/15 from the existing base, confirmed by current `0x6e7b31..0x6e7ba6`; the initial 80 ms frame cadence comes from MonoGame `NPCAnimator`. Current special/extended poses and exact live cadence remain to be checked. Player feedback reuses the same original combat sprites as NPC feedback. Offline parser/state checks and a synthetic iPhone render are verified; live incoming damage is not yet verified.

Mining uses the existing gathering exchange, not a second reward path. Official attack dispatch `0x4e43c9..0x4e447d` matches weapon subtype 14 to mineral resource kinds 3/4; subtype 15 remains restricted to wood kinds 5/6. The same server availability, challenge, cancellation and item-confirmation rules apply. Targeting is shared in `WorldMap.GatheringTarget`. Rusty Diggy equipment and held-tool Iron Ore and Grimite Ore rewards are live-confirmed. Eight Grimite Ore were collected for Another Aeven; the live challenge/reply timing path remains unverified.

Player collision uses the complete [0.4.58 tile audit](../protocol/TILE-COLLISION.md), including directional edges and server-controlled portal overrides. Both D-pad steps and tap routes use the same edge-aware rules. Special-tile metadata alone must never imply a wall.

Unsupported incoming NPC attack batches retain existing state and request a rate-limited own-player appearance refresh rather than terminating the connection. Normalized field diagnostics identify unsupported layouts; unknown outcomes are never applied as guessed damage. Live Aeven exposed a rejected field variant after an Underworld return; its exact semantics remain unverified.


### Stat training

Stats display the server's available stat and skill points separately. Each ordinary attribute has a 44-point increase target. Selecting it stops held actions/routes and shows the attribute's confirmed value, proposed one-point increase and one-stat-point cost; Train submits once and Cancel changes nothing. Closing the panel or a changed baseline cancels the unsent choice. Keep the world/camera/HUD geometry stable. Until matching server updates arrive, values and balances stay confirmed, with pending feedback and duplicate spending disabled. An unconfirmed request never retries automatically; keep movement available and explain that explicit reconnect is needed before further spending. Skill-point spending, refunds and class switching are separate features.


### Item transfers

Trading and dropping preserve exact descriptors, quantities and server authority. Stop held controls/routes when a transfer opens. Serialize item mutations against equipment, use, pickup, training, shops and lockers; revalidate at dispatch. Offer revisions invalidate both approvals and the final review. An invitation/request or an acknowledgement is not a completed exchange. Only a matching completion reconciles the bag, and cancellation never transfers items locally. A sent final confirmation without a verifiable result requires reconnect before further inventory changes. Unsent stale commands are discarded; never automatically replay a drop or exchange.

Dropping requires quantity selection and a separate final confirmation. Keep the item in the bag and absent from local ground state until the matching own-drop reply; apply remaining quantity, ground identity/position, weight and capacity together. Refusal preserves inventory. A transition or changed stack cancels an unsent selection; an ambiguous sent request requires refresh. Offline previews use synthetic bags and a simulated partner, not a live account. See [current packet evidence](../protocol/PROTOCOL-0458.md#trading-and-item-dropping) and [remaining validation](../../TODO.md).


### Physical locker transfers and EXP consumables

Locker opening requires an adjacent current-map vault. The frame's visible vault pixels identify its tile; another actor or foreground object must occlude that target normally. Do not create automatic approach as part of this UI, or treat remote contents as physical transfer permission. The shared session owns exact-stack quantity checks, one pending mutation, ten-second deadlines and atomic bag/locker reconciliation. Closing a sent transfer hides its window without forgetting its outcome; it does not permit replay or another transfer. Known locker slot/capacity refusals finish immediately without changing either side or requiring a reconnect. Missing/unsupported confirmation still requires reconciliation before further item changes. Single items transfer directly; stacks and bank balances use one quantity action without a second review. Locker drag-and-drop targets the opposite Locker/Inventory tab, using the same exact-item and physical-vault guards. See [protocol evidence](../protocol/PROTOCOL-0458.md#exp-compensation-items-and-native-locker-integration).

EXP compensation requires a deliberate one-item confirmation. Never derive its reward from a name, catalog guess or the consumption reply. Apply only independent absolute EXP/progression updates; consumption may arrive before or after them. An already-applied matching inventory remaining count must not consume again.


### Chat submission boundaries

Local, whisper and guild messages use the session’s single writer and the current chat builders. Validate text and whisper recipient before enqueueing; keep one queued message, revalidate the scene/player at dispatch, and never replay after a failed write or map interruption. An accepted queue is Sending; completed transport is Sent to server; a failed write is Unconfirmed. Private refusal identifies a recipient rather than a message ID, so report it without assigning it to an arbitrary earlier whisper. Own local echoes reconcile a recent matching sent line instead of duplicating it. Logs retain the newest 200 entries only in memory. Native composition currently accepts at most 128 printable ASCII characters as a conservative supported subset, with no silent truncation or lossy emoji conversion; this is not a measured server limit.


### Hair tools and owned skills

Hair tools require explicit one-item review. Apply the matching consumption reply, then request authoritative own appearance; retain the item-use lock until that snapshot or the bounded timeout. Do not append a guessed hairstyle, trigger a local appearance edit or automatically retry. The Skills browser requests a complete owned roster through the single session writer, with scene revalidation and a ten-second timeout. Its second field is remaining cooldown seconds, not level. Keep the last valid roster on malformed responses; an unanswered request is not an empty roster. Learning purchases, skill-point spending and casting remain separate flows.


### Cure Potion and completed quests

Cure Potion consumes only a matching confirmed stack and applies its supplied max/base/derived stats. It does not predict current HP/TP, points or returned items. Explain the removal of cursed equipment before use; after confirmation, request own appearance and Paperdoll, retaining the item lock until both results or a bounded timeout. Keep exact remaining descriptors and the known equipment mode; never locally manufacture an uncurse or bag return.

Completed quest history is a read-only page with an independent snapshot, status and deadline. Its IDs never enter active objectives, NPC selection or abandonment reconciliation. Preserve server order and repeated completions, resolve names from the quest catalog and retain prior data after failure. An unanswered page is not an empty history.

### Global chat

Selecting Global requests subscription/history; switching to another channel requests close. A completed subscribe write enables composition but does not establish server membership or delivery. History has its own ten-second deadline; a timeout preserves received messages and never resends automatically. A selected Global tab can be tapped again to refresh. Coalesce unsent tab changes and discard stale scene commands; preserve an already-written subscription across ordinary map changes. Merge the recent snapshot with ordered overlap from retained/live messages, preserving repeated messages within the snapshot and other channels' history. Keep failed/unconfirmed outgoing lines visible and reconcile own echoes only against recent matching sends. All chat state is in memory and bounded to200 entries; no message text enters diagnostics.


### Verified object interaction boundary

Chests, notice boards, quest tiles60/61 and equipped-tool mining/woodcutting use one scene-bound approach intent and a cardinal neighboring goal. Gathering faces first, then dispatches once through the existing harvest exchange. Manual controls, another tap, disappearance, map/cutscene change, an unreachable goal or three seconds without progress cancel it; a two-minute absolute limit bounds cycling paths. Automatic facing/attack commands also carry cancellation generation. NPC talk stays immediate. Other resource kinds and type62 confirmation use separate adapters described in the [world-object evidence](../protocol/WORLD-OBJECTS-CURRENT-PROTOCOL.md).

Chests are shared storage: explicit deposit quantities warn that other players can take them; Take reviews the entire selected stack because the verified request has no quantity field. Preserve inventory until the full server reply validates. Closing a sent transfer keeps reconciliation alive without reopening its modal. Optional item-information replies do not change chest contents or confirm a transfer. Notice boards allow read-only list/post browsing with server-owned text and context. See [world-object evidence](../protocol/WORLD-OBJECTS-CURRENT-PROTOCOL.md).

Type62 quest objects ask explicitly before aborting the current quest and leaving the map. Cancel and stale choices send nothing. Knowledge books consume only after confirmation; stat resets require a separate review and fresh confirmed attributes/point balances. Class-reset items remain separate services.


### Resource and posture presentation

Active/depleted gathering artwork follows confirmed remaining amounts and original map metadata; unknown availability retains static artwork without inventing depletion or rewards. Resource-only object sprites retain normal depth and visible-pixel picking. Chair/bench taps approach a valid empty side using the current map's chair restrictions and wait for confirmation; floor and chair poses remain distinct across reconnects. The common sitting state still requires standing before movement. Equipped chair composition uses the original body, boot, armor, hair and back-item resources.

Incoming overhead emotes and confirmed level-up arrows use the original current atlas with a bounded800ms timeline, follow the actor's rendered head, and do not create world targets. Routine appearance/vital refreshes do not restart them. New dropped and scripted item props have a short fall/landing bounce; initial/reconnected ground items stay settled. These offsets change no collision, pickup range or authoritative location. One-shot everyday audio reuses original WAVs and plays only in the foreground and follows the game’s audio toggles/volumes, including when iPhone Silent Mode is on.

During map loading, confirmed own NPC damage updates the retained health display even while no own sprite exists. Keep destination actors/location absent until appearance; a later absolute appearance supersedes loading vitals without replaying damage.

### Explicit attack at movement completion — October20

An enabled Attack press during an outstanding local step retains one short-lived
input intent, rather than silently dropping it until the620ms hold repeat. It is
released immediately when that exact destination is authoritatively confirmed;
the ordinary dispatcher still enforces the verified500ms cadence and current
equipment/posture/session restrictions. The620ms grace expires without a matching
reply. New movement/action cancellation, scene replacement, corrected coordinates
or ineligible state discard it. Repeated presses coalesce; automatic resource
interaction does not use this grace. Neither movement, swing outcomes nor enemy
health is predicted.

### Update-sampled native controls — October20

Attack and D-pad holds now share one on-demand display input sampler, adapting the
official client’s held-key input loop. Touch-down remains immediate; subsequent
updates sample held state and existing eligibility. Attack no longer waits for a
620ms repeat timer; its shared dispatcher reports readiness after the existing
500ms cadence, with no attack already queued/buffered or movement/action lock.
The cadence is reserved before awaiting a write, preventing repeated display
samples from queuing duplicates during a slow write. Release/cancellation and
view/background lifecycle stop held sampling. No sampler runs while idle.

D-pad input retains turn-first taps, the180ms turn grace,360ms minimum step pace,
confirmed movement boundary and existing one-step visual interpolation. Readiness
updates do not create/reschedule per-step timers or dispatch from network callbacks.
These are mobile-compatible timing/reconciliation choices, not a claim that the
complete official prediction model or exact animation timing has been copied.

Water sources use verified current tile64. Tapping one approaches an adjacent tile and fills one owned Empty Bucket through the server’s approval, five-second challenge and complete replacement reply. Show opening/filling/result feedback; do not predict water or repeat a failed action. Missing buckets show a concise notice. A complete matched result updates exact container/output identities and carried weight atomically.


### Holding against another player

Keep holding the same D-pad direction against a player to request ghost passage
after about five seconds. Show the original “Keep moving into the player to pass
through.” notice once early in that continuous hold. Releasing, changing direction
or losing the same blocking player restarts the wait. Walls, NPCs and closed doors
remain blocked, and the server confirms the move. Tap routes do not automatically
ghost. See [current packet and timing evidence](../protocol/PROTOCOL-0458.md#manual-blocked-player-ghost-walking--october-21).


### Dash presentation

Dash and Double Dash use a short200ms visual glide along the cardinal segment validated at dispatch, with original moving-character poses. This is a mobile adaptation of the official special Dash sequence; it does not predict server position, grant passage, delay a request or animate unrelated corrections/teleports. Camera, picking and character layers share the interpolated position. If a confirmed walking step is still being drawn when Dash starts, retain its fractional visible position and any cardinal corner before passing through the cast origin. Capture this position before replacing the walk snapshot with the Dash endpoint; keep the original200ms dispatch clock across matching replies and repeated snapshots. Expired events do not replay after returning from background. Ordinary release settlement cannot compress the glide, and stepping-stone hopping does not overlay Dash. The trail uses the verified original gfx003/13 directional start/middle/end crops and strength60 in ordinary scene depth order; it cannot replace picking or survive the matching segment’s expiration.

### Manual turn and combat handoff — October27

Manual turning reads the current engine input-facing value rather than waiting
for a HUD refresh. A changed-direction tap requests facing even while walking is
not ready. One pending turn may finish after the matching already-sent step;
release retains that turn, while new walking, full cancellation, scene changes,
correction and expiry discard it. A turn never queues a reverse walking step.
The180ms turn-only window accommodates short physical taps; held steps retain
the360ms minimum pace. Attack stops held walking; new D-pad input stops held attack.
These are explicit manual intent handoffs, not altered server attack rules.

Decoded combat outcomes publish before auxiliary inspection writes. A local swing
starts on its actual write, and its prompt server echo cannot restart its animation
or undo a later turn. HP, NPC health and damage numbers still require server data.
Offline timing and touch fixtures establish these client paths; current live-server
latency and phone feel require a later authorized account/device check.

### Held walking and Dash — October27 follow-up

Directional controls act as held keys, sampled once per display update. With a
live engine eligibility provider there is no second UI360ms pacing gate. Offline
previews without an engine retain a bounded fallback. Local movement is fixed
speed rather than adaptive cadence; remote interpolation remains unchanged.
Changed-direction taps retain the mobile turn-only window described above.

Direction keys permit a simultaneous second touch on quick cast. Dash input keeps
the held direction instead of stopping controls. One Dash requested during an
in-flight step waits for that matching authoritative destination, pauses further
walking, rechecks skill identity/resources/path, then uses the confirmed origin.
Cancellation, correction, scene change or expiry discards it. Ordinary casting
rules stay strict; only Dash has this movement handoff. After confirmed Dash,
the still-held direction resumes normal eligible stepping. Releasing the key
cancels an unsent Dash as part of manual input cancellation. No replay of an
unconfirmed Dash or relaxation of prediction/collision limits is introduced.

### Portal entry, Dash trail and awake lifetime — October27

An ordinary type0 portal that passes the existing entry/level/collision checks
may be the final step in the bounded two-step walking window. Entry remains a
prediction boundary: no further step is admitted beyond it, and authoritative
transition replaces the scene. Closed and gated portals keep their restrictions.
This removes the extra pre-entry wait without predicting a map transition.

Dash trail tiles appear only after the interpolating body reaches them. Original
32-pixel crops are centered on their tile anchors, instead of extending a half
crop ahead; expiration, depth order and authoritative displacement stay unchanged.

The foreground world-session owner holds a scoped auto-lock override. Leaving
that session restores the previous system setting, including failure/logout.
Login and character selection do not acquire that override.


### Dispatch-time Dash and bounded packet work — October28

A validated Dash starts a visual-only segment when dispatched, before awaiting the
socket write/reply. The scene snapshot substitutes the rendered local actor while
server coordinates, vitals, occupancy and action eligibility remain authoritative.
A matching confirmation retains the dispatch timestamp and cannot replay the glide.
Refusal, correction, interruption or timeout clears prediction and resets local
presentation. Silence still locks uncertain movement; never retry Dash automatically.
The existing200ms glide and body-relative original trail remain mobile adaptations.

Native gameplay uses one bounded background byte reader across entry, map downloads
and world traffic. At most eight8KB chunks are queued, with one producer chunk,
one consumer chunk and a reusable8KB scratch buffer. Backpressure waits without
dropping bytes. One decoder/state owner preserves ordering; no UIKit or mutable
world state is accessed by the read worker. Cancellation/session exit closes the
reader and clears retained buffers. Socket errors reach the existing session owner.
The session yields its owning context after each16-packet burst; this is scheduling,
not an artificial action delay. HP remains immediate; heavy world/HUD presentation
coalesces at the next display opportunity. Transition invalidation remains immediate.

An unknown NPC movement/attack now requests its actual appearance, including during
map entry, with bounded per-ID deduplication. It never guesses identity, position or
health. Authoritative damage still applies independently. Destination NPC appearances
received before completion survive both same-map and cross-map transitions. A known
NPC whose requested action bitmap is blank falls back to real standing artwork;
if that orientation is absent, use its existing opposite standing art. Missing all
art remains a diagnostic limitation rather than a fabricated monster sprite.

### Dash successor and missing-entity notice — October28

Held walking resumes at the end of the existing200ms Dash presentation once the server has confirmed the endpoint. Matching confirmation replaces the pre-Dash walking cadence; it never starts another360ms delay. Early replies preserve the unfinished glide, and late replies release walking immediately. Refusals/corrections discard the presentation handoff. This removes client-added delay, not the requirement to reconcile an unconfirmed Dash.

A separate, noninteractive HUD notice remains visible for an unresolved NPC damage source attacking the local player: “Unseen attacker—refreshing…”. Ordinary missing-appearance recovery runs silently; it must not show “Updating nearby entities…” during routine movement. The notice clears on actual appearance, disappearance, authoritative visibility exclusion, or scene replacement; it has no arbitrary expiration and does not invent an attacker’s location. Recovery and spell-target notices retain their own space.

Server visibility ID lists do not define geometric monster coverage. A bounded October28 measurement on map73 observed NPC entries at Manhattan17–18; it is not a server-advertised completeness or safety guarantee. Once visibility state is available, ordinary gameplay uses an18-tile Euclidean entity drawing budget centered on the presented local player, intersected with the actual viewport. Players, NPCs, drops and scene effects outside it skip composition while server state remains intact. Terrain and static scenery still draw across the viewport. There is no haze, fog mask or terrain tint pass. When the displayed viewport extends beyond the entity drawing range, show the quiet noninteractive “Faraway NPCs may not be shown” notice at the bottom of the world; cache its text/geometry and never request root layout per frame. Hide it at normal nearby zoom, in Map mode and during cutscenes. Cutscenes bypass the entity distance budget. This is a presentation warning, not an assurance that nearby NPC visibility is complete. Routine missing-appearance recovery stays silent; unresolved damage sources still show the unseen-attacker warning. No distance rule changes movement, collision, input or networking. Zooming out must not increase raster dimensions: keep at most the normal320-pixel reference width, compensating scale to preserve camera framing and tile picking. This intentionally trades fine sampling detail at distant zoom for bounded drawing/lighting/upload cost; default zoom is unchanged.

### Frame rate and movement handoffs — October28

The official0.4.42 developer post documents dynamic Classic~12/Faster~24fps modes, not a universal30fps cap: https://www.endless-online.com/devpost/0442.html. The local0.4.58 setup exposes `FpsMode`, but that configuration value alone does not prove an exact runtime frame rate. Official local progression (`5a8b14..5a8b9c`) advances its own movement phase and commits local coordinates; it does not use a server reply as each animation frame. The Apple implementation already predicts bounded sent walking steps, but input sampling, the serial protocol writer and asynchronous render worker have separate clocks. Sent local position/Dash changes submit the latest snapshot directly instead of waiting behind the next durable-HUD refresh; native raster/presentation requests now coalesce onto the display clock as described below. Its two-unconfirmed-step bound remains native policy; the360ms dispatch gate matches sustained current-server receipts. Delayed confirmations can exhaust the prediction window independently of the drawing rate. A turn/reverse or special-tile fence deliberately retains stricter confirmation. Do not infer which gate caused a recorded hitch without dispatch/confirmation/presentation timestamps.

Native production presentation uses a30fps display link; the shared timer fallback retains its33ms deadline and offline previews can compare60fps. Higher drawing frequency alone cannot remove a dispatch gap or a discontinuity between walking and Dash. The local interpolation speed remains four tiles/second; acknowledgements must neither restart a segment nor add a second gait timer.


### Stationary-frame RCA and held-step handoff — October28

Local walking presentation now retains the actual dispatch timestamp through the immutable frame input. Worker/snapshot delay advances the already-sent segment to its elapsed position; it must not restart the segment at first render. Matching acknowledgements keep that clock. No unsent tile is animated, and local speed remains four tiles/second. A pending frame with newer local position/facing/Dash/dispatch clock supersedes an older local frame that is still rendering; remote-only/HP changes do not trigger that discard policy.

Display sampling owns held intent, while the sole session writer owns its dispatch. One freshly sampled continuation can wait until the existing360ms boundary. The session waits on a one-shot deadline alongside network/input/timeouts; an acknowledgement that frees the prediction window can dispatch it immediately. This removes the readiness-then-next-display-callback gap. Release, direction replacement, scene/correction/action cancellation invalidate the intent. A blocked source/destination, full prediction window or ordinary action guard still prevents movement. Consuming that intent cannot autonomously rearm it; another held display sample is required. No wire pacing, collision rule, authoritative position, prediction capacity or recovery deadline is loosened.

Ethan's `ArrowKeyController.CanWalkAgain` permits the last walking frame to arm the next action; `CharacterAnimator.StartMainCharacterWalkAnimation` retains a replay and `AnimateCharacterWalking` starts it as the current walk completes. That is readable source evidence for the handoff pattern, not evidence of the current official wire constants. Current official0.4.58 local phase progression remains independently documented at5a8b14..5a8b9c. Apple uses its own verified current protocol/360ms measured pace and a cancellable single continuation rather than importing classic packet layouts.

Offline frame-repeat counters classify turn-startup, new-step boundary, old in-flight snapshots, full reply windows and post-readiness input sampling separately. They count image assignments, not physical display scanout; repeated assignments less than a refresh apart do not establish a visible whole-frame pause. The native fixture now delivers synthetic replies independently of rendering, rather than polling them only on raster-loop wakes. Intentional turn-first startup and actual blockers must not be conflated with steady free walking.


### Display pacing, rather than image-repeat counts — October28

A nonzero position delta on every assigned image does not prove smooth walking: no-image gaps and images held for unequal numbers of display refreshes bypass that metric. Offline diagnostics now sample the latest assigned position at every display opportunity and retain bounded numeric traces, including render duration and assignment time. These callbacks are not physical scanout evidence.

Native world rendering uses a session-owned30fps display pulse. Packet and touch updates replace the latest immutable snapshot; they do not insert off-phase raster bursts. Active animation advances once per pulse instead of being gated again by a relative33ms timeout. Completed rasters await the following display pulse before image assignment, retaining their buffer and picking ownership together. This deliberately trades up to one30fps frame of presentation latency for consistent delivery; it does not delay touch sampling, packet processing or movement dispatch, predict unsent movement, or change speed/collision/acknowledgement limits. Settled worlds pause the display link; deadlines and invalidations wake it. Backgrounding pauses native callbacks and disposal releases pending presentation.

If a newer sent local step supersedes a raster while it is still rendering, discard and render its replacement immediately rather than waiting an additional display period. Once a completed raster awaits its scheduled presentation, ordinary subsequent walking keeps the constant presentation offset; scene/correction/view invalidation still prevents stale presentation. Clear-pending increments a generation so in-flight buffers cannot resurrect a cleared image. Native callback errors return to the owning async session instead of escaping through UIKit.

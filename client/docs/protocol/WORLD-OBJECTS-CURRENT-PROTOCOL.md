# Current portals and world objects

Evidence is the retained official 0.4.58 executable and shipped assets, with MonoGame used for readable responsibility boundaries. Offline fixtures do not establish current-server acceptance. No account login was used for this implementation.

## Portal eligibility

Official `0x4e8bfc..0x4e96c4` distinguishes ordinary key doors (type3), completed-quest gates (type4) and active-or-completed gates (type5). Type3 calls `0x66b8ec`, which searches inventory for current item type9 whose effect target matches the portal key category. It does not compare the gate field directly with an item ID. Current item loader `0x65e9ce..0x65e9de` reads the shared three-byte effect target; the existing item-table offset47 supplies that value. Types4/5 use the quest controller's completed/active lists (`0x6d5b3c`, `0x6d4b3c`).

Eligible gates use the existing coordinate-only door request. The current builder is `0x503b2c` (wire31/35, normalized36/213); the older documented `0x5041e0` is not this version's entry point. Eligibility never changes `WorldDoors`. Only confirmed open state permits actual entry. Opening checks retain the decoded minimum-level requirement; destination/arrival state remains server-owned. Missing quest caches are fetched when the user attempts a quest gate, and a completion notification makes the cached history refreshable.

Type7's closed-portal interaction calls `0x503a60` through `0x4e8d20`: wire22/35, normalized25/213, X/Y chars. It does not set open state or predict a step. Type6's guarded closed branch (`0x4e8c4e`) shows dialog47: the gate is controlled elsewhere on the map. Type8 has no ordinary-open request in this dispatcher. Types6/8 continue to wait for server opening. The raw portal-record char at zero-based offset12 supplies packed flags: creator460742→46907c stores bit3 at record+0x0f (469119..469133), so only a type6 closed gate with that bit shows dialog47. Other bits and the high-bit selector are retained without guessed effects. Remaining special visuals are separate presentation work.

Movement `0x4e4e92..0x4e4ec8` checks minimum level even for initially open passages, with explicit exemptions for types7/8. The native adapter and play-tester use this shared eligibility check for path planning and actual stepping. Server placement on restricted/under-level terrain still permits leaving the current tile. A generation check after an asynchronous turn prevents superseded door/portal requests from dispatching.

## Chest metadata and requests

The count-prefixed13-byte map section after resources and the following four-byte record section supplies chest spawn records. The first five bytes are X char, Y char, type char and key-category short; consume the remaining eight bytes without inventing meanings. Loader `0x461bf3..0x461de1` calls `0x467aac`, updating an existing physical chest at the same coordinate. Repeated spawn records therefore do not create duplicate interactable chests. Out-of-bounds optional records are consumed and skipped. Only metadata on an actual type67 tile authorizes chest interaction. Current chest tile type67 is separate from personal vault type69.

The click path `0x4af111..0x4af20d` validates cardinal range through `0x4f5410`; key checks reuse `0x66b8ec`. A positive chest type bypasses that key check in the inspected branch. The shared adapter requires the current map's chest metadata and adjacency both at queue and dispatch.

| Operation | Wire | Normalized | Payload excluding identifiers/sequence |
| --- | --- | --- | --- |
| Open (`0x505da8`) |31/58|36/235|X char, Y char|
| Deposit (`0x505e74`) |16/58|17/235|X/Y chars, exact ten-byte descriptor, quantity triple|
| Take (`0x505fc8`) |17/58|20/235|X/Y chars, exact descriptor; **no quantity**|

Taking requests the selected whole stack. Native review shows its quantity, with no editable partial-take field. Depositing has an editable quantity and warns that the chest is shared.

Opening reply `0x553c0d..0x554181`: wire31/58 has X/Y chars and repeated descriptor10/quantity3 entries. Wire19/58 supplies a full contents snapshot without coordinates and is only applied to the currently open chest. Wire32/58 is an opening failure. Wire20/58 is a separate item-information schema (`0x55418a..0x5545b0`): it resolves an item name and calls `0x67b8c4`, setting the chest presentation's information fields. It does not replace the contents listing or acknowledge an item transfer. The 13-byte payload has three initial chars (identity meanings unverified), item short at3, activation/roll-band char at5, attempt short at6, guarantee threshold short at8 and chance-bonus triple at10. Setter67b8c4 and presentation67c03e..67c47a establish those roles; the triple is not an item quantity. The desktop probability formatter67cf0c caps at1,000,000 parts per million and truncates to hundredths of a percent. A separate read-only Special tab shows this information only within an established open chest. It cannot open a chest, settle a transfer, award an item or change contents. Malformed information preserves the previous good details and leaves transfer safety unchanged; close/transition discards it. Early information without an established chest context remains ignored. The inspected505fc8 request is the existing coordinate/descriptor whole-stack take; no separate activation request is inferred.

Deposit reply wire2/58 (`0x554cf2..0x5554f9`) has descriptor10, moved quantity4, absolute owned quantity4, weight2, capacity2, then entries13. Take reply wire36/58 (`0x5554f9..0x556014`) has descriptor10, received quantity3, weight2, capacity2, then entries13. Validate the complete reply before mutation. Own bag quantities are reconciled against the baseline or an already-arrived authoritative bag snapshot; chest contents come from the supplied listing because another player can change them. Duplicates do not reapply a completed transfer. Unsupported or ambiguous sent results gate inventory changes until reconnect. Closing a sent transfer keeps its result tracking without reopening the modal. Opening/read failures do not invalidate the bag. Deadlines are ten seconds, with no automatic mutation replay.

## Quest objects

Bundled Pacy Cave (map81) has a type61 quest device at(17,37), graphic2420 on layer4, and no ordinary chest records. An offline rendering retains3642 device pixels in the object-picking band. Its map description identifies a quest device and explains closing Map and tapping nearby; it does not claim storage, a reward or an available quest. Server outcomes still depend on the actual session/quest context.

After a quest-object request is written, the session publishes its coordinates, scene and a presentation revision. UIKit shows one local atmospheric clue per revision: “A curious mechanism. Perhaps someone knows its purpose.” This is observation/guidance rather than a server activation acknowledgement. Repeated world updates cannot replay it; another scene or a quest-exit request cannot display a stale device clue. Journal, inventory and quest outcomes remain independently authoritative.

Current special tile60/61 click handling `0x4afc51..0x4afd5e` requires Manhattan distance at most1 through `0x4f5410`, then calls `0x503dd8`. The request is wire51/78, X/Y chars. It is normalized to90/57;90 is an internal adapter identifier, not the wire action. Existing quest notifications, journal snapshots, awards and inventory handlers continue to own outcomes. Sending the request never grants progress or creates a reward locally.

Type62 shows confirmation type40; accepted callback `0x4a475f..0x4a47a9` calls `0x503bf8`, a distinct wire26/78 coordinate request (normalized31/57). EDS dialog202 identifies it as **abort the current quest and exit the map**. Tapping approaches a cardinal neighbor, then shows Cancel / Exit quest in the shared wood modal. The exact unsent selection carries coordinates, scene, movement generation and a30-second expiry. Cancel, movement, scene changes, missing target, changed readiness or a copied/stale selection cannot authorize the request; dispatch revalidates again. No local quest removal or travel is predicted. Headless `quest-object` remains limited to60/61; it does not silently authorize abandonment.

## Notice boards

The map click branch `0x4af991..0x4afa46` identifies special types70–77 and sends type-minus70 as a short using `0x502dc4`: wire31/23, normalized36/140. Reading a selected post calls `0x6b53c8` → `0x502f4c`: wire17/23, normalized20/140, board context short and post ID short.

The opening response (`0x54b260..0x54b405`, `0x6b4690`) has context2, permission1, page1, count1, then count triples of FF-terminated fields: numeric post-ID short, author, title. The permission byte is a read-only flag: nonzero blocks posting (`6b56f5..6b57bc`); page remains opaque. The read response wire18/23 (`0x54b48b`, `0x6b4414`) contains post-ID short followed by body text. List/post decoding is atomic and bounded; a post response must match the requested ID. Native presentation includes Back/Close, subject/body composition, public-post review and access-gated deletion review as described below.

## Approach and picking

`WorldApproachIntent` uses the shared pathfinder to reach a cardinal neighbor, avoiding portal tiles and the object's occupied square. Chests, boards, quest tiles60/61 and verified mining/woodcutting resources have separate dispatch paths. Gathering faces the resource first and then queues one attack through the existing harvest exchange; tool subtype14 matches kinds3/4 and15 matches5/6. Missing availability is not reported as depleted.

Target identity includes scene and coordinates (plus resource ID where applicable). Manual controls, replacement taps, transitions, cutscenes, disappearance, unreachability and a three-second progress stall cancel approach. A two-minute absolute limit also stops cycling routes. Queued automatic facing/attack carry the movement generation so canceled intent cannot dispatch later. NPC conversation remains immediate without approach. Pixel picking uses a separate object target band and the same scenery/actor occlusion pass. Immutable per-map coordinate indexes avoid repeated metadata scans in rendering/pathfinding.

The play-tester's `quest-object` control exposes the same type60/61 request and exact range/scene predicates. It reports attempted only after the write revision advances; that status is not a quest acknowledgement. `observe` section `objects` lists relevant map types without inventing eligibility. The controller retains its health floor, damage stop, increasing IDs and action timeout; it neither walks automatically nor retries.

## Original dialog text

`DialogCatalog` decodes the shipped English `data/data/dat002.eds`. Official `0x630cca..0x631060` reads a two-byte dialog count, pairs of char-length strings, then a two-byte interface-label count and single strings. `0x631918..0x631aac` transforms each string backwards: subtract the already-decoded next byte and add one at one-based positions divisible by three. The last byte is retained. The current table contains313 dialog pairs and922 labels and consumes the file exactly. Truncation/count/suffix checks are bounded and atomic. The iPhone bundles that original table by reference; missing optional text uses verified English fallback wording instead of blocking world entry. No proprietary table is copied into source.

## Hand collection

Cotton268 and Jute267 both use resource kind1 in the inspected current maps. The official click branch selects kinds0/1/2 at`4ae116..4ae1bc` without branching on the output item ID, and the shared challenge handler at`5224ca..52267d` arms the same twenty-tick completion through`6fd8b8`. The inspected Cotton node in Shadow Desert S5 and Jute node in Aeven both have zero hit count and capacity2. Graphics/output identity differ; no Cotton-specific tool, attack or completion-delay rule was found in this client path. This describes executable and map evidence, not proof of server-side refill or eligibility rules.

Official4ae116..4ae1bc accepts available resource kinds0/1/2 in cardinal range and calls504874: wire17/60, normalized20/237, a single resource-ID char. It is separate from tool attacks. The shared session captures node/position/facing/scene/movement identity, revalidates metadata and authoritative availability before dispatch, and writes once. It waits for the normal wire18/60 challenge before scheduling its two-second reply; it never sends a tool-style challenge-zero request. Missing challenge is bounded, movement/death/scene changes cancel, and rewards still use the existing exact descriptor plus one-item confirmation. Malformed challenge data cancels without fabricating depletion; malformed reward data preserves inventory and blocks further item mutations. The native tap approach selects this path for0/1/2 and retains tool matching for3/4 and5/6. The headless collect control shares the same adapter. Current0.4.58 can send a local-player facing update (raw18/30) immediately before the hand challenge. An authoritative turn toward the resource must not cancel that hand attempt; explicit movement/facing inputs still cancel through the session command path. Tool swings retain their facing guard. Native hand-resource approaches start collection directly instead of adding a separate facing request. Current asset inspection found kinds0,1,3,5,6; no unsupported additional kinds were found.

### Notice-board authoring and moderation

Current `6b57c9` blocks posting while muted; `6b58b6..6b58ee` permits fewer than two existing posts by the own character. `6b4e24` bounds subjects at32 and bodies at450 characters. Builder `502c28` sends **wire15/23**, normalized16/140: context short, FF, subject, FF, body, FF. The adapter rejects invalid/oversized input instead of silently truncating it and follows desktop `BoardActions.AddPost`'s LF→CR conversion. Input remains transient; draft record text is excluded from its string representation.

Current deletion `6b5b4b..6b5bcd` requires the access getter `4f37dc` to be positive. Welcome numeric byte4's low3 bits supply that field (`5a1432..5a14ed`); unknown/default access does not permit moderation. This is narrower than MonoGame's classic own-post-or-admin rule, which cannot replace current behavior. `6b5174`→`502b5c` sends **wire24/23**, normalized27/140: context short plus exact post-ID short. The native delete control is absent for ordinary access and requires an explicit second confirmation when available.

The desktop updates its list optimistically. The shared adapter instead sends one mutation followed by one explicit board refresh. Posting is confirmed only by exactly one new ID with the own author and exact subject on the same page, followed by a read matching its complete body. Deletion requires the refreshed same-page list to omit the selected ID. No retries are automatic. Exact board/entry identity, scene, position, permission and mute are rechecked before dispatch; stale unsent reviews are cancelled. Dismissing a sent change preserves its confirmation tracking without reopening the modal. Ambiguous replies/timeouts/transitions disable further board mutations until reconnect, without locking inventory. Offline fixtures do not establish server acceptance or moderator privileges on a real account.

Current constructor `782fec` initializes portal hold at record+2c to4. `46907c` keeps that initialized field: its last explicit argument at+4c is copied into the six-word list ending at record+2a, not the hold field at+2c. `468130` uses hold×10 countdown ticks, with100ms updates at `46f216`; this confirms the existing four-second timed-open behavior. Do not infer a configurable hold duration from an unrelated map-record argument.


### Tool-node availability evidence — October 22

`ResourceAmount` preserves raw reported counts, including entry zeros. User observation
of the current desktop showed zero-count nodes that still yielded ore; therefore an
entry snapshot zero is not used as proof of tool-node exhaustion. `ResourceDepleted`
tracks explicit zero delta updates separately. Positive snapshots/deltas clear this
evidence and cross-map transitions discard it. An ambiguous zero snapshot cannot erase
an already observed depletion delta. Resource observations expose both fields so Python
planning and native action admission agree. Hand collection retains its existing
positive-count requirement; this is not a claim about unknown hand-node availability.

No wire timing was changed: ordinary tool input still owns the initial one-second
challenge-zero request and bounded two-second challenge response. Offline fixtures cover
an initial zero, an omitted entry, positive/zero deltas, wrong-map snapshots, warp reset,
reward confirmation and rejection of confirmed depletion. The retained classic EOLib
helpers do not define current normalized resource packet semantics; the explicit packet
fixtures exercise the current adapter rather than importing a classic resource handler.

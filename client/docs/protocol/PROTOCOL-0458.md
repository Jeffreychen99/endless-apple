# Official client 0.4.58 compatibility

## Water filling (bounded collection control)

Official `4e8650` gates source interaction on current map tile64; `506694` sends raw31/60 with coordinate chars. `522c0b` opens the filler from raw31/60: mode char, context int, display title. `711ac0` requires a fillable inventory item and keeps its item ID (catalog lookup at `660058`; retained by `711c02`). `506760` sends raw16/60 with mode char, context int and source item ID short; the approval supplies a replacement challenge. `506874` sends completion after the five-second filling delay.

Result handler `522eb8..5231bb` requires24 payload bytes. It reads descriptor1/10, source item14/2, carried weight16/3, presentation effect19/2 and duration21/4 (one-based offsets). Bytes11..13 are not used by this handler. It explicitly sets result quantity1, removes source quantity1 via ID-based `66c374`, merges the descriptor through `66bad8`, and assigns carried weight through the same player-weight field as ordinary inventory updates. The shared controller correlates the requested exact empty-bucket descriptor with the source ID and applies the replacement atomically. Complete mismatches, missing source, changed inventory or overflow preserve the old inventory and require reconciliation; explicit approval refusal creates no inventory uncertainty. No optimistic output or automatic retry is emitted. Native tapping recognizes type64 scenery and approaches one adjacent tile before one filling attempt. Live October23 verification at the Stronghold well filled26 empty buckets into20 regular and6 pure buckets, with confirmed inventory updates and no damage.

## Current cursed equipment metadata

The official item loader reads the fourth post-type char at numeric record offset7 and stores its high bits (`value /32`) at metadata+14 (`65e71f..65e747`). Accessor `660240` returns this field; ordinary removal rejects value2 (`671e65..671e77`), and cure removal checks the same value (`67769e..6776a9`). Current Frog Head1646 carries value64, restriction2; Lotus Helmet1640 carries3, restriction0. This is distinct from the classic MonoGame ItemSpecial.Cursed enum value5. Native labels expose Cursed and ordinary double-tap/drag refusal is immediate; the shared guard rejects removal/replacement before dispatch. Cure remains an explicit item-use action with authoritative equipment/appearance reconciliation, never an automatic response to refusal.

## Wire adapter

`RechargedIdentifiers` translates explicit action/family identifiers at the session boundary. Existing shared handlers retain their documented 0.4.57 domain IDs and payload validators. New unidentified packets cannot fall through to a handler whose legacy ID happens to collide. Unknown outgoing identifiers fail before sending.

The mapping was obtained by comparing official packet builders and dispatch branches in 0.4.57 and 0.4.58, not by guessing a numeric offset. Examples:

| Operation | Legacy action/family | 0.4.58 wire action/family |
| --- | --- | --- |
| Synchronization | 244/3 | 64/3 |
| World confirmation | 240/30 | 60/7 |
| Walk | 21/206 | 18/31 |
| NPC damage | 35/220 | 30/45 |
| Equipment snapshot | 241/227 | 61/52 |
| Gathering reward | 42/237 | 36/60 |

Evidence locations in the new executable: initialization builder `0x4f2d78` (marker 113 at `0x4f3116`), synchronization builder `0x504bec`, world confirmation `0x50590a..0x505912`. Old detailed protocol documents continue to use domain IDs unless explicitly labeled wire IDs. Supporting an identifier does not establish every payload variant or gameplay system as complete.

The version rejection can append a flag plus a two-byte length-prefixed download URL. Parse the required version and validate the bounded suffix length; never navigate an arbitrary server URL automatically.

## Server notices during sign-in

Current wire `30/3` (domain `35/3`) carries a server dialog, not an authentication result. The current dispatcher checks family 3 at `0x507f78` and action 30 at `0x508493`. It reads two FF-delimited strings using `0x4f8764`, then the remainder using `0x4f8634`; exactly two remaining bytes are decoded as optional presentation metadata (`0x50857b..0x508590`). The dialog is displayed at `0x50859f..0x5085ed`. This matches the older domain `35/3` handler at `0x508bb6..0x508d12`.

`RechargedServerNotice` validates bounded title/body fields and the optional presentation value. During sign-in, a notice is presented as pending, while the reader continues for explicit Account/Agree confirmation under the existing 25-second deadline. Unrelated replies do not close the session or resend credentials. EOF/timeout preserves the notice and reports unconfirmed authentication. UIKit only saves credentials and opens character selection for `login-accepted`, never a pending notice.

Run `Endless.Protocol.Tests --login-only` for fragmented-stream login, both identifier versions, interleaved notices/updates/keepalive, explicit refusal, EOF, silent timeout, malformed notice and credential clearing. These synthetic checks do not establish the cause of the user's October 14 phone failure: that original response was not captured and no account login was performed for this fix. The user subsequently confirmed login recovered before the prepared update was installed; the new notice reader was not physically verified in this investigation.

## Assets

### Secondary map-tile placement

Graphic layer 6 uses the same gfx004 tile resources as the floor, but a different vertical origin. In the current executable, the map loader writes this layer to `0x19c7d4` at `0x463bba`. The scene renderer reads that array at `0x40ea41..0x40eaf3`, retrieves the tile frame, then draws it at the tile's floor origin minus 32 pixels (`0x40eb5f..0x40eb71`). The underlying tile projection is established at `0x40dfab..0x40dff1`; ordinary floor drawing uses the same projection without the subtraction (`0x40ccbf..0x40cd01`, `0x40d00e..0x40d029`). This offset applies to the layer, not just a list of bank graphic IDs.

The shared renderer previously placed layer 6 at floor height, allowing the bank's front walls to cover its countertop. `WorldRenderer` now applies the 32-pixel lift. Focused original-artwork checks exercise three Aeven Bank surface tiles at desktop and phone viewport sizes, verify that removing the layer removes the surface, and preserve the lower wall/floor pixels. All nine supplied bank maps render successfully; separate visual review also covered Atlantis/Anundo Bank, Aeven Rail Office and Aeven Church. These are offline render checks; live and physical-phone verification remain separate. Run with `--scenery-only --assets <official artwork directory>` in `Endless.Protocol.Tests`.

### Catalog and map layouts

The NPC table retains its older version marker but expands records from 85 to 89 bytes and moves the NPC type from offset 11 to 13. Parsing is atomic: try the complete legacy layout, then the complete current layout, rejecting truncation. Name/graphic/type comparisons across common records support this interpretation; this is not a claim that all other new fields are decoded.

Map version byte 9 is 59 (encoded patch 58). A count-prefixed section of 12-byte records now precedes compressed graphics (`0x461f86..0x462041`). The expanded graphic layout is unchanged. All 465 supplied 0.4.58 maps load in the offline audit.

## Passage collision

The official Mapswitch constructor initializes types outside 3–8 as open (`0x783041..0x78305f`; older equivalent `0x77f8b5..0x77f8d3`). The shared map reader follows that complete constructor rule; see [tile collision audit](TILE-COLLISION.md). Type 1 covers the Factory Control exits; its auxiliary field is not an ordinary door-key requirement. Closed door types retain their restrictions. Explicit server closure overrides the initial state; confirmed opening permits a portal regardless of type, without opening unrelated wall tiles. Server transition acknowledgement and destination validation remain mandatory.

## Verification limits

Live 0.4.58 login, world entry, inventory/journal snapshots, ordinary tool swap, dialogue with the Inventor, walking, and the factory-to-Aeven passage have passed. This does not establish combat safety, harvesting rewards, crafting consumption or quest completion. Unfinished validation is tracked in [TODO.md](../../TODO.md). Simulator/UI verification remains separate from headless state checks.

Live transport listings, zero-cost Sea Liner 104 boarding, and disembarkation at Shadow Island also passed. The type-91 skull entrance approach was incorrectly blocked by the old special-tile whitelist; correcting it allowed live entry to Shadow Cave. Idle portal-proximity transfers were observed without prepared movement requests; moving away prevents repeated returns. The earlier initialization code-4 refusal is no longer active.

## Initial progression and recovery

The welcome body has an FF-delimited header, name, guild and 94-byte numeric stats section in the observed current variant. The official handler strips the prefix at `0x59671c`, then calls `0x5a1200`. Within numeric stats, EXP is five bytes at zero-based offset 7 (`0x5a15d2`); stamina and maximum are shorts at 28 and 30 (`0x5a1818`, `0x5a1875`). These are not appearance fields 30/32. Unsupported welcome variants leave progression unknown. Live initial EXP and stamina/max decode into the shared progression state.

Recovery domain `21/232` (wire `18/55`) carries absolute HP3, TP3 and SP2. The official client reads them at `0x50dcd9..0x50de98`; do not add these values as deltas. Domain `2/232` provides an absolute five-byte EXP refresh. The threshold function `0x4ed568` truncates `(level * 1.1)^3 * 100`, then adds 800,000 times levels beyond each of ten thresholds starting at 80 with interval 30, and 7,000,000 times levels beyond each of four thresholds starting at 150 with interval 30. The original truncation helper is `0x628504`.

Appearance posture: decoded byte at data offset10 combines direction in the low three bits and seated state in bit8. October14 controlled live evidence: server-confirmed sit facing3 → reconnect flags11 → normal stand confirmation; fresh synthetic standing/seated snapshots were separately rendered and visually inspected through the shared decoder/renderer. The prior bit32 decoder incorrectly rendered this standing. Current recovered code508fbc..50907b splits bit8 into floor state and bit16 into chair state;5b1dce..5b1e1f applies both, with chair taking precedence. Synthetic tests now cover standing, floor, chair and independent bits32/64 in all directions. `WorldActor.Sitting` remains the common input lock, with `ChairSitting` selecting the distinct pose.

Posture requests use domain `21/210`, sit action1 plus X/Y or stand action2. Replies may carry an opaque trailing presentation byte. A separate post-death Aeven entry reported flags2 and ignored movement until an explicit stand; no stand acknowledgement arrived, but the next step was server-confirmed. That entry discrepancy remains unresolved. `reconcile:true` permits a single explicit request despite an equal local posture, waits five seconds, and never predicts success or retries. Normal seated reconnect → stand → bank traversal passes live; physical iPhone verification remains pending.

## Ordinary equipment activation and removal

Current builders `0x4fe340` (wire 16/52, domain 17/227) and `0x4fe498` (wire 24/52, domain 27/227) both serialize descriptor[10], mode[1], sublocation[1]. The removal caller is `0x66a4f8..0x66a51c`. Ordinary modes below 5 are supported; cosmetic modes remain excluded.

Removal acknowledgement dispatch at `0x51976a` calls the appearance handler, then reads descriptor[10] at body offset 23 (`0x5197ad..0x519819`), mode and sublocation chars, and weight[2] (`0x519833..0x519977`). It explicitly sets quantity one at `0x519820` and adds the item through `0x66bad8` at `0x519c58`. The supported packet is exactly 39 bytes including opcodes; malformed or mismatched replies retain prior values and block further mutations. Duplicate confirmations cannot add the item twice.

Ordinary type-to-slot dispatch at `0x519a56..0x519ac7` subtracts 10 for types 10–18, maps type 19 to rings 9/10, type 20 to armlets 11/12, and type 21 to bracers 13/14. The second member uses sublocation one. Inventory activation selects an empty compatible slot; explicit weapon swaps remain available to the playtest host. Removal correlates the selected slot and exact descriptor. Both flows request fresh own appearance and Paperdoll, and retain the existing bounded unconfirmed-action lock. Equipment attributes beyond the existing actor stats, cosmetic normalization, and live confirmation of new slots/removal remain unverified.

These rules are verified against the local official executable and encrypted synthetic sessions, not a new account login. iPhone gesture and rendering checks are separate from current-server acceptance.

## Currency ground artwork

Current type 2 is currency (Eon); the ordinary Gold item has type 0 and must keep its catalog artwork. The world renderer calls `0x65d48c` at `0x410144` only for type 2. It selects indices 1–5 at quantities 1, 2, 100, 10,000 and 100,000. The map-item loader at `0x65c478..0x65c47f` uses bitmap resource `101 + 2*index`, corresponding to logical gfx026 sprites 3, 5, 7, 9 and 11. These original Eon sprites were inspected locally. The classic `MapItemGraphicProvider` supplies the same threshold behavior but its gold resources 269–277 are not used.


## Inventory healing-item use

Current request builder `0x504800` calls descriptor serializer `0x66d630` and sends wire **30/13** (domain **35/100**), with exactly the ten-byte descriptor. Inventory type 3 enters the ordinary use path at `0x6646ab` and reaches this builder at `0x664bfc`. The native/shared implementation exposes types 3 (healing), 4 (scroll), 5 (transformation melt) and 30 (hair dye). This ordinary-use boundary does not establish support for string/short-target builders or other special effects.

Reply wire **2/13** (domain **2/100**) at `0x51efac..0x51f7b3` carries type1, descriptor10, absolute count4, weight2, recovered HP2/TP2/SP2, then absolute HP3/TP3/SP2. The healing variant is 31 payload bytes. Validate the entire reply and exact pending identity/count before atomically updating the bag and vitals. Recovered amounts are presentation fields, never added to the absolute values. Refusal wire26/13 begins at `0x5205c4` with a reason byte; supported one-byte reasons leave inventory unchanged. No reply, malformed data or ambiguous consumption locks further inventory mutations until recovery/reconnect; no automatic retry. These are static and synthetic checks, not a live consumption claim.

## Ordinary character attributes

Current wire **62/52** (domain **242/227**), `0x51a529..0x51adf8`, reads six attribute shorts, HP3/maxHP3/TP3/maxTP3, five derived triples, and a final presentation char: 40 payload bytes. The six ordinary attributes occupy player fields `0x1a0..0x1b4`; derived fields occupy `0x188..0x198`. The current Stats presenter reads the damage pair together at `0x677240..0x67724f` and the following derived values separately. Names/order follow the desktop CharacterStats model: STR/INT/WIS/AGI/CON/CHA, minimum/maximum damage, accuracy, evade, armor. No classic packet widths are reused.

The 94-byte welcome numeric block supplies the same six attributes at zero-based offset55 and derived values at39 (`0x5a1a35..0x5a1e47`). Unknown welcome variants leave attributes unavailable. Full updates replace own vitals and attributes atomically; malformed variants preserve the last confirmed values. The final char is validated but not treated as inventory capacity. Separate level-up/stat-point/special-attribute variants and live ordering remain unverified.


## Progression and independent vital updates

Static 0.4.58 evidence; offline synthetic fixtures only, no account login:

- Wire `53/55` → domain `100/232`, handler `0x50de99..0x50e19c`: payload is stat points2, skill points2, maximum HP3, maximum TP3, maximum stamina2. Point balances are absolute, including zero. Each maximum is applied only when positive; a zero maximum preserves the prior limit. This packet does not heal current vitals or replace attributes.
- Wire `33/55` → domain `38/232`, handler `0x50e19d..0x50f253`: 61-byte payload. Zero-based offsets: level2 at 0; absolute EXP5 at 2; stat points2 at 7; skill points2 at 9; maximum HP3/TP3/stamina2 at 11/14/17; current HP3/TP3/stamina2 at 19/22/25; two intervening shorts at 27/29; six attribute shorts at 31; five derived triples at 43; three presentation bytes at 58/59/60. The intervening/trailing fields are validated but not assigned speculative state meanings. Level goes through `0x5b912c`; EXP through the same absolute setter `0x5b8f18` as initial EXP. Do not add an award to this total.
- Wire `61/55`, `62/55`, `63/55` → domain `241/232`, `242/232`, `243/232`: absolute HP3, TP3 and stamina2 respectively (`0x50f254..0x50f439`). These call the same vital setters as ordinary recovery; the extra setter flag controls presentation, not addition. Duplicate updates are idempotent.

`WorldProgressionUpdate`/`WorldPointUpdate` parse complete supported layouts before `RechargedWorldState.Progression` changes any state. Unsupported lengths or invalid numbers retain the last confirmation and set `ProgressionIssue`. Five-byte EXP stays 64-bit. Initial point balances also come from welcome numeric offsets 33/35 (`0x5a1925..0x5a19b4`). Point balances and the explicit level are available in shared state; UIKit exposes point balances and one-point allocation as described below. Existing attribute/vital/EXP consumers receive confirmed progression updates. Unfinished implementation and live validation are tracked in [TODO.md](../../TODO.md).

### Stamina fill direction (official 0.4.58)

The welcome SP setter `0x5b8b50` passes the raw current value and maximum to `0x6b3870`. That routine computes current/maximum, converts it to 0–20 five-percent steps, and stores it in the HUD SP slot. The HUD renderer at `0x455462` reads that slot through `0x6b3a28`, then calls `0x446424` with bar index 2. That crop routine keeps the left edge fixed and sets the right edge to left + 4 × steps. Thus 0/100 draws no fill and 100/100 draws the full 80-pixel fill; this is not an inverted depletion counter. This establishes display direction, not why the observed account starts at zero or whether all subsequent recovery updates are handled.

The current-value getter is `5b8824`; maximum is `5b883c`. Calls to the current setter come from welcome (`5a1848`), recovery (`50de88`), level (`50e5fc`/`50e757`), absolute SP (`50f387`), potion (`51f5ac`) and skill-vital (`5258e8`) handlers. The setter stores the supplied absolute value and refreshes the HUD. No client refill timer or local cast subtraction was found in these paths; this does not establish the server regeneration policy.

SP is a skill resource, distinct from skill points. The current ESF numeric record has signed TP/SP cost shorts at offsets20/22 (`6b900a`/`6b901e`, object fields+3a/+3c). Activation checks (`6bd670`, `6bef3c`) compare available resources against positive costs. Current metadata includes Double Dash TP10/SP10, Minor Heal TP10/SP0, Warcry TP50/SP0 and Boulders TP200/SP1. The shared catalog retains these costs, verifies affordability again at dispatch/preparation and leaves spending to confirmed updates. Skills shows costs and the specific resource restriction.

Desktop SP setters operate on connection-owned character values without requiring a map sprite. The adapter now retains recovery/skill SP updates before own appearance and during a map transition, then reapplies that baseline to later appearances. Previously those updates could be dropped. Offline ordering fixtures establish this fix; they do not establish that it caused the reported account's0/100.

### Scrolls, melts and hair dye

Current item-use replies share a 17-byte payload prefix: type1, exact descriptor10, absolute remaining count4 and weight2 (`0x51efac..0x51f1c0`). Type 4 has no additional effect fields (`0x51f7b3`); its destination comes through the ordinary server warp exchange, never from a locally predicted scroll target. Types 5 and 30 append one char at one-based payload position 18. Type 5 (`0x51f7f2..0x51f8cf`) calls `0x5b2488`, which clamps skin to 15. Type 30 (`0x51fb3f..0x51fc1c`) calls `0x5b2428`, setting hair color. The appearance composition at `0x5aabec..0x5aac1e` separates skin, hair style and hair color; the current catalog confirms type-5 Melt and type-30 Hair Dye names. Classic item type numbers cannot be used here.

All supported types send the ordinary exact-descriptor request. Validate complete variant length, identity, expected type, remaining count and current stack before changing state. Dye/melt effects preserve HP, TP, stamina, gender, hair style and equipment. A pending scroll survives one server warp boundary; consumption, completed map preparation/acceptance, and authoritative own-player arrival must all be present before releasing the item-use lock. Fixtures cover consumption before warp, warp before consumption, consumption after arrival, completion before appearance, and refusals/invalid confirmations. Static decoding and synthetic sessions establish adapter behavior; current-server acceptance, scroll restrictions and physical-phone interaction remain unverified.

## Personal locker (live October 14)

The official 0.4.58 client sends physical open on wire action 31/family 64
with vault x/y and mode 1, and remote `#bank` view on action 33/family 64
with zero x/y. The two transfer routines at 0x506b20 and 0x506c74 send
deposit action 16 and withdrawal action 17 with vault x/y, a full ten-byte
item descriptor, and a three-byte quantity. These map to shared-engine
actions 36, 38, 17 and 20 respectively.

The live Aeven Bank locker returned normalized open action 36/family 241:
x/y, three-byte bank Eons, two-byte slot count, bag weight/capacity, then
13-byte descriptor/quantity records. Deposit reply action 2 includes the
descriptor, four-byte **remaining bag amount**, weight/capacity and the new
locker listing. Withdrawal reply action 42 includes the descriptor,
three-byte **quantity moved**, weight/capacity and the new listing. The
different amount semantics were confirmed by two consecutive one-Rock
withdrawals; the second reply still reported one while the bag had two
before the transfer. The shared engine checks both sides of each transfer
before changing local inventory. Fourteen stacks and the 56/124 bag weight
persisted after reconnect. Remote mutation remains unverified.


## Stat-point allocation

Current 0.4.58 allocation differs from MonoGame's classic `TrainingActions.LevelUpStat` request. The current allocation panel initializes six rows from player fields at `0x71f68c..0x71f72e`, in **STR/WIS/AGI/INT/CON/CHA** order. It clears the six draft increases at `0x71f734..0x71f75a`; `0x71f861..0x71f86d` combines each increase with its original value for preview. Confirmation action41 (`0x721647..0x7216c2`) reaches `0x4a47f9..0x4a4839`, which passes those increases to serializer `0x4fcd14..0x4fcf14`.

The serializer sends **wire16/16** (domain17/103): mode char2, followed by six two-byte increases in that allocation-row order. These are deltas, not final attributes. The mobile adapter currently sends exactly one positive increase; it does not expose redistribution, class changes, refunds or bulk allocation. Ordinary Stats rows retain STR/INT/WIS/AGI/CON/CHA order, so serialization deliberately permutes INT/WIS/AGI.

Allocation does not predict point consumption, base attributes, derived values or vitals. It requires confirmed positive points and available attributes, one outstanding request, a ready living player and no competing item/equipment/trade operation. Confirmation requires fresh point and attribute updates, in either order, matching exactly one consumed stat point and exactly one increase to the selected attribute. Other attributes must match the original snapshot; skill points remain separately server-owned. Existing progression/attribute decoders apply the complete supported updates atomically. Equipment and item-use requests wait until training settles so they cannot contaminate its attribute baseline.

An unsent request invalidated by changed points/stats or a scene transition is canceled. A sent request without matching confirmation after ten seconds remains unconfirmed, locks further spending and is never replayed. Matching late updates may reconcile it; otherwise reconnect explicitly. Movement remains available. Unsupported/refusal outcomes are not guessed into success or an automatic retry.

Evidence: inspected current executable and retained MonoGame source, plus synthetic session assertions for all six request vectors, both confirmation orders, duplicates, malformed data, timeout and late confirmation. No real account login or point expenditure was performed in this investigation; its synthetic evidence does not establish current-server acceptance or allocation ordering. Outstanding checks are tracked in [unfinished client work](../../TODO.md).


## Trading and item dropping

Evidence: current executable sender/receiver disassembly, retained MonoGame trade/item implementations, synthetic packet fixtures and an in-memory session peer. These establish parsing, encoding and offline lifecycle behavior, not a successful live trade or drop. No account login or real transfer was performed for this implementation.

Trade retains domain family 236 behind the 0.4.58 wire family 59 adapter. Requests preserve the complete ten-byte item descriptor, including variants; classic item-ID-only packets are incompatible.

| Request | Domain action/family | 0.4.58 wire | Body |
| --- | --- | --- | --- |
| Invite | 1/236 | 1/59 | kind 138 char, player short |
| Accept invitation | 3/236 | 3/59 | kind 0 char, player short |
| Offer | 17/236 | 16/59 | descriptor[10], quantity[4] |
| Remove offer | 27/236 | 24/59 | descriptor[10] |
| Agreement | 22/236 | 19/59 | stage char: 0 edit, 1 accept, 2 confirm |
| Cancel | 37/236 | 32/59 | char 0 |
| Drop | 44/100 | 37/13 | descriptor[10], quantity[3], X char, Y char |

The current trade sender family starts at `0x506dc8`; compare the older identified routines in [0.4.57 notes](INIT-0457.md#trade-adapter-and-facing-commands). Incoming domain 36 opens two named participants; 2/70 replace both offers; 22 updates a participant's stage; 46 acknowledges our stage; 35 completes the exchange; 37 closes it. Unknown request-status codes (32) do not imply acceptance. Existing domain parsers validate participant identities, stages, offer quantities and exact descriptors before mutation.

One socket writer owns requests. The shared state revalidates readiness, exact identity/count, offer revision and consent at dispatch. Any offer update resets approval, including the final review. Adding an already-offered stack requires removing it first. Completion must match the current participants and reviewed offers after an explicitly sent final confirmation. Apply each net descriptor delta exactly once against the opening inventory, accepting either the original count or an already-applied final count; reject unrelated count changes. A missing/malformed completion cannot synthesize success or retry the exchange. Completion has no carried-weight field: mark weight unknown when counts change, until a server weight-bearing update arrives; retain a separately received final snapshot's confirmed weight.

The current drop sender `0x5042cd..0x50452d` uses a three-byte amount (maximum 16,194,276) and explicit current coordinates. Its own-drop reply handler `0x51ddce..0x51e717` uses **four-byte** amounts and has exactly 28 bytes including action/family:

| Zero-based packet offset | Field |
| --- | --- |
| 2 | descriptor[10] |
| 12 | dropped quantity[4] |
| 16 | remaining inventory quantity[4] |
| 20 | ground identity[2] |
| 22, 23 | X, Y |
| 24 | carried weight[2] |
| 26 | capacity[2] |

The remaining count is an absolute assignment (inventory setter `0x66c504`), while the dropped count is used for the ground item (`0x63dc10`). The client preserves inventory and ground state until this exact request's matching confirmation, then applies both atomically. Other-player appearance domain 17/100 cannot confirm an own drop. Domain 31/100 refusal retains the bag. Stale queued selections are discarded before sending; silence after sending marks inventory unconfirmed and requires explicit reconnect before another item action. No automatic destructive retry is allowed.


## EXP compensation items and native locker integration

Current catalog type6 names are `Exp Compensation`. Official inventory activation `0x6646ab..0x6646bc` admits types3–7 to the ordinary use path; the request is the existing ten-byte-descriptor wire30/13 builder `0x504800`. The current reply branch `0x51efac..0x5205c4` reads the common type1/descriptor10/remaining4/weight2 prefix and has no type6 effect suffix. The adapter accepts exactly that 19-byte normalized packet for type6. It confirms consumption without inventing an EXP amount, level, point balance or vital change. Independent absolute EXP/progression packets continue through the existing handlers, in either order. A preceding authoritative inventory count equal to the reply's remaining count is accepted without consuming twice; unrelated counts still invalidate the mutation. Synthetic fixtures cover both EXP orderings, inventory-first updates, variant matching, refusals and malformed replies. Live type6 acceptance/ordering remains unverified.

Knowledge books (catalog42) are not enabled as classic SkillReward items. The current activation at `0x663a7f..0x663caf` prepares a dedicated confirmation with service data before using the ordinary serializer. Hair tools (catalog31, `0x6644f3..0x6646ab`) compare the current appearance with item metadata and dispatch ordinary use; this does not establish a free-choice hairstyle request. The complete stat-reset and knowledge-book adapters are documented below. Ordinary hair tools now use the confirmed-consumption/appearance flow below.

The native locker UI adapts the [live-verified physical locker exchange](#personal-locker-live-october-14). Aeven Bank map21 tile(7,7) has current special type69, as do its other vault tiles. Original layer4 vault artwork now writes a separate frame-matched picking identity, preserving actor/NPC/scenery occlusion; floor fallback uses the same map classification. A tap requires adjacency and never automatically approaches or authorizes remote transfer. Type69 identifies an interaction, not a walkable destination.

`RechargedWorldState.Locker` serializes one open/view/transfer with exact descriptors, source amounts, vault authorization and generation rechecks at dispatch. Both bag and stored counts must match a transfer before atomic reconciliation; a separately applied final bag count is idempotent. Open and transfer have ten-second deadlines. Closing an unsent selection discards it; closing a sent transfer preserves its result tracking while revoking further vault authorization. Transition/death or silence after sending a mutation leaves inventory unconfirmed and never retries. Read-only remote listing does not grant physical coordinates. Unsupported refusals/variants remain unverified, with bounded failure instead of assumed success. These additions use offline peers and simulator fixtures; no new account login or real transfer was performed.


## Local, whisper and guild chat

Current official family26 is domain200. These layouts were inspected in the local 0.4.58 executable, without an account login:

| Operation | Domain action/family | Wire action/family | Payload |
| --- | --- | --- | --- |
| Local send | 21/200 | 18/26 | raw message remainder |
| Guild send | 1/200 | 1/26 | raw message remainder |
| Whisper send | 51/200 | 43/26 | recipient, FF, message remainder |
| Local receive | 21/200 | 18/26 | player short, message remainder |
| Guild receive | 1/200 | 1/26 | name, FF, message |
| Whisper receive | 51/200 | 43/26 | name, FF, message |
| Whisper not found | 2/200 | 2/26 | result short1, recipient remainder |
| System log | 22/200 or250/200 | 19/26 or250/26 | message remainder |

Builders: local `0x4fc48c..0x4fc521` (raw string passed to the sender at `0x4fc4fc`); guild `0x4fc22c..0x4fc2c1`; whisper `0x4fbffc..0x4fc0f9`. Whisper inserts FF between the name and message, with no numeric string length. Desktop input calls include `0x48cfc4` for guild and `0x48d8bd` for whisper; classic numeric Talk enums cannot replace these. Incoming family26 dispatch begins `0x52a808`. Local `0x52cb8c..0x52cf42` decodes the initial short and then the remaining text, resolving actor identity separately. Whisper `0x52b596..0x52ba36` and guild `0x52c729..0x52c8f3` use the FF field reader `0x4f8764`, which stops at the delimiter or end of payload; accept an optional final FF, but reject additional fields. Result `0x52a812..0x52aadd` reads short1 and the remaining name. Simple log branches are `0x52c657` and `0x52c6c0`. Other family26 actions stay unsupported rather than being misclassified as ordinary messages.

The adapter supports these flows and the [global extension](#global-chat-0458) below. Its mobile send limit128 and one-second rate gate are conservative local policies, not measured server maxima/cooldowns. Incoming text is bounded to2048 bytes and the log to200 entries. Character names can arrive before their appearance; retain speaker ID with a neutral fallback. Socket write success does not prove delivery; unknown-result sends never retry. Not-found results have no message identifier, so they are separate log entries rather than guessed per-message acknowledgements. No live-account validation has been performed for this implementation.

### Local-world speech

Local-world speech presentation uses the already-verified wire18/26 (domain21/200) player-short/text message above; it adds no wire format. Only actors already in the current snapshot receive a balloon. Own Local writes attach speech after transport completion, while matching own echoes reconcile the log without restarting expiry. Normal appearance refresh preserves active speech; removal/map transition and known death clear or hide it. WorldSpeech omits its text from serialized and record diagnostics. Lifetimes, wrap/display limits and the original desktop-repository artwork are presentation adaptations documented in [engine reuse](../architecture/ENGINE-REUSE.md), not claims about current-server message limits. NPC speech is decoded separately as described below; party speech uses verified membership.

## Global chat (0.4.58)

Offline executable inspection, October17; no account login or broadcast was performed.

| Operation | Domain action/family | Current wire action/family | Payload |
| --- | --- | --- | --- |
| Subscribe/open |36/180|31/25|ASCII `y`|
| Unsubscribe/close |37/180|32/25|ASCII `n`|
| Send |70/200|49/26|raw message remainder|
| Live receive |70/200|49/26|name, FF, message; optional final FF|
| Recent history |38/200|33/26|up to50 name/message FF pairs; no numeric count/header|

Open builder `0x4fb6a4..0x4fb705` loads the static y string at `0x7c2cf3`; close `0x4fb640..0x4fb6a1` loads n at `0x7c2cf1`. The chat selector calls these at `0x4f2373`/`0x4f2397`, with corresponding tab-enter/leave paths `0x4f23c1`/`0x4f23ed`. These are family25, unlike the older public schema's Global numeric enum. Send builder `0x4fc194..0x4fc229` passes the raw nonempty string to action49/family26. Input dispatch calls it at `0x48bc92`. Receive branch `0x52ba36..0x52bc03` reads two FF fields, checks the ignored-name list, and writes to the global log.

History `0x52c8f3..0x52cb8c` tokenizes FF fields and loops at most50 times (`0x52cb7f` compares with0x32). Name/message shorter than2 ends the official loop; the adapter conservatively rejects malformed/short rows atomically rather than publishing a partial history. Empty payload is a supported empty snapshot; a message's final FF is optional because the field reader also returns the remaining string at EOF. No dates, IDs, counts, membership acknowledgement or delivery result are present in this message. Validate names<=32, text<=2048, complete pairing and the50-row bound before modifying any log.

The mobile adapter subscribes only on explicit Global selection and closes on selecting another channel. It retains the selected subscription when hiding the drawer. Unsent rapid tab changes coalesce in the existing one-slot writer queue; new scene generations discard unsent choices. A completed write enables Global composition without claiming membership confirmation. Backfill has a separate ten-second budget and never silently retries. Late history after close/timeout is ignored. A fresh valid batch merges by ordered overlap with older retained messages and messages received during loading; repeated rows and other channels remain. Matching outgoing lines/own echoes reconcile without treating a write alone as delivery. This historical Global-chat adapter does not establish restrictions, moderation, party/admin channels or world-balloon support; subsequent adapters are documented below. MonoGame `ChatActions.SetGlobalActive` and `ChatPacketBuilder` supply the readable responsibility boundary, not current opcodes.


### Hair tools and known skills (0.4.58)

Hair-tool activation `0x6644f3..0x6646ab` reaches the same exact-descriptor UseItem serializer `0x504800` (wire30/13, domain35/100); no hairstyle-choice parameter is appended. Current Aeven Shaver (231) and Magic Hairtool (232) are catalog type31. The item-reply dispatcher has no type31 effect suffix: it retains the common 17-byte payload (19 bytes including opcodes). Shared state accepts only a matching type/descriptor and absolute remaining count, then explicitly requests own appearance. The item lock remains until an own snapshot arrives after refresh dispatch; previous snapshots cannot complete unacknowledged use. No hairstyle, emote, dye or equipment is synthesized. A missing result is bounded and never retried. UIKit requires deliberate one-item confirmation. Current-server acceptance and already-matching appearance refusal remain live checks.

Owned-skill refresh builder `0x4fd02c..0x4fd09a` sends **wire61/16, domain241/103**, with **char1 only**. Incoming wire61/16 dispatch `0x527115..0x527147` calls `0x5a26f4`, replacing the roster with repeated **ID short + cooldown short** records. `0x71fb6c` multiplies a positive second value by1000 and sets a timer via `0x6c0a80`: it is remaining seconds, **not a skill level**. The adapter validates the entire bounded batch, rejects zero/duplicate IDs and retains the previous good list on malformed data. Missing and confirmed-empty rosters differ. Refresh uses the session writer, scene revalidation and a ten-second deadline. The native list counts cooldowns from a monotonic receipt timestamp; learning is supplied by the separate trainer interface below. Casting uses the separate adapters documented below.

October18 live diagnosis: the account received a two-byte raw61/16 packet at world entry, confirming an empty roster. A subsequent explicit roster request produced no matching response before the existing ten-second deadline. Opening the native drawer now reuses the entry snapshot instead of replacing that confirmed empty state with a redundant loading request. Manual Refresh still sends one bounded request and reports a missing response honestly; a timeout never establishes an empty roster. Evidence contains opcode/length metadata only in ignored `.local/artifacts/skills-live-trace.jsonl`.

The current ESF loader `0x6b882c..0x6b95a2` reads three char lengths, three strings (name, description, chant), then119 numeric bytes. Its first per-skill numeric short is the icon (`0x6b8ee2..0x6b8eec`, stored at+0x10). Both current dat_skills files parse completely into718 records. Original current spell icons use gfx002/6, not gfx003/19 (the latter is a creature atlas). The current Skills drawer uses the catalog icon at4c4976..4c498f and rectangle helper447918: one-based IDs,20 columns,30×30 cells,origin20,10,31px column stride and62px row-pair stride; the second row in each pair is the selected tint. Black is transparent. Dash6 uses icon17 and Double Dash7 icon16, depicting moving people. Classic gfx025 contains shadows in this profile. The earlier creature-atlas interpretation is superseded by this traced crop and visual comparison. Classic ESF's two strings /60-byte record and icon resource mapping cannot be copied.

Single-stat builder `0x4fcf3c` sends mode1 plus attribute ID; it is NOT skill learning. Actual learning uses `0x5005c4` (wire17/16, trainer context int + skill short), and the learned-skill reply at `0x526c51..0x526f86` optionally applies its four-byte amount to currency item1 through `0x66c68c`; it is **not** proof of one skill-point allocation. Trainer offers, eligibility and learning now have a separate implementation below. Trainer learning, casting and class services are distinct operations; the skill-point audit below resolves the earlier assumption of an additional classic training operation. Knowledge books (type42) use the separate item-use confirmation described below; the roster is not a generic point reward.


### Cure Potion (0.4.58)

Current catalog item212 is Cure Potion, type32. Activation `0x664141` opens confirmation type15; its acceptance at `0x4a370c..0x4a3741` calls the ordinary exact-descriptor UseItem builder with no extra payload. The native client likewise requires one-item review. The reply branch `0x51fc1c..0x520452` reads the common 17-byte payload followed by max HP3, max TP3, six attribute shorts (STR/INT/WIS/AGI/CON/CHA), five derived triples (minimum/maximum damage, accuracy, evade, armor), then one presentation char. Thus the normalized packet is 53 bytes including opcodes. Current HP/TP, stamina, point balances and EXP are not supplied and must not be invented from this reply. The final char remains opaque.

The official client then calls `0x67766c`, which removes ordinary equipment entries whose current metadata is marked cursed (`0x660240 ==2`), and clears affected appearance layers through player setters. Classic MonoGame `ItemReplyHandler` corroborates the remove-cursed-equipment and max/base/derived-stat boundary, but its ID-only inventory/paperdoll data cannot supply current descriptors. The shared adapter never guesses which current items disappeared: it requires a known equipment baseline, validates the entire reply/identity/count before atomically consuming the potion and applying stats, then requests own appearance and Paperdoll. Both post-dispatch responses are required before releasing the item-use lock. Own profile slots replace equipment using its existing mode. Missing or unsupported confirmation times out without retry and requires reconnect before further item mutation. No item is locally moved into the bag or stripped of variant bytes.

Synthetic fixtures cover snapshot-before-consumption, both appearance/profile orders, absent appearance/profile, changed identity/count/type, refusal, malformed effects, duplicate replies and exact variant preservation. This is offline adapter verification; no live Cure Potion was consumed.

### Knowledge books and stat-reset items (0.4.58)

Knowledge-book activation `0x663a7f..0x663c95` uses dialog218 / confirmation43. Accepted callback `0x4a3bb7..0x4a3c31` sends the ordinary `0x504800` exact-descriptor item-use request. Type42's wire2/13 reply has the common19-byte normalized acknowledgement, with no classic SkillReward suffix. Consume only the exact confirmed remaining stack and weight. Knowledge/point outcomes come from independent authoritative updates; never assign a guessed skill count, level or reward.

Reset item type8 has distinct targets: `0x6642e4` handles target0, checks character level **above10**, and opens dialog132 / confirmation32 (“All stat points will be reset. Are you sure?”). Acceptance `0x4a2cca..0x4a2d04` calls the same descriptor builder. Target1 opens a separate class selector (`0x664484..0x6644b4` → `0x70fd30`), without the target0 level gate. The selector builds choices from the ECF, translates index to class ID+1 (`0x7101fd`), and refuses the current class. In item mode1, `0x710120` calls `0x504744`: raw30/13 carries descriptor10 followed by chosen class short. Ordinary item use never sends a class reset without this explicit choice. Consumption uses the common19-byte type8 acknowledgement; the adapter then requests an own profile and requires its class to equal the selection before reporting success. It does not infer a stat refund or mutate class optimistically. Queued dispatch rechecks the exact stack, class baseline and catalog eligibility; timeout/malformed/wrong own-profile results disable further inventory changes without replay. Unknown targets are unsupported. Wire2/16 result-short1 (`0x526972..0x526acf`, dialog133) refuses a reset while equipped items remain; it clears only a matching pending unconsumed reset without invalidating the bag. Unknown/malformed results do not claim a refusal or clear a pending mutation.

The target0 adapter requires known level, attributes and point balances, an eligible owned descriptor and no conflicting mutation. Its common type8 acknowledgement confirms consumption only. Keep item actions pending until fresh point and attribute snapshots also arrive, in either order, and use their actual values without predicting refunds. A ten-second unresolved sent request gates further item changes until reconnect and never retries. Independent snapshots arriving before the consumption acknowledgement are retained; they cannot alone mark the item used. The native inventory gives both knowledge books and stat resets a separate one-item review. Simulator outcomes are synthetic; current-server acceptance remains unverified.

Quest text follows `0x41d0a8..0x41d95f`: `%NAME%`; gender0 `%GENDER2%`→Missy / `%GENDER%`→Ma'am, gender1→Mister / Sir; class names only when known. Journal `%RKILL_VALNAME%` and `%RKILL_NAME%` resolve NPC definitions independently of item requirements. Unknown character/class data stays unknown. Character arrival/identity changes refresh journal substitutions without requiring a different journal packet.

### Skill organization and point-spending audit (October 21)

The earlier backlog combined a classic-client feature with an assumed current-server operation. The current 0.4.58 executable (SHA256 `1713a9c142735377a0f27c26249d2446c4b583f18b990c29647a690354aa22e6`) does not expose the classic skill-level training operation in its audited stat/skill path:

- A scan of direct calls to the common sender `4f5dc0` finds exactly two builders sending raw16/16: `4fcd14..4fcf3a` sends mode2 and six attribute deltas; `4fcf3c..4fd02a` sends mode1 and an attribute ID for single-stat allocation. Earlier documentation incorrectly labeled it learning. Trainer learning instead uses caller `4a3eaa` → `5005c4`, raw17/16, context four bytes + skill two bytes.
- The learning result `526c51..526f86` adds the skill and applies optional absolute currency through inventory setter `66c68c`. It does not confirm a consumed skill point or increased skill level. The owned roster retains remaining cooldown seconds, not classic levels. Point-balance fields alone do not establish a spending operation.
- Slot layout is local. `6bbf34..6bc26c` reloads up to40 slot records through the settings layer (`66f558`/`66f954`); it reconstructs position and skill identity from stored text. `6bbca4..6bbe63` saves corresponding records through `66f840`/`66fae8` and finalizes with `66f640`. These paths do not call the packet sender. A server roster refresh invokes the local reload at `527142`; that is not server assignment of slots.
- Ethan Moffat's `ActiveSpellsPanel` likewise maintains a local `_spellSlotMap` and `SpellSlotDataRepository`. Its separate `TrainingActions.LevelUpSkill` sends the classic `TrainType.Skill` operation and uses an `InventorySpell.Level`; that packet/level interpretation cannot be transplanted into this current dialect. Mobile quick-cast assignment remains local and neither spends points nor claims server slot assignment. The former Pin/Unpin control was removed on October25.

This resolves the server-assignment/skill-point-spending backlog entry: the audited current-client operations are already implemented, and the presumed additional operation is not supported by this evidence. No speculative Train button or classic packet is added. Actual skill-point balances remain displayed as supplied by the server. This audit is offline executable/source evidence, not a claim about undocumented future server capabilities.

### Skill trainers and learning (0.4.58)

NPC type14 (`0x4aeaf5..0x4aeb19`) opens the trainer via `0x500474`: wire31/16, NPC instance short. The reply at `0x527148..0x527af2` contains two FF fields: the first begins with a context short; the second contains repeated31-byte offers. Offer offsets are skill ID2 at0, required completed quest2 at2, minimum level2 at4, class char at6, Eons cost4 at7, four prerequisite skill shorts at11, and six attribute shorts at19. `0x6c2924` filters completed-quest/known-skill eligibility. `0x6c485b..0x6c4c15` compares class ancestry, money, level, the six current character fields at1a0..1b4, and four known-skill IDs. Those character fields are populated in the same order by the existing attribute handler (`0x51a597` onward). November10 live comparison corrects the previous display mapping: with unchanged equipment/class, raw Wisdom25→26 increased hitrate204→208 and evade141→142, with Armor49 unchanged. Raw Wisdom is Accuracy, and raw Intelligence is Defense. The protocol model retains Strength/Intelligence/Wisdom/Agility/Constitution/Charisma for that order; the app displays the current desktop names Power/Defense/Accuracy/Dexterity/Vitality/Aura, including training reviews, skill requirements and item bonuses.

Class loader `0x6d1f40..0x6d1f5b` reads parent from the first numeric ECF byte into record+9. `0x6d2968` allows class0 requirements and follows the actual class's parents, rather than requiring exact equality. The shared class catalog bounds the traversal, including cycles and unknown IDs. Listing requirements, learned skills/cooldowns, own profile and completed history stay distinct caches; missing context never grants eligibility. A trainer requests missing read-only dependencies once, without automatic learning or retry.

Learn caller `0x4a3eaa` invokes builder `0x5005c4`, sending wire17/16 with trainer context four-byte integer and skill ID short. The former adapter incorrectly used single-stat builder `0x4fcf3c`; that raw16/16 mode1 request must never be used for learning. Reply wire17/16 has learned ID short and optional four-byte **absolute Eons item1 quantity**. A paid result requires the exact expected remaining Eons balance; a free result may omit it. Validate the whole result against the current exact offer, descriptor/balance baseline and scene before updating currency/skills. A previously arrived matching bag snapshot is idempotent. Preserve other skills' cooldown timestamps; do not reduce skill points. Wire2/16 result-short2 plus class char is a class refusal (`0x526acf..0x526c3f`) and does not spend currency; when an own profile is present its supplied class is refreshed.

The shared session permits one mutation, revalidates NPC/scene/player position and eligibility at dispatch, and cancels stale unsent choices. A sent request remains tracked when the modal closes. Opening/read errors never invalidate the bag. Timed-out opening context cannot authorize a new learning request; a late listing is consumed without reopening the modal. Ambiguous sent learning results gate item changes until reconciliation/reconnect and never replay. The native view uses original icon/catalog data and separate Details → Review → Learn steps showing the Eons cost. Class services and casting use their separate adapters; neither is a skill-point training confirmation. Offline fixtures and synthetic UI previews do not establish current-server acceptance.

### Chat moderation and announcements (0.4.58)

Wire26/26 (domain31/200), handler52d30f..52d535, carries mute minutes short followed by moderator text. The desktop sets its edit mute flag and displays “You are muted for … minutes by …”. Wire20/26 (domain24/200),52cf42..52cfe2, with a one-byte ignored payload explicitly clears that flag and displays “You are no longer muted.” The shared adapter preserves this server-owned state across map transitions, cancels unsent queued chat and rejects composition until a valid release. It does not infer release from zero minutes or a local timer. Malformed variants cannot clear a confirmed mute. No message is replayed after release. Wire9/26 (52bda1..52bf09) is a plain announcement; it appears in every channel with its own Announcement speaker label. Other party/admin/NPC variants remain unsupported; wire60/26 is a separate numeric verification flow, not ordinary NPC text.

## Title certificates and love messages (type33)

Current activation `664039..664141` stores the exact inventory descriptor and opens input mode12 for effect target1 (title; EDS label605) or2 (anonymous love-message recipient; label606). This is a recipient-name input, not a message-body editor. Both calls configure filter1 and a12-character editor cap (`4e6868`, setters `47a950`/`47a97c`; editing `4780ef`, `47885a..47893f`). Submit `4a8b19..4a8d7f` requires at least4 characters; its separate24-character guard is broader than the actual editor cap. Mobile accepts4–12 printable ASCII characters, rejects all-whitespace/control/non-wire text and never silently truncates.

Serializer `50469c` sends wire30/13 (domain35/100): exact ten-byte descriptor followed by raw input text, with no delimiter or length field. Ordinary descriptor-only Use is unavailable for type33. Reply `520452..52059a` reads one extra encoded char after the common consumption prefix:1 displays “You obtained a new title!”,2 displays “Your message has been delivered!”. The normalized reply is20 bytes. The engine requires that effect to match the chosen item's target, exact remaining count and descriptor before consuming. A confirmed title also requests the own Paperdoll; no submitted title is assigned optimistically.

UIKit owns the original-wood input and separate one-item review. Back preserves editing text; Cancel before confirmation sends nothing. Pending use isolates item changes and stale queued stack/scene/target changes never dispatch. Malformed/missing/mismatched sent results remain unconfirmed and never replay. Input text is transient, absent from statuses/diagnostics and cleared on dismissal/completion. Only synthetic offline peers/previews were used; no item or message was sent to a real player.

## Server-wide online player list

Current request `4fe6e8..4fe75f` sends wire33/48 (domain38/223) with one raw FF byte. The response dispatch at `517ce4..517d12` calls `5a31d0`. Payload is count-short plus FF, followed by that many triples of FF-separated name, title, and a metadata field: marker char, class char, guild text. The final metadata field may be unterminated, consistent with the desktop string splitter. No map coordinates or player instance IDs occur here. Class IDs resolve through the current class catalog; marker values are retained without guessed role/icon meanings.

`WorldOnlinePlayers` validates the complete bounded batch and preserves confirmed-empty versus unavailable. Bad responses retain the last valid list. Requests use the single session writer, one pending refresh, scene/generation revalidation and a bounded deadline. A stale queued request cannot cancel a newer scene's request. Late valid read-only lists can refresh the cache; they do not authorize gameplay mutations. UIKit keeps Nearby and Online separate, with manual refresh and a read-only server list. It does not turn remote names into nearby actors or fabricate Paperdoll identities. No online roster was requested from the real server during implementation.

### Party-chat evidence

Offline tracing identifies current group composition at `48d0eb..48d3c5`: leading single/double quote, existing group rows required, decoration literal ` >grp`, and `4fc3f4` sends raw31/26 with the message remainder. This is group chat, correcting the earlier uncertainty about that serializer. Incoming raw31/26 (`52b17e..52b596`) is **not** a plain name/FF pair: its first field contains speaker session-ID short plus group-member-key short; the next field is message text. The key is resolved through `639d90`; a confirmed member name and matching nearby session ID anchor speech. Do not enable this by copying the whisper/guild text parser.

Group family50 handlers (`52d850..531198`) include full roster replacement on raw15/50 and61/50 via `5a3674` (FF-delimited records), member addition raw16/50 at `52f642`, leader replacement raw59/50 via `63a7cc`, and clearing raw32/50 at `530483`. Member records start with key short, session-ID short, packed char, two shorts, two chars, then name (11-byte numeric prefix). Remaining numeric field meanings and outgoing group controls need separate evidence. Membership-gated composition/reception and incoming invitation acceptance are implemented below.

### Item refusal variants

Current wire26/13 (normalized31/100), `5205c4..5211b8`, has a reason char. Reasons0–5 have no suffix: daily transfer limit; recipient offline; love message to self; love messages unavailable; class knowledge limit; another speaker on the map. Reason7 adds an item-ID short (overweight); reason8 adds an item-ID short and amount triple (overloaded). Reason6 and unknown variants remain unsupported. Source7/8 presentation does not change inventory counts/weight.

The shared `WorldItemRefusal` parses the full recognized layout before releasing a pending item use/drop; item-specific refusals must match its item ID. Valid refusals preserve all counts and show the specific reason. Missing/invalid suffixes or numeric bytes remain ambiguous and keep the existing inventory safety behavior. This also corrects the prior drop path that treated any three-byte body, including a malformed numeric byte, as a confirmed refusal.

### Implemented party chat

`WorldParty` decodes full15/50 or61/50 FF-delimited rosters and16/50 single-member additions, validating the11-byte numeric prefix while assigning member-key, session-ID, the packed char’s low leader bit and name. Keys are opaque and may be zero. Leader replacement59/50 carries a key short; removal24/50 carries mode char/key short/clear-party char.32/50 clears membership. Bad membership data retains the last roster but disables party composition until a valid full replacement. Member-only numeric updates and invitations are not treated as membership evidence. Updates can arrive before world readiness or during map travel.

Party sending requires a living ready player, a confirmed own row/name, at least two members and normal chat availability. Membership identity changes cancel queued group messages, including replacement by a different still-valid party; they never send an old draft to new participants. Dispatch rechecks the membership generation. Incoming messages require matching member-key/session-ID before resolving a name. Known nearby members receive the existing world speech presentation only when their current name also matches; no actor is created from a party roster. Own echoes deduplicate the sent log entry. Failed writes remain unconfirmed and never retry.

UIKit adds a fifth original-style Party tab, independent retained drafts, membership/mute feedback and disabled sending when membership is unavailable. The composer keeps the existing keyboard/input isolation. No real group was formed and no live party message was sent during implementation.

### Incoming party invitations

Current raw1/50 (domain1/225), `52f0f7`, carries mode char, requester session-ID short and name remainder. Mode0 is a request to join the recipient’s party (EDS37); mode1 invites the recipient into the requester’s party (EDS38). Accept callbacks `4a2474` and `4a24f2` call serializers `507358` and `507518`: raw3/50, mode char plus session-ID short. Cancel is local; no decline packet is inferred.

The adapter keeps an exact invitation generation/scene identity, expires local consent after30 seconds, revalidates at dispatch and never joins optimistically. A sent acceptance waits up to10 seconds for a valid roster containing both the own confirmed identity and the named requester’s session ID. Already-sent membership changes can complete during map travel; unsent consent is cancelled on transition. Refusals raw2/50 (`52d85a`) have reason0–6 and an optional name remainder. Malformed/missing results disable further acceptance until a fresh full roster or reconnect; inventory remains independent. Interrupted writes never replay. The iPhone prompt uses separate Join party/Allow and Cancel actions, and dismisses during other modal interactions or cutscenes. No real invitation was accepted.

### Outgoing party controls

Nearby-player actions `4ac7d8` and `4acdca` call `507198` / `507278`: raw1/50 contains mode0 (ask to join) or1 (invite) followed by target session-ID short. The party-panel leave hit region `63aa90..63ab82` refuses an empty roster with EDS907 (“You are not a member of any group.”), otherwise calls `503f18`, which sends raw7/50 with encoded char1. This differs from MonoGame’s classic RemovePartyMember ID request; do not substitute its serializer.

The shared adapter snapshots target name, scene and membership generation before review and rechecks them before dispatch. One request is tracked, with no optimistic party change; full/add/removal/clear updates reconcile membership. Outgoing invitations have a30-second response budget; silence reports no party update and never retries. Leave waits10 seconds; a missing or malformed sent result disables further group actions/chat until a fresh full roster or reconnect without locking inventory. Sent tracking survives map travel using the captured own name. UIKit adds Invite/Ask to join to the existing player context menu, explicit outgoing/leave review, and a Party tab alongside Nearby/Online. Member levels and health are not inferred from the unknown roster fields; verified leader/removal controls are described below. No real requests were sent.

### Illustrated documents (type34)

Current activation `663e7d..663ed6` opens the local picture viewer with the item effect target (`6f85d4`), then calls ordinary exact-descriptor UseItem `504800`. The viewer’s `436f80` resolves graphics archive30, resource100+target. The shipped catalog contains illustrated guides, flyers, posters and notes. Unlike world sprites, page lettering must retain opaque black ink.

The common wire2/13 acknowledgement supplies the absolute remaining quantity/weight; type34 has no extra effect suffix. The adapter accepts a matching unchanged count or one fewer item, keeping the server’s actual value, never predicting consumption or quest progress. A queued changed graphic/stack/scene is rejected, a refusal opens nothing, and malformed/missing sent results retain existing inventory containment. The original illustration is presented only after confirmation, once per read revision; duplicates do not reopen it. UIKit uses explicit Read/Cancel review, a portrait wood reader with pinch zoom/pan, and Close. Artwork failure does not fabricate a page or send an unavailable native selection. These semantics are statically traced and synthetic; actual server consumption/reuse behavior remains a live verification item.

### Skill vital updates and casting research

Current raw2/80 (domain2/59), `525694..52592e`, contains mode char, opaque context short, current vital triple and maximum triple. Mode0 calls current/max **TP** setters `5b8a58` / `5b8c88`; mode1 calls current/max **SP (stamina)** setters `5b8b50` / `5b8cc8`. The prior HP/TP labeling was incorrect. Current HP uses `5b8960` / `5b8c48` and HUD routine `6b371c`; TP uses `6b37c0`, while SP uses `6b3870`. Their separate stored bar arrays establish the three distinct resources. The shared adapter validates the full11-byte normalized body before changing the matching resource pair. TP remains tied to the existing own actor; SP is retained as connection-owned state even before appearance or during a transition. SP updates also retain the private stamina baseline so an own appearance refresh cannot restore stale values. HP is unchanged. Zero limits are actual values in this variant; neither counts nor maxima are predicted or clamped. Unknown modes/malformed layouts preserve the last confirmation and set a read issue; an SP update does not require a destination sprite. This is incoming vital support, not a casting acknowledgement or skill-cooldown update.

Further static tracing identifies current skill activation categories at record+28: `6be5fc` admits2–5 and reaches `4fd1a4` (raw12/80, skill-ID short); `6be72c` checks7 plus group membership and reaches `4fd228` (raw53/80, skill-ID short); `6be940` and targeted paths use separate serializers. `6bd81c` includes cooldown and delayed preparation through `6bf4cc`, so sending these builders alone is not a complete cast flow. The record+16/+18 effect fields also appear in aura presentation and must not be labeled mana costs from the send branch alone. Untargeted routes, common preparation and supported target modes have separate adapters documented below; their evidence does not establish every skill effect. No spell was sent to a server.

The current ESF numeric reader `6b8edc..6b944b` consumes119 bytes. Traced field offsets within that numeric block are: icon short0 (`+10`), effect shorts2/4 (`+16/+18`), preparation short29 (`+34`, consulted by delayed preparation), and activation category char86 (`+28`). These are offsets in current ESF, not classic60-byte metadata. The adapters below combine these fields with verified cooldown/preparation behavior; observed request builders alone do not authorize enabling other modes.


### Ground appearance final records and NPC attack flags

Current appearance dispatcher `50a1f5..50a557` reads UID2, descriptor10, amount3 and X/Y chars from each FF field. Its token reader `4f8764..4f8835` also returns the final remainder at end of payload, so a complete17-byte final record does not require FF. The adapter accepts both endings, validates all descriptor variant bytes and the entire bounded batch before mutation, and keeps prior state/pickup containment on malformed later records. Drop dispatcher `51b9c6` retains its descriptor-first17-byte core. This expands a statically verified layout; it does not identify the previously reported unknown appearance variant.

Current NPC attack handler `514a4e..5151dd` uses the existing13-byte records. NPC lookups `637c5c` / `637e5c` compare opaque instance keys directly, including zero. `514f1a` starts the attack pose only for animation value1; other valid encoded values still reach outcome handling. The adapter now keeps damage for those values, accepts zero NPC source/victim keys, and continues requiring positive player IDs. Local HP subtraction is `515002..515033`; the health char is overhead feedback. Unsupported target kinds, invalid directions/numeric digits and malformed batches still retain prior state. These corrections do not establish the cause of the observed Underworld-return packet.


### Fairysoda consumption

Current inventory dispatcher `6646ab..6646c2` explicitly admits type44, alongside ordinary item types3–7 and30, into the descriptor-only UseItem path (`664bfc` → `504800`). Current catalog entries are Minor, Small and Big Fairysoda. The current reply dispatcher `51efac..5205c4` reads the common19-byte normalized type/descriptor/count/weight acknowledgement and has no type44 suffix branch. The adapter therefore confirms exactly one consumed item and weight only; it does not derive a reward from the catalog target or predict stats/stamina/EXP. Separate absolute effects remain independently authoritative in either order. UIKit uses the existing explicit one-item review. Offline/simulator evidence does not establish today's server acceptance or reward.

### Inventory update containment

Current absolute counts (`51c4ab..51c6be`, raw25/13 → domain30/100) assign an existing exact descriptor through `66c504`; they do not create an unknown positive stack. Awards (`51d0bd..51d6dd`, raw13/13 → domain14/100) add a three-byte delta through `66bad8`, including currency. Identical consecutive awards are separate events, not duplicates to discard. These corroborate the existing layouts; they do not diagnose the reported stale quest rewards or ticket charges.

Malformed full snapshots, awards, counts and pickup acknowledgements remain inside the inventory reader. Parsing and the resulting bag validate before any bag, ground identity or pickup acknowledgement changes. Failure preserves the last bag, disables item changes and records only opcode/length metadata; unrelated actor updates continue. Partial updates cannot repair an invalid inventory baseline. A complete valid inventory snapshot repairs that baseline only. An independently unconfirmed sent transaction remains locked: a bag snapshot does not confirm its effects, equipment, trade or other outcomes, so explicit reconnect is still required. Pickup never removes a ground item after an invalid delta or without a usable baseline.

### Additional incoming server chat

Current raw59/26 (`52bc03..52bda1`, normalized180/200) and11/26 (`52c1e7..52c392`, normalized12/200) each use the common FF reader for sender name and message. Both accept an optional final FF and reject extra fields. Raw59 is private Shadow Guide chat, as corroborated by the current sender and the [official Shadow Guide reference](https://www.endless-online.com/devpost/0448.html); it stays in the Guide channel. Raw11 remains a named System notice visible across channels. This corrects the earlier classification of raw59 as a public System notice. Raw47/26 (`52c610..52c657`, normalized56/200) is a plain server message remainder. Receiving a Guide message never grants permission to send. Unknown named-message transformations such as raw46/26 remain unsupported.

### NPC speech

Current raw7/45 (`5151e3..515488`, normalized7/220) repeats NPC instance short, log char, text-length char and exactly that many text bytes. Raw42/45 (`515801..5159ac`, normalized50/220) carries instance short, log char and the text remainder. Neither is ordinary player chat or FF-delimited fields. Both expand character syntax with quest context−1 (`41d0a8`) and call `6386f4`. That routine looks up an existing NPC, resolves its definition, conditionally writes the local log (`638929..63895c`) and attaches its balloon (`639378`). Nonzero log char explicitly requests a line; additional desktop preference/type12 logging is not invented here.

The shared adapter validates each whole batch before applying it, resolves only existing living NPCs, expands the existing character tokens, retains explicitly requested local log entries and ignores unknown speakers without replay. Keys may be zero and remain separate from player IDs. Empty speech clears a balloon. Existing speech survives ordinary appearance/movement for the same NPC definition, and never transfers to a different definition or a removed/dead instance. Player/NPC balloons share one32-speaker bound, original artwork and cache; native placements use separate identity namespaces. Map travel clears old speech, and ordinary cutscenes suppress both kinds. No account connection was opened for this implementation.


### Incoming player skill chants

Raw1/80 (`525937..525aa6`, normalized1/59) reads player-ID short and skill-ID short, resolves the ESF record through `6b9d88`, and passes its third text string (record+0c) to player speech `5b0f04`. The current desktop also passes preparation×4 from record+34 to its own timer. The mobile adapter validates the exact6-byte normalized packet, resolves an existing living player and a known nonempty catalog chant, and reuses its existing bounded speech lifetime. Exact desktop preparation/pose timing remains part of casting parity. No local learned-skill ownership, target, resource cost, cooldown change, chat line or successful cast is inferred from this incoming presentation event. Missing metadata/speakers are ignored without replay; invalid layouts retain prior speech. This sends no spell request.

### Ghost Box custom sound

Current inventory activation663edb..663f34 admits type35, plays its catalog effect target through42f680 (the custom WAV bank), and sends the ordinary exact-descriptor UseItem request504800. Current catalog item2202 Ghost Box targets custom sound3. The common reply51efac..5205c4 has no type35 suffix. The adapter requires an explicit one-item review and matching confirmed consumed count/weight, then queues the original sound once. This is a deliberate mobile presentation adaptation: cancelled/refused/unconfirmed uses and duplicate acknowledgements never play it. Dispatch rechecks the captured effect target; no HP/TP, progression, skill or equipment outcome is inferred. Unknown/missing target metadata stays unavailable. Noise/Fart/Quack boxes and fireworks are different types and are not enabled by this type35 adapter.

### Shadow Guide chat composition

Current caret-prefix path48c078..48c177 requires4f37b8>0 and sends the text after the caret through4fc0fc: raw59/26 (domain180/200), a plain text remainder. This is private guide communication. Welcome5a146f..5a14d3 stores numeric-stat byte4 divided by64 through4f37a4, independently of the low3 bits used for board moderation. Only the complete94-byte welcome stats establish this capability; partial/unknown welcome data cannot grant it. The adapter does not infer rank, moderation powers or membership from an incoming message.

Shared queue and dispatch both require this capability, living ready player, current scene, normal chat availability and unmuted status. A write is only Sent to server, never confirmed delivery; failures remain unconfirmed and never retry. Map travel cancels an unsent send and disconnect clears the capability. UIKit adds a Guides tab only for granted access or an actually received Guide line. Received-only visibility is read-only. Six tabs share the same smaller pixel lettering; ordinary chat retains its five existing tabs. Drafts stay separate, revoked sending access clears its draft, and private Guide messages never appear in Local/Global/Guild/Party or as world balloons. This does not implement guide applications, rank/member management or moderation commands.


### Incoming tile effects

Current raw19/12 (domain22/80), `529469..52961c`, reads repeated X char/Y char/effect-ID short records and removes four bytes per row before calling72c1d8 with sound enabled. There is no count, FF separator, actor identity or damage value. `WorldTileEffect` validates the complete bounded batch before presentation. Malformed later records preserve existing visuals and queue no audio; transitions clear old effects and reject source-scene presentation until entry completes. At most64 recent immutable instances and32 pending effect sounds are retained. Their original metadata controls frame expiry. Repeated equal valid events remain distinct.

Both native iPhone and the play-tester spectator pass a copied collection to the [shared effect renderer](CUTSCENES-CURRENT-PROTOCOL.md#localized-scene-effects). Ordinary effects preserve gameplay controls; only an actual cutscene controls the cutscene HUD. No actor, vital, inventory, ground item, collision, cast success or quest state is inferred. Actor-attached/projectile effect messages are separate variants and remain unsupported.


### Instant self-use skills

Current self-use route `6be4d4..6be5f9` requires activation category9 (`+28`). Its shared validator `6bd840..6bd98d` checks the owned skill’s current cooldown; nonzero preparation (`+34`) diverts through the separate delayed flow. The instant subset admits confirmed owned category9 skills with preparation0; prepared self-use is described below. ESF numeric offset86 supplies category (`6b92b4`), and offset29/2 supplies preparation (`6b907f`). The shipped catalog contains eight category9/preparation0 entries, but effect15 (Dash/Double Dash) takes a dedicated movement branch before generic self-use; see below. Tiny Selfheal and Tiny Selfregen retain generic self-use. The area, party and special untargeted categories are described below; actor/coordinate targeting remains read-only.

Builder `4fd120` serializes only the skill-ID short on raw50/80 (domain80/59). Its unused caller arguments must not become a player ID or target field. The shared session rechecks exact roster identity, cooldown, metadata, scene, living/standing player and competing actions before writing. A changed/removed selection, travel, death or canceled unsent use sends nothing. Native interruptions cancel unsent uses; a sent use is never replayed.

After one successful write, the client requests the existing authoritative skill roster once. Its cooldown controls later availability, but the roster is not presented as proof of healing, costs, damage, movement or another effect. No local HP/TP/SP, points, attack pose or metadata-based cooldown is predicted. Missing/unsupported roster replies keep use unavailable until an explicit refresh; there is no automatic second cast. Independent vital/entity/effect messages remain authoritative.

Raw26/80 (domain31/59), `525aa6..52617b`, contains reason char + skill-ID short. Reasons6/7 use original EDS303/304 exhaustion messages for TP/SP. They finish only a matching sent skill request. Reasons0–2 are skill-slot-assignment refusals (EDS861–863), not cast confirmations; other reasons are not interpreted as success. Unsupported/malformed responses cannot change vitals or grant ownership.

Further preparation research corrects an earlier tentative interpretation: `720298` searches the owned-skill timer rows, rather than proving a separate loadout-slot requirement. `71fbbd..71fbf1` multiplies metadata preparation/cooldown by100 before initializing those local timers, and `6ba7b3..6ba887` resumes a prepared selection after its timer ends. Prepared self-use is now adapted below. This timer evidence does not establish exact pose/chant timing, every desktop interruption rule or active/passive/attack slot assignment.

## Prepared self-use skills (0.4.58)

Category9 with positive ESF numeric29/2 enters preparation through `6bd92d..6bd963` → `6bf4cc`; it does not send an early cast. `720318` finds the owned skill timer and `6c0bb0` starts it locally. `71fbdd..71fbf1` stores signed preparation ×100 milliseconds; `6c0be0` returns2 when elapsed time reaches it. `6ba7b3..6ba887` resumes selection with the skip-preparation flag, eventually reaching the same category9 `4fd120` raw50/80 builder. `6bf650` cancels the local timer/selection; no new cancellation packet is inferred.

The shared adapter accepts category9 preparation0..32767 and retains roster identity, scene, metadata duration, player position/health and ownership until dispatch. It uses the existing serialized100ms session tick, without blocking packet reads or scheduling a second command stream. Cancel, movement-intent cancellation, another queued action, scene changes, sitting/death, damage, displacement or changed availability discard the unsent cast. These conservative mobile cancellation choices prevent an unattended delayed action; they do not claim every original desktop interruption rule. Refresh is unavailable during preparation. Once sent, the existing authoritative roster/refusal/unconfirmed handling applies; no local heal, movement, resource cost, mount or station is invented. Original Mount preparation20 means2seconds; Cooking Station300 means30seconds. Prepared actor/coordinate and party targeting use the shared adapters described below.

## Ticket consumption balances (current0.4.58)

Current original Boat Ticket747 and Air Ticket748 have type43, effect targets1/2. The raw2/13 handler (`51efac..5205c4`) reads the common type-char/descriptor10/remaining4/weight2 prefix and assigns the exact count through66c504 (`51f173..51f1a4`) before its type-specific effect branches. Type43 has no suffix. The official assignment is independent of a pending inventory selection.

The mobile handler previously entered this family only through a matching pending Use action, while tickets are spent through transport selection. A separate type43 decoder now accepts the exact19-byte normalized response, validates known type43 catalog metadata and applies the absolute count/weight to the matching existing descriptor. It works before or during transition; duplicate counts do not deduct twice, zero removes only that identity, and missing/unknown positive stacks or malformed replies retain the baseline and gate mutations. It cannot enable inventory Use, confirm travel, award anything, change vitals or clear a separate uncertain-inventory lock. This fixes a concrete offline missed-reply path. No sanitized live ticket-charge packet has yet established that this was the cause of the historical stale-ticket report, which remains open for reproduction.

Paid transport has a distinct balance reply: raw3/37 (domain3/214), official547b8b..547e1f. Its19-byte body is descriptor10 atoffset2, absolute remaining4 at12, carried weight2 at16, then feedback char1 at18. The original handler assigns the count through66c504 at547da9. October27 header-only tracing recorded raw3/37,length19 on the accepted Tropica crossing; the old owner retained a spent ticket until reconnect, and no raw2/13 ticket charge was observed. The shared dispatch now applies this variant through the same exact-descriptor/catalog/baseline guards. Feedback is validated without guessed presentation. This does not confirm travel, create inventory, enable ticket Use or clear an unrelated uncertain item action.

Focused ticket/containment/dialogue suites pass511checks;shared-model suites pass6677checks. The host builds without warnings. The running old owner cannot consume a previously ignored reply; authoritative reconnect is used instead of replaying it. October27 Railroad144 boarding subsequently confirmed TrainTicket749 updating1→0 in-session, with a valid bag and no reconnect/optimistic debit. Physical-iPhone presentation remains a separate check.

## Player-attached effects (current0.4.58)

Current `529327..529463` handles raw18/12 (normalized21/80) as repeated player-short/effect-short pairs, without a count or separators. It calls `5b37a4` with sound enabled. That helper ignores unknown players/metadata and admits at most two active effects per player. It stores the EME definition and100ms animation/repeat counters; `5a864a..5a86e7` advances them through `6b2998` and removes completed entries. These are visual events, not skill-use acknowledgement, healing or stat mutation.

Player rendering `6eda33..6eda74` draws EME layer1 behind the body. `6ee203..6ee282` draws layers2/3 after the body, using the same60-pixel centering height and a baseline63 pixels below the original body origin. The shared renderer follows the existing map projection/elevation and actor interpolation for its floor-origin+(30,31) anchor, reusing the original sheet crops, signed offsets, mode1/2/3 blending and metadata timeline. Layer0 and secondary emitted particles are not guessed. Effect pixels create no picking identity.

Shared state parses the complete batch before accepting any record, requires an existing player presence and a known bounded EME lifetime, retains at most two active effects per player and64 globally, and bounds original effect-bank audio at32 queued cues. Movement/ordinary appearance retains the instance; removal/reuse, changed name/presence, expiry and map replacement discard it. Unknown actors are not requested or replayed on later appearance. iPhone and spectator capture the same immutable records. NPC-attached effects have a separate adapter documented below; this handler does not infer other effect-bearing messages or invent effects for a locally attempted cast.

### Type45 visual potions

Activation `66424b..6642da` calls `5b3cd0` for the own player; this is the current attached-effect count. Only zero permits the ordinary descriptor-only raw30/13 request. Item metadata's effect-target field is not serialized or used as the resulting EME ID. The current catalog has Potion of Terror/Evil/Flames/Love/Celebrate/Sparkles (252–257). This does not establish their resulting effect IDs by name.

Reply `51fa8b..51fb3c` reads an additional **effect short** at one-based body offset18, after the common type1/descriptor10/remaining4/weight2 prefix, then calls `5b37a4` on the own player with sound enabled. The normalized reply is exactly21 bytes. Zero/unknown effects leave confirmed consumption intact but produce no invented art or vitals. The mobile one-item review, dispatch-time active-effect recheck, exact descriptor/count settlement and duplicate/refusal/uncertain-write rules reuse ordinary item use. Only a matching valid acknowledgement adds the server-supplied effect through the shared player-effect/audio path. An unrelated effect received before dispatch cancels unsent use; one received after the write does not erase valid consumption. The existing original metadata timeline frees the effect slot. Secondary emitters remain separate presentation work.

## NPC sleeping status (current0.4.58)

`63571c..635751` separates the NPC appearance’s final packed char into mode (`/10`, NPC+10) and direction (`%10`, NPC+25a). Mode4 selects sleeping pose9 (`6efa05..6efa12`); loader `6ea61d..6ea664` fills it from the current gfx024 base+18(front)/+19(rear). The renderer also calls6f0234, which divides NPC+13 by3 and selects four24×24 indicator cells via445ed0. Original gfx003/2 has these Z frames at(1+25*frame,15), without the cyan gutter. The100ms NPC update increments/wraps the12-step counter at63614f..636176. The marker anchor is(−12,−64) from the NPC foot.

The shared appearance keeps the packed mode; only4 has a presentation adapter. Current89-byte ENF numeric49 is split at67e4ac..67e4f2; its low `%5` enables the sleeping body. Five shipped definitions have that flag and original front/rear art. Sleeping body art requires that catalog flag and its verified directional resource, with ordinary-body fallback when optional art is absent/blank. Existing attack/walk poses retain priority; living mode4 NPCs get the original animated Z marker, without a separate picking target. Repeated unchanged appearances preserve its local phase. A plain appearance or confirmed independent mode/movement update clears the flag, and scene removal discards it. Other modes remain opaque; this does not establish quest availability or alter combat, coordinates, inventory or eligibility. Both iPhone and spectator consume the same renderer, with four marker crops cached per artwork instance.

### Continuous NPC idle animation

Current89-byte ENF numeric35 (`67e390..67e398`) supplies animation style at record+36. Style1 starts continuously; `63619d..63624c` cycles an idle counter0..4 and selects the alternate pose for values2..4 (`6efa19..6efa1f`). The loader uses base+1/front and+3/rear (`6ea3d6..6ea424`). Native/shared rendering uses the original200ms standing/300ms alternate cadence for style1, with the existing standing fallback for missing/blank optional art. The bundled catalog has135 continuous definitions. Attack, walk, sleeping and dead presentation retain priority. The shared presence clock preserves continuous phase across unchanged appearances and freezes it during known walking, attack and sleep presentation. Resuming advances the retained counter; it no longer follows unpaused wall-clock age through an interruption. A first idle snapshot retains its known monotonic appearance phase. Unsupported forced-scene flags do not authorize an inferred pose.

Styles2/3/4 have occasional starts: while phase0, `6361b6..636213` rolls once per100ms tick with modulo10,25 or50 respectively. A successful roll enters phase1 (still standing); the next three ticks show phases2..4, and the following tick returns to0 without rerolling. The original update skips walking, attacking and its separate forced-animation flag (`63617f..636197`). The shared `WorldNpcIdleAnimation` retains a phase per NPC presence, pauses for known walking/attack/sleeping presentation and discards removal, death or map replacement. It rolls at100ms intervals independently of redraw frequency and uses the original front/rear resources. Current metadata has49,62 and25 definitions for these three styles. Ordinary skipped frames catch up at most one second; longer hidden/background gaps are rebased without replaying old random actions. This bounded mobile presentation policy is not a claim of identical desktop PRNG state or unsupported forced-scene poses. Older85-byte metadata and other styles remain static. iPhone and spectator use the same session-owned clock, with no NPC/state/action packets generated by rendering.

### Independent NPC status and attack motion

Current raw22/45 (`514916..514a42` →6385ac) sets an existing NPC’s mode from instance-short/mode-char. Raw41/45 (`5142f1..51441b` →6385dc) supplies instance-short/direction-char and sets mode2 plus attack animation. Neither carries target, damage or health. Raw41 has no older global action mapping; a family-scoped incoming-only adapter uses internal252/220. It has no outgoing serializer and cannot reinterpret raw41 in another family.

The shared reader validates exact five-byte normalized messages, updates only known living NPCs outside transition and preserves unrelated actor/vital/reward state. Malformed packets retain the prior NPC; unknown IDs are not queued for later replay. Movement’s packed `/10` mode is also retained (`637f54..637fea`), so an authoritative move can clear sleeping independently of a full appearance. A verified animated damage attack also sets mode2 through the same original helper. Animation-only messages never clear an unresolved damage-parser issue or fabricate damage results; the historical Underworld attack report remains unresolved.


### Area, party and special untargeted skill activation

The current desktop category2–5 route `6be5fc..6be726` shares the same owned cooldown/preparation validator (`6bd81c` → `6bd840`) as self-use, then calls `4fd1a4`. Its raw12/80 request contains only the skill-ID short. Current metadata has one such skill, Warcry133 (“Boost nearby allies”); the mobile action needs no selected player or coordinate. Category7 route `6be72c..6be93e` first requires a nonempty desktop group vector, calls that same validator and sends the skill short through `4fd228`, raw53/80. The current catalog contains six group skills, including Minor Groupheal287. Category8 uses the same validator in `6be940..6bea64`, then `4fd2ac` sends raw45/80 with only the skill short. Its four current definitions include Puppet571 and Adminheal Map706. The adapter enables only confirmed owned entries; metadata presence never grants ownership or administrator access. Other actor/coordinate targeting and slot assignment remain unsupported; supported named player skills are described below.

`WorldSkillUse` centralizes the verified route and preparation duration. One shared pending controller handles self, area, party and special requests; metadata route changes invalidate queued/preparing choices as well as duration changes. The mobile party policy requires a valid roster with at least two members including the confirmed own name/session identity. This is deliberately stricter than the desktop vector-length check. A changed, removed or malformed party cancels unsent party casting, even if a later update restores the same members. An identical complete roster preserves intent. Party membership is independent of chat mute, so a chat mute does not prohibit a valid cast. Area/self/special skills do not acquire a party requirement.

The request never assigns a recipient, predicts a heal/buff, changes vitals, spends resources locally or acknowledges outcomes from the cooldown roster. Existing refusal, timeout, manual refresh, interruption and no-replay rules apply. The original catalog currently uses preparation0 for area/group skills; nonzero durations use the independently verified shared preparation flow. UIKit reuses the original Skills rows and marks unavailable group skills “Party required”. Synthetic peers and simulator previews do not establish live group effects or range.


### Named player support skills

Current `6bf288..6bf46b` validates an existing player, uses the shared cooldown/preparation validator, then calls `4fd444`: raw51/80, skill-ID short + target-kind char2 + player session-ID short. This is distinct from the NPC target-kind1 builder `4fd558`. The implemented mobile subset is current ESF category1 and preparation0, with effect kind4/qualifier0 or4, or kind0/qualifier15 or17. `6b9091` loads ESF numeric31 into effect-kind+3e; `6b9111` loads numeric45 into qualifier+4e. Sixteen bundled definitions meet this subset, including Minor Heal270 through Grand Heal275, regeneration280–282, Holy Shield296, Holy Boost297 and Power Rush640. The player route has no different request branch for these kinds/qualifiers; only qualifier1 introduces the original non-PK-zone rejection at `6bf33e..6bf3ce`, and that qualifier remains unavailable. Discover's kind19 opens a different local NPC interface. This subset excludes player damage, other qualifiers and additional NPC modes; current coordinate and ordinary creature-damage routes are documented below.

The Skills Use action opens an original wood player list and a named Cast review. It can choose the own player or another confirmed living actor in the current scene; it never guesses a target from the nearest sprite. Consent includes a scene and monotonic player-presence identity. Ordinary movement/appearance updates retain identity, while removal/reappearance (even the same ID/name), name replacement, death or map change invalidates it. The shared writer revalidates ownership, cooldown, metadata and target before the single request. No heal, cost, effect, projectile or target HP is predicted from a successful write or cooldown roster. Closing/backing out sends nothing; an interruption closes the native chooser. Current server outcomes remain authoritative.


### Medikit facing-player use

Current type40 activation `663caf..663dd9` calls `5b4628`. That helper finds another player exactly one cardinal tile ahead of the own actor's facing; it checks neither a healing amount nor a resurrection result. If a positive player ID is found, activation uses the ordinary `504800` builder: raw30/13 with the exact descriptor10 only. No recipient ID is appended; the server resolves the facing target. The shipped Medikit118 has type40/effect target0. Other effect targets remain unsupported.

The mobile Use action adds a named recipient review. It requires one unambiguous facing player, an exact known positive stack and an issued30-second choice. The shared player-presence identity is reused by support spells and this item: movement/ordinary appearance retain presence; removal/reuse or a changed name cannot inherit consent. Copying the choice, cancelling review/intent, changing own position/facing, patient tile, scene or metadata prevents an unsent request. Queued dispatch revalidates again. The choice is discarded on native interruption; there is no automatic turning, targeting or repeated use.

Type40's supported reply is the common19-byte absolute remaining-count/weight prefix, without an effect suffix. Exact consumption is idempotent with a prior bag snapshot; unknown results preserve the shared unconfirmed-mutation lock. Patient movement after the write cannot undo a confirmed consumption. Neither request nor acknowledgement assigns health or a resurrection; independent server effects remain authoritative. Original lookup permits an existing zero-HP player; the mobile adapter likewise leaves success/eligibility to the server rather than inventing a revive.


## Coordinate-targeted skills (current0.4.58)

Current6beb30 requires category6, then calls common6bd840 with preparation mode1 and the selected X/Y.6bf4cc stores mode1 and both coordinates at+90/+94/+98;6ba817..6ba836 re-enters6beb30 with its prepared flag when the timer completes. This is the same100ms preparation counter used by existing self/area/party casting. Current ESF has eight coordinate definitions: Small Earth/Wind/Water/Fire, Boulders, Fire From The Sky, Izotzas Wrath and Adminheal Area. Boulders224 has preparation30 (3,000ms); the other seven have0.

Builder4fd330 serializes skill-short, X-char, Y-char and sends **raw55/80**, without a target discriminator or timestamp. There is no older global alias for raw55; a current outgoing-only family-scoped internal251/59 adapter supplies it. The builder rejects legacy dialect use and validates the full short/0..249 ranges. This does not reinterpret raw55 in another family or normalize a guessed incoming message.

Shared state requires a learned available coordinate skill and an explicit scene-bound tile accepted by the platform's current-map bounds callback. It never substitutes the own player or a previously selected actor. Both queue dispatch and preparation completion recheck scene, metadata, cooldown/roster and tile bounds. Existing movement, health-loss, death, Cancel, modal/background and no-replay rules apply. One request is followed by the ordinary cooldown refresh; neither proves damage, resource spending or an impact effect. Current desktop resource prechecks are visible in6beb8c..6bed53; mobile retains the existing authoritative TP/SP refusal path rather than guessing cost fields or predicting payment/range outcomes.

UIKit reuses the Skills Use/Cancel row, scaled inverse world projection, existing target bracket and shared wood Cast review naming the spell and coordinates. A tile-selection tap is intercepted before ordinary actor/NPC/object/walking actions. The target hint is a separate pending notice cleared on review/cancellation without erasing unrelated messages. The world/camera remain live and fixed under the drawer/review; quick cast is not added. Model fixtures and native previews establish local behavior only, not current-server acceptance.

## NPC-attached effects (current0.4.58)

Current513dfd..513f52 handles **raw48/45**, repeated NPC-short/effect-short records with no count or separators. A family-scoped incoming adapter keeps this previously unaliased action distinct from other families. NPC IDs remain opaque, including zero. The whole batch is checked before presentation changes, with64 records retained as a defensive local bound.

Current6383a0..638536 ignores missing NPCs and effects below1, resolves original EME metadata and admits at most two simultaneous effects per NPC. Only the first wire record has sound enabled; an unknown, missing-metadata or full first recipient does not make a later record audible. Shared state follows that distinction, bounds the existing sound queue, and uses monotonic presence identities so removal/reuse, replacement definitions and post-death appearance cannot inherit an old animation. Ordinary movement and same-definition appearance retain the current instance. Metadata expiry and scene replacement clear presentation; effects never change HP, damage, quests or inventory.

Current6efaf3/6efce2 draws layer1 behind the NPC body and layers2/3 above, using the same body foot and the loaded graphic height (6399d8, cache+2c) for centered effects.72c493 subtracts half that height when EME's centered flag is set. Both native gameplay and the spectator reuse the existing NPC pose/elevation anchor, original gfx027 sheets,100ms timeline, blend modes and interpolation. This does not recover additional NPC body-offset metadata, projectiles or secondary emitted particles. Effect pixels do not create a new picking target.

## Explicit creature-targeted damage skills (current0.4.58)

Category1 selection6bede8 requires the original selected-actor kind, routing kind2 to6bf0c0 for NPCs. That path rejects nonpositive instance IDs, requires a currently present non-dying NPC through637c5c, resolves its definition through67f950, and passes preparation mode2 plus instance/definition to common6bd840.6ba839 re-enters the same NPC path after preparation, rechecking presence. Ordinary casting then calls4fd558: **raw51/80, skill-short, target-kind char1, NPC-short**. Player support uses the same opcode with kind2 instead. Discover(effect-kind19) branches locally before the serializer and must not be sent as ordinary damage.

The currently enabled creature subset is category1/effect-kind1/qualifier0: Ultima Blast228 and T7 Purple Aligner715. Both original definitions have preparation0. Other qualifiers, Discover and player damage remain unsupported. Mobile conservatively offers only known living creature definitions(type1/2), positive keys and explicit named presence-bound consent; service NPCs are excluded. This is a mobile targeting restriction, not a claim that the desktop helper itself filters service roles. Map bounds/range, costs and actual damage remain server-owned.

The common single-cast queue stores NPC definition, name, scene and monotonic presence; removal/reuse, death, changed metadata/eligibility, cancellation and scene change invalidate an unsent request. Ordinary creature movement keeps the selected identity. The same validation runs after a synthetic nonzero preparation interval, without claiming a current prepared damaging definition exists. A failed write never retries. One normal skill-roster refresh establishes cooldown only, with no predicted impact, health, costs or reward.

UIKit reuses one typed named-actor choice/review implementation for player support and creatures. Coordinate labels distinguish same-name creatures in the list/review; the confirmed instance remains selected if it moves. Home/controls/scene interruption discards unsent review. No implicit nearest target, automatic attack loop or quick-cast slot is added.

### Discover is local inspection

Current6bf20f branches on category1/effect-kind19 after validating an existing NPC and before4fd558. It calls6e7f68 with the NPC definition name and definition+72, then returns without a cast request. That small original viewport shows “no weakness found” or “weakness discovered !” plus the NPC name (literal86167a/86168c;6e80f3 checks only whether+18>0). It does not show an element name, numerical weakness, level or predicted damage. The earlier resource/preparation validator is shared, but current Discover9 has preparation0.

NPC loader67e5ed/67e5f7 reads ENF numeric78 into definition+72. All1,076 defined NPC records in the retained current catalog have zero there. The adapter therefore reports no weakness for those actual assets; a positive result is exercised only with synthetic metadata. Older85-byte tables and absent definitions return unknown, never a claimed no-weakness result.

The shared local-inspection API requires learned/available Discover, current creature eligibility and valid name/definition/scene/presence. It cannot enter the outgoing cast queue or cooldown refresh, and changes no actor, resource, inventory or NPC state. UIKit reuses the explicit creature chooser, then shows the name/result through the existing amber notice on selection. A read-only inspection has no extra Cast review. Damage spells retain their separate review. Other qualifiers, actor types and prepared Discover variants are not inferred.

### Stimpack boundary still requiring downed-state support

The sole current type41 item is Stimpack117.6638a0/456d8c reads interface+68: while that flag is set, type41 alone follows ordinary descriptor UseItem; other items show original dialog210, “You are downed”. Without the flag,6639c9..663a7a reports “There was no need to use …” and sends nothing. Raw18/56 (511f94, not player-appearance family49) sets the downed presentation through5b1f74/456d78; raw26/56 clears it and carries player-short/HP-int through5b1fa0. These paths are static evidence only. Stimpack remains unavailable until downed/revival state, dispatch eligibility, outcome ordering and native presentation are implemented together; generic consumption alone does not establish support.

### NPC combat outcome compatibility

Current5138a0..513d30 handles raw39/45: attacker-short followed by nine-byte NPC outcomes. The target lookup in638044/6382f8 and death lookup637e84 compare opaque keys directly, including zero.6382f8 clamps the valid numeric health char to0..100. The adapter now accepts zero-key outcomes and clamps101..252 instead of disconnecting on fields the desktop accepts. It still validates the entire batch and EO digits before mutation; missing/dead NPCs are not created or revived.

Current513ba3..513c71 separates packed flags into /8 and remainder bits; only bit2 (`(flags %8)/4`) enables critical damage presentation through638044. High bits alone no longer make an ordinary hit critical. This correction does not decode another attack variant or diagnose the reported Underworld-return event. NPC-to-player attacks retain their separate validated format and containment.

### Support spells on creatures

The same category1 NPC path6bf0c0 has no damage-only restriction: after common target validation/preparation, effect-kind19 is the local Discover branch; the ordinary16 verified support definitions use the same4fd558 NPC discriminator as damage. The mobile adapter now accepts exactly one reviewed player OR creature recipient for those existing support definitions, preserving their current preparation0 subset and creature-role restriction. It never substitutes a player ID for an NPC key. Service/zero-key/dying/unknown recipients remain excluded.

One presence/definition/name check now serves cast dispatch and preparation completion for both actor kinds. A support cast revalidates creature presence and eligibility, sends raw51/80 kind1 once and refreshes cooldowns; count/damage/healing and effect outcomes remain independent. Existing player support uses kind2 and retains its own name/presence validation. Supplying both target kinds is rejected before queuing. UIKit combines labelled players and coordinate-labelled creatures in the same support selector, with separate accessibility namespaces and a named Cast review.


## Local casting presentation (0.4.58)

Current6be592..6be5ac (self),6be6c3..6be6dd (area),6be8ed (party) and6bea18 (coordinate/target path) call5b406c when dispatching the skill, after the existing preparation timer. The call passes−1 for pose length;5b407a..5b4097 clamps it to2 and sets pending player+108. This does not acknowledge a server outcome. Preparation and skill refusal/cooldown handling retain their separate semantics.

The5ms multimedia timer is installed at4071b9..4071c6 through the timeSetEvent import (IAT8a8dfc). Callback40a714 calls40b38c;40b4a5..40b518 advances actors every20ticks (100ms). Composition5afc52..5b0554 builds casting artwork and marks player+18 ready.5a9437..5a94b9 converts pending+108 into active+109, sets counter−1, increments through0,1,2,3 and clears on the following update. That is400–500ms from the first composed pose, depending on timer phase. The mobile adaptation uses a bounded500ms window from dispatch, rather than replaying desktop redraw-readiness flags or restarting a pose when returning from background. This is a documented presentation policy, not frame-exact desktop timer-phase parity.

`WorldActor.CastStartedMilliseconds` records the local attempted dispatch. Facing/movement, posture and newer basic attacks clear it; dead/seated actors and expired snapshots do not render casting. The field never changes requests, readiness, resource costs, cooldowns, healing or damage. `CharacterSpriteRules.Casting` emits the verified artwork commands; the renderer consumes the same cached appearance values as other poses.

Incoming raw1/80 handler525937..525aa6 resolves the actor/skill and calls5b0f04 for catalog speech with preparation×4 duration units. It does not call5b406c. Its chant alone therefore does not trigger casting or invent a remote preparation delay. Unsupported specialized poses/projectiles remain separate presentation work.


### Party leadership and member removal

Further current-client tracing corrects the earlier raw59/50 interpretation: `52ff2f..52ff95` reads a roster-key short and calls `63a7cc`, which clears member `+16` for every row and sets it to1 for the matching key. It does **not** remove that row. Full-roster parsing at `5a398e..5a39d4` splits the packed char at numeric offset4: its low bit is the same leader flag; upper bits remain separate, undisplayed metadata. The local leader enables removal via `5a3a8c..5a3aab` and `63a658`. This is independent of names, list order, or character levels. Unknown leader keys and multiple leaders retain prior state and disable group actions until a valid full roster.

The desktop member-row control `63ab82..63ac70` sends raw24/50 with the member's opaque **roster key short**, including valid key0, rather than its player/session ID. The shared adapter requires a confirmed local leader and a different current member, explicit named review, the exact roster snapshot at review, and unchanged scene/roles/identity at dispatch. It queues once through the existing writer and keeps the roster intact until an authoritative removal/full snapshot. A leader handoff cannot confirm a removal. Refusals preserve membership; missing/malformed results or failed writes become unconfirmed without replay, block further group actions/chat until refresh/reconnect, and do not lock inventory. Sent reconciliation survives map travel. The UI identifies the confirmed Leader, offers44-point Remove actions on eligible other rows and preserves the separate Leave party control. This adapts MonoGame `PartyActions.RemovePartyMember`'s responsibility boundary using the current packet/key semantics; no real party request was sent during implementation.


## Ordinary actor damage and combat-map qualification (0.4.58)

Current `6bede8..6bf0aa` checks category1, resolves the explicit selected actor kind, then calls `6bf288` for a player or `6bf0c0` for a creature. The player branch requires a positive known player ID (`5b2f90`); common validator `6bd840` owns cooldown/preparation with mode3. `6ba817..6ba887` resumes that same selected kind/ID after preparation. `6bf440` → `4fd444` sends raw51/80 with skill-short, discriminator2 and player-short. The creature builder uses discriminator1. Sending/cooldown refresh does not establish damage, resources, effects or another outcome.

The ordinary metadata subset is category1/effect1/qualifier0 or1 with valid signed preparation×100ms. Current assets contain two qualifier0 definitions, Ultima Blast228 and T7PurpleAligner715; no qualifier1 damage definition is present in this snapshot. Qualifier1's verified player check (`6bf33e..6bf3ce`) refuses a map type other than3. Map loader `45ea36..45ea90` reads that type at zero-based EMF104 into map+2cdd08; getter `4704b8` supplies it. Cursor tracing includes the additional increment through `45d02c` at `45db53`, avoiding a one-byte header error. Bundled map650 (Jail Sewers) has type3; map1 does not. The qualifier0 path has no such map gate. No other qualifiers or effects are inferred from this evidence.

The shared adapter gives actor damage the existing combined named player/creature chooser and separate Cast review. Player/creature presence, scene, roster, metadata, cancellation and preparation are revalidated before dispatch; combat-map eligibility is checked both when choosing a qualified player and on dispatch/preparation completion. Missing map policy denies that qualified player route without inventing a map flag. Creature roles keep their separate policy. Ordinary movement preserves actor identity, removal/reappearance invalidates it, and no nearest-target fallback exists. The original server remains authoritative for range, resources and outcomes. This implements the traced activation routes; it does not prove server acceptance or unrestricted PvP.

## Bow equipment prerequisite (0.4.58)

Current `4e4186..4e41e6` reads authoritative equipment slots0/1 through `670ec8`, then their current item subtype through `6602e0` (record+0f). A weapon subtype1 requires offhand subtype5; failure displays EDS425 and returns before `4fd09c` attack dispatch. This agrees with MonoGame's separate MissingArrows validation responsibility, while current EPF/slot identities remain explicit. Other shooting subtypes do not inherit the bow-only condition. The shared adapter checks the current actor's confirmed weapon/offhand items at request and again at dispatch; the phone provides a brief missing-arrows notice. It never auto-equips ammunition, consumes it locally, chooses a target or predicts damage/range. Unknown weapon metadata does not invent an equipment prerequisite. These checks do not establish live ranged outcomes or exact pose/range parity; no implementation gap is inferred from that limitation alone.


### NPC attack health-byte compatibility (October19)

Raw30/45's13-byte rows (normalized35/220) read the health operand as a complete encoded char at514c65..514cc5. Both target branches accept it: player514f97..514fae passes it through5b3680/5b36e0; NPC515077..51508e passes it through6382d8/6382f8, which explicitly clamps0..100 at638308..638316. There is no packet-rejection rule for a decoded value above100. The shared parser now preserves every valid0..252 char, player bar state keeps that byte, and NPC bar state applies the original clamp. Both original-art and missing-art fallback player bars bound their drawn fill to0..100. Own HP still subtracts only the independent four-byte confirmed damage; malformed numeric bytes, direction/kind/identity errors and truncated batches remain atomic failures. This fixes a verified overly strict parser condition. It does not establish that the historical Underworld-return attack had this field value or that every future variant is decoded.


## Resource artwork, chair posture and overhead emotes (October19)

Resource map records retain their sequential server IDs and17-byte width. Current46152b..461a2e loads the active shadow, overlay and object shorts at zero-based byte offsets5/7/9 into Mapgather+C/+E/+10; the server remaining amount occupies+1A. Rendering40ce74..40ce98 selects the active overlay when positive;40d7cb..40d7ef selects the active shadow when the object graphic is positive;40f6de..40f702 selects that active object. The corresponding current layers/archives are1/25,2/5 and4/7. Zero or unknown availability keeps the bundled static art; a positive confirmed amount selects the alternate art without changing collision, resource identity or rewards. Missing base entries receive empty depth-order placeholders, so resources such as Big Dig ore can appear. Original Butterfly Plains resource0 is(62,17), shadow1/object23; static object24 is its depleted stump. Immutable resource snapshots cross render workers, including the spectator; shared cached artwork does not capture an old availability value.

Current chair requests4fd760/4fdd70 use wire18/33: sit payload1,X,Y or stand payload2. Floor remains18/32. Their incoming families normalize to211/210 respectively, with own sit/stand actions2/37 and remote21/27, sharing the existing positional prefix and optional trailing presentation byte.4e8380 accepts approach sides: type40 north,41 east,42 south,43 west,44 north/west,45 east/south,46 all cardinal sides. Other interactive values47/48 are not promoted to chairs. Resource metadata takes precedence over a shared tile value. The phone approaches an allowed empty neighboring tile, revalidates occupancy and scene at dispatch, and waits for server position/facing/posture; it never teleports locally onto the seat. Standing up uses the confirmed chair/floor family. The current chair body is gfx011/5, four24×52 crops per sixteen skin rows; floor gfx011/6 remains24×43.

Current51373f..513873 handles wire18/29 (domain21/203): player short followed by kind char1..19.5b3db0 maps these to gfx003/7's nineteen rows, each four50×50 cells. Kinds1,3,6,5,8,4,7,2,10,9,11,12,13,14,15,16,17,18,19 map to rows0..18.5a7e54..5a7ee3 steps100ms through four frames twice, then ends at800ms. The shared actor holds the original start time across ordinary appearance updates; unknown/dead actors do not replay notices. Level progression38/232 starts kind13's original arrows and client60 once for a confirmed level increase, never for duplicate absolute snapshots. Overhead emotes follow interpolation, elevation, sitting head offsets and hopping without acquiring a picking identity. Facial-expression composition is distinct from this overhead atlas.

Native everyday cues use the existing bounded audio worker/client bank: hop32 at a permitted sent stepping-stone step (5a8904), sitting13 at confirmed posture (512b44/513285), level-up60 (5a9abe), and door24 only on a closed-to-open update (524eae/52505e). Inventory pickup20 and placement21 are desktop-style mobile feedback choices on confirmed owned transfers, not evidence of an additional server message or exact official world-pickup timing. Queues are one-shot/bounded and discarded across map changes; foreground/background audio retains Ambient/Silent behavior. All bundled original client WAVs are available to the native adapter. No new audio background entitlement is used.

Confirmed drops and scripted kind25 props retain a monotonic appearance time. Ground sprites draw at their settled tile position, matching the retained MonoGame MapItemLayerRenderer and current40ff5b..41030d; the earlier speculative mobile bounce has been removed. Authoritative identity, quantity, tile, pickup range, collision and depth remain unchanged. Scripted props stay outside real pickup/inventory dictionaries and have a finite subtype countdown described in the scene evidence.

## Audio, outgoing emotes and ranged traces (October20)

Outgoing emotes use wire45/29 (domain53/203), one encoded kind char, from4fcbf4..4fcca0. The native chat picker offers ordinary kinds1..11/14, with an800ms shared dispatch guard and scene revalidation. It changes no vitals or targets. Own echoes retain the dispatched animation clock. Original gfx011/9 is a143×448 face atlas: eleven13×14 columns, sixteen skin rows per gender. Current6ee038..6ee191 draws faces only for front facings0/3 and suppresses them during an attack/casting pose; the renderer inserts face pixels immediately after the body. The face uses the body’s flip/pose anchor and the existing original overhead emote clock.

Weapon sound mapping is current69511c..69530e, reached at5a92e8 for ordinary attacks. The caller obtains volume through5b4560:−200 hundredths of a decibel per Manhattan tile from the local player (`5b45d9..5b460e`), then passes it through69511c to42f420. Shared attack cues retain this distance gain using the effect-audio logarithmic conversion; camera movement does not move the listener. It maps weapon graphics to control groups1..16;425b10..425c24 resolves four variants as `sfx/ctrl/sfxNNN-V.wav`. This differs from the classic MonoGame client sound enum. The native player honors the same effects preference for these cues and scene, item, skill and other gameplay sound banks. Muting invalidates queued effects and stops current effects without deactivating music’s shared foreground audio session. Enabled music and effects use Playback audio so the Silent switch does not mute them; presentation pauses in the background.

Map loader45ed00..45edca reads zero-based EMF110/111 into music ID/control, then466bc5..466d4e applies the familiar0..6 interrupt/finish/repeat/off policies. Aeven15 carries track8/control0. Original `mfx/client/mfxNNN.mid` files play through AVMidiPlayer on iOS, with no external game session. Channel-volume MIDI events are scaled independently of notes and timing because that native class has no volume property. The original MIDI file is always the source for each preference change. The native background/resume path retains position; generation checks discard stopped playback completions. Simulator checks establish native playback startup, not physical-phone listening balance.

Raw16/15 (domain17/102) at510650..5108cc carries direction/X/Y/range/style, all chars.46c958 creates range+1 tile segments, including the first obstruction, without claiming hit outcomes. Current41052d/4b4e30 uses original gfx003/13,32×18 crops at(100+33×style,155+19×direction), cyan color key and240 strength. The shared renderer draws these200ms traces in world depth order. Current weapon subtype3 creates the same local visual100ms after a successfully written attack, using EIF numeric69 (65eab2..65eaba) for its range; its currently decoded default style is0. This visual range is not an authorization/targeting rule. Ordinary bows and thrown weapons are not relabeled as beams. No homing target or predicted hit is manufactured. The temporary trace list is bounded, suppresses overlapping echoes and clears on scene replacement.

Player presentation treats confirmed zero HP/health as dead, clears stale transient actions and stops drawing a walking/attack/casting pose. A short mobile fade retains the known body until the server replaces it; it is not presented as a frame-exact desktop death animation. Original skin7 is drawn when supplied, without inventing a ghost appearance or respawn destination. Confirmed positive HP and a fresh appearance clear the death clock.

## Eon bank teller — October20

The current type9 teller is distinct from item lockers. Original `4aea24→4febfc` opens with raw31/62 (domain36/239), NPC-instance short. Reply `5420dd..54243f` is context triple, Eon balance int, second opaque balance int, triple, char, short, char. Only the verified first balance is presented; the second is not called storage capacity.

Deposit `686d36→4ff414` sends raw16/62 (domain17/239); withdrawal `686ffb→4ff300` sends raw17/62 (domain20/239). Both carry context triple, currency char1, amount int. Reply `542466..5426e1`, raw2/62, carries currency char, absolute wallet int, Eon bank balance int and opaque second balance int. This updates the canonical Eon descriptor (current `66d438`) without guessing item weight. Other currencies and unrelated bank facilities are not enabled.

One reviewed transfer is dispatched through the shared session writer after revalidating scene, teller and cash/bank baseline. No optimistic balances or retries occur. Exact conservation against the submitted amount is required before both balances change. An interrupted, timed-out or malformed sent mutation remains unconfirmed and blocks further spending until reconciliation/reconnect. Closing before dispatch cancels the unsent transfer; closing after dispatch preserves outcome tracking without reopening the UI. A dismissed read-only opening releases controls while retaining one outstanding reply boundary until settlement/timeout. Classic MonoGame bank actions inform service boundaries, but the current executable supplies these different field widths, currency and identifiers.

### NPC attack facing and bounded transport writes — October20

The original NPC attack handler `514a4e..5151dd` passes the direction field to animation (`6385dc`) only for animate1. Health/damage handling at `514f5b..5150bb` is independent. The adapter therefore accepts validated opaque direction values without dropping outcomes; unsupported facing suppresses only pose/facing mutation. Target-kind handling is clarified by the subsequent audit below.

Session writes now have a five-second deadline. A blocked underlying movement write previously prevented the acknowledgement timer from even starting. Timeout closes the uncertain transport, does not replay the action, and clears ended-session readiness. Synthetic blocked-write evidence establishes this bounded failure path, not the cause of the historical long-session report.

### NPC attack target kinds and loading HP — October20

Original `514f5b` branches for target kind1; `51503b` branches for kind2 and otherwise jumps directly to record cleanup/next iteration at `5151ac`. Thus other valid numeric target kinds are opaque effects to skip, not malformed13-byte framing. Source animation precedes these branches. The adapter validates the entire numeric batch first, retains source motion for mapped facing and applies target effects only for known kinds. It never guesses opaque damage, death or rewards. Known later hits in a mixed batch remain authoritative. Truly malformed numbers/truncated records retain atomic containment.

Own HP subtraction at `515002..515033` targets the global local-character vital store without requiring a destination sprite. During transition the adapter now updates retained loading HP when the own actor is absent. It creates no actor or location, and later absolute appearance supersedes these retained values without damage replay. This closes a synthetic map-loading gap, not the historical Underworld reproducer.

### NPC cursor eligibility and ranged dispatch — October20

Current cursor `46e83a..46ea0f` resolves the NPC definition and its visible hit box; `46e990..46e9a1` admits only definition type1/2 before storing NPC selection kind2. Actor activation `6bf05e..6bf096` consumes that selection through `6bf0c0`. This establishes the existing creature-only skill-target policy; the activation builder alone did not establish service-NPC eligibility.

The ordinary attack dispatch ends at `4e4619`→`4fd6dc`. The serializer appends one facing char and sends raw30/15 (domain35/102), with no selected target, tile, distance or predicted outcome. The preceding bow prerequisite at `4e41dd..4e41e6` requires weapon subtype1 to have offhand subtype5. No ranged target/range operand is invented by the adapter. Shooting body crop `6ecf4c` uses25×58 cells with gender/facing offsets; current compositor references it at `5af5a9`/`5af610`. These observations establish request/crop responsibilities, not the server's accepted range or frame-exact timing.

### Held attack input comparison — October20

Read-only audit of the retained official0.4.58 disassembly and the local Ethan
Moffat MonoGame reference clarifies the input boundary:

- Official `47c77c..47c7eb` reads held left/right Control keys (DIK1d/9d) and
  invokes the attack route `4e3f1c`→`4e3f34` from input processing. The route
  checks player presence and local state before acting. `4e4085` calls
  `5b3f5c`, which reads actor flag+c4 and returns early when set. The flag is
  advanced/cleared by the local movement/animation path `5a8b14..5a8b9c`, including
  position-copy and phase-counter updates. This supports a held-input/local-state
  gate, not the native client's coarse620ms input retry. It does not establish the
  full update frequency, a server-approved swing rate or a mobile tap buffer.
- The accepted official route starts its local attack state with `5b3f8c` at
  `4e45fb` and serializes the ordinary direction-only request via `4fd6dc` at
  `4e4619`. No extra damage-presentation wait is established by this input path.
- Ethan's `UserInputHandler.OnUpdateControl` checks handlers on game updates;
  `InputHandlerBase` has a shared200ms gate after accepted input. A failed attack
  does not advance that successful-input timestamp. `ControlKeyHandler` examines
  held Control; `ControlKeyController.CanAttackAgain` permits Standing or the
  final attack render frame, then validates, sends and starts animation. It does
  not wait for a620ms retry timer. `CharacterAnimator.TICKS_PER_FRAME` is12
  ten-millisecond ticks for attack animation; classic timing is not proof of the
  current official server's accepted rate.
- Ethan's `NPCTakeDamageHandler` forwards actual server outcomes to
  `NPCActions.NPCTakeDamage`, which calls `ShowDamageCounter` immediately. There
  is no wait-for-swing-completion in that inspected path.

The native one620ms buffered tap is explicitly a mobile adaptation, not copied
classic/current behavior. It preserves a short touch after a pending authoritative
step; the original keyboard keeps supplying held input instead. The native client
still waits for movement confirmation before attacking and uses its existing600ms dispatch guard.
Do not claim those constants or acknowledgement dependence reproduce the official
client. The implemented update-sampled input adaptation is described in [gameplay](../design/GAMEPLAY.md#update-sampled-native-controls--october20); full local-coordinate prediction parity is not established by it.

Source evidence remains local: `.local/analysis/eo-0458.asm`; reference files under
`.local/reference/monogame/EndlessClient/{Input,Controllers,Rendering}` and
`EOLib/PacketHandlers/NPC`. This was a static source/disassembly comparison; no
server session, physical update or comparative live latency measurement was made.

### Bounded local movement prediction — October20

The retained official actor update `5a8b14..5a8b9c` increments local walking
phase+cc, copies destination fields+158/+15a to presentation fields+15c/+15e,
and clears walking flag+c4 after its final phase. Together with the held-input
state gate above, this establishes local movement progression independent of a
reply-driven animation clock. It does not establish an unlimited outstanding
window, exact250ms rate or the full official correction algorithm.

The native adapter now predicts a maximum of two legal sent destinations, at its
360ms cadence (corrected October28 from measured sustained receipts), with map-specific barriers and a unique path. Current own
movement replies carry coordinates rather than an echoed request sequence, so a
matching coordinate removes the confirmed path prefix; unexpected coordinates
cancel prediction and unsent intent. Reversals to any unresolved coordinate wait
for confirmation. Authoritative actors, damage and interaction eligibility remain
separate from local display. The bound, special-tile fences and correction handling
are deliberate mobile policy; they are not represented as recovered original code.


### Ordinary mining with unreported availability — October20

In the local0458 disassembly, `4e441b` checks the front resource amount and
branches to `4e45d6` when it is zero, bypassing the gathering timer. The ordinary
attack path still follows at `4e45fb`/`4e4619`. Missing resource availability is
therefore not a reason to suppress all tool attacks. The existing0457 live
evidence (`INIT-0457.md`) also records ore awards before the delayed gathering
request. The October20 controller trial confirmed two Grimite inventory gains
from initially unreported nodes using ordinary attacks, without seeding an amount
or adding a packet. Explicit server depletion remains a controller stop condition.
This establishes the supported attack path, not a general claim about respawn
timing or sustained ore throughput.


## Ordinary miss feedback presentation

The current damage-label compositor `6f055f..6f05d5` selects the MISS branch for a zero ordinary result (record value0 and style0); nonordinary styles continue through numeric drawing. Its source rectangle comes from `446390..4463d7`. The shared mobile adapter now displays MISS for its supported zero-damage/noncritical `CombatHit`, while a critical zero stays numeric. This is visual feedback from an already accepted outcome, never a predicted hit/miss, resource change or inferred blocked-hit flag. NPC/player outcome parsing and authoritative HP remain unchanged.

The presentation reuses MonoGame `HealthBarRenderer`'s retained original classic gfx002/58 MISS crop at(132,28),30×11, centered above the same health-bar anchor as damage. This is the selected retained desktop artwork, not a claim that every current-client glyph/style is identical. If the optional classic sheet is unavailable, the existing embedded desktop pixel font supplies a cached outlined pink MISS mask. Existing1200ms label lifetime, world-space motion, stacked-label spacing and death cleanup remain unchanged. Both health-bar paths now require an age from0 through3999ms, so a future-dated feedback record cannot expose a bar early. The Recharged combat samples in the reference notes independently show pink MISS labels above rendered actors; they do not set timing constants.


### Manual blocked-player ghost walking — October 21

Current `4e50ee..4e5175` detects an occupied player destination and retains
the blocking identity/direction/tile. The update at `4e9c77..4e9ec6` compares
consecutive blocking identities, resets on interruption, requests interface text279
at count4 (`4e9c98..4e9ce1`), and admits a ghost attempt after count42 with
additional action-state gates. Original EDS label279 decodes to
“Keep moving into the player to pass through.”

The ghost builder `4fb708..4fb803`, called at `4e9e58`, emits raw39/31
(normalized46/206). Its payload is three chars: direction, destination X,
destination Y. There is no classic timestamp or serialized blocking-player ID.
Ordinary walking remains raw18/31. The inspected upstream `CharacterActions.Walk`
uses a distinct classic WalkSpec request; that payload was not imported.

The mobile adaptation uses a conservative five-second monotonic continuous hold
(classic `Constants.GhostTime=5`), not an asserted conversion of the current43
update counters to wall-clock time. The original warning appears after400ms
of continued eligible input, once per hold. The existing HUD notice timer owns
its display. A gap over500ms, release, direction/scene/source/target-position or
presence change resets the hold. A stable player ID is chosen for overlapping
players. NPC occupancy and terrain/door predicates still block ghosting.

Only explicit D-pad `RequestManualMove` input can accumulate a hold. Ordinary
route/tool `RequestMove` never ghosts. A ghost uses the sole session writer and
normal authoritative movement reconciliation, fences additional predicted steps
and is not automatically replayed on timeout. No local server position or actor
collision state is rewritten to manufacture success. Legacy sessions cannot emit
the new current-only request. Server acceptance and exact timing remain live checks.


### NPC movement, attack and death audio

The current89-byte ENF adapter retains numeric operands20/21/22 as walk/attack/death groups. `67e259`, `67e268`, `67e277` read them into NPC definition offsets33/34/35; the subsequent two-byte read and single-byte fields lead to the independently verified numeric35 idle field at `67e390`. Legacy85-byte tables and reserved entries do not acquire inferred sound fields.

The NPC movement timer resolves offset33 at `6365ee`, obtains Manhattan attenuation through43103c and calls42f2e8 (`636623..636647`). Its4255e4 resolver uses `sfx/walk/sfxNNN.wav` (constant79ce9c). The mobile adapter queues a bounded cue on accepted coordinate changes for an existing live NPC; appearance snapshots, repeated coordinates, malformed batches and absent actors do not emit steps. This admits sound at the confirmed movement update rather than claiming exact desktop walking-frame scheduling.

The attack timer reads offset34 at636760. Zero uses client sound10 (`636767..63677d`); positive groups use42f1c0→42534c and `sfx/attack` (79ce75). Accepted animated attack outcomes and attack-motion notices play this cue without inferring damage or a hit. The mobile cue follows its existing attack-pose admission rather than claiming the desktop timer’s exact frame latency. Remote player weapon sounds separately retain5b4560 distance attenuation.

Death admission637e84 sets14 remaining ticks at637eb5. The50ms NPC update plays offset35 when8 remain (`636db7..636e6c`), through42f4a8→425d08 and `sfx/died` (79ceed). The shared adapter schedules that sound300ms after a confirmed death and dispatches it on the existing100ms session tick. It requires the same NPC presence and death timestamp, expires with the700ms fade, drains once, and clears on travel. It does not replay expired sounds after suspension or attach an old corpse’s sound to a new presence. The seven shipped walk groups, five attack groups and referenced death files remain original resources; Apple hosts bundle those banks explicitly. Slider scaling and generation cancellation use the existing one-shot player.

### Embedded extended wall headers

Current6eb6d8 identifies RGB(8,8,8) orRGB(8,8,16) at pixel(0,0), then reads operands from(1,0). `616181..61621f` overrides the width-only frame layout: red8 selects one frame (two door frames at width64), red16 selects two, red24 selects eight, and other red values select four. The adapter validates divisible geometry, keeps ordinary nonheader artwork untouched and caches each prepared wall once per artwork owner. Metadata header pixels are restored from pixel(2,0) when red+2×green>32, otherwise keyed transparent, following 6eb7ea..6eb878. Raw archive rasters are not mutated. The corrected BMP-mask-aware offline archive audit found37 marker-shaped wall resources,36 using the supported8/16 variants. Other marker variants retain the ordinary fallback.

Original wall3185 uses its entire128-pixel static artwork; wall4149 decodes two32-pixel frames. The source615fb0 clamps the supplied four-phase counter to the available frame count; eight-frame headers do not independently create an eight-phase timer. In4116d1..41173f the door flag selects frame1, a two-frame portal follows its confirmed state, and header variant16 selects frame1. The adapter retains the original closed/open door distinction and forced second-frame variant.

40c5ef..40c85c and4117c6..411a4f divide the green header operand by8. Style0 is normally opaque; styles1..5 use normal interpolation and6+ use lighten interpolation. Style modulo6 selects constant,80..100 flicker, intermittent50..100 flicker, or one of two pulses. Blue supplies strength. Special tile54..56 overrides strength80 and57 uses100. The shared wall adapter applies those branches with deterministic time-based variation instead of the original per-redraw RNG. It does not apply the effect-layer zero-strength fallback to walls. Both scaled and unscaled drawing use the same blend. Current524dab..524e66 retains the complete portal-state char in468102, so positive states beyond1 are accepted as open rather than rejecting the packet; two-frame art clamps them to its open frame.

### Player life notices and chant timing

Current raw18/56 (normalized21/150) reads kind char and player short. Kind1 sets death presentation through5b1f74 and plays client62 (512538..5125a4); the optional cause suffix is reason char, source short, value int. Kind2 plays client112. Raw26/56 (normalized31/150) reads player short and absolute HP int, calls5b1fa0 and plays effect7 (512710..512844). The shared adapter validates complete supported variants before mutation, keeps these banks explicit, clears transient actions on death, suppresses duplicate death audio, and accepts positive recovery without inventing a respawn coordinate or ghost skin. Transition cleanup discards pending cues.

Raw1/80 chants use the ESF preparation short at+34:525937..525aa6 multiplies it by4 and passes it to speech helper5b0f04. The actor100ms update5a7dd8..5a7e52 decrements this countdown until negative. The mobile speech record uses(4×preparation+1)×100ms when catalog metadata is available; ordinary speech retains its normal lifetime. This holds complete ticks rather than reproducing the desktop global timer phase. Casting remains the separately verified500ms pose, not an action inferred from a chant.

### Presentation scope audit

The broad P3 projectile entry included a false assumption about ordinary bows and thrown weapons. In the current attack update5a9326..5a9431, subtype3 alone creates a separate ray through46c958; subtype13 separately activates instrument presentation. Subtypes1/2 use the existing shooting body and weapon-sheet composition and do not create an independent travelling projectile in this branch. The adapter preserves that distinction: shooting layers for ordinary ranged weapons, confirmed bounded ray geometry for subtype3, and no invented target or damage trajectory. The ordinary attack request contains facing, not an impact target. The retained MonoGame renderer likewise separates weapon layers from effects.

Ordinary zero-result feedback is the verified MISS branch; critical zero remains numeric. Accepted player/NPC effects already select their original impact sheets and banks, while NPC attack/death metadata and explicit player life notices supply their separate sounds. There is no inferred BLOCK result or pain sound added to an ordinary zero/damage result. Death/health presentation changes only from accepted outcomes or explicit life/vital notices; it never predicts a death animation from attacking.

Pet **display** uses the same unfiltered NPC appearance, movement, depth, animation and removal path as other NPCs. The retained protocol's type3 “pet” comment does not establish a separate current packet or ownership system, and the inspected current89-byte ENF corpus contains no type3 definition. No special type filter prevents such a supplied NPC from rendering, and no pet acquisition or owner-following mechanic has been fabricated. Mount metadata is a distinct feature and is not treated as a pet packet.

Special doors use embedded wall geometry/blending, confirmed portal state and the forced-open header variant described above. Type6's bit3 controlled-gate hint and type8's closed-gate feedback remain intact; neither hint locally opens a gate. The source/corpus audit resolves the speculative duplicate-projectile, hidden-Demonbox-particle and special-pet-renderer assumptions rather than creating extra visuals or unsupported network actions. Deterministic random variation, timer phase and retained-body player fading remain documented mobile presentation adaptations, not claims of pixel-for-pixel Windows output.


### Locker refusal handling and transfer UI — October21

The actual0.4.58 reader at553585..5538ee handles raw26/64 (domain31/241), one encoded reason char:0 selects original dialog296, No Free Slots;1 selects298, Full Capacity. The paired interface label896 explains that locker upgrades expand slots/capacity. Previously these replies fell through and the sent transfer expired, incorrectly locking inventory with a reconnect message. Accepted refusals now finish the pending transfer immediately without changing either inventory or locker contents; unknown/truncated variants do not establish a refusal. The reported Broken Quiver outcome alone does not establish which refusal or reply variant occurred.

The retained MonoGame InventoryController.DoItemDrop sends a single item directly and opens one ItemTransferDialog for larger quantities; LockerDialog.TakeItem dispatches its classic whole-stack withdrawal without an extra confirmation. The iPhone adapts the single-item/one-quantity-action pattern, retaining the current exact-descriptor and quantity-moved protocol instead of copying classic ID-only packets. InventoryGridView owns both existing rearrangement gestures and locker transfer dragging. Item stats are immutable catalog data, formatted once, with base bonuses separate from unverified per-instance modifier semantics.

The current item loader65e866..65e902 reads eight shorts at numeric offsets18/20/22/24/26/28/30/32, followed by return/attribute/resistance chars. Cached base presentation covers HP/TP/stamina, damage range, accuracy, evade, armor and attributes35..40. Original Dagger960 has damage5–10/accuracy12; Broken Quiver1189 has damage0–1. Classic MonoGame EIF offsets differ and cannot be transplanted. No character-derived stats, instance bonuses or transaction outcome is invented from these labels.

## Duplicate-account sign-in

Current Account/Reply raw2/2 reads a result short at `598b24..598b98`. Result5 (`5991b1..599292`) displays EDS23, whose original text states that the account is already logged on and asks the player to retry later. This branch displays feedback; it sends no takeover request. The credential builder sends the encoded account and password separated/terminated by FF, without a force-login flag. Ethan Moffat’s login controller likewise treats `LoginReply.LoggedIn` as an error, not a session-replacement action.

The adapter now recognizes this refusal as `login-account-in-use` and tells the player to sign out elsewhere. It never exposes a roster, retries credentials or claims that the older session was disconnected. Forcing another device or the official client off the account requires a server-supported session-replacement operation; the inspected client provides none. This is offline source/asset evidence, not a new live duplicate-login test.

## Optional items, cosmetics and administrative input (October21)

Offline inspection uses current `Endless.exe` SHA256 `1713a9c142735377a0f27c26249d2446c4b583f18b990c29647a690354aa22e6`. No account connection or privileged action was performed.

Types36/37/38 activate the descriptor-use builder504800 at663f34..664039. Their inventory result uses the existing common type/descriptor/count/weight acknowledgement; it contains no invented heal, hairstyle or explosion suffix. Scene effects remain authoritative independent messages. Type41 Stimpack follows6638a0..6639c9 only while the own downed flag456d8c is set; ordinary items are refused then, and Stimpack is unnecessary otherwise. Raw18/56 kind1 sets the own interface flag at5125c9..5125e2, while raw26/56 supplies recovery HP. The adapter retains downed state through appearance refresh, gates actions, and never treats consumption alone as recovery. Type47 routes through6d3874 before504800: known quest, not already active, minimum/maximum level, and completed prerequisite. These checks share current quest metadata/history/journal; confirmed consumption invalidates and refreshes the journal.

Lucky Charm46 instead calls4fdee8: **raw1/53**, char1. It opens the current item selector without consuming a descriptor. **Raw2/53** (`52167b..521ad9`, domain2/230) is exactly11 payload bytes: seven chars, selected item short, charge short. Selector734a4a/734aaf/734b00 labels uses-left and weekly reset hours/minutes; charge is displayed against1000. Selecting an item calls4fdf68, **raw18/53**, item-ID short.735810 updates the selection, with explicit review above500 charge. The picker follows735649: the EIF short at numeric offset15 must be positive (loaded into item offset0x20 at65e853). Currency and Lucky Charm itself therefore cannot become targets; name/art presence is not eligibility. The adapter shows the server result, never predicts consumption or rewards, and never replays a timed-out selection. A late reply cannot reopen a dismissed window. Status operands without a verified meaning are preserved without invented labels.

Equipment snapshots retain fifteen ordinary and eight cosmetic descriptors. Current5199be..519c21 and6669bd..6671c7 map item types22–27 to cosmetic slots0–5: armor, hat, wings, shoulder companion, ground companion, mount. Mode5 places ordinary armor12/hat13/boots14 into cosmetic slots0/1/7 respectively. Slot6 has no supported current catalog operation and is not offered. Equipment commands preserve descriptor, mode and sublocation; mode5 is separate from the mode of the snapshot used to establish the baseline. All paths use the existing one-at-a-time inventory reconciliation and independent own appearance/profile refresh. Other players' paperdolls expose inspection only.

### Cosmetic offhand acceptance audit — October28

User authorized static analysis only; official0.4.58 `Endless.exe` SHA256 remains `1713a9c142735377a0f27c26249d2446c4b583f18b990c29647a690354aa22e6`. No execution, account login, session interruption or equipment mutation. Independently rechecked with bounded x86 disassembly.

The cosmetic paperdoll input path at `671923..671ab5` reads the item's type via `6602a8`. `671961..67198e` admits ordinary types12–14 only, mapping armor→slot0, hat→slot1, boots→slot7. Other types branch to `6719f9..671a12`, where only22–28 can enable dispatch. Type11 (ordinary shield/offhand, including quivers/arrows) satisfies neither branch; the success flag remains unset, and `671a69..671ac2` skips the equip packet call at671ab5. No item-ID/subtype exception for quivers/shields exists in this acceptance branch. Type28 acceptance is not evidence of an available torch item or a general offhand override.

Cross-check: the authoritative equip-response dispatch `5199be..519c21` special-cases cosmetic mode5 only for ordinary armor12/hat13/boots14, while type11 remains an ordinary equipment slot. The inventory activation path at665991 sends type11 to ordinary slot1; dedicated wings type24 maps to cosmetic slot2 at666cf9. Thus the inspected official client's normal UI does NOT support retaining one ordinary shield/quiver for stats and displaying another as a cosmetic. Dedicated cosmetic wings are a separate supported item category. This establishes official-client behavior, not a claim about hypothetical manually fabricated server requests; no such requests were sent. Native ordinary armor/hat/boots-only style acceptance matches this gate; no missing cosmetic-offhand parity implementation is indicated.

The appearance's first five item IDs are the server's displayed boots/armor/hat/weapon/offhand; boots, armor, hat and wings overlays replace those displayed values. The following fields carry shoulder companion, ground companion and mount; the final retained field is not assigned an invented rendering purpose. Current5aacac..5aacd8/5ab7b7..5ab9ac select gfx029 companion groups of40. Mounted presentation reads the explicit char at zero-based33 (`509401..50943a` ->5b1baf), not an inferred mount from inventory. Mount sprites use gfx028 (`6c014e..6c0220`), front/rear eight-frame sheets, current EMM X/Y/rider offsets (`72f9ac..72fa4b`), and riding body8 (`6ecfd8`,22×58 crops). Cosmetic appearance and mounted state participate in the bounded sprite cache key. Both archives and mount metadata are bundled for iPhone; rendering remains shared with the spectator.

Administrative rank is the low three bits of the validated94-byte welcome stats, independently of Guide permission. Current48c7e8..48caba accepts `@` broadcasts only for rank>=2 and calls4fc2c4: **raw46/26**, plain text. Named incoming raw46 (`52bf09..52c1e7`) uses sender/message FF fields and remains visible as an announcement. `$` administrative commands are gated at47dafc..47db29 and flow through the ordinary local text sender4fc48c; the adapter preserves that text path rather than inventing classic Kick/Ban/Jail opcodes. Local-only desktop debug/map commands are not reimplemented. A private native Admin composer is available only with the confirmed rank, with broadcast/command modes and independent drafts. Queue and dispatch both recheck permission, mute and scene. Server messages report outcomes; a completed socket write is only “sent to server.” Existing board moderation retains its separate validated permission and result handling. Receiving messages never grants composition authority.


### Desktop resource hover and sparse availability — October22

Official0458 `6fd976..6fda6a` finds the hovered resource by map coordinates and formats its remaining byte at MapGather+1A divided by the capacity short at+18. This path reads cached state; it does not issue a hover query or require adjacent player coordinates. Constructor `6fd644..6fd677` initializes remaining to zero. Map loader `461966..461a2e` reads the capacity from the last byte of the17-byte resource record. Snapshot raw12/60 (domain13/237), `509ec9..50a155`, supplies map ID and resource/amount records, buffering for the destination map when necessary. Raw19/60 and13/60 (domain22/237 and14/237) replace single/batched amounts (`521af4..52247f`).

Correction after the timestamped zero-yield run: the constructor's default zero is presentation state, not proof of server depletion. In the actual attack path, `4e441b..4e441f` branches on zero to `4e45d6`, bypassing only the timed gathering setup. `4e45fb` updates the attack pose and `4e4619` still sends the ordinary attack. Therefore hover zero cannot be used as a mandatory positive-count gate. The earlier implementation inferred zeros for omitted snapshot IDs and stalled mining; that inference and gate are removed. Missing explicit amounts remain unknown; only explicit reported zero excludes a node. Ordinary attempts use the same1500ms cadence, without availability-dependent timing. The prior October20 successful ordinary mining evidence remains applicable. Capacity parsing and optional receipt timestamps are retained. Full hover loop6fd8fc..6fde35 contains display/presentation and gathering timer handling, with no per-hover resource query found. No server update frequency or independent node depletion conclusion is established from the empty snapshot alone.


Live correction check October22: the fresh368entry snapshot had no records at03:02:22.855PDT. The ordinary mining path then received raw19/60 for resource5,amount1 at03:02:38.445562PDT, followed by raw36/60 harvest reward at03:02:38.448101PDT; inventory323→324. The explicit count update preceded the reward packet by about2.5ms in the client receive callbacks. Therefore omitted entry data cannot establish depletion, and this sample shows a count update accompanying a successful harvest rather than a proved periodic refresh. It does not yet establish the respawn cadence or every trigger.


The corrected five-minute observation also captured two confirmed depletion→positive-count cycles: resource5 reward03:04:17.266285PDT→batch refill03:06:37.776161PDT (140.510s), resource4 reward03:05:49.535372PDT→batch refill03:08:08.142089PDT (138.606s). The first batch included resources0,1,2,3,5while the player was61,35, far from resource5at40,65. Positive availability is therefore pushed without hovering/standing next to that node. Five harvest-associated update/reward pairs were0–4ms apart by monotonic receipt timestamps. These are two observed respawn delays, not a universal fixed timer or periodic-message frequency. Explicit server zeros remain planner exclusions; unlike missing/default counts, those have actual resource-message evidence. Header-only `resource-packet` logs now include all raw family60messages, even when a payload has no accepted parsed receipt.


Further initial-count trace October22: the fresh03:18:11.959505PDT raw12/60 packet was exactly4 decoded bytes (opcodes plus map368), with no node records. Instrumentation at both the accepted welcome and start of the world loop recorded zero pending resource packets; early-reader loss was not reproduced and the speculative entry buffer was removed. Raw13/60 at03:18:42.484238PDT was also an empty batch. At03:21:43.951835PDT a later batch supplied counts for all six nodes remotely. These observations rule out an early resource packet being discarded in this run; they do not establish why the server's entry snapshot omitted counts.

The desktop constructor6fd690 also explicitly zeros remaining; map insertion6fde48 preserves that zero while setting capacity, and6fe62c only copies amounts from previously received destination-map records. The hover is not an independent availability source. User clarification: only an empty node's0/1 hover was checked, not an untouched available node immediately after login. Therefore desktop initial positive availability remains unverified; do not treat that observation as proof that the adapter is omitting a positive initial snapshot. World-entry builder505680..50575d sends raw11/7 with the session getter4f8928 (field+98), encoded in3 bytes, then characterID in4 bytes. ConfirmWorld505788..505919's final option comes from477698 (+B0), whose option key is HEARWHISPER, not a resource subscription. No speculative resource request was sent.


User desktop check October22: immediately after login, most Grimite nodes showed0/1 or0/2, yet mining those zero-display nodes yielded ore. This reproduces stale/default initial availability in the official client itself; the hover display is not a reliable initial depletion test. It does not prove that every explicit pushed zero is wrong. Preserve missing counts as unknown and the ordinary mining fallback; do not infer depletion from the initial display or its art.


### Automatic server verification — October22

Current wire31/81 (normalized36/99),55140b..551726, supplies two short operands and an outer encoded field. The outer decode (551566,4f5ba8) yields a four-byte numeric operand plus a ten-byte inner text field;55166f applies the second decode. Initial messages are therefore at least34bytes including opcodes. The earlier16-byte minimum recognized the opcode but was not the complete format. Current wire19/81 (normalized22/99),551784..5518f0, supplies a replacement short and ten-byte field with its own transform. Supported text is normalized to five uppercase ASCII letters, matching607154 and the original comparison/submission path. No challenge text or response content is logged.

The shared engine submits one response per distinct challenge through the sole session writer. Current507a80..507b5a builds wire3/81: the two-byte low digits of challenge context plus the initialized player ID, followed by the five entered bytes. Duplicate pending notices neither resend nor reset the confirmation deadline. Replacements supersede the old response; old answers are cleared from memory. This path is shared by iPhone, playtest, autominer and autofarmer.

Gameplay remains gated until current wire32/81 (normalized37/99). Official55174d..551783 ignores the close payload entirely; the live server sends a three-byte body, while the original synthetic fixture used two. The handler now accepts the opcode irrespective of unused payload bytes, with regression coverage for both forms and additional opaque payload. A missing confirmation or unsupported challenge ends with a non-retryable `WorldVerificationException`, preserving uncertainty instead of reconnecting indefinitely. The previous CAPTCHA-triggered reconnect policy is superseded by the user's automatic-answer instruction.

Live October22: the first automatic response received raw32/81 after86milliseconds. Its extra byte exposed an overly strict acknowledgement check; that initial attempt stayed locked until timeout and the next login reported death/respawn. The parser was corrected to match the official close handler. A build alone does not establish live mining safety; use independently confirmed session outcomes.


### Atlantis ground item UID0 (October23)

A live BigOcean392 ground appearance13/100 included RareShell865 with UID0 in a multi-record batch. Rejecting zero poisoned GroundItemIssue and disabled otherwise valid later pickups. Official0458 appearance50a271..50a447 passes the decoded UID unchanged to63dc10; constructor63dc40..63dcc1 accepts/stores zero. Zero is a valid UID in appearance/drop, pickup request42/100 and confirmation42/100; it is not a missing identity. Invalid wire bytes, descriptors, quantities and coordinates still reject atomically. Encoded-session UID0 collection regression passes.

October23 live correction: the old learning adapter sent single-stat allocation and spent one Charisma point when asked to learn Dash6. Do not reuse that payload. Corrected shared learning uses the trainer context and distinct take opcode above; lifecycle fixtures now assert both.

### Dash movement — October23

Effect15 is intercepted by `6bdd15..6bdef3` before generic category9 casting. Current range comes from ESF24/2 (`+36`), cooldown from27/2 in tenths of seconds. `467480` checks successive forward tiles. `6bdeb2` calls `4fba74`, sending raw20/31 (domain24/206): direction char, origin X char, origin Y char, skill short, clear distance char. Dash6 has range2, TP5, cooldown2000ms; Double Dash7 has range3, TP10/SP10. Generic self-use consumed TP without movement in the live check and must not be used for effect15.

October25 presentation trace: before packet send, `6bde78..6bde91` calls `5b3efc` with player identity, clear distance and facing. This sets actor fields+ac/+b0/+b4 and initializes+b8. Actor update `5a8bb4..5a8e66` consumes this state, creates transient map objects along the route (`46ca58`, direction and endpoint/middle variation), updates destination and clears the short retained state. This establishes a dedicated visual sequence, not a generic self-cast. It does not yet establish smooth continuous body travel, exact trail artwork or exact wall-clock appearance. Apple now records a visual-only Dash segment at validated dispatch, preserves its clock on matching confirmation, and presents a200ms glide with original moving-character sprites, separate from generic casting and ordinary correction snapping. Continuous body travel and200ms duration are mobile adaptations. October26 trace identifies the trail art:46ca58 stores type0/direction/part in the transient object;4105d4 calls4b4dc0, which returns32×74 rectangles at(1+33×part,155+75×direction) in original gfx003/13.4105d4 supplies strength60 to4b592c, using the verified256-denominator interpolation; the atlas cyan key stays transparent.5a8cc0..5a8cf0 uses start/middle/end parts2/1/0 for directions0/1 and0/1/2 for directions2/3, across origin through endpoint. The shared floor-center projection uses offset(−16,−64) to center each32-pixel crop on its tile anchor. The shared renderer uses these exact source crops and ordered route segments, revealing them only after the interpolating body reaches each tile, with the bounded confirmed mobile lifetime and no picking side effects. Crop centering and body-relative reveal are mobile presentation adaptations.

Shared casting rechecks ownership/resources/posture, facing/origin and the same clear distance at dispatch. Native/host callbacks exclude portals and blocked edges; occupancy is checked in shared state. No authoritative position or vital prediction; only the rendered local actor anticipates the validated endpoint. Own raw2/31 movement confirms position and releases action isolation. Dispatch reserves the metadata cooldown locally without rewriting the authoritative roster. A missing position after7s retains the movement lock and requires reconciliation/reconnect, never retries. Dash avoids the currently nonresponsive roster refresh request; normal spells retain their existing behavior. Live Dash6 moved14(8,36)→(8,34) with raw2/31 confirmation.


### Resource hover item identity — October25

The17-byte map resource record’s zero-based bytes11/12 are an encoded item short:461913 reads positions12/13,4619d9 passes that value to6fde48, and6fdebc stores it at MapGather+12. Hover6fdb6f reads+12 (subtracting1 for the item table lookup at660058) before composing the item/name display. `MapResource.ItemId` now retains that original value. Remaining/capacity semantics and sparse/default-zero limits above are unchanged. Native taps and map details resolve names through the current item catalog; no resource-name list or new network query is introduced.


## Item lookup and coordinate snapshots (0458)

Official builder5075f8..5076ac sends current action17/family22 with a type1 char
and item ID short. Incoming action3/family22 type1 is decoded at55b61d..55d64a:
three char-counted NPC short/rate short sections; char-counted recipes containing
length-prefixed names, two3-byte prices and counted short-ID/3-byte-quantity inputs;
counted ingredient-for shorts; counted seller/quest labels; three gathering totals.
Rates are hundredths of a percent (formatter5a5da4). The shared `WorldItemDetails`
parser validates the complete reply atomically; unknown suffixes do not become facts.
The reply has no item/request identity. `RechargedWorldState.ItemLookup` permits
one pending request and gates future lookups after an uncertain sent request, so a
late reply cannot populate a different item's result. Game actions continue normally.

The playtest's authenticated local Unix mailbox submits the same read-only request
through this owner, not another socket reader/writer. See the
[tool contract](../../../playthrough/automation/lookup/README.md) for the desktop
binary fingerprint, public documentation links, private discovery, compatibility
and actual live receipt. Native `#range` and playtest range observations deliberately
format current known world coordinates locally; no invented server request or
claim of unseen map entities is involved.

### Held arrow state — October27 audit

Retained official0.4.58 `47c8d7..47c958` reads DIKDown d0, Left cb,
Up c8 and Right cd with `64d440`, tests the held high bit and stores directional
booleans at+45..+48. `5a8b14..5a8b9c` advances local walking phases, independently
of a response-driven presentation clock. This supports treating touch-down/up as
held-key state with one engine update/dispatch gate. It does not establish the
native250ms constant, two-unconfirmed-step bound or180ms touch turn grace as
exact official behavior. Those remain explicit mobile policies. The new constant
local travel speed and removal of a duplicate UI repeat gate correct mobile
slowdown without altering current packet schemas or remote actor smoothing.
Dash retains the verified dedicated serializer and confirmed-origin checks; a
bounded moving-input handoff is a mobile input feature, not a new server packet.


### Sustained walking receipt pace — October28

A bounded current-server Atlantis out/back check recorded consecutive ordinary
walking confirmations359.6ms apart on average (355,348,378,348,429,294,365ms).
The initial requests were approximately303ms apart; send-to-confirm delay grew
76→129→172→247→299→418ms before the outstanding window limited sending.
An idle step initially confirmed in76ms. This distinguishes a growing service
backlog from a fixed single-step network delay. Native250ms dispatch/presentation
was faster still and could exhaust its two-step window after the first smooth tiles.

`WorldMovementTiming.WalkMilliseconds` now supplies a360ms nominal local pace to
both dispatch and presentation. The two-step reconciliation bound, collision and
special-tile fences remain unchanged. This is measured current-server pacing,
not a claim that an exact360ms constant was recovered from the official binary.
Ethan's last-frame replay remains a reference for handoff structure; its classic
source alone does not establish the current server's timing.

Dash waits for the confirmed walking endpoint and completion of that tile's local
presentation. An acknowledgement received before presentation completes cannot
launch a catch-up Dash from a fractional tile. The sole writer uses its existing
one-shot deadline selection to wake at the walking boundary. A Dash requested
after a fast acknowledgement follows the same rule. Matching Dash confirmation
retains its original200ms presentation clock; walking can resume at that endpoint.


## In-world information dialogs

Current raw30/family3 normalizes to35/3. The world dispatcher now uses the same
bounded two-string parser as login, retaining a scene-scoped information event.
The body reuses confirmed character-name/gender/class syntax expansion; absent
context remains unknown rather than inventing values.
Repeated packets are separate events; ordinary HUD refresh does not reopen a
message the player closed. Malformed information preserves the previous accepted
message and records a contained issue, without completing a quest, dialogue or
inventory transaction. Apple hosts show a scrollable, read-only wood dialog;
closing it does not enqueue a network reply. Transition/scene replacement discards
old presentation. Playtest observations expose the current scene's information.

The old parser's `Duration` name was unsupported. Further tracing4e5e6b..4e5f66
shows the positive optional value increased by100 and used to select an auxiliary
presentation through6ebe30/6eb10c/6eb290/6eb33c. It is not an expiry interval or a
server acknowledgement token. The text path retains that value as `PresentationId`
without inventing a callback or additional interaction. The optional desktop
illustration itself is not yet reproduced by the Apple text dialog.

Offline suites: `server-information` and `login`; native regression:
`testServerInformationScrollAndDismiss`. These establish decoding and local
presentation, not completion of a live quest.

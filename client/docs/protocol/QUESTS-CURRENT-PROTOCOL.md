# Current-server quests and rewards

Implementation evidence: official Windows client 0.4.57, cross-checked against Ethan Moffat's readable `QuestActions`, `QuestDialogHandler`, `QuestListHandler`, `QuestItemChangeHandler`, and `RecoverReplyHandler`. The older handlers explain the interaction model; their packet layouts are not interchangeable with the current client.

## Implemented messages

| Action/family | Meaning and evidence |
| --- | --- |
| outgoing 35/57 | NPC instance short + quest short (zero for initial talk). Official NPC click at `0x4af220` calls `0x50038c`. No mobile approach/path request is issued. |
| incoming 50/57 | FF-delimited eleven-byte header: title-count char and five shorts. Counted title records precede text/link records. Text kind 1; choice kind 2 includes a short choice ID. `0x58cf1c–0x58d8bd`. |
| outgoing 3/57 | Echo server tokens in the order used by `0x6d91d5`/`0x6d94f1`; reply kind 1 + zero for OK, kind 2 + offered choice ID for a link. Writers `0x500480`/`0x500790`. |
| outgoing 38/57 | Active journal page char 1, `0x4fedc8`. |
| incoming 38/57 page 1 | Handler removes eleven header bytes, then parses pairs of FF records. First: quest short, state short, requirement flag, optional required-entity short/quantity short, then text. Second: progress type short, current short, target short. `0x58e0fe–0x58e6e8`, `0x6d3868–0x6d442b`. |
| incoming 14/100 | Item descriptor (10), amount delta (3), weight (2), capacity (2). Calls inventory Add, including gold item ID 1. `0x51cb06–0x51d0a5`. This is separate from pickup, harvesting, and absolute stack updates. |
| incoming 21/231 | Reason char, absolute EXP (5), notification award (4), two notification chars; optional context short/three-byte number/short. `0x510f4a–0x51214b`. `0x5a2e68` decodes five-byte base-253 values; `0x5b6be0` **assigns** total EXP. Reasons 2/3 format quest-related notifications. The last two core fields are not level values. |

Journal snapshots replace current entries; malformed snapshots retain the last valid journal with unavailable feedback. Replies, quest notifications and reward updates trigger a bounded journal refresh. The journal can also be re-requested by closing/reopening Quests. Completed history page 2 now has a separate snapshot and native tab, as described below; full notification presentation remains missing.

Inventory awards are deltas processed once by the session reader; ordinary 30/100 stack updates are absolute and must not add those awards again. There is no invented cross-packet deduplication key: two genuinely separate equal item awards must both count. EXP is always assigned from the five-byte total, never accumulated from notification text. No reward is applied from a user pressing OK or choosing an answer. Stats display the confirmed total; a TNL fill/level is not inferred without the current EXP thresholds.

## Lifecycle and presentation

### Quest cancellation and reward previews

The official [0.4.10 developer post](https://www.endless-online.com/devpost/0410.html) describes reward tooltips and cancellation buttons. MonoGame's `QuestActions` predates these current flows. The iPhone journal now includes always-visible rewards and a compact right-aligned X with named Yes/No confirmation, using the original amber button surface and shared typography. Confirmation scrolls into view without moving the world camera; No sends nothing.

Current-client journal cancellation goes from the right-edge row control (`0x6d5246`) through confirmation types 33/34 (`0x6d537c`, `0x4a47b9`) to writer `0x50455c` at `0x4a4bcb`. It sends **action 45/family 57, quest ID short only**. The former identification of `0x4fef74` (16/57, operation 1) was incorrect: it belongs to quest activation, not journal cancellation. The nearby operation-0 path explicitly displays “Accept quest” and activates daily/weekly quests; it is not cancellation either. The Apple adapter also checks that the confirmed quest state is still current, rejects duplicate requests, revalidates before sending, and refreshes the authoritative journal. Incoming 16/57 prompts refresh; disappearance from a valid journal confirms removal. A retained entry/refusal/timeout never becomes a local deletion. Reconnect reads fresh state; no mutation is retried automatically. Generic warnings retain their original text and do not themselves prove cancellation.

EQF fixed metadata is 26 bytes after the title: the explicit ID is at offset 0; EXP at 18 (four bytes), additional EXP at 22 (four bytes). Official loader `0x7043aa/0x7043c1` stores these at object fields `+0x38/+0x3c`. Tooltip `0x6d6725–0x6d684c` renders the latter as extra EXP, **not currency**. The two following char-counted lists contain item shorts and quantity ints. Tooltip `0x6d7004` calls the first **possible**, and `0x6d730e` calls the second **chance**. Both lists are previews, not guaranteed awards or selectable choices. As in `0x7059a0`, repeated item IDs are aggregated within their own list. Currency is an item (ID 1) whose name comes from the item catalog. A zero quantity is shown without an invented count; unknown quests explicitly say reward details are unavailable. Other special rewards outside these decoded fields remain outside the preview.

Validation: encrypted synthetic sessions cover the exact outgoing request, duplicate suppression, stale confirmation, success, refusal and silence/timeout, with no predicted rewards or quest removal. All 228 bundled records load; Fix Billy's 25,000 EXP matches the official developer example, Toolshop Approved preserves 5,440 plus 2,760 EXP, Shady's possible list includes currency, and chance-only costumes remain separate. Simulator interaction checks use synthetic quests; no real user quest was abandoned. The user confirmed official-server cancellation works on October 13 after the corrected Cancel command.

### Existing dialogue behavior

NPC picking uses visible rendered sprite pixels with a separate NPC identity namespace. Talking stops held controls and routing, without moving toward the NPC. Only current ENF type 15 sends quest dialogue requests (official click handler `0x4af1e5`). The type is the byte at record offset 11 (`0x67b995`); creatures (types 1/2), reserved and unknown definitions do not request conversations. Other service NPCs use separate service interfaces rather than this quest-dialogue flow. Dialogue is a wood-framed modal with a dark title/content well, scrolling speech and underlined server-provided choices. Replies cannot be submitted twice while pending. Cancelling invalidates queued commands; map changes discard dialogue context. Responses from a different NPC definition or after dismissal are ignored. The wire has no known client request ID for distinguishing a delayed reply from a newly reopened conversation with the same NPC; do not promise stronger correlation than the protocol provides.

The server determines whether a distant conversation is allowed. Current UI does not impose adjacency. Shop/training/bank interfaces use separate message families and are not implemented by sending a quest reply.

## Verification and limits

Offline tests cover a distant-NPC encoded session with no walk packets, cancel-before-send, duplicate talk/reply suppression, offered choices, dismissal, automatic journal refresh, journal replacement/progress, item and gold award application, absolute follow-up balances, missing snapshots, malformed records, and EXP above Int32 with repeated absolute updates. Synthetic previews are `--hud-preview --quest-dialogue-preview` and `--hud-preview --quest-journal-preview`.

The initial live quest probe stopped at an interleaved 17/70 update during character selection. Login now waits for the actual 2/30 selection result, and a read-only live probe subsequently confirmed world entry, the player, NPCs, inventory and equipment. Actual official-server quest acceptance/completion and reward combinations remain **not live-verified**. That initial probe did not establish header semantics, richer dialogue syntax, multiple-quest navigation or journal variants; subsequent evidence is documented below. Do not equate source-based parsers or synthetic fixtures with completed live quest compatibility.


## Quest names and NPC warnings

The current EQF `dat_quest*.epf` catalog supplies quest names by explicit ID, not record order (`0x70639c`). Its version marker is bytes 5/56, unlike ENF's 5/58. Loader `0x7041b7..0x704a95` reads a length-prefixed title, 26 fixed metadata bytes (starting with the quest short ID), two char-counted lists of short/int pairs, then a short-counted state list: state short, char-counted char/short links. The Apple reader walks these boundaries with bounds checks, loading names and the reward previews described above. Real asset verification covers all 228 bundled records, including sparse IDs. Unknown IDs get a distinct fallback heading, never another quest's name.

Incoming 36/3 is a plain server warning (`0x5086a5..0x5086ee`), displayed as transient HUD feedback. A live quest-NPC request on map 18 returned a maximum-level refusal for Rare Rock, rather than a dialogue. This verifies a real server refusal, not successful conversation or completion. Pending request timeouts must not overwrite an intervening server explanation. No dialogue modal appears until 50/57 content arrives.

## Overhead quest markers

The native renderer and tools spectator show a gold exclamation above living NPCs with a confirmed eligible, unstarted quest. Unknown repository/level produces no marker. No dialogue probes are sent to discover availability.

Current `637894..6379d7` resolves each ENF type/reference, calls `6d346c..6d3871`, and stores marker kind/alpha/visibility. Its available-quest branch excludes active/completed IDs, checks prerequisites and maximum level, and matches EQF start/end NPC references. The original dims below-minimum-level offers; the mobile adapter suppresses these, so an available marker means the known level requirement is met. EQF’s24-byte metadata after the explicit ID supplies kind at0, prerequisite short3, NPC references shorts5/7 and minimum/maximum level shorts11/13. These references are not necessarily quest IDs. Active-objective marker styles are separate from this new-offer indicator.

The mobile glyph is original gold artwork from `gfx003.egf`, bitmap2, rectangle159,24,9,12, without cyan guides. This is an original-art mobile adaptation; the exact desktop marker rendering uses its own glyph selection at `6f034c..6f0530`. It anchors above the actual NPC sprite, follows elevation, participates in ordinary scene occlusion, and is suppressed during cutscenes/death. Marker sets are immutable and cached by confirmed repository identity, level and explicit unavailable-offer snapshot; movement does not rescan the catalog. NPC type15 alone and packed sleeping mode4 never imply availability.

## Conversation failure diagnostics

The session sends an opening request once and services incoming frames immediately; the five-second budget is a missing-response deadline, not an intentional response delay. Loading feedback has a 250ms grace period. Walking and turning do not cancel an unopened conversation. Its NPC context remains valid while moving, and a matching reply can still open the modal. Explicit dismissal and scene changes retain generation/context invalidation for stale replies. Valid dialogue already displayed and a sent quest choice remain distinct from an initial read request. Generic warnings suppress loading feedback without proving a correlated outcome. The HUD does not stop held input merely because an opening request remains pending.

Ordinary quest-NPC taps open quest zero, allowing the server to select the opening dialogue and offered titles. Current0.4.58 click branch `4aeb19..4aeb6b` checks type 15 and passes zero to `4ffd5c`; the older0.4.57 addresses above describe the same request boundary. Journal text mentioning an NPC does not authorize preselecting a quest for a type 15 NPC. The separate active-objective route for merchants remains unchanged. The native router previously preselected journal matches for both kinds; its corrected ordinary route is offline-tested. This does not diagnose all server-silent conversations or prove their availability.

A valid level refusal does not explain timeouts from other talkable NPCs. `DialogueReplyIssue` records only `npc-mismatch` or `unsupported-format`, never packet contents or server tokens. A malformed reply while awaiting a conversation reports a display failure without disconnecting the world session. Mismatched replies remain rejected to preserve identity correlation; if no matching reply follows, feedback distinguishes received-but-unmatched dialogue from no reply. A later matching reply clears the issue. Unsolicited replies after dismissal are ignored before parsing.

The read-only probe accepts `--npc-dialogue-test --npc-name NAME`, selecting one visible matching quest NPC without movement, quest choices or acceptance. Reports include the sanitized failure category and available quest-NPC catalog names. Offline scenarios cover normal replies, server warnings, silence, malformed replies and mismatched identities. After two rejected login attempts, world entry succeeded. A live request to Ayla in Aeven (map 15) was queued and timed out without a 50/57 dialogue or 36/3 refusal packet. No unsupported-format or identity-mismatch diagnostic was set. This reproduces silence, but does not establish its cause.

MonoGame references for service separation: `EndlessClient/Controllers/NPCInteractionController.cs` dispatches on ENF type; `EOLib/Domain/Interact/MapNPCActions.cs` sends distinct shop, quest, bank, skill and other requests. Its classic quest request uses the ENF vendor ID; the current official click handler explicitly passes zero initially, so do not substitute the classic payload unverified.

Live inspection inside Creepy Witch House confirmed Witch type 6 and Book Of Change type 5. Official click handler `0x4af081..0x4af0a6` dispatches both to shop-open writer `0x5036ec`; neither is a type-15 quest conversation. Their actual shop interface remains unfinished, independently of the Ayla timeout.

## Offered-quest selection

The official title click at `0x6d92bf` calls `0x50038c` with the NPC instance and the selected server-offered quest ID. Request `35/57` therefore supports both initial quest ID 0 and subsequent offered IDs. The client now renders the offered titles and waits for the next authoritative dialogue; switching does not accept a quest or invent rewards. An encrypted synthetic session verifies the request and subsequent reply/journal refresh. Live multi-quest navigation remains unverified. Merchant types 5/6 instead use the [shop flow](SHOPS-CURRENT-PROTOCOL.md); Mandy Magic's listing passed live. This does not establish a fix for Ayla's silent quest response.

## October 12 bounded follow-up

Billy Broke was requested in Aeven from distance 11 and again at distance 1. Little Eddy was also requested from an adjacent tile. All three sessions entered successfully, sent the request, and received neither a dialogue nor a refusal. This rules out distance alone for these reproductions; it does not establish NPC eligibility or a server defect. No quest choice was submitted and no quest completion is claimed. The diagnostic `--walk-to X,Y` can reposition once on ordinary same-map terrain before requesting a named NPC; it never changes product tap-to-talk behavior.

The official FF splitter permits an unterminated final record. Dialogue now accepts that form while retaining header, title-count, entry-type and choice validation. This fixes a real parser incompatibility but is separate from requests receiving no packet.

Current `0x58eecf..0x58f02f` handles raw15/78 (domain16/57) with a quest ID and updates the quest-state repository through6d40d0. Supported two-byte IDs now trigger an authoritative journal refresh. Neither this notification nor a submitted choice grants local predicted rewards; EXP, currency and items still require their own updates.

### Active objectives on merchants

Request the active journal after world entry. When its current objective text names the tapped merchant (case-insensitive, whole-name boundaries), request that specific quest with the existing 35/57 NPC-and-quest writer before opening its shop. This is an objective-text routing fallback, not decoded NPC target metadata or evidence that every service NPC has a quest. Creature taps remain excluded; unrelated merchants retain their shop action. A live check found quest 85’s “Talk to Creative Caroline.” objective, selected her type-5 NPC, and received quest dialogue. No choice or reward completion was performed.

### Repeated reply IDs

Billy Broke's active Fix Billy conversation returned three pages and two different labels with the same reply ID. The former parser incorrectly rejected duplicate IDs and discarded the whole conversation. Official 0.4.57 handler `0x58d6c0` reads each link's short ID; `0x6d8138` appends its label and stores that ID by row without enforcing uniqueness. Preserve every label in server order and echo the offered ID unchanged. Do not manufacture distinct IDs from row indexes. A live read-only check now opens this conversation successfully; no choice was submitted and completion/rewards remain unverified. Synthetic fixtures cover repeated IDs, unchanged reply encoding and out-of-range rejection.


## Completed history (current 0.4.58)

The current active/history request builders are `0x4fe7d4` and `0x4fe844`: **wire33/78, domain38/57**, with **page char1 / char2 only**. These supersede the older executable addresses in the initial evidence table. Incoming dispatcher `0x590422` reads the shared 11-byte header, removes it at `0x590887`, then selects page1 (`0x590899`) or page2 (`0x590942`). History renderer/parser `0x6d6dc8..0x6d6ea1` repeatedly reads/removes two-byte quest IDs and resolves each through the quest catalog. This is a packed short-ID list, not the active page's FF-delimited objective/progress pairs. There are no supplied completion dates, reward results or active states.

`WorldQuestHistory` validates the complete bounded batch (up to 2048 IDs), preserving server order and duplicate/repeatable completions. Empty confirmed history differs from a missing or unsupported reply. A malformed snapshot retains the previous history and cannot replace active objectives, change NPC routing or satisfy cancellation. Unknown catalog IDs remain explicit `Quest ID` rows. Refresh uses the session writer, scene revalidation and a ten-second deadline; stale requests cannot cancel a newer scene's refresh and nothing retries automatically.

The native drawer follows MonoGame `QuestStatusDialog`'s separate progress/history presentation, adapted to shared wood tabs, status and scroll wells. Completed rows are read-only, with an explicit refresh and retained data after failure. Switching pages discards an unsent abandonment choice; a sent cancellation still waits for the authoritative active snapshot. Native preview data is synthetic. No live account history was queried for this implementation.

## Requirement context in NPC dialogue

Current dialogue renderers `6daa60..6dab3c` call ParseSyntax with their quest ID (`+24`). Requirement expansion `41d3e5..41d95f` looks up that explicit ID in the active quest repository via `6d4b60`, returning the item/NPC definition and required amount (`+8/+a` in its active record). The shared adapter therefore resolves requirement tokens from exactly one matching confirmed journal entry, not from the selected NPC type or a different offered quest. Item and kill names use their respective catalogs. Unknown/ambiguous context stays unresolved; no invented count or target is assigned.

Original server text/reply tokens stay cached separately from presentation. Matching late or replaced objective data re-expands open pages/choices, an objective’s removal revokes those values, and unchanged context keeps the same rendered dialogue instance. Other offered quest titles do not inherit the current quest’s requirement. UIKit and the headless host supply the same item/NPC catalogs. This is text presentation only: journal data does not authorize choices, rewards or quest completion.

## Named EXP quest notifications

Optional EXP context’s first short is an explicit EQF quest ID for reason3 (`511318..511425`, literal “for completing quest”) and reason2 (`51142a..511537`, “from quest”), resolved by `7098e8`. The following triple/short remain opaque. The decoder exposes that ID only for these reasons. UIKit adapts the existing timed amber notice to show a named completion or quest EXP reward; a zero-EXP completion still has a completion notice, and a missing/unknown catalog name never borrows another quest’s title. Ordinary XP notices retain their existing form.

This does not predict journal removal, completed-history membership or item rewards: absolute EXP assignment and the existing bounded journal refresh remain independent. Exact repeated snapshots do not compound EXP or repeatedly restart the same rendered notification. This layout does not establish support for other quest-event packet variants.

## Named start/refusal notices and quest NPC speech

Current raw15/78 (`58eecf..58f02f`, domain16/57) reads a quest ID, marks the matching existing quest repository record via6d40d0 and formats original EDS846: “Quest started: ” plus the explicit EQF title. Raw62/78 (`591aa3..591c28`, domain242/57) and63/78 (`591c31..591db6`, domain243/57) read a quest-ID short and use EDS847/848: “Quest already started: ” / “Quest already completed: ”. These are notices, not journal snapshots or reward acknowledgements. The shared parser validates the full four-byte normalized packet, contains malformed notices and retains the prior good event. Starts request the existing bounded journal refresh; refusal notices never predict membership, rewards or abandonment. Explicit already-started/completed refusals suppress the corresponding new-offer marker without changing journal/history snapshots. Each valid event has its own immutable identity so unrelated world refreshes do not replay it. UIKit resolves the exact quest title, falls back to its ID, and uses the existing timed amber popup.

Raw45/78 (`58f038..58f197`, domain53/57) reads two FF fields: NPC instance short, then text, expands character syntax with context−1 through41d0a8, and calls6386f4 with log0. The shared NPC speech adapter now accepts this distinct schema, with an optional final FF and no extra fields. It preserves the same known/living instance, separate player/NPC identity, character-token expansion, speaker bound, expiry, replacement/removal and transition behavior as ordinary NPC messages. Empty text clears that balloon; no player actor, quest progress or explicit chat-log line is fabricated. Desktop preference/type12 logging remains separate.

## Quest-limit refusals (current0.4.58)

Raw39/78 (`590a0c..5912a3`, domain46/57) begins with a mode char. Mode0 displays EDS dialog183 (Daily Quest Limit), mode2 dialog184 (Weekly Quest Limit), and mode4 dialog152 (Quest Limit). These have no additional fields. Modes1/3 additionally read an explicit quest-ID short (`590b8b..590bf4`) and show per-quest daily/weekly repeat-limit feedback using labels591–593. The desktop resolves that exact ID through7098c0 and displays record+34 (`590c88..590c91`). Current EQF loader7078e0..707954 supplies this field from the low nibble of the packed char immediately before the two EXP integers: metadata offset15 after removing the ID. It is the repeat ceiling, not remaining attempts, an observed completion count, a timer or money.

The shared adapter validates the entire3/5-byte normalized packet and retains the previous notice on malformed/unknown variants. Every valid refusal has a new presentation identity. UIKit uses the original EDS wording for the three general limits and compact named per-quest text with the confirmed catalog ceiling. Unknown names use the explicit ID; missing metadata omits a numeric ceiling instead of assuming1x. A refusal does not remove an active quest, add completed history, acknowledge cancellation, award anything or reset a counter. A per-quest refusal with an explicit quest ID now suppresses that offer’s overhead availability marker for this session. Other eligible offers on the same NPC remain; identity-free global notices do not guess which NPC/quest to suppress. A server-confirmed start clears that quest’s restriction; there is no guessed reset timer. Feedback uses the existing timed amber notice; it sends nothing.

## Quest task-result popups (current0.4.58)

Raw20/78, normalized24/57 (`58fcf5..58fe9d`), reads quest-ID short, count short and style char, removes those five payload bytes and expands the remaining text through41d0a8 with that quest ID. There is no FF delimiter. It passes the explicit quest title, expanded body, count and style to784448. That widget omits counts≤0 (`78447f`), adds literal ` (failed)` for style0 and appends the same supplied count twice as `N/N` for style1 (`784764..78489b`, strings893974/89397e/893982). Other styles add no suffix. This is a task-result presentation; it does not alone establish whole-quest completion, a reward, cancellation or removal.

The bounded parser validates the full numeric header and text before replacing the previous immutable notice. Character/class/requirement syntax reuses the shared quest expansion with exactly one matching confirmed objective; missing or ambiguous context remains unresolved. Expanded text is excluded from structured and record diagnostics. UIKit uses the existing amber popup with the explicit quest title and body. Distinct equal events may display independently; unrelated world updates do not replay them. Existing bounded journal refresh remains independent; no inventory, EXP, point, membership or actor changes are inferred.

## State, removal, completion and selected-quest refusal (October20)

Current raw19/78 (`58fbab..58fcec`, normalized22/57) reads a quest short and state short, then updates the matching existing journal record through `6d5b60`. Raw24/78 (`58feae..590152`, normalized27/57) reads a quest short and removes the active record through `6d5b88`; it does not append completed history. Raw32/78 (`590155..59041f`, normalized37/57) removes the active record and additionally calls `6d595c` with the quest ID and zero, appending a named completed-history record. Removal alone therefore cannot be labeled completion or failure.

Removal/completion accept the short-only form or an additional two four-byte numbers, passed to the desktop reward-display widget `783a34`. That widget resolves the explicit quest title and animates the supplied numbers; it does not establish an authoritative inventory or absolute EXP assignment. The shared parser validates all fields, including this optional suffix, before changing its retained event. Numeric state events request a bounded journal refresh because the delta supplies no replacement objective text. Removal/completion also request that refresh; actual active/history snapshots remain intact until independently replaced, and an unrelated abandonment is not acknowledged from the delta. Explicit completion produces a named timed HUD notice even when no separate EXP notification arrives. This concise toast is a mobile presentation adaptation, not a claim of an identical desktop popup.

After a validated delta, retained objective text is stale for abandonment consent. Both initial confirmation and queued-command dispatch require a fresh valid active snapshot; malformed replacement pages cannot restore that permission. A cancellation already written still waits for its independent authoritative result and is never replayed.

Current raw26/78 (`59194f..591a9a`, normalized31/57) reads one mode char; only mode2 displays EDS194: “The selected quest is unavailable today. Please try again tomorrow.” It carries no quest/NPC identity, reset timestamp, or eligibility flag. The adapter accepts this exact variant and uses the existing quest-limit notice path with the original EDS text. Other modes and unexpected suffixes do not inherit this interpretation. It changes no journal, history, balance, reward or availability marker.

MonoGame's `QuestStatusMessageHandler` and `QuestListHandler` provide the reusable notification-versus-snapshot separation. Their classic schemas do not contain these current family78 variants, so the current executable supplies the identifiers and field boundaries. The numeric repository and class-selection variants are described below; neither is a standalone reward acknowledgement.

## Trainer Steve investigation (October 19)

Trainer Steve on Aeven North Entrance (map 14) is definition 661, type 15, linked to Training 26 in both inspected official ENF snapshots. The [official developer post](https://www.endless-online.com/devpost/0436.html) identifies him as the attack-control/dummy tutorial NPC, not the type 14 skill-trainer service.

After explicit account authorization, an adjacent request at (18,32) was written in 4ms. Over the next 5.076s the connection received 19 packets (NPC movement, synchronization and keepalive), but no raw 42/78 dialogue, generic warning or alternate quest response. The server's completed journal includes 26. Morty 28 and Happy Berry Picker 30 likewise returned no dialogue, and their quests are also in completed history. A bounded read-only comparison using their exact linked quest IDs was equally silent; that diagnostic override was removed after it failed to explain the behavior.

The positive control was Crow Girl (instance 39, definition 849) at (7,17), whose Crow Hat 38 was in the active journal. The normal quest-zero opening was written in 1ms and received raw 42/78 in 163ms; matched dialogue was displayed by the shared state in 166ms, with one page and two choices. No choice/reply/acceptance/completion packet was sent. The character returned beside Steve at (18,32), standing, HP 274/480, and disconnected. No items were spent. Evidence is retained in ignored `.local/artifacts/steve-live/{report,linked-report,active-control-report}.json` and metadata-only header logs. Early diagnostic harness observation-shape/visibility failures were stopped before the relevant NPC request and are retained separately.

This establishes that the reported five-second wait is the client's no-content deadline, rather than a slow decoder or a broken quest-zero route. Steve's quest is completed and no further dialogue was returned; the server's exact eligibility policy for every NPC is not inferred from these cases. Unknown/ineligible/completed content must not be presented as a proven transport failure.

The opening request remains unchanged: current click 4aeb19..4aeb6b passes NPC instance/zero to 4ffd5c, which appends two shorts and sends raw 30/78 at 4ffe1a..4ffe27. The dialogue handler checks action 42/family 78 at 58f1cf. MonoGame's linked-quest opening was a useful comparison, not grounds for changing verified current routing.

`LastConversationDiagnostic` records relative queue/write/completion times and up to 32 action/family/length groups before identifier normalization. It retains no packet payload, dialogue text, credentials or session/context tokens. Local write completion is not a server acknowledgement. Generic notices remain uncorrelated; matching, unsupported and mismatched dialogue are distinct. Timeout/dismissal/session end freeze evidence and emit one completion event. The tools `dialogue-diagnostics` observation, standalone probe and Debug iPhone completion log expose the same bounded record.

Completion feedback uses the NPC's linked quest only with known active and completed snapshots. If it is completed and not currently active, the normal brief grace notice reads “Completed: Training” (or its actual catalog title), and absence of dialogue expires quietly instead of displaying a retry error. Active repeatable quests take precedence over historical completions. An independent completed-journal read may be queued after the NPC opening when history is unknown; dialogue never waits for it. The normal server request is always sent, and a matching late reply—including another offered quest—still opens. Missing history/active state does not invent completion; malformed/mismatched incoming dialogue retains its separate error handling. This changes feedback, not quest eligibility or rewards.

## Numeric repository and quest class choices — October20

Raw61/78 (domain241/57), `591dbf→6d5c10..6d61e4`, carries six header chars, active count short, active records (quest short, state short, requirement char and optional entity/amount shorts), then completed count short and packed quest shorts. Duplicates in completed history are retained. Header meanings are not established and are not displayed as remaining attempts or reset counters. The bounded parser validates the whole message before replacing state. It refreshes the text journal independently; numeric state does not invent objective text, EXP, inventory or other rewards. Verified lifecycle deltas update the same repository, so movement and active-journal refreshes cannot restore a just-completed offer from older history.

Raw60/78 (domain240/57), `591813..59192d`, is **quest class selection**, not an auxiliary reward display. It reads a selector parameter short and replacement context triple, then invokes `70fd30` in quest mode. The selector enumerates current class definitions and prevents selecting the current class. `710158→500160` replies using the retained dialogue fields: session short, replacement context short, dialog short, NPC-definition short, quest short, kind char2, selected class char. The adapter requires a known matching conversation, known own class, catalog-approved selection, current generation and a context representable by the verified short writer. Unsolicited, malformed, dismissed or stale offers grant no submission permission. A missing own class triggers a read-only profile lookup with a bounded timeout and actionable feedback; a remote profile cannot enable the choice. Submission requests a fresh own profile independently. Choosing a class does not predict class changes or consume an item. UIKit reuses the existing class choice/review view with quest-specific wording; item class reset retains its own consumption contract.

## Quest map pickups — October23

Current raw12/78 (domain13/57), official0458 `508e31/50b3b4..50b6b4`, adds FF-separated X char, Y char, item short records. IDs are assigned locally by `45a87c`, starting63004 after scene reset63003 and wrapping above64000. These are quest map objects, distinct from normal ground drops.

The clicked plain quest map-item path `4adc92..4adcf3→503cc4` sends raw51/78 (domain90/57): clicked X char, Y char, synthetic UID short. Quest dialogue mode2 belongs to a different object class and does not collect these objects. Raw35/13 (domain41/100), handler `51c940..51d0bd`, awards descriptor10, quantity3, weight2; capacity stays unchanged. Raw27/13 removes the map UID. Matching authoritative awards settle the pending pickup; local writes do not.

Live Shabby Job proof: Grooming Mirror860 was removed and journal advanced to17; fresh login confirmed inventory1. With the award handler, Grooming Comb859 was collected with explicit pickup confirmation, inventory1, and journal21. The comb approach/escape caused no damage. Scissors861 remains uncollected. Dangerous failed approaches emitted player-dead events; these are not successful safety validations. Offline pickup/ground-appearance/inventory-containment checks passed335 checks and host build passed.

### Water filling source identity correction

Official0458 `711ac0` resolves the selected value through the item catalog (`660058`, selectedID minus1), checks subtype26, and `711c02` retains that same item ID for `506760/506874`. The short in fill and completion is the source item ID46, not the one-based bag position. An earlier interpretation sent the bag index: opening received raw31/60, but no approval followed. Reconnecting confirmed no container consumption. After correction, a live Stronghold well fill returned a confirmed regular bucket47 and consumed exactly one empty bucket46. Water fixtures passed109 checks. The mandatory five-second approved fill interval remains.


## Conversation reply after NPC disappearance — October23

The Neptune’s Adviser report identifies definition453 on Atlantis Neptune400, with ENF service reference232. The shipped quest catalog contains231 (Trident Trouble) but no232. That absence is not proof that the server has no dialogue, and does not justify changing the verified quest-zero opening or fabricating completion/eligibility feedback. No live request was performed for this report.

Offline inspection found a separate concrete reply-loss path: raw42/78 decoding required the requested NPC still to exist in the visible NPC dictionary. A normal NPC disappearance (normalized27/220) or scene visibility refresh could therefore make the client discard a valid reply. The adapter now captures the NPC definition when the opening is dispatched and matches dialogue against that conversation identity. Visibility removal or instance reuse cannot replace it. Dismissal, timeout and scene transition still clear the conversation; wrong-definition and malformed replies retain distinct handling. MonoGame’s QuestDialogHandler likewise builds dialog state from the received packet rather than requiring a current map-NPC lookup. Its classic packet schema is not substituted for the current adapter. This fixes the reproducible offline path, without claiming it caused the Adviser’s observed silence.

### Windows quest journal offer tabs

The controller at 6dc4b4 and EDS labels 580–584 identify Active Quests, Possible
Quests, Completed Quests, Daily Quest Offer and Weekly Quest Offer. 6d9144
builds the additional pages from EQF kinds above 2, 0 and 1 respectively.
EQF loading at 70cf70 derives the offer group from the high nibble of the
same char whose low nibble supplies the repeat limit. Raw 231/77 at 595d7a
passes a numeric repository to 6dafb8. The fifth and sixth header chars are
the character's two permitted offer groups. Group zero is available without
an assignment. The older 61/78 numeric snapshot remains supported without
interpreting its header as these group assignments.

Possible, daily and weekly rows honor level bounds, prerequisite completion
and the server's completed list. Possible rows omit already active quests.
Daily and weekly rows display active quests but cannot accept them again.
The Mac uses reusable native rows in the quest panel. Possible quests open
details locally. Daily and weekly acceptance uses the explicit confirmation
path 6dd270 → 4a5b33 → 500678, raw 13/77 with selector 0 and a quest short.
Quest posters use selector 1. The Mac revalidates the scene, character and
offer before writing, keeps the server's current state and sends no retry.
A synthetic peer verifies the packet and receipt. Visual validation uses
the Mac's native panel and original publication without a live account.

# Official0.4.59 compatibility

November1,2026. Shared iPhone/Mac/playtest engine migration; no movement/cadence/combat algorithms changed. Official binary SHA256 `fd7717bb9cf3257db96137c0c499825d52c05e7eb894688f300ff6ad59b5c70b`; private comparison artifacts stay in ignored `.local/analysis/`. Source:https://www.endless-online.com/devpost/0459.html and official download0459. Server rejects0458 asout-of-date; credential-free0459initialization succeeds.

## Wire boundary

`ServerProfile.Official` selects0459 explicitly;0457/0458 fixtures remain supported. `RechargedIdentifiers0459` translates domain→verified0458wire→0459wire, reversing for incoming packets. Matching244officialpacketbuilders plusincomingdispatchcontexts yielded consistent global mappings. Family218appearance-refresh oldraw42→newraw44 was separately verified by an identical normalized25-instruction window around old50ce56/new50ebb3 after live admission caught the missing mapping before sending. Unknown identifiers still reject/quarantine; no blanketnumericshift/fallback.

Examples: synchronization244/3→234/3,world-confirm240/30→55/7,walk21/206→16/34,appearance1/218→1/44,auction1/54→1/74. Incoming equipment231/53→241/227; vital233/56→243/232. Item lookup uses raw 3/24 at 55e21c. Raw 232/24 at 55ddc4 supplies map drop history. Unknown packets cannot collide withold handlers. Session-level initialization unknown/out-of-date/refused/layout statuses now survive shutdown and display their actual reason instead ofhost-exited; no blind credential/refusalretry. Host logs onlynon-sensitive initializationcode/length.

## 0.4.60 sign-in compatibility

November 21, 2026. The official server refused 0.4.59 initialization with required
version 0.4.60. The shared profile now advertises 0.4.60. Comparison of the
official releases found matching identifier operands at 260 outgoing packet
builder call sites, and a credential-free 0.4.60 probe received the 15-byte
initialization reply, acknowledged it, and answered the normalized 244/3
synchronization request using the existing adapter. This verifies pre-login
compatibility. Authenticated sign-in and world entry are pending. The 0.4.60
release changes publication revisions and gameplay content. The iPhone now bundles
the same 0.4.60 world assets as Playtest. The Mac build retains its existing
asset profile.

Playtest and the combat farmer use matching 0.4.60 maps, graphics and catalogs
from the official distribution. Using 0.4.59 graphics against the 0.4.60 Bird
Fortress map reproduced the misplaced wall sprites. The 0.4.60 map keeps the
previous header revision but uses five-byte resource placements instead of
17-byte records. The presence of the release resource publication selects the
layout for local and downloaded maps.

## 0.4.61 world compatibility

The iPhone bundle uses the [official 0.4.61 release](https://www.endless-online.com/client/download.html), including the map name index. The shared protocol profile advertises 0.4.61 and keeps the existing packet adapter.

The [resource rework](https://www.endless-online.com/devpost/0460.html) replaces the inline record with X, Y, a reserved byte and a two-byte ERF reference. The seven-byte ERF rows are identical across 0.4.60 and 0.4.61. Matching positions and item IDs to 0.4.59 identifies gathering kind at byte 2, capacity at 3 and the two-byte item at 5. This item describes the node, not a guaranteed reward. Preserve the zero-based map ordinal for network actions. On two-frame object sheets the left frame is stocked and the right depleted.

The [winter patch](https://www.endless-online.com/devpost/0461.html) adds global key doors at raw type 4. Map decoding maps these to key eligibility and shifts 5–10 back to the existing logical kinds. Open state still comes from the server. ENF byte 34 selects ordinary, animal or bird tracks. Scene 67 contains two-byte operands for events 88 and 89. The reader preserves both records and playback currently skips their unverified effects.

## Assets and automation

NativeiPhone/Mac build roots,farmer,gatherer,dailies,lookup andsharedrouter defaultto `.local/official-0459`. Unchangedsourceassetfileshardlinked locally;modifiedfilesseparate,old0458snapshotpreserved. Existing publicationenvelopes unchanged;233questrecords independentlydecoded,pinnedbyhash. All470mapsload/render; newgraphicsIDs inasset-specifictests matched byexactDIBSHA ratherthanweakenassertions. Originalwalls3185/4149/2283 movedto3209/4175/2307. Itembundlemetadata isbundled;newbundleuse UI isnot established by this compatibilitymigration.

All12huntmapnavigationmetadata compares equal; currenthashespublished throughimmutableevidence API. OldBlobsie-readybenchmark isdowngradedselectedpendingfreshreleasevalidation. Existingtargets/default/lootpolicy retained. Sharedroute51maphashesupdated;navigationchangedon15,55,153,701,so discovery usesnewgeometryandaccessguards,notoldliveclaims. Everyconfiguredharvestnode id/coordinate/type/item matchesnewmapmetadata;gatherhashesupdatedwithoutclaimingharvestfailurefixed. Noarbitraryroutesorrelaxedgates.

## Validation

17new independentidentifier checks;login/auction/GiftBox/newassets/quests total9847checks pass. Fullautomation951tests pass; additionalcollectorapproachregression includedin62focusedexchangestartup/sessiontests. iPhonesimulatorbuildpasses; oneexistingCADisplayLink deprecationwarning remains. Nativehostbuild0warnings/errors.

Live0459confirmedlogin,world/inventory/NPCappearance,ordinarywalking,dash,maptransitions,Scuba travel,AncientCollector dialogueandtwo durablecoinrewards. Coins12→14,pearls68→48,EXP+4000,Eons48353unchanged. Nouncertainquestwrite replayed. Collector longapproach completedaftertheold20secondclientwait; confirmedsettledstatebeforeconversation,then helperwalkbudget150seconds,dialoguebudget20retained.

Sandfarmerrestartedsoleowner11991/map290;10confirmedkills,2pickups,600/600HP observed. One earlier liveprobehitunmappedappearance-familyanddisconnectedbeforetheunsupportedrequest; mappingfixedandverifiedbeforefinalrestart. iPhoneofflineHUDsimulatorpreviewlaunch/visualacceptance remains underinvestigation; buildsuccess isnotvisualapproval. No physicalphoneinstalled.

Finalnativevisualcheck:simulatorservice recoveredbootbutofflineHUDlaunch remainedwhite/stalled; simulatorlaunch, appconsole andstack-samplingtools failedtoterminatepromptly. UIKitvisualacceptanceisNOTpassed. Independentcurrentasset/sceneryrenderchecksandliveheadlesssessionpass. Nosafetyguardwasremovedtobypass this environment/previewblocker.

Command-scoped `rejected` pickup and `stopped` map-change replies must not latch session-terminal refusal state. A real Sand run exposed the collision: rejected pickup778 blocked recovery from a later movement timeout. Added end-to-end reader/retry regressions; the full951-test automation suite passes. First run25kills/6pickups/zero deaths retained; replacement owner13158 starts with normal injury recovery, not a reset of evidence.


## Versioned raw map downloads

Map-file envelopes bypass session decryption but still carry versioned packet
identifiers. The shared parser uses the owning session's explicit wire version:
0458 login61/7 and transition18/40; 0459 login231/7 and transition16/42.
The FF FF06 marker, exact declared size and phase remain mandatory. Only the
embedded identifier pair is mapped; file bytes are never decrypted or shifted.
Both iPhone/Mac and headless world entry/transitions use this same path.

A November1 Scorpion run reached155kills before death exposed the old fixed0458
checks during respawn and then login-map loading. Focused map/identifier suites
pass58checks, including both versions/phases, synchronization during transfer,
wrong-version/phase rejection, truncation and cache protection. The repaired
live login downloaded Aeven15 (40292bytes) and entered the respawn scene. Further
farm/route outcomes are recorded in the personal progress checkpoint.

## Desktop account registration

The name check uses raw action 1, family 8. The Windows callback at 4a0208 passes the proposed name to 4fb964, which sends its bytes without a delimiter. The reply handler at 59aefc reads raw action 2 on family 8. A result of at least 13 enters the challenge branch at 59bc6e. The following fields are a one-byte divisor, four-byte dividend and one trailing byte. The Windows client derives a session value with integer division at 59be81, using (dividend − 12) / divisor − divisor. The Mac name check recognizes this response and closes its connection before any registration submission.

The Create Account form keeps one connection for the name check, optional email verification and final submission. Raw 55/8 supplies the delay and validation flag. Windows stores the result short as the registration ticket (59bd1e), separately from the derived sequence. Email verification (4fbd10, raw 3/8) includes an extra encoded 113 after the ticket. Final submission (4fbff0, raw 13/8) uses the signup-specific credential parameter (+138 at 4fc287), and appends a seven-digit PIN only when requested. On Mac the form discloses the device name and installation identifier sent with the request. Result 3 confirms success; result 8 allows a new PIN entry. Ambiguous writes are never retried automatically. Both branches were exercised on loopback. Live registration is unverified.

## Opening character design

From the authenticated roster, Windows calls 4fca54 to send `NEW` followed by FF on raw action 1, family 9. Inbound 59e920 dispatches the character reply; the branch at 59f77e opens creation for result shorts of 10 or greater. The Mac roster uses the same socket, keeps servicing keepalives, and waits for the offer before presenting its appearance preview. The accepted login packet provides the skin count, maximum hairstyle and name length at payload offsets 2, 4 and 6 respectively. Windows stores these fields at 59d8e5, 59d901 and 59d919, and clamps name length to 12–14. The designer intersects the server limits with the available sprites and the session writer independently enforces them before submission.

Final submission requires an explicit confirmation. Windows 49c084 calls 4fcc5c (raw 13/9). The form passes four short fields from offsets 4, 6, 8, and 10, then two bytes from offsets 12 and 13, in addition to the ticket and character name. Wire replies 5 and 6 include a replacement roster after the result short. Windows passes it to the same decoder used for login at 59eb6a and 59ec44. The Mac replaces its roster only after parsing the full list, including an empty list, and retains the authenticated session. The designer now renders the official gfx001/20 frame and color swatches. The toggles stored at offsets 12 and 13 correspond to official dialog IDs 213 (Iron mode) and 214 (Survival / Undefeated), referenced by 49b278 and 49b411. Submission uses the ticket, gender, hairstyle, color, skin, Iron flag, Survival flag, delimiter, name and final delimiter. A confirmed roster containing the new character is selectable on the same connection. An uncertain submission is never automatically repeated. No player or account was changed by the offline design check.

## Deleting a character

The roster sends the selected character ID (four EO bytes) to raw 15/9. Windows 4fcafc builds that read-only request. The raw 16/9 response supplies a two-byte ticket followed by the same four-byte character ID (59fa5b through 59fb26). After explicit confirmation, 4fcb80 sends raw 21/9 with the ticket and ID. Result 6 on raw 2/9 carries the authoritative replacement roster, as decoded at 59ec44. Mac discards stale or canceled offers, verifies that the character is absent from the replacement roster, and never retries an unconfirmed deletion. Tested on in-memory sessions only.

## Friends and ignore lists

Recharged stores both lists on the server for the account. In 0.4.59, raw 231/48 replaces friends and raw 232/48 replaces ignores. The handlers at 5447bd and 544801 clear one list and parse a semicolon-separated name stream. The Friends list is the one used for the whisper shortcut in the 692b81 branch. Add and remove send raw 14/48 or 22/48, followed by the list selector (zero for friends, one for ignores) and the name with no terminator. The Mac retains snapshots delivered before world entry, shows online status using the server player list, and waits for a matching replacement before confirming an edit. An empty packet is an empty authoritative list; a list that has not arrived is unknown. This is independent of the legacy file-import and clear commands. Synthetic checks covered both selectors, server confirmation, and whisper addressing. No live account list was edited.

Official feature description: https://www.endless-online.com/devpost/0448.html

## Guild and friends filters in the online roster

The Mac filters the current online roster by the signed-in character’s guild tag or by the account’s synchronized friends. A player omitted by the server is not assumed to be online. Names are sorted case-insensitively and the native table reuses visible rows. Selecting a name opens a whisper draft and sends nothing until the player submits the message.

Windows checks Guild Master NPC publication type 11 at 4b050d. The Mac sends raw 28/68 with the two-byte NPC instance (Windows 502a74). Reply handler 53eea4 reads two three-byte numbers and two single-byte fields. 53f152 passes the first number to the Guild Master window, which stores it at offset 88 and passes it back to the lookup builders. The Mac shows the first text field after the eight-byte header and opens the shipped guild help. The last header byte supplies the operator’s guild rank. The second three-byte number is the registration fee used in dialog 75. The Windows tag queries at 502f68 and 5031cc send the four-byte ticket followed by the tag on raw 42/68 and 40/68, respectively. No membership or administrative action is exercised by opening the panel.

Mac guild profile lookup uses raw 42/68. After the common eight-byte header and first text field, 53f6bc reads the guild tag into window offset 2c, its name into 24 and its description into 3c (displayed after label 230). A reply must match the requested tag and an active Guild Master interaction before the Mac displays it. Closing the interaction discards the ticket.

The profile renderer at 4d9800–4d9b48 displays labels 741–743 (Founder, Since, Bank), the two text fields at +34/+38, and the level with progress out of 100,000. The packed field contains the one-byte level at offset zero, four-byte progress at one, and four-byte bank rating at seven. Ratings 0–4 select labels 744–748, while larger ratings appear numerically. Empty founder text uses the Windows fallback “Unclaimed”.

The raw 42 guild profile handler consumes packed metadata after the description, then reads rank slots 1 through 9 at 53fd4e–53fe92. It lowercases ASCII titles at 60b8a0. The ranking display at 698d5a skips empty slots, retains their ordinal positions and adds +++, ++ and + to the first three named positions respectively (by slot number).

The Memberlist command at 696654 calls 5031cc (raw 40/68, four-byte Guild Master ticket plus plain tag). The Windows response loop at 53f1f5 reads a bounded count and up to 500 rows of numeric rank, name, activity and rank title. It skips rows with empty activity. The insertion routine at 695ea8 orders rows by their first numeric field, then the first character of the member name, and preserves arrival order on ties. The first activity byte selects Online, Today, or elapsed days (value minus one) at 5aa090. The member list has no verified query-tag echo, so the Mac drains a superseded reply before issuing another member read on that connection.

The bundled Windows help (data/help/chat.ehf) distinguishes an explicit !name message from !message in a named whisper tab. The Mac derives conversation partners from the sender on inbound whispers and the recipient on outbound whispers. Changing tabs or closing the drawer switches the desktop input draft so replies stay with their conversation.

The shipped config/setup.ini sets ShowFps=off. The Mac option measures actual world images presented during the elapsed sample interval. The shipped help topic commands.ehf describes #engine as a local client-version and renderer query. The Mac reports the current EO profile version and its software renderer without sending a game packet.

The 0.4.59 distribution also defaults ShowBW to off. On Mac, Show bandwidth samples successfully received and written EO world-frame bytes per elapsed second, including the two-byte frame header. It shares the FPS display timer and can be enabled independently. Login traffic, TCP overhead and unsuccessful writes are outside the measurement.

Windows 540bc1 reads a two-byte outcome on raw 2/68. Code 1 selects busy dialog 76, and code 17 selects guild-not-found dialog 89. A settled Mac Guild Master request handles those responses immediately. Ambiguous late errors are not applied to a newer request.

The Windows join form at 697faa displays dialog 79, queues tag entry mode 5 and recruiter entry mode 4 (698060–69816a). Mode 5 sends the member-list request; mode 4 validates a recruiter name of at least four characters and at 4a9976 calls 502bb0 to send raw 22/68, four-byte Guild Master ticket plus the name without a terminator. The Mac requires the matching verified member-list profile and a deliberate submit. Raw 2/68 codes 9–12 describe recruiter refusals. Raw 4/68 (543739) uses dialog 90 for admission. The Mac reports admission only after a matching guild identity and never automatically resends the application.

Recruiter decisions use raw 2/68 status 13, then a two-byte applicant ID and the applicant name. Windows stores the ID in the 541745 branch (guild window +c4), presents dialog 86 with the guild-account charge from label 226 and opens decision type 3. Accept at 4a8d84 calls 5040e0: raw 27/68 with just the applicant short. Cancel at 4a8bc2 closes the dialog locally. Status 15 reports insufficient funds and 16 confirms acceptance.

Guild departure: the welcome parser at 5a585c puts three bytes from position two of the numeric section in the local player’s guild-tag field (+18). Guild Master dialog 80 opens confirmation 12; 4a505b passes that tag and the Guild Master ticket to 504164, which sends raw 21/68 with a four-byte ticket followed by the original tag. The reciprocal raw 21/68 handler at 542dcd clears local guild data. The Mac preserves membership until that server event and never retries an uncertain departure automatically.

Guild description editing: Windows 696f2d / 50358c sends raw 15/68 with a four-byte Guild Master ticket, short operation 1, and the player’s guild tag. Its raw 15/68 reply (5407e3) supplies the description text. Mode 3 at 697dc3 allows 240 characters; 4a96ec / 503e40 submits raw 17/68 with the ticket, short operation 1 and the replacement text. Shared updated-details notifications are followed by a fresh description read before the Mac reports success. Unanswered writes are never resubmitted.

Windows rank-title editing uses operation 2 on raw 15/68 and 17/68. The read sends the Guild Master ticket and own tag. Raw 53/68 at 5408e7 opens nine fields of up to 16 characters. The Windows save at 4abf0b passes ten slots beginning at modal offset 9c: the nine editable values followed by an empty tenth slot. Builder 503968 terminates each with FF. The Mac preserves cleared and skipped ranks and verifies saved titles with a second server read.

The Windows Guild Master uses the final byte of its eight-byte welcome header for the operator’s guild rank. The member assignment form (0x4ac259) restricts rank 2 operators from assigning rank 1. The sender at 0x503860 emits raw 53/68 with a four-byte ticket, one-byte destination rank and plain member name. The Mac requests a fresh roster after each assignment and verifies the returned numeric rank. The title is separately editable and can be shared by multiple ranks.

Windows 543f77 reads an incoming guild invitation on raw 1/68: a two-byte inviter ID and the displayed name. It ignores its own ID, checks guild membership and opens invitation dialog 77. The accept path at 4a8ce6 calls 5034c0: raw 3/68, four-byte constant 0x4eea and two-byte inviter ID. The Mac keeps this decision distinct from recruiter approval and waits for server membership before showing admission.

Guild formation has a separate membership receipt from ordinary admission. At 54134f, status 8 on raw 2/68 appends server text to the registration window. At 543af6 raw 13/68 reads the founder ID, guild tag and guild name. Only when the ID matches the local player does Windows read the founder’s rank title and absolute Eons balance (543cee–543e4a). The Mac accepts progress without granting membership, and applies the formation receipt without replaying any registration or invitation action.

Founder registration uses two distinct writes. Windows form 697c35–697df0 accepts a two- or three-letter tag, a name of 4–24 characters starting with the same letter, and up to 240 description characters. The first sender 502c68 writes raw 1/68 with the four-byte Guild Master ticket, FF, tag, FF, name, FF. The fee comes from the second three-byte welcome number at 53f083. Status 7 opens dialog 75. Only an affirmative decision at 4a514b calls 503284 for raw 13/68, which also includes the description and capitalizes the name’s first letter. Membership and the final balance are confirmed separately by the formation receipt.

Windows stores the seventh welcome byte at guild window offset D0 (53f0a0). Raw 231/68 (542f0f–543181) opens the forming-guild page and substitutes that number into interface label 223. It lists the local player first, then status 8 appends server text. The Mac displays that list for the active registration and never uses its length as authorization to pay.

Raw 232/68 removes a matching name from the open member list (5431be, 698570). Raw 233/68 reads a name followed by an FF-separated field whose first byte is rank and whose remaining text is the title (54320b, 69842c). Windows edits the numeric rank and title of the matching row in place (`6984c5–6984f9`). The guild member renderer at `4d9fad–4da04a` displays number, name, activity and title separately. The Mac retains all four values and checks confirmed numeric ranks for assignment and removal eligibility. It applies these untagged messages to a settled own-guild roster, deferring to the full response during a list read or pending rank assignment.

Guild ownership transfer: Windows 697031 requires founder rank zero, and form mode 13 uses label 902 to request a leader’s name. The submit handler at 4aaaae calls 502af8, sending raw 12/68 with the four-byte Guild Master ticket and the entered name without a terminator. Raw 2/68 statuses 25 and 26 display the not-a-leader refusal (dialog 307) and confirmed ownership transfer (dialog 308). The Mac expires the prior visit’s transfer authority on confirmation and never replays an uncertain request.

The guild bank deposit form enforces a minimum of 1,000 Eons at 4a8682. 4a888d calls 503690 to send raw 26/68 with the Guild Master ticket and deposit amount, both four-byte numbers. Windows treats raw 25/68 as the guild balance (5404b1); raw 26/68 carries the personal wallet balance in the first four bytes (540137–5401dd). The Mac distinguishes the two balances and requires a matching personal balance to confirm the reviewed amount.

The current Guild Master’s member removal opens the member-name form in mode 4 (697680–697997), restricted to the displayed own guild and ranks below 2. Mode 4 submits the ticket and name through 4a9976 / 502bb0, raw 22/68. Windows shows the named raw 2/68 outcomes 20 (protected leader), 21 (missing member), and 22 (removed). The Mac matches the outcome to the reviewed name and refreshes the roster after confirmed removal. The Guild Bank view displays raw 25/68 updates independently of the deposit controls; an unreported balance stays unknown and a changing personal wallet invalidates the entered amount.

Personal guild rank: raw 3/68 handler 543428 reads a one-byte rank and the remaining title text, updates the local character (5434fe, 543520), then marks it for redraw. The Mac refreshes its own cached paperdoll and reevaluates guild controls for the current visit. Windows 6972f3 allows ranks zero through two to assign ranks to lower-ranked members. Membership changes invalidate the previous guild’s rank.

Nearby guild updates: Windows 54355d handles raw 17/68. It decodes the actor ID and two FF-separated strings, then 5b6a54 sets the guild tag and name on the matching visible actor. The admission branch passes the same tag/name pair at 543993. The Mac shows the received tag on desktop hover and updates a matching inspected paperdoll; these actor notifications never grant local guild permissions.

The Mac online-player list also applies nearby guild notifications to matching names already reported online. A change of guild does not create an online row or trigger a network request. My guild uses the character’s known guild tag, including when the online list omits that character; a later full roster replaces earlier notices.

Guild departure at 696a6f checks the local guild rank. Founder rank zero opens dialog 306 directing the player to transfer ownership. Positive ranks proceed to the ordinary departure confirmation. The Mac rechecks rank before sending the departure packet.

The 0.4.59 welcome handler at 5a5a84 reads four bytes at offset 12 in the 94-byte character stats section for total minutes played. The documented #usage command at 489c91 adds whole minutes elapsed since entry and shows hours and minutes. At 48ad84 and 48adac the exact #bank and #locker commands branch to the same remote locker operation.

Character creation responses 1 and 4 select official dialogs 31 (name taken) and 33 (name not approved) at 59ed03 and 59ef7f. Responses 2 and 3 share dialog 32 for a full roster at 59ee4d. The Mac keeps the design for a name correction. Choosing Edit name requests a new creation offer, and submitting the revised draft requires a new confirmation.

Character replies 7 and 8 distinguish claimed and verification-required names (59f0c9–59f436). Reply 9 reads the repeated character as a literal third payload byte (59f491–59f4b7). Account replies 1 and 2 select dialogs 24 and 25. Replies 11 and 12 distinguish a connection-level signup ban from a daily limit, with the latter reading a short after the result (59ba74). These account refusals apply in both the name check and the final submission.

Roster password change uses the authenticated connection. Windows reads fields 1, 5 and 6 at 49d267–49d30e. Builder 4fc5cc sends raw 17/8 with the account name, current password and new password, each followed by FF. The passwords use distinct encoding offsets (+135 and +136). The form checks the replacement at 479350, including its six-character minimum. Replies 5 and 6 at 59b375 and 59b523 select dialogs 27 (credentials declined) and 28 (password confirmed). Losing confirmation leaves the result unknown.

Change recovery email uses the active roster connection. Windows reads fields 1, 5 and 6 at 49c7f7–49c89e and calls 4fc7f4. Raw 12/8 contains the account name, encoded current email (+137), and replacement email in plain ASCII, each followed by FF. Status 9 rejects the current email; status 10 confirms the replacement at 59b754 and 59b873. The Mac treats a different or missing result as unconfirmed and does not replay. This was exercised with synthetic addresses only.

The local #ping command takes its start time at 48baf7, then calls 5096b4 to send raw 231/3 with one char of value 2. Windows handles raw 232/3 at 50a3ad, subtracts the stored time at 50a3f9 and reports the round trip. This is distinct from the periodic keepalive. Replies carry no probe identifier; the Mac serializes manual probes and reports late replies against the original send.

### Hairdresser and nearby appearance changes

Type 10 opens the hairdresser using raw 28/67 and the NPC instance short (50171c).
The offer carries ticket4, last style2, and optional base fee2 / fee per level2.
The six-byte offer defaults to zero base and 20 eons per level. Windows sets the
last style to at least 20 and displays twelve colors (5484bb–5486c8, 693ae4–694438).
The buy request carries style1, color1, ticket4 (4a4f30, 5017a0). Raw 17/67
supplies the remaining wallet4 followed by the actor appearance update.

The shared Windows appearance reader at 5a4ea8 also serves raw 17/50.
It addresses an existing actor by ID, then reads a kind and sound flag.
A positive sound flag plays client cue 12 (5a4fdb–5a4ff0).
Kind 1 sets the mount flag and nine two-byte graphic IDs. Kinds 2–5 set
hair style and color, hair color alone, skin, or gender respectively.
These changes can arrive without a new full character or movement record.

### Innkeeper

Type 7 opens raw 28/47 with the NPC instance short (4b0484, 500ea8).
The reply at 53e65e splits the body into a numeric header and three town
questions on FF. The header holds the inn ID3, service1 and ticket2.
The player can request a price using raw 1/47 with ticket2 and ID2.
The raw 1 quote carries price4. Accepting the stay sends raw 3/47 with
the same two shorts. The raw 3 reply supplies the authoritative wallet.
Citizenship sends raw 2/47 with ticket2, ID2 and three text answers, each
field separated by FF (500c58). The raw 2 result is the number incorrect.
Resigning sends raw 21/47 with inn ID2, and its result distinguishes an
existing citizenship from a player who was never a citizen of this town.

### Marriage registration and ceremony

The type-13 registrar opens with raw 28/64 and the two-byte NPC instance.
The reply at 544e8a supplies ticket3. Approval and divorce share raw 1/64:
operation1 (1 or 2), ticket4, FF and the named partner. Both name-entry
handlers require at least four characters (4a9ceb, 4a9dbb). Replies carry
result2; success code 3 also carries the absolute wallet3. Code 7 is an
unsolicited partner-divorce notice and must not consume a pending request.

The type-12 priest opens with raw 28/15 and replies with ticket4. Proposing
to a named partner sends raw 5/15, ticket4, FF and the name (5011d8).
The response selects the wedding options form, whose submission is raw
1/15 with ticket4, seven option chars, FF and the name (501300). The
checklist's first row is a locked ceremony heading and is not serialized:
4a53b8–4a555f reads rows 1–7. These are Allow objection (free, initially on),
Announcement (2,000), Bells before (1,000), Bells after (1,000), Fireworks
(3,000), Batmaso's Approval (5,000) and Big Giveaway (12,000).
The price table is read at 71e0c8 and the option labels/defaults at
5494ba–54998c. The Mac uses the original GFX002/67 background and reviews
the chosen flags and total before dispatch. A wallet receipt still determines
the actual debit or refund. An incoming raw 1 invitation has a new two-byte
ticket and a name. Acceptance sends raw 3/15 with ticket2. A separate
raw 2 status 6 asks for vows; affirming sends raw 27/15 with ticket4.
Raw 4/7 cost and refund events carry wallet4 and cost3 (548836).

### Collecting NPCs and opening item bundles

In 4b0615–4b0745 the Windows client accepts ENF types 16 and 22 for
collection. The distance helper at 4f6f38 allows at most five cardinal
steps. Collection sends raw 33/46 with the clicked NPC’s two-byte instance
ID (501904). The client waits for ordinary server inventory and NPC updates.

Type 48 selects an EIB group using the item effect target. The 0.4.59
dat_itbun publication has six-byte rows: group2, item2, quantity2. The
official Halloween Bounty Pack points at group 1. Windows tests whether
each reward can be placed before using the bag item (668e50–6690ab,
6708ac–670c30). It sends the ordinary exact-descriptor use packet at
669609 and the common use receipt updates the original stack. The Mac
shows the published contents and updates the bag from server messages.

### Player death, recovery and actor timers

Raw 16/57 and 23/57 are the death and recovery branches at 513cf1, distinct
from other uses of wire family 57. Windows sets the downed flags at 5b6688,
and recovery clears them at 5b66b4. The appearance reader also sets and clears
the flag. At 50adef–50ae48 it divides the second appearance flag byte by 16,
then 50af00 passes the quotient to 5b6164 argument 36. Value one sets the
downed flag at 5b64b4. The lower nibble remains beam style. The Mac can show
the downed marker on the initial snapshot, preserves its clock for a matching
downed actor, and clears it when the current server confirms ordinary posture.
The viewport pulse advances three per rendered frame between zero and sixty
(40c03c). The downed body uses opacity 140 plus that pulse (410c05).
The overhead skull is the 24×24 crop at (139,1) in gfx003/45; 444200 sizes
the backing surface, 446400 selects the crop, and 410aa7 offsets and fades
it using actor phase 1–4. The global actor timer cycles 1,4,3,2 and hides
the skull during a speech balloon.

Recovery sets a separate eight-tick marker at 5b66d6–5b66da.
The actor timer at 5ace01 decrements it. The viewport at 41097b–410a99
uses the adjacent GFX003/45 cell at (164,1) with phase ticks modulo four,
alpha 150 plus 25 times the phase, and the same bob and speech exclusion
as the downed marker. The recovery sprite uses the 5c6fc0 lighten path
and the skull uses the 5c7698 interpolation path. Both use a 256 denominator
on the Windows 32-bit surface. The Mac renders recovery independently of the confirmed
HP change and shared effect-bank sound, with an asset-backed pixel fixture.

The desktop actor timer ticks every 100 ms (40b51b, 40b588). A spell pose
starts counting only after the caster sprite is composed. The update at
5adb49 seeds the first phase and releases it on the fifth tick. The Mac
culls without advancing the pose and uses the same tick boundaries for
chant expiration.

### Shadow Master and Aeven Charger

The Shadow Master (ENF 23) opens raw 28/30 with the NPC instance and page zero
(4b078e, 4fe2dc). In the thirteen-byte reply header, byte 2 marks an active
application and byte 12 is the guide role. Windows checks role >1 before
offering an application, then checks for an existing application (786ada).
Explicit apply and cancel send raw 14/30 with value one and 35/30 with zero
(4fe454, 4fe4c4). Both success replies carry a three-byte counter. Raw 23/30
carries the refusal code, followed by two bytes for a level requirement or
four for a usage requirement. The rules come from the release's data/txt/guide.txt.
These are the applicant operations; reviewer and guide management remain separate.

ENF 18 opens Aeven Charger using raw 28/58 and the two-byte instance. Its
reply handler at 556304 opens the local charger panel. The Windows callback
at 705e88 returns without writing a purchase or charging the wallet.

### Desktop contacts and player context menu

Opening contacts sends raw 28/48 with one encoded 1 (507718). Closing the panel is local. Raw 35/48 with encoded 1 is the explicit #clearsoc operation at 507798. The default 100-entry limit (458c53) is replaced with the short from the server’s raw 28/48 reply (5446ef). Ignore compares sender names case-insensitively at 692690 before publishing incoming player chat, including local speech and global history. The Mac applies confirmed snapshots to both text and balloons. Its #impsoc file picker reads the official one-name-per-line friends.ini and ignore.ini format, discards comments and invalid-length names, then adds missing entries to the selected list one confirmed edit at a time. Windows reads both files at 6902e0. The bulk path first sends raw 35/48 at 69062a to clear the account lists, then writes semicolon-terminated chunks with raw 231/48 (friends) and 232/48 (ignore) at 69073c/6907c8 and 6908ec/690978. It paces chunks with sleeps. This is a destructive replacement sequence, not an atomic merge; Mac single-file import retains the other contacts and confirms each addition.

The eight right-click rows are in gfx002/41. The 4addcc dispatch assigns rows 4–7 to Whisper, Friend, Ignore and Report. Report opens the named 16-character player field and 48-character reason at 6d3fa8. Submitting dialog type 5 at 4ac42a uses 4fe0c4 to send raw 42/71 with the name, FF and reason. The native Mac form uses the original heading, prompt and field labels, validates the two fields before sending, and discards consent when the scene changes. The Mac labels a completed write as sent; it does not infer a moderation outcome.

### Character commands, guide lists and weather

The command dispatcher at 47da44 opens the guide service remotely for #guide
or #g using (instance 0, page 1) at 48c80a. Guide log and guide roster tabs
require a server role of at least 1 or administrative rank above 2 (78659c).
Tabs request raw 30/30 and 40/30 with encoded 1. The server supplies a
count and FF-delimited row fields, capped at 500. Rules use raw 15/30 with
FF and return through raw 5/30 with the server's agreement suffix.
#spawn and #spawnpoint send raw 5/47, zero char; raw 6/42 prints the current
spawnpoint. #kills sends 5/24, char 2; raw 5/16 returns two integers and
Windows displays the second as weekly kills. #rep uses 5/71, zero char and
raw 6/71 with nine three-byte counters. #warmth counts EIF subtype 27 in both
equipment sets (67cbc0). #readme uses release labels 628–631. #expsoc
exports the selected character's two confirmed contact lists to user-chosen files.

0.4.59 raw 20/42 subtype 3 sets weather type and level. A completed destination
also supplies those chars at body offsets 15/16. The map loader at
`45eac8–45eb6c` reads EMF offsets 95 and 96 (zero-based). The cursor
helper at `45d4b8` advances past the reserved header byte. The Windows
loader starts authored weather at `45f5eb`. A zero completion kind
leaves that weather in place (`55022b`), while an explicit subtype-3
clear stops spawning (`5507e5–550803`, `71004c`).
The Windows tick at `71005c` lets the current precipitation pool drain.
The Mac lets the current compositor falls finish in the same scene and
clears the overlay immediately when changing scenes. The Mac uses this precedence for
both rendering and weather audio. The original weather surface
at 4b63dc is 221 x 460 (gfx003/13); 71139c draws seven-pixel sprites from
y=29, every eight pixels. Snow uses indices 0..8, rain uses 9..(9+level).
The frost corners use the four 100 x 100 quadrants of gfx003/4. The Mac
composites these on a separate layer without invalidating the cached world
frame for weather motion. Native paths approximate the Windows random drift
and pulse; these effects have not been frame-matched.

Environment subtype 2 supplies the ambient bound, bright bound and entity light strength (raw 20/42, handlers 470d60/470dbc). Explicit bounds apply immediately. A later phase message recalculates the outdoor range from those bounds. Values over 250 restore the map bounds and keep the transmitted entity strength. A map change clears the override.

Desktop #stats and #st request the seven class progress records (48c4aa, 725034, 4fe8cc; raw 28/31, char 1). Reply 52a4e2 reads a flag and seven repetitions of training level (short), training total (int), knowledge level (short), knowledge total (int). Raw 17/31 (52a989) replaces only the named class's knowledge total while the stats window is open.

In-world information raw 27/3 (50a1ea, 4e7824, 4e7a15) selects GFX archive 31 with the positive presentation short plus resource base 100. Mac displays that image with the original message. A missing illustration still permits reading and dismissing the message locally.

The class UI reads its two cumulative threshold lists from EEF dat_exps001.epf (729b2c) and training/knowledge caps from each class publication record (6d6d58). The display caps the total at the published maximum and shows the level interval from adjacent thresholds. Server inventory, character XP and account state are independent of this view.

Event scores: #score emits raw 5/78 with char 0 (508250). The event scoreboard accepts raw 4/78 reset, 19/78 percentage pairs, 30/78 point pairs, and 53/78 team roster snapshots. Windows 537096..53766d reads two scores and a tick lifetime. Snapshot mode 1 uses the supplied scores, mode 2 counts players on each side. Roster rows are FF-separated player names and five-byte score records. 71b1bc decrements display time every twentieth multimedia tick. The roster has a second counter that can hide the overlay even when a later score update extended the first counter. Both pause while hidden. Freeze results at 538d3d–538d81 use the normal point setters and a sixteen-tick display. Mac keeps the overlay passive so that movement continues.

Boss meters: Windows 5350eb accepts raw 231/72 (instance short, definition short, three-byte field, health percent, defeat flag). 6ee688 maintains three slots. 6ee7ac also populates them from nearby NPCs with the boss marker at ENF offset 12, and uses confirmed NPC health when available. 6ee0f4 expires absent entries after five seconds. GFX003/11 contains the 206x5 border and 200x2 health rows selected by 4470a4/447290. Mac displays unknown health separately from a defeated boss and clears all slots on a map change.

Explicit #clearsoc reviews both confirmed list sizes before sending raw 35/48 char 1 (48c58e, 507798). Only fresh snapshots for both lists settle the account-wide change. A late or missing reply never causes a resend. Closing the social panel remains entirely local.

Correction from whole-dispatch analysis: raw 3/24 at 55e21c is the lookup reply; its leading char selects item, NPC, or shop. Raw 232/24 at 55ddc4 is an independent drop-history window, not an item lookup reply. The Mac NPC command finds an ENF entry (case-insensitive exact then partial name or ID) and sends raw 15/24 selector 2 and definition short. #shop and #craft share selector 3 followed by plain shop name, per 509424 and 509500. Replies provide NPC drop chances/spawn totals or vendor locations, prices and craftable items. These are inspection operations and do not perform purchases or crafts.

NPC inspection draws the local profile before the server reply, as in 6d0f34. Recharged's 89-byte ENF record supplies HP at offset 52 (4 bytes), TP at 56 (2), damage/hitrate/evade/armor at 58/61/64/67/70 (3 each), undead at 74, level at 83 (2), and XP at 85 (3). Earlier ENF record shapes do not imply these fields.

Raw 232/24 shows map drop history independently from reference lookups. 55ddc4 reads map ID, row count and eight-byte item rows; 5aa654 formats the four-byte age in days/hours/minutes. The map publication index maps server map IDs to names without loading terrain. The Mac also uses this index for map-exit labels.

Ground devices: Windows 50c2bd/50c6a9 and 518a8e/5199c9 process initial raw 10 and incremental raw 14, families 20 (deployments) and 23 (traps). Each trap is an eight-byte record. Each deployment has seven numerics bytes and a label. Raw 22 removes either device and raw 36/23 also removes a triggered trap. Scene changes clear device state. The original device manager decrements lifetimes every 900 ms; deployments at or above 60000 persist. GFX003/45 has trap frames at 446548 and three deployment visuals at 446448/4464a0/4464f4. Skill Disarm uses the self-cast route after confirming sitting posture and a trap directly ahead (6c2c94); the Mac checks again before dispatch after preparation.

Equipped skills: raw 231/18 is six four-byte slots; 528e42/528f77 store the first short of each pair, three attack and three passive. Raw 16/18 changes one slot (group, column, row, skill short, class). 5a5654 reads the active class from byte 33 of the numeric welcome block. 78b0b0 checks ESF offset 84, with 2 for attack skills and 1 for passive. Windows 78b39e/78b4af sends raw 16/18 for assignment with selector 2/0 respectively, zero-based column, row zero and skill ID. Both right-click removal paths send raw 22/18 selector zero with the previously equipped skill. The Mac keeps the confirmed roster until a matching reply or full snapshot and never replays an uncertain change. The equipped-skill window uses the original GFX002/87 lower board and the 78a894 attack/passive cell positions. It exposes original spell icons, drag-to-slot assignment and secondary-click removal through the same validated writer. Non-castable skills cannot be dragged into an ordinary hotkey. The current bundled catalog supplies Backstab and Explosive Arrows as attack-group skills; the passive row supports protocol snapshots even when no current publication entry supplies a passive skill.

### Guide logs, bounties, dungeon boards and jukeboxes

The Shadow Master’s first restricted tab lists logs. Windows 786978 opens a selected record through 503100 using raw 8/30, selector 2 and the server-provided record ID. The reply at 55ce4d includes the log ID, counts, three text fields, and separate local/global chat snapshots. The Mac discards replies for a different log and never permits a stale roster to select an entry.

Tile 80 opens the bounty board through 504a74, raw 5/25 with char 1. The response reader 71bc5c decodes a three-byte reset/count header and 17-byte rows. Windows 71c87c offers collection only when the current kill count meets the goal and the row is unclaimed. 504af4 sends raw 33/25 with the zero-based row. The reply at 54df21 contains the exact ten-byte item, quantity, row, weight and capacity. The packaged Mac panel uses the first frame of GFX002/59, matching the Windows paint at 4c20ac.

Tile 82 reads the dungeon board through 4ff7b8, raw 1/73, with selector 1 and tile X/Y. Raw 28/73 passes its body to 717c8c. The renderer 4d6a0c prints the level from offset 6 of the numeric block and the name following byte 16. The only window action at 7182b4 is Close. Mac uses the 484×290 GFX002/78 board.

Tile 88 opens the jukebox with raw 28/69 and X/Y through 5054ac. 6bc1fc cycles through 20 songs and asks for confirmation before spending 25 Eons. Windows 4a5245 and 505578 emit raw 9/69, two zero chars and the zero-based song short. A raw 2/69 reply reports the busy jukebox through dialog 107. Raw 17/69 supplies the absolute wallet balance. Playback announcements are a separate stream: raw 27/69 supplies the jukebox MIDI file number and raw 16/69 switches to a regular music file. The Mac resolves them against the original jbox and client MIDI directories and honors the music settings. GFX002/60 is loaded at 43731f.

### Map events, timed effects and interactive music

The original executable handles the loot-box preview through raw 7/59 and the
explicit purchase and reveal through raw 12/59. A reveal identifies a prize. A
separate inventory receipt grants it. Raw 5/76 supplies the event timetable.
The desktop waypoint HUD opens via 458a50 → 5008ac (raw 30/47). A confirmed
unlock or travel selection sends only the waypoint ID. The separate party
settings controller reads raw 5/51 and sends three mode flags through 55/51.
Only a leader within the server's change limit may edit the shared modes.

The map objective is independent of the competitive scoreboard. Raw 31/76
starts or clears an objective and 7/76 updates its tally. A destination map
completion can supply the initial kind, current count and total. Controller
734e04 selects the label and progress theme from GFX003/39. The player buff
and server-effect controllers use distinct families (12 and 11). The two
full snapshots enter 5a6e20 and 5a6cbc respectively. Player stacks have
independent deadlines derived from ESF duration and elapsed tenths. Server
effects report seconds remaining, with zero denoting a persistent effect.
Raw 35 clears only its own family. Raw 22 removes the specified effect.

Bard (skill effect 17) opens the musician keyboard locally through 6c34a4 and
6d46a0. Equipped weapon or shield subtype 13 provides the instrument sample
and percussion flag from EIF offsets 50 and 51. The 36-key melodic and six-key
percussion layouts use GFX002/65–66. Playing a key sends raw 27/69 containing
the sample and note, each one byte (505cd8). Received raw 9/69 carries an actor
ID, direction, animation type, sample and note. Melodic playing uses the attack
pose, percussion uses emote 15. Playback uses the original instrument WAVs at
the frequency calculated by 42fad4 and 430b4c. These paths can be exercised
using synthetic actors and the offline desktop preview without a game login.

### World refresh, graves and portals

Windows 5111a9 handles the server's refresh separately from the F12 request.
Raw 16/4 repositions the local actor. Raw 231/4 carries character coordinates.
Raw 21/4 clears the actor presentation and ordinary ground objects before the
server repopulates the view. Bit 0 also clears quest-local drops. The Mac
retains the last confirmed player position for presentation until the new
appearance arrives and keeps inventory independent of this exchange.

Raw 10/57 contains grave records and raw 10/39 contains portal records.
Both use FF-separated entries with a trailing name. Raw 14/39 updates a
portal and 22/39 removes it by tile. Duplicate entries update the lifetime
in 724300 and 7924e8. The world renderer uses GFX003/45 and /46 respectively
(40ff40 and 40fd71). The names are available through pointer inspection
and the coordinate list. Walking remains subject to server movement and warp
confirmation.

Raw 231/78 replaces the arena boundary overlay, or clears it for mode zero.
53947c..5397b8 decodes a leading char and a layout char. The three verified
layouts begin at x13, x34 and x54, y31–36; the center has no side segments.
40db35..40dbdd and 44662c draw the original 64×32 tiles from GFX003/38
beneath actors, with a repeating 20×100 ms opacity phase. These are
presentation markers only; they do not grant movement or change collision.
Raw 52/78 is a separate minigame activity status, not a timed match message.
535f1f..535fe7 reads a two-byte value and chooses label 664. The Mac presents
it in the ordinary status area and preserves the original short repeat limit.

Raw 17/78 selects the minigame welcome, ready and result messages from
dat002.eds. Raw 27/78 includes a player count, and 46/78 names the mole-game
winner. Raw 23/78 carries a kind char and a remaining-player char;
53921c..539455 inserts that count between EDS labels 657 and 658 for four
seconds. The Mac queues that notification without blocking movement. Raw 43/13 selects the map hazard overlay. The Windows compositor
uses GFX003 resource 143 + kind, crops a 620×299 row and alternates the two
rows during the first four ticks (789230–789498). Mac presentation runs this
fade on a separate layer. The local defeat HUD uses the optional cause fields
from raw 16/57 and clears on 23/57 recovery, independently of nearby deaths.

Quest removals and completions can include two four-byte reward amounts
(raw 21/77 and 29/77). The Windows popup 78989c displays them with the XP
and bonus icons from GFX003/41 and uses the quest name from its publication.
The Mac shows both independent of balance updates. A progress notice uses
the supplied quest task and count, and a reward popup supersedes that notice.

### Class book and attribute allocation

The class window at 4c96b8 uses GFX002/83. Its five tabs cover progress, general skills, class skills, attribute allocation and class selection. Windows 72620c lists general skills by class zero and class skills by the selected class, including owned skills and those marked public in the skill publication. Class-page skills can be dragged to the Mac hotbar. Original class caps and EEF thresholds drive training and knowledge progress. Multiple attribute increases are sent in a single mode-2 raw 16/16 packet. The six shorts are Strength, Wisdom, Agility, Intelligence, Constitution and Charisma. The Mac waits for both updated point balances and updated attributes. Loopback fixtures cover mixed allocations, both reply orders and stale balances. The class and quest-reward screenshots in the local Mac artifacts use offline characters.

Raw 33/78 carries a three-byte capture-the-flag result followed by an FF-delimited player name. The four outcomes select EDS 708–710 or 707 and the flag or team name. The pickup and scoring branches play cues 16 and 17. Raw 3/78 and 36/78 are arena and freeze-tag outcomes. Freeze-tag results replace both team scores, and the win marks the specified team. The ordinary arena winner and eliminations have no team scores. Raw 18/78 marks a team separately, and raw 34/78 announces a delayed arena round. Confirming these receipts does not send an action or change any live account.

Bounty row clicks follow 71c87c. Incomplete rows show EDS dialog 198 and their current and required kills. Already collected rows show dialog 199. Only a completed unclaimed row can send a claim. Category markers come from the two small GFX003/15 crops used at 4c257c. These inspections never send an inventory action.

Mouse combat at 4b07b4 accepts ENF types 1, 2 and 4. Weapon subtypes 1–3 use the cardinal five-tile reach check at 4f6f38. Other weapons use the adjacent-square check at 4f6fb0. A rejected click displays the target name. Accepted clicks use regular facing and attacking and leave the outcome to the server. The bounty and dungeon boards and jukebox now use their visible sprite pixels for hit testing.

### Map signs and quest posters

The original map loader builds signs at 4669fd. After scenery it consumes an extra sparse graphic layer, 16-byte effect cells, nine-byte records, then the sign list. Each sign has X, Y, quest ID, packed interaction mode and quest condition, optional picture ID, and separately sized title and message. The shipped 470 maps decode with 184 sign records. Aeven's welcome sign at (21,41), the Port Master job poster at (40,14) and the two picture signs on map 76 are corpus checks. Clicking a sign opens its message or original GFX030 picture locally. An eligible player can explicitly accept a poster. Windows 4a6747 calls 5005ac to send raw 13/77 with mode one and the quest ID. The Mac rechecks the map, tile and quest eligibility at dispatch and waits for server quest state.

Quest-object clicking uses the Windows tile reach rules. The hit check at `46dc94` allows kind 60 only from the object tile. For kinds 61 and 62, `4f6fb0` allows the same tile or one cardinal step. The Mac uses those rules before dispatch rather than creating an approach to the wrong side of a floor trigger. Kinds 60 and 61 send raw 48/77 through `505a04`. Kind 62 still asks for confirmation before sending raw 23/77 through `505824`. Both builders encode X and Y as chars.

### Area artwork and switched scenery

Windows 46c4ac compares character level and Manhattan distance to each of a map's area triggers. On first entry it displays the original GFX034 graphic at 7116b8, revealing five rows per tick, then holding the picture for six seconds. The 0.4.59 maps contain 24 triggers. Mac presentation resets their visited state on a new scene and animates the picture independently of world rendering.

The additional sparse map layer stores a switch ID modulo 10000 and an off-state visibility flag in the quotient (46576e). Raw 231/42 updates ID/value pairs and 232/42 updates consecutive slots starting at zero. Map completion skips two counted sections and resets slots 200–999 before loading map-local overrides (55003d). Cutscene operation 35 writes the same switch table (7122d4). The immutable state selects visibility and the zero-based frame of linked objects and walls on all 15 affected maps. Ordinary framed GFX007 objects now use their embedded frame count and blend operands (618fc0, 618f30) rather than displaying an entire animation strip.

### Equipment market purchases

The purchase control at 74351c calls 5046bc with the currently selected category and listing ID, including equipment categories. The common raw 26/74 acknowledgement at 54d4f6 carries listing ID and absolute remaining Eons without an equipment-specific variant. Mac equipment listings now use the same explicit whole-listing review and Gift Box delivery reconciliation as material purchases. The captured category travels with the pending request. Current-release loopback tests exercise success, delivery-before-cash, delayed collection, silence, wrong listing ID and wrong cash. Material behavior for 0.4.58 is retained. Official-server equipment purchase acceptance remains untested.

The picture-sign and area-banner Mac previews use local fixture actors. Three scenery, map and cutscene suites verify actual switch-linked artwork disappearing and reappearing with confirmed values. The optional quest poster request is covered through the regular session writer on loopback. The private decompiler pass also recovered 46 additional function-pointer entrypoints, recording their original data-reference addresses.

### Group member details

Current raw17/51 updates an existing member by its opaque key. Mode0 carries a map short, mode1 carries HP/TP percentage chars and mode2 carries a level short. The corresponding setters at63ee54,63ee80 and63eeb4 write member offsets24,28/32 and12. Party drawing at44e344 selects the health color using the percentage, and44e824 resolves offset24 to a map name and appends the positive level to the member name. Initial member records supply those same values after the packed role byte. These updates change display metadata without changing membership, replaying a control action, or canceling party chat. Full membership receipts invalidate old leave/removal reviews. Loopback checks cover metadata ordering, opaque keys, malformed/unknown updates and review lifetime. Native Mac tables now expose the original online-player columns and party map/level/resource values.

### Opaque NPC key zero

The official mouse path at4addcc resolves the picked NPC object and passes its instance key directly to service builders. It does not reserve instance zero as an empty mouse target. Native picking now represents absence separately from key zero. Current0.4.59 NPC service and targeted-spell writers accept a known zero-key instance while retaining the older dialect restrictions. A loopback cast verifies the NPC discriminator, exact zero target, single dispatch and absence of predicted damage. Presence, scene, definition, life-state and spell-eligibility checks still govern target selection.


### Map ambient records: official 0.4.59 evidence

The sparse layer after switches contains sixteen-byte cells (rowY is outside the
cell). Loader45d530 passes X,Y,kind,parameter,size,strength,first/last phase,
condition,value,range,Xoffset−120,Yoffset,placement and secondary kind/size/strength
to46b79c. Primary kind0 suppresses construction; primary placement divides by2
for pass0–4, falling back to0, and retains bit0 separately. Secondary emitters
use pass0 and do not inherit primary offsets. WorldMap preserves raw records;
this decoding alone does not implement the effect animation.

Corpus verification reads470 original maps and9,574 records, including3,960kind10
and343kind1 emitters. Exact map15 first-record fields are independently checked.
Subsequent181 in-bounds signs and24 banners remain intact; three raw signs lie
outside their map bounds and retain the existing exclusion.

November6 caller-verified recovery corrects5b8de4 to three arguments: a collection
at MainForm+400 and the emitterX/Y. Both dispatchers remove12stack bytes after
calling it. It returns the minimum Manhattan distance to entries at offsets160/162,
or1000 for an empty collection; condition3 rejects distances above the record
range. The collection is now independently identified as the player collection: MainForm
initialization40379c assigns the Sys_player constructor5ac368 to+400, the
player-emote dispatch51549c feeds5b8448 into this collection, and5b73d4
resolves a session ID to the stored character name (also used for the local
player at696958). Condition3 therefore considers all stored players, not just
the local character or NPCs. Its160/162 position fields advance in5ac468;
the native stored-player tile tracker now reproduces the ordinary/raised-ground distinction described below.
Renderer5c61b4 takes three arguments (caller5c0148 removes12bytes), and the kind22
kernel5c1ec8 takes eight (caller5c315a removes32bytes). Graphics-setting getter
4776c4 reads byte13 of its argument; its caller removes one argument.

Private evidence is under `.local/analysis/recharged-0459/ambient-verified/` and
`ambient-followup/call-sites.txt`. These are executable-derived rules, not a claim
of official-server acceptance or completed map-effect visual parity.


The ambient selector is **not a locally advancing clock**. Instruction52b0a4
checks raw family19,52b0ae checks action27, and52b0fe reads one numeric byte.
52b15e stores that value at MainForm→3a8→2cdaa4. The shared adapter normalizes
this to35/106. It is now retained as AmbientVariant and copied into the native
map snapshot independently of daylight; zero is a valid value. Only session
initialization resets it, matching the recovered constructor assignment.
Malformed/truncated packets preserve the prior value. Condition2 performs
`(variant-value+16)&15 <= range`; retain the original byte rather than truncating
it at receipt. The neighboring raw36/19 branch updates actor vitals and is not
an ambient-emitter control. Private instruction evidence is in
`ambient-clock/instructions-more.txt` and `ambient-clock/effect-control.txt`.

The5be878 map-light kernel is reproduced independently of the existing entity
light routine. It preserves byte-wrapped intensity, signed32-bit ellipse arithmetic,
clamping before the alternating-frame radius increment, and outer+7vertical shift.
Cached horizontal runs are bounded by252possible radii and preserve even split
runs caused by integer overflow. Four hundred full-field comparisons cover all
edge clips, negative light ranges, maximum intensity and alternating frames.
The native map-light pass now applies this kernel before RGB shading, with the shared phase/activation gates and original blink/pulse variants.

Correct x87 signatures recover5c2d84 as a radial falloff: distance is rounded to
float before subtracting from an integer half-diameter and dividing by that
half-diameter.5c2920 multiplies by a float intensity factor and truncates to a byte,
using integer half-diameter even for odd widths. The existing attached-emission
renderer is not changed to this equation without verifying its current caller
path.5be1f8/5be18c independently confirm the existing nineteen-color palette.
Private corrected exports and80-bit constants are in `glow-verified/`.


### Physical map mechanisms — November 6

The thirteen-byte map section formerly skipped before chest metadata contains physical lever/dial definitions (`45d530 → 468628`). All131 in-bounds, coordinate-deduplicated definitions across470 original maps match an independent record-offset scan. Numeric switch variables remain a separate namespace. Definition fields retain neutral operand names where uses have not been verified.

Raw16/41 normalizes to21/215 and supplies ID, active state and dial, with an optional two-byte lifetime. Map-completion tails start with a two-byte count of five-byte mechanism states. The official receiver resets physical active states before applying those entries (`468414/468434`); IDs may address multiple map objects. The shared receiver now publishes immutable map-local snapshots, validates updates before replacement, and retains the confirmed lifetime units. The timer trace (`468434 → 46efd8`, called on every twentieth five-ms timer event at `40b3fc`) establishes a sixteen-bit `lifetime << 4` countdown on the shared100ms map tick. Timed active states now reset at that deadline; repeated confirmations renew it, zero counters remain untimed, and map changes discard old deadlines. No outgoing action is triggered.

The object branch at40f9be chooses the dial for kind2 and raw active state for other mechanisms. Numeric switch-linked object frames take precedence. The original crop helper618f30 caps dial frames at the last sheet frame. The renderer now follows that rule and no longer cycles these objects as ordinary scenery; settled mechanisms do not by themselves keep the animation clock awake. The inverted activation used by ambient conditions (`46e2dc`) is distinct from the raw object-frame selector. Map mechanism interaction requests and the other mechanism-controlled graphic layers remain separate parity work.

Offline evidence:498 state/corpus checks and310 mechanism original-art comparisons, plus96 scenery viewport/picking comparisons. No account login or live interaction occurred.


The emitter pass wrapper `5bfc98` was verified directly from call-site instructions: pass4 precedes terrain, pass3 follows the lower map layers, pass2 is invoked per map row, pass1 follows the depth-ordered map region, and pass0 follows world lighting. It forwards row255 to the shared dispatcher. Calls are at40c376,40e001,412996 and413321; the row-specific call is412663. These are compositing passes, not animation phases. The global pulse multiplier is `abs(counter - 4) * 0.25` with counter0..8; the other recovered increments are1.0 and0.6 with threshold315. All five Mac compositing passes now follow these stages; pass1 is before the final foreground loops412a07/412d2f. The standalone emitters are described below.


Physical-switch audio is now recovered from instruction operands, not decompiler argument guesses. `468434` initializes switch-bank cue1 for activation and cue2 for release; activation value1 uses the last nonzero definition byte18 override (the thirteenth map-record byte). Flags bit5 suppresses that definition for receipt audio. Linked IDs emit one cue, with the maximum positional gain across eligible definitions, while the override remains map-order based. `42fe1c → 426668` resolves `sfx/switch/sfxNNN.wav`. The native bundle and shared audio drain now include this bank.

The countdown branch at `46f5d0..46f663` emits client-bank cue124 when the decremented counter is divisible by5, including zero, using the nearest location across due mechanisms without the activation-silent exclusion. The existing session clock schedules these cues without adding a timer. Late ticks coalesce; expired sounds are not replayed after suspension. Packet validation precedes admission, cue queues are bounded, map transitions clear previous cues/deadlines, and repeated valid confirmations retain official sound behavior. Focused offline state, receipt, clock and sound-bank checks pass109 comparisons; this is not live acoustic acceptance.


Raised-mechanism standing anchors are recovered at `6f31b0` for characters and `410392` for ground-item artwork. A nonzero low-three-bit Behavior field raises the drawing by5pixels while inactive and3pixels while active. The condition-inversion bit does not reverse this presentation. The shared compositor applies the offset to character layers/feedback and ground-item placement without changing movement or collision. Independent camera-shift pixel comparisons cover both states; ordinary tiles and inversion-only definitions retain their previous anchors. The definition index uses weak collection-identity keys, keeps the first definition at duplicate coordinates, preserves per-ID map order and allocates nothing during standing-height lookups. It also replaces repeated definition scans while preparing scenery and admitting switch audio.


The secondary object layer (map array140efc, draw branch412298–4124bc) uses
the same object header/crop helpers618fc0/618f30 as layer4. Its mechanism
frame comes from coordinate lookup46e324: raw active XOR Behavior/8 inversion,
not the dial value. Native layer10 now decodes those original frame sheets
and follows this inverted boolean selector. Layer4 continues to use raw
active/dial state. This change does not claim to resolve all layer10 anchor
comparisons or the separate overlay-layer2 loader.

Effect clock recovery: InitTimer4071e4 calls timeSetEvent with5ms. Its render
divisor is20 by default,10 for setting1,5 for setting2; HandleMMTimerEvent40b3fc
sets the redraw gate when tick modulo divisor is2. RenderMainLoop_Game40be68
consumes that gate and skips an unchanged viewport. The effect updater5be600
runs from viewport renderer40bf6c, not every timer callback. Consequently the
nominal redraw gates are100/50/25ms, and emitter state advances only when a
viewport is actually rendered. These recovered gates are not measurements of
real achieved Windows frame rates, nor a reason to reduce native movement FPS.

Environment snapshot application now retains numeric switch updates even on
maps without switch-linked artwork. Such values can control ambient condition6.
One map copy applies light, variant and both switch families together; unchanged
snapshots return the existing map and allocate nothing. Animation classification
is cached by prepared geometry plus fill graphic, so state-only receipts do not
repeat static artwork scans.


Map overlay loader788bcc and crop788b3c use embedded frame headers (mode8
static,16 two frames,24 eight frames, otherwise four), matching the object
header scheme but in GFX005 rather than GFX007. Size getter78841c returns the
frame width. Viewport branch40d43d centers the frame in both axes; it does not
clip every overlay to64×32. Native layer2 now preserves that full geometry,
uses its own archive-scoped sheet cache, and uses the coordinate-based inverted
mechanism selector46e324. Header blend operands use the existing shared blend
presentation; this does not claim that its deterministic flicker matches each
random Windows frame. Original-map pixel checks and two-pass local visual
review cover the changed mechanism overlays.


Script opcode34 is verified at712274–7122a9: operandA is a16-bit group ID,
operandB is compared against zero, and5bfc40 applies that boolean only to
condition5 emitters whose byte-sized group equalsA, across all five passes.
The session now retains immutable enabled-group snapshots through scene
completion, clears them on new-map entry/session reset, and passes them into
the world snapshot. IDs beyond the map byte domain are ignored, not truncated.
The shared condition evaluator covers physical state/inversion, wrapped server
variant ranges, all stored-player proximity, script groups and numeric switches.
The animated native map-emitter compositor uses those same activation conditions across all five passes.


Attached emission in current5c14c8 retains definition14/16/18 or frame0c/0e/10
operands, creates kind10 glow records, and invokes5c023c. Viewport40e035 calls
it after lower layers and before the depth-sorted actor/object pass. Native
composition now follows that ordering; a regression fixture first reproduced
light incorrectly painting over opaque original furniture and now verifies
occlusion. The separate exact5c2920 glow kernel passes108 independent
fraction-based x87 reference hashes plus clipping/blending checks. Its bounded
32-entry geometry cache replaces the official unbounded linear-search design;
it now supplies the native Mac attached-effect presentation; the iPhone keeps its existing presentation.


Final foreground graphics (layer13, map array2168f4) use object loader618fc0
and viewport412f77–413172: cropped sheet frame plus ordinary/lighten blending.
They now share cached decoding with layers4/10; only layers4/13 use the blend
operands (layer10's412448 branch explicitly uses the ordinary blit). The shipped
corpus contains243 foreground graphics, including15 animated and4 blended.
Independent full-image crops reproduce the pre-fix graphic3591 failure and pass
after correction; animation wake checks cover static and variable blend styles.
Do not expand ordinary scenery to eight sequential frames:45b64c wraps the map
counter at20 and the viewport divides by5. Eight-frame sheets remain accessible
through mechanism-selected frames; normal scenery deliberately cycles0..3.


Layer7 (map array1f80ac, viewport40ed66–40efbd) also uses618fc0,
frame cropping and blend operands. Its decoding now shares the same cache.
Across layers7/13 the regression covers436 layer/graphic pairs,17 animated
and4 blended. Existing native anchors are deliberately unchanged by these
sheet fixes. Instruction export`foreground-anchors.txt` records the original
layer10/13 anchor expressions for a separate positioning comparison; it does
not establish a Windows screenshot match.


Global-channel agreement:4b4d30 opens bundled`globaltos.ehf`; the
`globaltosagreed` link in6cbed4 calls4f3a60 (local`agreeglobal` preference),
then4b4324 opens the channel. Mac Global now presents that original text through
the help window and persists local acceptance only after explicit agreement.
Cancellation queues no subscription. Offline native fixtures exercise cancel,
visible topic, button geometry, acceptance exactly once and restoration of
ordinary help; callbacks are synthetic and do not write preferences or use a
session. WebKit snapshots are used for page-content review because a hierarchy
capture can omit asynchronously painted WebKit content.


Scenery blending:40bfed–40c0d1 increments the fast byte by8 until above99,
then decrements until below21 (initial sequence8,16,…104,…16). The slow byte
steps by3 from3 through60 down to0. Styles2/3 sample80..100 and50..100,
with the latter independently disabled one third of the time. All scenery in
a viewport shares those operands. Mac now uses this shared sequence, paced at
the default100ms redraw gate recovered from4071e4/40b3fc. Native movement
refreshes do not speed up scenery; hidden time does not replay a backlog.
The iPhone presentation keeps its existing timing. Blend kernel5c7698 clamps
alpha to0..255, including fast-pulse overshoot above100percent. Targeted tests
cover counter sequences, shared operands, random endpoints, pacing and zero
hot-path allocations, plus an original-map fixed-timestamp render difference.


Daylight fade:40b3fc calls46efd8 every20ticks of the5ms timer. On dynamic
light maps it moves current bright/ambient channels toward their targets by
one per100ms. The native Mac now retains that separate presentation state
across environment snapshots and keeps a100ms render deadline only during
transition; ordinary movement/input deadlines stay earlier. Direct server
overrides and cutscene ranges remain immediate. Initial map lighting starts
at its supplied range. Emission selector470b08 is not the raw daylight byte:
map loader45d530 sets static modes1/2/3 to1/2/3;70b9c maps daylight0→0,
2→2,1/3→1, with mode5 forcing twilight for daylight0.46efd8 updates this
selector when the ambient channel reaches its target. The native light clock
now retains this selector for the map-emitter pass. Counter, deadline and
compositor tests plus fresh original-map day/transition/night renders pass.

Auction collection attention now includes confirmed sold own-list rows, as
well as Gift Box entries and outstanding purchased goods. Public sellers do
not imply collectable proceeds. Synthetic seller tests verify the indicator
is absent on active listings and clears after receipt, cash and list removal
confirm collection.

The blend scale constant at41710c is x87 extended0.01. The viewport stores
the scaled strength as float, then62cc14 truncates it before5c7698 clamps
alpha. Native Mac scaling now truncates that stored float; the previous
nearest rounding could differ by one alpha unit. The mobile approximation
is unchanged. A37-strength,8percent fixture verifies2rather than3.


Attached Mac emissions now use that gradient and the original kind10 setup:
byte-sized diameter operand, nonlinear mapping above10, default quality3 cap220,
byte-wrapped strength after caller0..9noise plus shader0/1noise and alternate
bit, then float0.8quality scaling with truncation (5c0e20). Default quality3
is taken from shipped`config/setup.ini`. Zoom samples this cached byte mask
with the renderer's existing pixel-center nearest sampling, preserving target
alpha and the original skip of mask endpoints0/255. Visual noise remains a
deterministic per-identity100ms sample; no frame-for-frame Windows RNG match
is claimed. Native and mobile foreground occlusion fixtures both pass, plus
108 independent gradient hashes, scaled clipping/compositing and zero hot
draw allocations.

The native default viewport gate now owns scenery counters and the downed
opacity counter together. Both advance at most once per shared100ms tick,
without replaying hidden time or drifting a relative deadline when draws
arrive late. A40-step downed cycle therefore retains its nominal four-second
period while movement can use a higher presentation rate. A settled downed
actor needs100ms rendering; recent attacks, hits and other live animations
retain their faster deadlines. Offline counter and cadence tests cover both
irregular and high-frequency calls, with original-map pulse renders.


### Native account form presentation — November 6

Mac registration, name checks, roster password/recovery-email changes and
recovery/PIN entry share a scrollable desktop account form. Original GFX001/23
framing and tiled wood retain native texture density; GFX001/13 plaques and
the EO pixel font supply the actions. Actions remain fixed below the scrolling
fields, including in a360×360-point window. Password fields retain native
secure entry; all fields clear on submission, cancellation and dismissal.
Submission is latched before dismissal so repeated Return/button input cannot
queue a second account request. The original protocol adapters and their
validation rules are unchanged.

The debug-only `--account-forms-preview` runs before sign-in and checks
synthetic registration, password, recovery email and PIN forms, invalid/valid
transitions, single submission/cancellation, secure flags, field cleanup and
compact geometry. Fresh normal/compact/top/bottom screenshots received two
visual passes. Three loopback account suites pass104 checks in artifact
`validation-1794013257735585000`; these are not official-server account changes
or a claim of pixel-exact Windows layout.


### Native map effects — November 6

Native radial glows10–21/24 use5bfcb8→5c023c. Pass4 precedes
terrain, pass3 follows the lower layers before actor/object composition, pass1
follows the core region before final foreground loops412a07/412d2f, and pass0
follows world lighting. Primary zero size normalizes to1; secondary glows keep
their own size/strength, zero color/offsets and pass0 placement. Primary kind0
suppresses both records. Original316/158 coordinates resolve relative to the
320/160 tile center, with signedX and upwardY offsets. Nonzero phase limits
decrement when lighting is active; the random upper-bound mask can bypass only
the upper limit. Mechanism, variant, player, numeric and script-group gates use
the shared evaluator. Standalone kinds use their own recovered shaders or atlas cells rather than
generic particles.

The pure variants preserve their individual rules:12 changes diameter on
alternating frames and subtracts bounded strength noise;15 uses the nine-frame
pulse;16 skips alternating frames;17 has its separate0.7 alternate and one-in-six
half-strength flicker;18 truncates half strength before applying its pulse.
The shared final quality step uses the original stored float0.8 and truncation.
Noise is stable within100ms environment frames; deterministic samples are not
claimed to duplicate Windows RNG sequences. Prepared definitions are weakly
cached; offscreen glows are rejected before mask preparation, and zero-strength
pure glows do not prepare a mask. Prepared glow and map-light frames allocate
nothing in their isolated hot paths.

The pre-terrain pass uses a bounded worker-owned transparent ground buffer.
Opaque/transparent terrain and chunk caches keep separate identities, so the
animated effect remains outside cached terrain. Original opaque ground covers
the glow; transparent diamond corners reveal it. Unit/zoomed cached and direct
frames match across camera changes and cache-mode switches. RGB shading and
picking retain their existing order. Map-light kinds1–9 join the original field
before shading; original620×300 field coordinates resolve to tile center+0,+10.
Radius wraps to a byte before clamping and alternate increment;2 shrinks on the
alternate frame,3 flickers on non-alternate frames,4 pulses and5 skips alternate
frames. Light emitters ignore the graphical record offsets, matching5bf7b0.
The independent mask preserves its18/24px inset and7px shift under zoom.

Stored-player proximity is now independent of fractional body interpolation.
Loader45d530 stores raised graphics atb79b8 (the extra elevation byte follows
atd6200). Move helper5b6918 supplies position and facing to152/154/158. On the
100ms actor tick40b3fc→5ac468, ordinary destinations copy160/162 immediately;
only raised destinations facing1/2 retain the prior tile until countercc reaches2.
Other facings, instant relocations and Dash copy immediately. All stored players
participate; removed players and map changes clear their old positions. Elapsed
actor ticks advance in constant time when renders are skipped. This tracker
only feeds ambient gates; movement dispatch and body interpolation are unchanged.

Offline evidence includes original-art foreground/terrain occlusion, RGB field
placement, script/proximity activation and source scalar pulse checks:
`validation-1794015112384608000` (five suites,25892 comparisons) and
`validation-1794015239398308000` (four suites,1876 comparisons). The independent
light-mask suite passes593 fields/allocation checks. These counts are comparisons,
not independent scenarios or Windows live-capture acceptance.

### NPC service form presentation — November 6

Mac inn registration, priest/wedding options, marriage office and Shadow Master
share tiled original GFX001/23 framing, GFX001/13 plaques and EO typography.
Long fields/instructions scroll without moving the Back/Close controls offscreen.
Partner-name fields preserve their prior capitalization behavior. Wedding options
use the original GFX001/22 checkbox cells, retaining bit flags and accessibility
state; the cyan sheet separator is outside the crop. Offline previews exercise
normal and compact forms, repeated checkbox toggles and fixed dismissal. The
existing inn/marriage/guide loopback suites pass56 checks in
`validation-1794013806109689000`; no NPC request or account change was sent live.


Glow accents: corrected five-argument recovery of5c27c4 and both5c234c call
sites confirm scanline trims0 at the center and10 two rows above. The helper
keeps randomized outer margins and a central gap, adds20–39 and saturates
at255 (which the blend itself excludes). These accents can remain visible
when radial strength is zero. Kind13 makes up to three original cross-shaped
stars; its center uses stored float4.5 with byte wrapping before the binary64
2.8 ray multiplier. One bounded62,500-byte mutation buffer serves the worker,
so cached gradients stay immutable rather than accumulating old particles.
Unit/zoomed modified-mask blending and zero hot-frame allocations are checked.

Runtime62d274 is a64-bit visual LCG: state×015a00004e35+1 modulo2^64, returning
the high word masked to31bits. The Mac reproduces those arithmetic steps with
per-effect/frame seeds to keep redraw noise stable; it does not claim the same
process-global seed or random call sequence as Windows. Independent low/high
word checks include carry overflow. This generator is never used for credentials
or protocol-security challenges.

Byte products at5c0e18 (binary64 0.7) and5c0e28 (binary64 2.8) remain extended
until truncation on x87. Native integer-significand helpers preserve that result
without runtime big-number arithmetic:100×0.7 truncates to69, and5×2.8 to13,
where an intermediate binary64 multiply would round up. The8-bit input bounds
keep the exact product within61bits. Tests derive independent binary64 fractions
for every byte value; artifact`validation-1794015933453030000` passes five
suites/3077 comparisons including composed original-art accent/star scenes.
Private corrected recovery is under`.local/analysis/recharged-0459/glow-scanlines/`.


Persistent radial particles14/19/20/21 retain their independent byte-state
machines from6f6884/5c023c. Kind14 draws blinking points,19 draws five small
crosses,20 advances its course/vector counters and five three-ray particles,
and21 draws falling points. Their state advances at most once per painted100ms
tick; faster movement redraws reuse that frame, hidden emitters do not catch up,
and map re-entry resets state. Native periods, byte wrapping, assignment order
and initializer RNG consumption are preserved. A separate Python reference
models the original58-byte record and produces64 frame hashes across two sizes;
zero hot-frame allocations and all470 maps pass the native environment sweep.

Standalone kind22 follows5c2eec→5c1ec8: an uncapped one-row horizontal flare,
a19-pixel central gap, triangular strength, randomized one-in-three holes and
exclusive0/255 blending endpoints. It uses the explicit local actor's tile,
never a panned camera or another player, and is suppressed at Manhattan21.
Only distances0–4 modify strength, with the original intermediate float fade.
The native316/162 origin resolves to tile(-4,+1) for the one-row span. The
span reuses one1018-byte worker buffer. Unknown local identity suppresses this
player-dependent emitter in generic exports; the native frame worker supplies
its actual local ID. It does not introduce a guessed account or player.
`validation-1794017722302311000` passes nine suites/702054 cheap comparisons;
these include every byte-size flare profile and the existing native environment
regressions. Private corrected standalone call evidence is under
`.local/analysis/recharged-0459/standalone-verified/`.


Native noise emitters60/61/62 use the embedded828e24 header (240×20) and
828e28 texture. Build-time extraction verifies the complete0.4.59 executable
SHA256 before reading its PE section; generated proprietary bytes remain in
ignored intermediates and the app resource bundle, never committed source.
The native5bdf00 transpose has forty storage rows.60 scrolls horizontally;
61/62 scroll vertically in opposite directions and use independent brightness
counters with targets30–99. Single-subtraction noise offsets, float intensity,
edge fades, native anchor and blend endpoints follow450c/46c8/50e0/55a4.
The Mac retains bounded row spill inside the original texture. Undefined
vertical reads beyond the native transpose are transparent rather than copying
adjacent process memory. Per-effect samples remain stable within100ms; they
reproduce the generator arithmetic, not Windows's process-global RNG sequence.
Global speed follows5be600:1 through viewport20, then1 or2. One shared worker
alpha plane covers these emitters; repeated preparation allocates nothing.
The extractor does not change account data or start the official executable.


Beam kinds40/41 now use the original211×359 mask at7fd518. The corrected
six-argument5c63c0 reads the cropped transpose179×211, not a full rotation.
Their distinct393/186 and312/236 origins, distance0–20 float attenuation,
strength byte wrapping and one-in-five integer dimming follow3bb0/61b4/5a88.
Both include clipped/zoomed composition and zero hot preparation allocations.
`validation-1794018530797636000` passes eleven effect suites/702214 comparisons.
The texture decoder shares bounded header validation and retains its original
file buffer rather than copying the payload. Native packaging verifies both
extracted resources byte-for-byte before signing; the first audit caught and
fixed the resource target running after Apple's bundle-resource collection.


Standalone sprites23/25 use GFX003/13 (221×460). Constructor436a74 assigns the
surface owner at+14;4b5c1c allocates the +48 atlas and sets the meteor rectangle
(0,38)–(73,152). Kind25 chooses one of four43×57 cells via4b6c94, then draws
up to three additional copies ten pixels apart with successive quarter-opacity
reductions. The original5c7698 32-bit blend skips black and uses a256 divisor;
the shared explicit-strength sprite blend already has those semantics.
The record constructor6f6884 starts phase at RNG modulo60; kind23 waits RNG
modulo200, then advances10 to200 with a70–169 tick pause between cycles.
Kind25 initially waits one tick and advances2 to160 with its late descent and
trail rules. The float .02 fade retains truncation; meteor horizontal motion
uses the original extended constant at5c33a4. One state per emitter advances
only on an eligible100ms paint and is reset on map replacement. The atlas
shares the existing render worker's GFX003 decode. No per-tick image copies,
no extra archive, and no additional work for mobile artwork creation.


Core scenery on Mac now follows40e046–412663: Y rows, X columns, then the
verified tile stages. Raised,6/7 and drops precede primary objects; NPCs and
players precede5, the walls,10 and12. The wall9 branch addresses stored Y+1
from the current row, so its depth key is one row before its stored tile; this
is separate from its existing sprite anchor. Layer12 belongs to the core loop,
not the two final foreground loops (11 and13). Mobile retains its separate
prepared scenery order, with no additional desktop cache allocation.

412663 draws row2 emitters for currentY−1 after the current row's last column.
The Mac merges one marker per defined row into the reusable scene list and
looks up that row's prepared emitter array, without rescanning all emitters for
every row. Empty rows still receive their effect, and the final map row has no
Y+1 paint (470e8c reads the original zero-based maximum Y). Source atlas
occlusion fixtures compare the row effect against an independent combination
of early scenery, the glow, and later scenery. The single kind100 map record
has no branch in5bfcb8 and intentionally emits nothing.


Original5c5a88 fog30/32/33 and columns45/50–53 now use their own embedded
masks, extracted alongside the beam and noise planes from the verified PE.
Fog uses its distance fade, one-in-ten integer dimming and pulse attenuation;
columns scroll two rows per painted tick, taper the first20 rows, and share
the original50/51 texture. Native record phase starts at RNG modulo60. Noise
60–62 now shares that initialization rule. The compact emitter entry retains
only one optional state reference, and graphical planes share culling and one
bounded scratch buffer (largest original beam:75,749 bytes).

45/50 also run the original five-slot5c4ee8 splash state, including the rapid
kind50 variant's shorter vertical limit, cell selection and jitter. These
sprites use GFX003/13 and the5c8710 blend, which truncates each source and
destination channel half separately. Kinds55/59 are local rising water effects,
not weather. Their original width30/height120 region, staggered timers, ascent,
pop cells and5c6fc0 lighten blend follow4160/4974/4cac. Verified client cues
107–109 and116 use Manhattan attenuation (200 hundredths of a decibel per
tile), original pitch steps, and kind59's strict35-tile range. The render
worker publishes cues only on their first ambient tick, and the host plays
only an accepted frame's cues. Sound is neither replayed during faster redraws
nor inferred from an unknown listener. No audio file is reopened per render.

All shipped sparse graphical kinds with a5bfcb8 branch now have Mac
implementations. The source's one inert kind100 record stays inert. This
includes all five composition stages and original map/light/resource assets;
it does not establish pixel-exact Windows comparison of the separate scenery
anchors or live-server acceptance. Private verified sprite/audio evidence:
`.local/analysis/recharged-0459/splash-verified/`.

The original map music loader (45d530, with one-based 7959b4 string reads)
uses zero-based EMF offsets **110 and 111** for MIDI ID and control; **112–114**
hold three loop IDs, and the fourth runtime slot starts empty. Aeven selects
MIDI8/control0 and loops12/13/16. The earlier109/110 interpretation was wrong:
Ghidra's simplified constants omitted the cursor mutation at45dfdf. Actual
instructions call45d4b8 with the cursor address;45d4ec fixes EAX to1 and45d4fa
adds it through that address. Tracking the real cursor to stores45f1e0,
45f256,45f2cc,45f342 and45f3b8 establishes the five offsets above. This fixes
the client regression that interpreted Aeven's track8 as an off policy.
Corpus checks require every map's music policy to be0–6 and every nonzero
MIDI reference to resolve to a shipped track. 46efd8 chooses the nearest Manhattan
hotspot of tile kind 89–92 independently per slot, within 22 tiles exclusive.
430e68 targets `min(0,(26-distance)*volumePercent*2-4500)` hundredths of a dB;
43110c/431130 use -4600 to stop and step by 200 normally or 600 when stopping.
The Mac mixes from accepted player positions and sleeps once levels settle.
Offline checks cover 101 shipped maps and 38 distinct original loop WAVs.

The sparse timed-object rows are decoded at 46141a–461864 into the 20-byte
records searched by 46e3b8. They are separate from player-deployed traps.
Raw 27/19 sets the phase and arms eight nominal 100 ms ticks (52b0ae–52b1a4,
40b3fc, 45b768). 788f84 determines repeated and mirrored phase windows.
46e518 plays only the loudest eligible sound per kind per packet, at
-1000 minus 160 hundredths of a dB per tile, strictly above -3000.
Kinds one and three use original client waves 127 and 126; other supported
kinds use 36. Mode one requires a player with positive ID at the tile for sound (5b7a54, the
player manager at MainForm+400; it is not resource stock).
40f5bd–40f6c0 separately gates layer 4 object art: mode zero can stay
visible across a continuing phase, mode one needs both a pulse and a
player at the tile, and modes two and three check player occupancy. The Mac attaches
this metadata only to affected prepared desktop objects; packet validation
and audio draining use the existing bounded queue. Offline checks cover
1,543 shipped records across 15 maps and an original-art reveal/expiry
fixture. Timings are nominal; Windows display and audio timing still need
direct comparison.

Mac Guild Master deposit, ownership transfer, member removal, rank assignment,
founder registration and fee review now use bounded original-art forms rather
than system alerts. The typed session operations above retain authority,
exactly-once submission and receipt reconciliation. Rank assignment also uses
the session's permission predicate for its enabled state. Registration and
payment remain distinct forms; closing a superseded fee review does not accept
or decline it. Inputs scroll independently of the fixed dismissal control.
Offline previews exercise invalid/valid entry, changing wallets, protected
members, tag/name validation and normal/compact/scrolled layouts. These
synthetic UI checks make no guild changes.

Rain sound follows 7103bc →710a00 →42fd60 →42fcd4 →425d58. Only weather kind7
plays the original intensity0–3 WAV. The date-fraction constant at710a5c is
exactly1300ms. Windows also rolls once per weather tick for a thunder
cue at `71048e–7104b1`. The roll is one in `30 − 5 × level`, with
client WAV 131, 132, or 133 selected on success. The Mac uses that
100 ms roll independently of the steady rain clip. It does not model
the Windows splash-pool saturation gate for the roll. Sampling uses
the existing session tick and the background sound
worker; late ticks never replay missed samples. Snow and frost stay silent.
Map changes and background scenes suppress sampling. Four original weather
WAVs are included in the Mac bundle.

The trap phase latch is session-owned. In788f84, mirrored special-case returns
leave the existing continuation flag untouched; the regular branch sets it
only when both this and the following phase are inside a nonempty window.
The Mac preserves that distinction in MapTrapPhaseClock and publishes a new
immutable tile set only when it changes. It never modifies cached map geometry.
Only occupancy-dependent traps scan the received player list. Ambient loops
receive a null listener during map loading so the old map fades out.
Focused post-correction checks pass five suites/2,034 comparisons. The wider
pre-correction offline run passed205 suites/1,103,926 comparisons; the later
player-occupancy/latch changes are covered by the focused checks, not claimed
as part of that earlier run.

Transport eligibility now follows the original item-publication index:
6625e0,402–403 stores type43 items under their effect target, and66391c looks
up the current service mode, normalizing values outside1–9 to1.
707161–70719e passes that published item ID to671b1c, which sums its bag
quantities. No service title or particular origin/destination map participates
in the payment decision. 706e70 rejects mode5 separately, including free
options, before opening the travel confirmation. The native client and
playtest now attach the resolved ticket metadata to each validated listing;
the UI displays the actual ticket name and missing-ticket reason. There is
no guessed Eon payment or new travel packet. Original747/748/749 mappings and
a synthetic additional mode, duplicate publication precedence, split ticket
stacks and missing metadata are checked offline.

Guild profile and member-list receipts now update a native scrollable profile
with the original pixel font. The existing founder/date/bank/level fields,
all member activity rows, description and numbered rank titles are preserved.
Same-guild updates retain scrolling; identical snapshots allocate nothing.
Help now uses a native page with the original pixel font and parses only the
selected EHF topic. Five fixture visits parse three unique topics; global
chat consent is still owned by its explicit button. The Upcoming Events
board retains GFX002/52 and reuses visible rows; the 512-entry fixture
reaches the final row with at most seven visible cells. Guild operations remain bound to typed session snapshots;
converting the display does not grant permissions or mutate membership.
Native guild-form regression covers twelve normal/compact/scrolled pages.
Current transport loopback also verifies a renamed service, a publication
mode7 ticket, mode5 refusal, exact offered choice/session serialization and
one boarding write without speculative ticket consumption.


### Fishing activation, receipts and presentation

The current official `6c2c94` effect18 route uses the player’s standing tile,
accepts map types50–53 and requires an equipped subtype17 fishing rod.
`4ff654` sends raw1/62 with const1,X,Y. The ordinary held-attack path
`4e5900→4ff298` sends raw36/62,const1 only while fishing and native event<2;
it reserves event2 before writing. Standing uses the existing posture route.

The raw62 reader at52594e..526dd8 supplies local start28, nearby start16,
catch2, nearby catch15, reel result36, nearby reel17 and stop29/35. Catch2
contains a10-byte descriptor, quantity3, weight2 and lift1. Odd parity of the
three reel-result bytes starts event1; it is not a CAPTCHA challenge. Only the
catch receipt credits inventory. Overweight35 includes actor2,weight2,capacity2.
The appearance reader at50ad60/50af1f passes bit32 to5b6164 parameter33,
independently of floor/chair bits8/16, so existing fishers are visible on entry.

The original gfx003/5 atlas is160×87;6f1b0c defines four rod crops and449224
selects9×42 float cells every10pixels.5ac468 advances idle dips, ripples,
reel and catch frames on100ms actor ticks.6f4048 supplies the direction offsets,
catch lift and ticks4..24 reward-icon arc. Mac normalization uses the
floor top-left (278,134) from 40cd60/40cd89 and the (310,102) actor origin
at 6f3040, including its +18 X for directions 2 and 3. The float offsets
from the resulting floor center are (-45,-30), (-45,-66), (33,-66) and
(33,-30). Direction 3 has a distinct rod correction at 6f41da–6f4201.
The four-direction fixtures verify coordinates and render the original atlas. The viewport-owned clock is bounded and never reels or awards
anything. Original client sounds13/90/123 are used;90 preserves the22000–22900Hz
four-way variation recovered from430b4c. Server start, catch, stop, standing,
scene replacement and authoritative refresh reconcile local pending state.
Unconfirmed writes expire without replay; neither a timeout nor a displayed
fish fabricates a reward. Synthetic session, virtual-time recovery, publication
and four-direction original-art checks cover this implementation; no game account
was accessed.

### Respawn registration

The current EMF loader advances its one-based cursor through a helper at
45dfdf before reading the spawnpoint in 45f41d–45f53a. The zero-based header
bytes are 125 (ID), 126 (X), and 127 (Y); an ID of zero means no point.
Aeven's distributed map decodes point 2 at (30,41). The Windows input paths
at 4addcc and 4ea494 open the offer by click and on entry to the tile.

507f48 sends raw 5/47 with a two-byte point ID, unlike the one-byte
`#spawnpoint` inquiry. Raw 6/47 carries the ID at byte offset 2 (width two),
the current-point flag at 4, the fee at 5 (width three), and the title at 8.
A zero at offset 0 starts the discovery display in 719ab0; 4e4244 shows
label 644 during that state. 719a48 counts down 20 times, once every
20 ticks of the 5 ms timer (40b3fc and 4071e4). The Mac swaps the notice
for registration details after two seconds using one native timer.
The review at 719bdc and the acceptance branch at 4a531f call 507fcc, which
sends raw 11/47 with the same two-byte point ID. The raw 11/47 reply at
53e55f reads the authoritative Eon balance at offset 4 (width four) and marks
the point current. Raw 21/47 is an unrelated town citizenship reply.

The Mac card uses the original GFX002/60 background (also used by the
Jukebox). Its review requires explicit approval of the same offer, validates the
map context and wallet again before dispatch, and neither deducts a predicted
fee nor retries an unconfirmed registration. Synthetic tests cover opening,
cancellation, fee and current-point restrictions, stale context, mismatched
IDs and the server wallet receipt.

### Desktop well, contacts, and Lucky Charm windows

The Mac well opens from the current tile type 64. The official well sequence
uses raw 28/61 for opening (5083e4), 14/61 to request filling (5084b0), and
33/61 for completion (5085c4); dispatch 524237 provides the title, approval
and inventory result. At 717954 the container filter is EIF subtype 26.
The Mac window uses GFX002/75 and defers the request until an owned empty
container is selected and Fill is confirmed. Closing the choice window
does not start filling. The legacy direct flow remains available to other
callers.

The Contacts window uses GFX002/52 (4370e8) and reuses visible list rows.
Import adds the confirmed names; the Windows bulk replacement sequence
at 69062a begins by clearing both lists, so that sequence is not used for
additive import. Lucky Charm uses the original GFX002/84 and /83 card and
picker (436d3c, 73a100, 4c568c, 73b678). Its high-charge replacement still
requires explicit approval against the current server snapshot.

### Desktop entry menu and Guild Master window lifetime

The main menu uses the original GFX001/13 four-row action sheet (Account,
Play Game, Credits, Exit Game), GFX001/30 background and GFX001/41
illustration, composed in the original 640×480 logical space. The desktop
click dispatcher is at 49a5fc; the Play Game branch is 4b5538. The Mac retains
native secure fields and account forms beneath that menu. It reads remembered
sign-in only after Play Game. Credits are shown locally using the attributions
recovered from 441870 with the 4f7118 string transform. The native offline
preview exercises Credits dismissal, Account and Play navigation without
reading stored sign-in or opening a socket.

Guild Master raw 29/68 (544632–5446d3) resets the window to its welcome page
for a zero flag and closes it otherwise. Reset discards the current profile
and reviews while retaining the active visit; close invalidates the visit.
Neither outcome changes membership or replays a transaction. The native
window also closes its descendant reviews when its visit disappears.

### Arena scoreboard presentation

The passive Mac overlay uses the original 185×189 GFX003/17 atlas. It
separates numeric and percentage modes, using the team banners, VS glyph,
single-digit cells, trophy, repeating 185×17 player rows and opposing meter
fills recovered at 71a2e4, 71b0d8, 71a74c and 71b26c. Larger scores use the
same pixel typeface rather than indexing beyond the digit atlas. Roster rows
are reused when the roster shrinks and expands. Identical display data with a
renewed expiry retains the same roster reference and does not rebuild its
view state. No scoreboard presentation
captures movement, writes commands or changes an event outcome.

Windows 71ad4c sets a ten-count per-team flash on point changes, with
100 ms ticks from 71b1bc. 71b170 selects the 10×10 arrow at atlas X174,
and 71b26c shows it when the remaining counter modulo four is 2 or 3.
Mac animates opacity on the existing layer. Percentage values and roster
headcounts do not generate point flashes. 71add4 ranks roster entries by
points within each team and keeps equal-ranked rows stable. Percentage fills
use the three GFX003/17 rows selected by 71a74c at 100 ms intervals and
reach 133 pixels at full scale (float constant at 71b950, truncated by
62cc14). The Mac
compositor animates the existing fill layers and stops when the overlay
hides. The waypoint card uses the Close-left, Register-right hit regions
from 719f54.

### Map channel directory and switching

The top HUD selector at 6b859c invokes 500390 (raw 1/43, encoded char 1).
551637 handles the raw 30/43 reply as FF-separated fields. Its four-byte
header supplies the additional-section flag, current channel, and cooldown
seconds. Public and private groups each contain records of a two-byte
channel number and a one-byte status. The optional third group describes
the existing private channel. The private footer offers creation when
that group is empty. Confirmation mode 56 at 4a69fc sends raw 13/43 with
encoded char 1, while mode 57 uses the existing private channel's ID.
Raw 2/43 provides a terminal refusal code and closes the directory.
Raw 16/43 sets the channel type in 6b89e0. The original HUD uses the
6×6 cells at X335 + type×6, Y44 in GFX002/58 (44795c and 4557a4).
700de8 rejects the current channel and, for ordinary
players, status 2. 500744 sends raw 16/43 with one encoded channel char.
The Mac uses explicit confirmation, checks that the row still belongs to the
current directory, and leaves scene replacement to the existing server
transition. A sent switch never predicts a channel or retries automatically.
The four decoded aliases #here, #chan, #ch and #pc call 50021c with FF
on raw 31/43. The same action replies with four shorts, FF and player
names. The Windows display uses the second short for channel and the third
and fourth for coordinates. The Mac matches the reply to a request from the
current scene and renders the reported names in the location window. The
separate #loc and #location commands at 48a512 display local map ID and
confirmed coordinates without a network request.

### Entry news

Windows 5a0f0b–5a0fd5 decodes raw 17/7 as up to eight FF-separated news
entries and stores them in Ctrl_news. At world-entry completion, 598397
checks whether any entries exist before choosing the opening screen. The
Mac retains early news until world entry and uses a scrollable Continue
panel. The world handshake retains its normal confirmation timing.

### Desktop function-key hotbar

The input loop at 47c210 polls DirectInput function codes 3b–44. Calls
47cfb4–47d6ef invoke hotkey controller 6c089c with columns 0–9 and row 0
or 1. Either Shift or the left Alt key selects row 1. With no binding,
6c0a08 loads EDS label 301 and no skill panel opens. The Mac presents ten
columns in both the Skills and floating hotbars, maps Shift and Option
to the alternate row and retains the existing F1–F8 storage keys for both
rows. F11 and F12 remain independent. Keypad decimal sends emote 10, matching
47d9c5. Keypad zero remains emote 14. The offline native preview checks
the key mapping and grid without capturing physical macOS keyboard input.

HotkeyNotifications is read into configuration byte +4b at 47669a. The
notification controller checks it through 47780c before displaying item
or skill feedback at 6eeae8. The initializer at 42882c uses (20,20). The
Mac reproduces the optional icon and selection name with an independent
800 ms native notice, so it does not replace quest or combat messages.

### Banker locker upgrades

The original banker uses GFX002/88, 272×252, initially at (185,35).
The raw 28/63 opening at `54484f–544bac` supplies two bank balances,
locker usage and both upgrade levels. The Locker tab shows capacity
`1,000 + 1,000 × level` and slots `25 + 5 × level` (`4d1d44`).
The next-level prices come from `68ce1c` and `68cea4`.

The confirmations at `4a67fe` and `4a6884` call the respective builders
`5087a4` and `5086d8`. Both send raw 18/65 with two encoded one-byte
numbers, the upgrade kind (capacity 0, slots 1) and the current level.
The raw 18/65 receipt at `555283–5556be` returns wallet4, capacity level1
and slot level1. The Mac reviews the cost before sending, invalidates a
stale review, and reconciles both levels and the wallet before applying
the result. An ambiguous receipt leaves the upgrade and wallet
unmodified locally and disables further spending pending a fresh session.
The native proof uses `--hud-preview --bank-preview --bank-locker-proof`.

The bank's second currency is item 2 (Gold in the shipped catalog),
as shown by the wallet reads at `4d23f6` and `4d2484`. Its transfer
uses the ordinary bank context, an encoded currency selector of 2
and the amount. Raw 2/63 returns the selected currency and wallet,
then both bank balances. Mac Gold transfers leave the Eon stack and
bank balance unchanged, and validate the selected Gold stack and
balance before applying the receipt.

### Equipment receipts and replacement latency

The session dispatches at most one equipment mutation at a time. Each
accepted intent is revalidated against the scene, slot and bag when sent.
The client waits at least 500 ms between writes, including when receipts
arrive immediately. This is a client pacing policy. The server's minimum
interval has not been measured. The receipt deadline starts at dispatch.

The client retains the eight most recent validated receipts. An exact
duplicate is ignored when it targets a different operation. Current-target
receipts still undergo full validation. A stale paperdoll response cannot
replace equipped descriptors while a matching confirmation is pending.

The current family 53 handler (`51be22`, raw 12/17/21) applies the
acknowledged descriptor and appearance to the local equipment slots.
The shared client now settles the addressed slot from the validated
receipt when the exact descriptor, scene, mode, sublocation, inventory
delta and accompanying gear appearance agree. It keeps the profile
and appearance verification path for incomplete receipts. If an own
paperdoll with combat stats is cached, its stats still refresh without
blocking the completed slot change.

Ordinary replacement uses the swap receipt to reconcile the new slot
and the displaced descriptor together. Offline tests cover weapon and
shield swaps, rapid equip and unequip, a receipt delayed across two
other transactions, and validation of mismatched receipts. Every
accepted operation writes once. Live timing remains to be verified.

### Transport board

The transport controller starts at (49,15) in `7060c8` and loads
GFX002/52 through `7062c4 → 436e88`. The renderer at `4bf6a4`
draws three 64-pixel rows. `7063d8` selects GFX032 and loads the
first option short plus 100 as its banner resource. The Mac uses that
short for artwork only and keeps the verified option index, ticket
and server receipt handling. Clicking an eligible row opens the
fare review. The synthetic native preview draws the shipped banner
and confirms exactly one boarding only after affirmative review.

### Storage and report presentation

The shared chest loader at `4374a0` uses GFX002/51, and the drawer
renderer at `4b92e0` uses 37-pixel list rows. The personal locker
loader at `43726c` uses GFX002/81, with five columns on a 57×37 grid
(`4bba0c`). The Mac uses these assets and positions, retaining the
existing exact-item transfer guards, quantity review, and read-only
remote locker behavior. Native storage previews use synthetic stacks.

The original memo uses GFX002/52 (`6cff64`, `4c0788`) and twelve
16-pixel text rows (`4dcb88`). The Mac uses that frame and a scrollable,
selectable report for nearby players, kill status, reputation and the
readme. The native 512-row proof reached and rendered the last row.

### Notice board and trainer windows

The notice board starts at (77,16) in `6b90d8`. The loader at
`43709c` uses GFX002 resource 159, and `6b8f4c` selects one of
its two 484×290 panes. `4c34dc` selects list or post mode, with
a 16-pixel list pitch. The Mac uses both panes and retains native
scrolling, the checked composer and the explicit delete review.
The opening and read responses use raw28/25 and raw16/25 at
`54d9c8`. The open, read, post and delete builders use raw
28, 15, 13 and 21 of family25, respectively. Both dialects
pass the synthetic authoring and deletion fixtures.

The trainer listing title is the string after context2 in
`5298c8–529a18`. The original window uses GFX002/52 and
37-pixel offer rows. Its second landing action prompts with EDS
dialog127 (`6ca77b–6ca7c7`), which asks for the full name of a
skill to forget permanently. The Windows client resolves that
name to a learned ID before calling `502124`: raw21/17,
context4 and skill2. The same raw header in the server direction
carries only the removed skill short (`529728–529862`).
The Mac revalidates the selected learned skill and active trainer
before sending one reviewed request. A matching receipt updates
only the addressed skill. Timeout invalidates the local roster
and requires a refresh, while leaving inventory available. No
live skill removal was used for validation.

### Desktop inventory drops and map shadows

Inventory mouse release `4b3094` forwards exact item data to the
trade offer handler `67f0b0`, shared chest handler `681a44`,
personal locker handler `68dccc`, and auction item-transfer
handler `744074`. The auction sell-mode target is the 65×67
rectangle at (25,58) relative to its board. The Mac opens the bag
beneath these panels and passes pointer input through to its grid
while the panel is ready. A drop enters the existing amount or price
review. The partner's offer is excluded, chest withdrawal uses the
whole stack, and remote lockers remain read-only. Offline Mac
previews cover view hit-testing, drop routing and review cancellation
using synthetic items. These checks do not simulate physical mouse
gestures or live transfers.

`476910–476963` reads the shipped ShowShadows option into config
offset BD, and menu command D4 toggles that field through `4774e8`.
The renderer at `40d6b3` checks it before drawing the map shadow
pass. The Mac stores the setting locally, defaults to on, and skips
layer1 when off. The exact-pixel fixture compares the disabled render
with the same map lacking only its shadow layer.

### Desktop chat and audio preferences

Raw40/28 whispers use client WAV009 at `52deec–52df06`.
Raw53/28 Guide and raw1/28 guild messages use client WAV029
at `52e433–52e44d` and `52ef84–52ef9f`. The original personal
and guild toggles read separate flags at `477760` and `47776c`.
The Mac audio controls independently gate personal alerts, guild
alerts and instrument playback. Ignored and refused messages are
silent. Synthetic wire fixtures and a native control preview pass.

HearWhisper values 0, 1 and 2 are Off, Everyone and Friends.
The Windows branch at `52dd1c–52de98` checks the friend list in
mode 2 and uses `4fd0b0` to send raw23/27 with the sender's name.
The Mac defaults to the shipped mode 2. It sends at most one
validated refusal per second and waits for a known friends snapshot.
The iPhone keeps its existing reception behavior.

The NpcSounds setting is read by both `42f724` (walk WAV)
and `42f8e4` (death WAV), via getter `477778`. The Mac
retains the stored footsteps preference under its existing key
and applies it to both verified NPC sound banks. Attack sounds
remain separate.

### Desktop experience and vital readouts

The shipped `ExpBar` default is 0. Configuration getter `477818` selects
the formatting branches at `455cb4–4562d5`: prefixed TNL, bare TNL,
TNL with progress percentage, raw XP, or compact XP with bare TNL.
The percentage is the truncated completed fraction (`5bd7c6–5bd81d`).
The combined format uses the original abbreviation ranges and precision
from `40158c`. The Mac exposes the five formats in More and persists the
choice independently of iPhone.

The shipped HP, TP, SP and XP dropdowns default to on change. The
`5bd070`, `5bd168`, `5bd260` and `5bd628` update paths open for 14 ticks
on a change (only gains for XP). Clicks at `6b8660` toggle the individual
readout for 40 ticks. The countdown at `6b87d4` runs every twentieth
5 ms timer event (`4071e4`, `40b3fc`). The Mac approximates the nominal
1.4 and 4 second durations with one wakeup timer shared by all four bars.
The Mac exposes all three individual `DropBarHp/Tp/Sp/Exp` settings
from the official configuration (click only, on change, always). The
global toggle follows menu command `B9` at `40887e–40895c`: if any
readout is always shown, set all to on change. Otherwise set all to
always. The Mac uses its existing HUD scale and text style.

The status field at the right of the Windows footer cycles through local
clock, session timer, bag weight, map and position, TNL and latency
(`4182xx–418ab2`, click `458279–4582e6`). Menu command `64` resets the
elapsed timer via `4087c5–4087d7`. The Mac exposes these through the footer
and More, with periodic updates only in the clock, timer and latency modes.

Windows sends the background latency sample every 2 seconds
(`40b4ae`, `42a266`, `5bdb28`). Builder `509738` emits raw `232/3`
with the previous latency as an EO short clamped to 1–30,000. Receipt
`50a5ad` accepts raw `233/3`. The Mac requests it only while the latency
readout is selected, waits for the outstanding receipt before sending
another, and saturates the displayed pending value at the original
`>2000ms.` label. This is distinct from the interactive #ping exchange
(raw `231/3` and `232/3`) and does not produce a chat line. Offline
coverage confirms the outbound bytes, matching response, prior-sample
payload, interval and delayed receipt. There is no live acceptance claim.

### Ground drop notices

Raw `14/14` uses the existing descriptor-first ground drop format.
The optional owner short follows the 17-byte drop record
(`51e3b3–51e415`). The Windows notice adds “for” the resolved owner,
or “by” for the extended trailer, and always retains the local player's
notice. The `ShowAllDrops` getter (`477b10`) gates notices for other
players at `51e79f–51e804`, independently of ground-item state. Mac
More exposes the original default-on preference. The offline fixture
checks both visibility settings, missing owner names, duplicate ground
updates, and malformed owner metadata without poisoning the drop.

The original system-message path at `4f0030` copies messages into Local
only when `SystemToLocalChat` is enabled (`477ba0`, menu command `D6`).
The constructor at `472bbc` defaults it off. Mac exposes the separate
read-only system log as a chat tab, with the original optional Local
mirroring. This is a local presentation choice and sends no packet.

### Desktop speech and tile cursor

Windows speech builds a rounded rectangle and five-pixel pointer at
`5c9940`; the composite at `5c9f3c` uses a fill alpha of 160 and
opaque dark text and outline. The optional name occupies a separate
row. The name colors for player, NPC and group use the shipped
`DefaultColor=5`, `NpcColor=4` and `GroupColor=2` palettes
(`52e8cb`, `63db40`, `52dbd2`). The Mac builds this surface with
the existing cached pixel font and checks cache reuse on movement.
Exact Windows font rasterization and pixel comparison remain open.

The default-on grid cursor getter is `477c90`, toggled by menu command
`C4`. The terrain pass at `40e8ad–40eaf3` uses three 64×32 frames
from the first row of GFX003 bitmap44, with a 65px pitch (`44753c`).
It checks ground items first, then occupied or restricted tiles, then
ordinary walkable ground. The Mac uses the same sprites and tile
projection in a lightweight overlay updated from the displayed camera.

The NPC speech path at `63d028–63d090` logs a Local line if
`NpcTalkToChat` is enabled, if the packet explicitly requests logging,
or if the NPC is a priest (type12). These decisions are separate from
the balloon. The Mac exposes the original default-off preference
(getter `477b70`, menu `D8`), keeping explicit and priest notices.
`ChatTimestamps` (getter `477b80`, menu `10F`) stamps each new line
with the local clock followed by a colon. The Mac retains the time
on the in-memory chat entry, so existing lines and unknown server
backfill times stay unchanged when the preference is toggled.

The Windows bundle placement loop (`6708ac`) tests existing X, Y and
page coordinates before reserving each reward. It searches 17 columns
by four rows on each of three pages. The Mac bag now uses those same
bounds and preserves existing valid positions through inventory changes
and page moves. Bounty Pack preflight reads the presented bag positions
for that exact snapshot. Inconsistent overflow stacks remain accessible
for inspection and transfers but are excluded from capacity. Synthetic
tests distinguish fragmented from repacked layouts, and the native bag
fixture checks paging and the bottom-right slot. Live reward ordering
and exact Windows bag appearance remain separate checks.

The official chat transcript is opt-in. The config defaults at `472bbc`
set `LogChat` off and name `chatlog.txt`. Menu command `110` updates the
active writer at `4090e2–409129`. The display append paths at `4f071a`,
`4f107f` and `4f1a7c` call the same writer (`709a58`), which adds the
local date and time and the channel tags stored at `870d9f`.
The Mac offers the opt-in in More and appends UTF-8 in the app's local
data directory under `EndlessApple/Logs/chatlog.txt`, using a bounded
background writer. It logs new accepted messages and completed local
socket writes once, including whispers while enabled. It omits
historical backfill and administrative command text, and skips delivery
echoes. The Mac uses explicit tags for channels outside the four
original tag formats.

The official item hover path uses the tooltip composer (including
`67c158` to `6e1ed8`) and size routine `6ec4f8`. Its
`ExtendedTooltip` setting defaults on, is read by `4777f4`, and
is toggled by menu command `BD` at `408989–4089b5`. The Mac bag
shows the item name and current stack amount under the pointer.
The paperdoll uses the same tooltip surface for the slot's confirmed
descriptor, including remote read-only equipment and cosmetic slots.
Extended mode adds available local EIF weight, stats and restrictions.
The tooltip is a non-interactive native overlay and performs no
server lookup. The Mac presentation uses its own HUD typography.

The item parser stores EIF numeric 68 as weight at item offset 0x5a
(`6631b1–6631b9`) and numeric 69 as range at item offset 0x5c
(`6631c0–6631c8`). The bag weight accessor at `66483c` uses 0x5a.
The subtype-3 attack visual at `5adafd` uses 0x5c. The shared renderer
previously supplied weight as beam length. The independent fields now
drive the bag tooltip and local beam visual respectively. Server trace
packets and targeting rules are unchanged.

The 0.4.59 appearance branch reads the low nibble of the twelfth
actor byte (`50adef–50ae65`, pushed at `50af13`) into the beam style
field (`5b6164`, actor +0x1a8). The subtype-3 local beam passes this
to `46ce18` and the draw routine `4b68d0` clamps to style 2.
The actor tick loops over the roster (`5ac468`) and starts the
effect on the first attack tick (`5ad964–5adb24`), so the same
appearance and range apply to received remote swings. The shared
client schedules these visuals with the local swing path and
deduplicates identical server traces. Damage, targeting, and server-reported beam
geometry remain server-owned.

The optional bag element glyph uses the publication's low decimal
digit at numeric offset 13 (`662ef6–662f1d`). In `6e2411–6e2447`, a positive
publication element takes precedence. For zero, the tooltip uses its item-specific
value: `672bdb–672ca9` subtracts one from descriptor byte six (zero-based) and
extracts the low two bits. `67350c` encodes the same field in the internal variant
string and `6733af/6e204b` restores it for display. The original image is the
7 × 9 crop at (120 + 8 × element, 38) in GFX002/70 (`43793d`, `448f70`,
`446f38`). Elemental Icons defaults on. The Mac extended bag tooltip follows
this precedence, and the complete original descriptor remains the action identity.
Windows typography and geometry still differ from the native tooltip.

The desktop speech name palette table at `5c9940` supplies seven
COLORREF values. The Mac allows individual player, NPC and group
choices while retaining the shipped defaults. A hidden name shares
the same raster regardless of its color setting.

Windows `CraftWarnings` is on by default. On a craft review the
`6f7864–6f7ab4` path compares the character gender with the type-12
or type-22 output's gender metadata. `6630f3–6630fb` reads that EIF
byte from numeric offset 50. The Mac workbench shows the mismatch
on first activation and requires another explicit activation to craft.
Back or Escape returns to the recipe review. The existing inventory,
ingredient and session checks still guard the actual craft request.

### Incoming interaction preference

The official `Interaction` option defaults on in setup.ini. Its getter
`477b20` gates new raw1/51 party invitations at `53185f–531880` and
raw1/60 trade invitations at `5397ec–539817`. Mac More exposes the same
admission preference for new prompts. The setting is local and sends no
reply for a suppressed invitation. Existing party/trade receipts and
already accepted requests still reconcile through their normal handlers.

### Chat filter investigation

The Windows client loads the base filter from `data/data/dat001.eds` via
`0x635f39` / `0x63623c` and `0x634c88` (mode 2). The shipped EDS 5.2
file contains a two-byte EO count, then 20 length-prefixed strings.
A second two-byte count starts at file offset 197. Its 484 entries each
contain four length-prefixed strings and consume the remainder of the
6,121-byte file exactly. Lengths use EO chars. Text uses the backwards
difference transform at `0x636028`, also used by the dialog catalog.
`0x6357c8` places the three rule fields in the filter lists for each level
greater than the first field's parsed level. The separate mode 3 reader at `0x6374e1` and `0x637553` loads localized
dialog and interface text, independently of the base chat rules.

Raw action 55 / family 28 passes the low decimal digit of its first EO
char to `0x634bb0` at `0x52d425`. The effective level is the greater of
this server floor and the local setting, capped at 3. The Windows
routine at `0x6361d0` handles repeated-character suppression, matches
and replacement. The fuzzy scanner at `0x636d94` skips punctuation and
counts spaces, digits and letters toward its gap budget. Three-character
fuzzy rules require a zero counted gap. The literal short-word path
checks the first occurrence against its enclosing word. The comparison
text folds ASCII uppercase only (`0x60b8a0`); rule text stays as published.

The Mac now loads the original base table and applies the
rules to displayed chat, retained global history and player speech.
Off, Standard and Strict map to desktop levels 0, 1 and 3. The raw
message is retained separately for outgoing echo and history matching.
The server floor takes effect on new lines even when the local setting
is Off. The base table fields are pattern, replacement, level and an
auxiliary field. The stored level is exclusive, so 0 applies at level 1
and above. The three-char settings packet carries the replacement mode in the tens
digit of the first char modulo 50, the match mode in its quotient by 50,
and the gap budget in the second char. The Mac applies these modes and
bounds repeated symbols and replacements. The third char requests a
settings notice. Exact Windows edge-case/channel comparisons remain open.

Windows setup language indices 0–3 select EDS 5.4 files dat002–dat005.
The Mac uses these tables for native game dialogs and labels on world
entry, with English fallback if the selected table is unavailable.
Mac-specific navigation and status text currently remains English.


### Server sounds and NPC alerts

Windows 52c285 routes raw 27/70 to the client, custom, NPC, effect or voice
WAV bank. The payload has a bank byte and sound short, with optional X/Y and
pitch. 431478 applies Manhattan attenuation and 430b4c uses 22,000 Hz plus
100 times the pitch byte. The Mac uses the shared bounded scene audio queue
and plays each accepted receipt once. The two original NPC and voice banks
are bundled. Malformed or unknown variants are skipped.

Raw 52/46 at 5171e5 sets an NPC alert kind and may supply coordinates and a
fallback sound. ENF numeric byte 18 overrides the fallback when present
(683539–683541). The positional cue has a minimum volume of −14 dB at
517510. The six-tick indicator arms on the next actor tick and alternates the
original GFX003/2 frames selected by 6f5b70. An active speech or hit overlay
takes priority. Ordinary quest markers and NPC posture use separate state.

ENF byte 19 supplies the idle call at 683548. The NPC manager rolls one in
80 at 63b72b after the shared cooldown. The short reset is 20–49 eligible NPC
updates and the long reset is 200. The Mac samples once per existing 100 ms
actor tick and discards the old cooldown on map change. The existing NPC
sound preference controls scheduling and playback.

The raw 33/46 collection/removal receipt has an NPC short, X/Y and an extra
sound byte. Windows 517936–517a10 plays the definition's sound from ENF byte
17 and the optional supplemental cue before removing the instance. The Mac
handles the receipt independently of inventory awards.

Windows 63ce08 applies the NPC speech mode before generating either a
balloon or a Local chat line. ENF byte 46 feeds that mode at 683715.
Mode 1 suppresses speech and mode 2 requires at most two Manhattan tiles.

### Unattributed NPC health and death

Windows NPC family 46, raw action 8 (517cad–517e7d), reads repeated
four-byte records: instance short, HP percent char, and damage char.
It queues ordinary numeric damage only when the damage char is nonzero,
and activates the HP meter independently for four actor ticks
(63c9ec–63caa6 and 63afe1–63b04b). The Mac applies the health immediately
and schedules the meter expiry on the matching tick boundary. These
records carry no attacker, kill flag, or reward.

Raw action 22 (517ac9–517bb6) marks NPCs dead by repeated instance short.
Raw action 35 (517a21–517ab0) marks visible NPCs dead by definition short.
Both use the existing death presentation and release collision immediately.
Neither sets the combat defeat flag checked by the boss meter (63c59c,
63c5e4, 6ee7ac).
Duplicate notifications leave the original fade and sound deadlines intact.
On Mac, the counter begins at 14 and decrements on the shared 100ms actor
tick (40b51b → 63b4b7). At 10 or more the sprite is opaque. At 9 down to
1 its opacity is `counter × 25 + 1`, and at zero the body is skipped
(410ede, 410fca–410ff8). The death cue plays before the decrement at
counter 8 (63b4c7) with up to 4.9 kHz of upward pitch variation
(63b584–63b5a0, 430b4c). The existing mobile fade is independent.

Raw NPC action 23 (518033–5180ff) reads repeated instance shorts for an
existing boss meter. 6ee710 starts a four-tick flash. The meter retains
the current HP and uses alternate GFX003/11 fill rows and the 55×10
GFX003/42 marker at x166, y0 (6ee198, 4467c8). The 100ms boss timer
(40b64a → 40bb7e → 6ee0f4) moves the marker one pixel per tick, then
restores the normal row. An unknown instance does not create a meter.

Raw NPC action 231 (517e83–518030) addresses an instance with a repeat
count and audible-impact flag. 63aae2–63aba5 emits the marked impacts
every three 100ms actor ticks. 459c7c, 4572b8 and 40c10e consume a five-pixel
vertical displacement on the next paint while 42f544 plays client sound
70. The Mac associates pending repeats with the instance's map presence
and allows a 40ms presentation window for each paint. Map replacement
clears pending repeats and their viewport offset.

Mac NPC attack poses use the same actor clock. 516173 and 516c9d call
63ccf0 to queue the pose. 63adb9–63aeca advances its counter from -1 to
0 on the first tick, plays the configured attack cue (or client 10) at
1, and clears after 3. 6f5111–6f5138 selects the first graphic at 0 and
holds contact art for counters 1–3. The Mac queues only presentation
audio at contact. Authoritative player and NPC damage still applies when
the packet arrives. Pending audio is discarded if the NPC disappears,
dies, or loses the attack pose before contact.

Raw NPC action 12 (516184 → 63cc8c) turns one existing NPC in place from
instance short and facing char. It does not advance the NPC movement
clock or start a swing.

The ENF visibility/speech mode at numeric byte 46 is also used by the
Windows renderer (683715 → 41104f–4111c4). Mode 1 hides the idle body.
Mode 2 hides it beyond two Manhattan tiles, and mode 3 fades it by
ten percentage points per tile to a floor of 30%, with a one-in-ten
75% flicker. An active attack or scene pose overrides the distance mask.
The retained publications use mode 2 for Tinka and Tovi and mode 3 for
the seven shade NPCs. Mac flicker samples once per actor tick to keep
appearance independent of additional redraws.

### Player visibility and repositioning

The full player appearance uses posture bit 6 for the hidden flag
(50ad60–50b4f2 → 5b64be–5b64db). Windows skips a hidden remote body for
viewer ranks 0–3 (410bbf–410bf9). The owner and higher-ranked viewers see
it at alpha 100 (410c75–410ca6). Mac uses the same gate for world picking,
visible speech and target markers.

Raw 21/24 and 17/24 address a known player by short ID and start effect
25 (592d73–592e25). The transition lasts nine actor ticks when hiding or
two when revealing (5b6628, 5b6658, 5ace4f–5acecf). The ordinary-viewer
hide path uses the translucent state, while a privileged local session
uses the confirmed hidden flag. Recovery clears ordinary translucency.
A scene transition discards pending effects.

Raw 231/50 (51ba0d–51bd54) contains player short, X, Y and facing. The
original requests appearance for an unknown player; for a known player
it replaces the movement anchors, updates facing and clears invisibility.
Mac reuses the authoritative correction path for the local player and
resets only the addressed remote actor's interpolation. Neither path
generates a movement command or footstep.

### Current cutscene refresh and combat presentation

Current Mapprelude tick 712084 advances the ESS timeline. Event 101 at
71213a calls the same 4ffa1c world refresh builder as F12, sending
raw 1/4 with FF. Thirteen retained scene scripts carry this marker.
The Mac sends it once when the timeline reaches the marker, before
the separate scene completion acknowledgement, and continues playback
while the server refreshes the world. A stopped, superseded, or
combat-interrupted scene drops its pending refresh. Current event
dispatch has no case for the retained 0, 31, or 237 records.

ESS event 13 reaches the same 63ccf0 NPC attack path as ordinary attack
receipts (71211c dispatcher). The Mac uses the same two actor-clock
phases and plays the original definition cue at contact even during a
scripted wait. Scene actors and their sound requests remain presentation
state and do not alter server actors or combat outcomes.

Current 515a06 gives player strikes a four-tick overhead NPC health bar.
NPC attacks against players or other NPCs use eight ticks at 516cf2 and
516dd2. The Mac keeps these display deadlines independent of damage
numbers and authoritative HP.

ESS 91 and 92 have separate presentation paths. The official 0.4.59 scene dispatcher at
`712184` forwards 91 to the HUD text renderer. At `7121ad`, 92 opens the
read-only Warning panel through `4e7824`, then returns without waiting for dismissal.
The Mac client uses its existing information panel, keeps the warning separate
from narration, and sends no acknowledgment when the warning is closed.

The HUD narration path at `459bec` stores the ESS 91 operand as a countdown.
The 100 ms interface tick (`40b55b` → `459b2c`) decrements positive
values and clears the caption on the next tick at zero. Mac narration uses
that lifetime independently of script waits, NPC speech and completion.

Guild recruitment replies 23 and 24 on raw 2/68 are separate refusals.
Windows `5428ba` selects dialog 206 for a guild that could not accept the
application. At `5429a7`, it reads a short capacity after the status
and appends it to dialog 207. The Mac uses these replies to settle only
an outstanding application or explicit recruiter approval. A malformed
capacity packet leaves the pending approval intact.

Guild banner editing is available to ranks zero and one in the Windows
Guild Master administration menu (`6968ba` and `696ee0`). The profile
handler at `53fb8c` reads the three banner choices at packed offsets
11–13. The editor bounds the zero-based letter, shape and color at
39, 23 and 5 (`6967cf`, `696804`, `696839`). Save calls `502e04` and
sends raw 7/68 with the four-byte ticket and the three one-byte choices.
Windows shows a local update message on click. The Mac reads the same guild
profile back and reports success only after all three choices match.

Both Guild Master views call the common emblem painter at `4bdcf4`.
The shield uses `gfx003/34` with a 96 × 117 crop at
`(selector3 × 97, selector2 × 118)` (`4b6994`). The glyph uses
`gfx003/35` with a 66 × 67 crop in a 13-column grid, 67 × 68 stride
(`4b69e4`). A nonzero first selector indexes glyph `selector1 + 25`.
Zero uses the uppercase first character of the stored guild tag
(`53f712`, `4bdd40–4bdd62`). Relative to the shield origin, the glyph
starts at `(15, 21)` and adds a vertical offset of
0, 7, 9, −5, −7 or 13 according to the third selector (`4bde02–4bde2a`).
The Mac profile and editor share this artwork and only recrop layers
affected by a changed selector. The paperdoll reads the same selectors
from the first three encoded bytes in its guild text segment
(`5a2e49–5a2f76`). The Windows paperdoll guild card reuses the same
emblem painter (`4c8681`) but uses the paperdoll guild name for the
default glyph (`5a4d73`, `676f7a`). The Mac opens its card locally from the
paperdoll profile and discards the old emblem on guild identity changes.

The paperdoll's Completed Quests tab sends raw 30/53 with an encoded
player short and mode byte zero (`6773ba`, `4ffe78–4fff45`). The reply
uses raw 30/53 as well. `51be80` dispatches it to `5a27fc`, which
checks the inspected player short, consumes a third byte and resolves
the trailing quest shorts in server order. This exchange is separate
from the local quest journal. The Mac applies it only to an outstanding
request for the matching paperdoll and uses the original `gfx002/91`
page with recycled native table rows.

The last paperdoll text segment contains pairs of encoded badge atlas
coordinates (`5a2fc4–5a307f`). `4c7b5c` selects 13 × 13 pixels on a
14-pixel stride, and `444442` initializes the corresponding surface
to 140 × 42, matching `gfx003/24`. The equipment page shows the first
three in packet order at y=55 with 16-pixel horizontal spacing
(`4c7a59–4c7b86`). The Mac caches the cropped badges per paperdoll
and validates each crop against the shipped atlas. The paperdoll header
uses the class glyph crop at `(classId − 1) × 35, 0`, size 34 × 49
(`4c7994–4c79dc`, `4b6a48`). The original `gfx002/7` has seven
columns including the blank first column.

The inn's raw 3/47 completion restores local HP and TP to their maxima
(`53e43c–53e4c1`) after applying the confirmed wallet. It plays
client cue 23 at `53e4d9` and posts the sleep message for 40 interface
ticks at `53e532`. The Mac restores the known vitals and plays that cue
only on the matching completion, including a late receipt, and retains
its existing readable completion message.

The citizenship test reply reads one encoded byte at `53e068`.
Zero selects the success message and cue 59. A positive value is the
actual number of incorrect answers, which Windows inserts into its
failure message. The Mac now shows that count and emits the success cue.

The official `#mute` alias at `48cb51` decodes through `4f7118` and
calls `47b25c` to toggle a local flag. The send checks at `48d0d9` and
`48d557` read that flag before sending. The Mac recognizes the command
from every chat tab, cancels queued ordinary sends when enabling it,
and keeps the local flag independent of server moderation.

The decoded desktop `#find <name>` command at `48a060` accepts names
4–16 characters long. Builder `4fbc94` sends the name as the entire
body of raw 3/49. Replies 231, 232 and 233 on family 49 contain the
name and select the offline, same-map and online-elsewhere messages.
The Mac matches the echoed name to its active read and shows only those
three server-reported outcomes.

### Desktop scenery anchors

The Windows core pass subtracts layer 3 elevation at `40e1d6` when the raised graphic is present. Relative to the primary object anchor at `40f816`, layer 7 is 32 pixels higher (`40ed61`). Layer 10 is 14 pixels left and 26 pixels higher (`412344`), with a 32-pixel rightward correction when wall layer 9 has a graphic one row south (`41238e`). The foreground passes use the primary anchor with their own dimensions (`412bd4`, `412efd`) and apply the same raised-graphic condition. Mac computes these offsets when preparing scenery, and its viewport index uses the adjusted bounds.

Core layer 5 uses the same GFX010 mask loader and dimension-based anchor as layer 11 (`41148c`, `4114d7`). Layers 6 and 12 use fixed origins at `40ec2c` and `41260a`. With the primary object baseline as the reference, those origins are (-30, -46) and (-30, -78) respectively, before elevation.

The platform itself starts at the lifted tile origin (`40e2e6`). Widths above 64 px shift left by half the excess over 63 px. This uses the logical width after sheet division (`703214`), so a 257 px strip still anchors using its 64 px frames.

Walls use the render row origin and their frame heights. The layer 8 baseline is one pixel below the main object baseline, plus six pixels over raised ground (`41174f`). Layer 9 uses the previous row origin (`411dc7`), equivalent to a +32/-16 translation from its stored tile before applying that row’s lift.

The Windows map clock advances every 100 ms and wraps after 20 ticks (`40bd58`, `45b74e`). Ordinary desktop scenery chooses one of four frames every five ticks. The 257 px raised strips take the faster branch at `40e334` and advance every tick. The Mac uses that cadence for scenery while preserving mechanism, door and switch frame selection. The ground pass at `40d00e` / `40d086` uses the same two cadences for 257 px and 256 px strips. Mac terrain caches key the two frame indices independently, with stable phase zero when the map has no animated terrain.

Layer 6 uses the ground atlas with the ordinary frame for both widths (`40ec02` / `61938c`).

### Environmental hit receipts

Windows `52b68e` handles raw 36/13 with a target short, kind char, damage three, and health percent char. The extended receipt additionally supplies absolute local HP and TP as two three-byte values (`52b96a`–`52ba7e`). These vitals belong to the local character even when the damage display identifies someone else. The short receipt only supplies the overhead bar and damage number. The adapter preserves that distinction, applies the eight-tick bar and rejects partial tails before changing anything. The original client plays cue 58 for kind 1 and cue 89 for kind 3. Kind 3 uses numeric zero and sends the frost renderer to its opacity peak through `710a84`. The Mac keeps the frost animation independent of world painting. Its blank interval uses the original minimum duration. Windows adds a randomized delay per cycle.


### Frost weather clock

The weather callback at `40b60a` runs every 20 multimedia callbacks
(`40b51b`, 5 ms registration at `407234`). In frost, `710354` advances
the phase up to 160. Rollover chooses a random hold of 0–49 ticks
and resets phase to zero. The hold pauses that phase before its
80-tick visible window proceeds. The painter at `711414` rises from
strength 40 to 80, then falls back to 40, and hides at phase 80.
A frost hit sets phase 40 without clearing the hold (`710a8a`).
The Mac uses a compositor keyframe approximation to the Windows
integer blend, and one timer at cycle rollover. It preserves the current
phase when resizing the viewport.

The rain/snow particle builder at `710c88` chooses the sprite, termination
height and vertical velocity. Rain spawns up to 99 pixels left of its
column and 20 pixels above the top. The weather tick at `710231` adds a
shared wind of 4–18 pixels per tick. Snow advances its sway phase by four
per tick, subtracts 62 when the phase exceeds 62, and uses
`2 × sin(phase × 0.1)` (`7101f9–71022e`). Mac trajectories use those
operands with smooth compositor interpolation. The particle pool
and rain wind refresh remain approximations.

Rain also starts independent ground splashes at `7103bc`. Each 100 ms
tick tries 1, 2, 4 or 6 positions according to the server weather level,
with a one-in-three chance per position. Ages 1–3 select sprites 14–16
at `71134f–711372`, then the splash expires. The Mac draws the same
frames and timing in the weather overlay with a bounded pool of 18
reusable layers. Splash ordering relative to actor sprites still needs a
Windows visual comparison.


Windows `710b06–710b48` replaces the server-selected particle target
with 24, 40, or 80 for its nonzero lower detail settings. The Mac More
menu uses the same counts for Low, Medium, and Good. Best follows
the server’s level. The shipped setup defaults to Best. The Windows
Off setting is conditional on server permission and remains unimplemented.

### Authored water lighting

Authored EMF weather kind 5 invokes the Windows surface multiplier at
`40da4d → 5bf364`, separate from the packet-driven precipitation overlay.
The original samples six interleaved frames from `data/data/dat007.eds`
(`EL2`, loader `5bf000`). Its lighting factor is
`min(255, round(sample × gain + 220))` with a base gain of 0.4 and
positive pulse strength scaled by 1/150. The Mac bundles that asset and
applies its samples to the desktop world raster before feedback, preserving
alpha and leaving other authored weather kinds on their existing paths.
The wider Mac viewport extends the effect across the scene. Its elapsed-time
phase and wrap at the texture boundary are approximations of the Windows
viewport counter and surface indexing. Frame-exact appearance still needs
a Windows capture.

Darkvoid WA-1 uses authored weather kind 13. The Windows map loader arms
its lightning clock at `45f5f6–45f602`, and the nominal 100 ms tick at
`40bd58 → 45b64c` waits 12–31 ticks between bursts. Four of six rolls
select a 2–3 tick burst. The other two select a 4–7 tick burst and play
client sound 125. At `4132b9–4132d7`, a burst selects the same light
painter as light mode 3. The painter reduces red and green light factors
to two-thirds for one fifth of shaded pixels and leaves blue unchanged
(`5beec3–5beedf`). The Mac uses a deterministic per-tick pixel sequence
instead of advancing the Windows global random stream on every repaint.

## Item-use cooldown metadata and playtest pacing

Offline official0.4.59 `6625e0` loads EIF numeric71 into item+0x5f and numeric72(short) into item+0x60. Tooltip `6e1ed8` formats+0x60 via `6eb064`, which converts100ms units to seconds/minutes. Item activation `667e20` checks the group timer through `78d678`; accepted-use finish `66bcbc` starts it through `78d6a8`. The private recovered functions are retained in `.local/analysis/recharged-0459/functions/`; they are derived pseudocode, not original source. Current0.4.60 health potion143/144 records have group1 and duration30(3000ms); elixir190/191 records have group4 and the same duration.

`ItemCatalog` retains these independent fields. Playtest `use-heal` waits before dispatch for a shared group gate started after a confirmed use; starting at confirmation is conservatively later than the original send. Different health potion sizes share this gate, separate groups do not, and an older timestamp cannot shorten it. The gate never consumes inventory, confirms a reward or retries an uncertain use. Inventory-uncertainty protection remains independent. Runtime iPhone/Mac item-use pacing is still tracked in the shared backlog; this tools-only guard does not establish runtime parity. Focused offline cooldown, stationary fight and existing Lucky Charm checks passed265assertions on November23; no live cooldown result is implied by that count.

November25 replacement repair: ordinary occupied-slot activation now uses the existing equip/swap request, as the explicit weapon API already did, rather than chaining removal and re-equip. Swap receipts must name the exact displaced descriptor and reconcile inventory quantity, selected slot, scene, mode and appearance before confirmation. Explicit removal remains independently confirmed; cursed replacement guards remain. Current-wire synthetic weapon/shield swaps, invalid returned-descriptor preservation, all-slot equip/unequip and sequential receipt tests pass (618checks). Latest live farmer failure was an unconfirmed ordinary weapon replacement; these tests do not establish the precise server-side reason for that timeout. No account login was performed for this repair; live acceptance remains pending.

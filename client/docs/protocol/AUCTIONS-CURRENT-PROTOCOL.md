# Auction protocol and transaction controls (0.4.58 / 0.4.59)

Scope: shared-engine item-type browse, material-category explicit whole-listing purchase, seller-listing creation/readback, and Gift Box collection. Mac seller cancellation is implemented for 0.4.59. Mac seller-proceeds collection is implemented for 0.4.59. Native Apple Browse and Collect now use this adapter with explicit review. The older MonoGame reference predates this system; current official executable supplies its wire layouts. It reuses the existing session writer, item descriptors, inventory reconciliation and transaction exclusion instead of introducing a second socket or predicting goods.

## Verified static layout

`502770..50283a` sends raw1/75 (domain1/54): category char + item-ID short. Category0 is used for ordinary materials. The official item-selection callback733a76..733acf copies the item definition type byte at0xe (loaded65e4e5..65e4f6) into the category; current playtest browsing derives this from ItemCatalog.Type, rather than hardcoding0. The historical0.4.58 adapter keeps nonmaterial purchases blocked. The current0.4.59 adapter uses the reviewed published category and listing ID; synthetic purchase fixtures verify category serialization, delivery/cash ordering and refusal containment. Official-server equipment purchase acceptance remains unverified. `54a81c..54acef` handles raw33/75 (domain38/54): FF-delimited records with listing-ID int at0, item descriptor10 at4, amount char at14, total listing price int at15, remaining minutes at19, then seller text from23. Current0.4.59 meaning is verified by the formatter trace below. Empty payload means no listings. Live October30 zero-result filters return encoded short zero01FE; only that exact short form is accepted as empty. Other short/malformed replies still quarantine the read connection. The official handler54a8e9 skips rows shorter than23. Malformed/truncated/duplicate records do not partially replace a snapshot. Live Cotton listing quantities20 and prices1000/1500/1600 confirmed October29.

`502a90..502b5b` sends raw29/75 (domain34/54): category char + listing-ID int. Purchase consumes a whole listing; it contains no caller-selected quantity or price. The official confirmation callback4a4985..4a49de supplies the selected category and listing ID. `54ad2a..54ae8c` handles the purchase reply: listing-ID int, then absolute remaining Eons int. The shared adapter therefore gates on a still-current listing snapshot, exact listing ID and caller maximum total price; it checks the returned ID and the expected absolute cash delta. It never sends a generic arbitrary packet.

## Reconciliation contract

A successful request is not a completed purchase. The engine captures exact descriptor, quantity, stock and cash before enqueueing. A matching listing and exact cash delta confirm the purchase, separately from delivery. Purchased goods wait in Gift Box: the live purchase deducted Eons without adding Cotton to the bag. The engine reports `purchased` while collection is outstanding and blocks another buy until an authoritative increment confirms delivery. Existing award/count/snapshot handlers and the verified Gift Box claim remain responsible for stock. No item is added from the auction acknowledgement itself.

Other inventory/currency mutations are excluded during the purchase. Queued requests revalidate scene, life, cash and readiness before writing. A sent transaction timing out, disconnecting, or receiving mismatched cash/identity marks inventory uncertain and blocks further spending until a fresh session reconciliation. Neither the engine nor controller retries it. The caller must persist an intent and reconcile holdings/receipts before choosing another listing; a fresh connection is not permission to buy the uncertain listing again.

Read replies have no query identity. A sent read timeout or malformed reply quarantines further reads on that connection, preventing a late reply from being attributed to another item. Unsolicited results do not mutate the selected snapshot.

## Gift Box collection

Current `5060cc..50613b` sends raw31/76 (domain36/55), payload char1. Reply `550391..550b95`, raw31/76, starts with a two-byte title ID, then length-framed entries: descriptor10, quantity3, note-length char, note bytes, auxiliary short. Each entry occupies16+noteLength bytes. The auxiliary field remains opaque; live auction notes were `AP`.

Current `50613c..5061f5` sends raw17/76 (domain20/55): descriptor10 + quantity3. Reply `550ce6..551401`, raw36/76 (domain42/55), contains descriptor10, received quantity3, weight2, capacity2, then the remaining Gift Box entries without the title. The engine checks the requested identity/quantity, bag baseline and exact remaining gift quantity before applying the authoritative inventory increase. Other gifts remain untouched. A sent ambiguous claim gates inventory and requires reconciliation, never automatic resubmission. Read/claim requests use existing session transport and transaction exclusion.

## Verification

`AuctionTests` independently checks wire fields, empty/multiple/malformed/duplicate listings, exact consent, packet ordering, missing replies/delivery, mismatched IDs/cash and no replay. Run the `auction` suite; affected integration groups include `bank-control`, `inventory-containment` and `equipment` (existing assets required). `GiftBoxTests` additionally checks entry framing, stale consent, exact claim quantity, remainder mismatch, timeout/no replay and unrelated-gift preservation. Five affected suites passed937checks. October29 live acceptance bought five20-Cotton lots for7300Eons and individually claimed them: bag4→104, cash63271→55971; every delivery was server-confirmed. Private receipts are linked in the playthrough checkpoint. Native Apple review/cancellation, background dismissal and More navigation pass offline simulator checks, with two-pass screenshot review. These use synthetic listings and do not establish native live transaction acceptance. Remaining acceptance and seller operations are tracked in client/TODO.md.

October30 equipment browse acceptance:AirguardRing1963 category19,42listings;Bracelet1991 category20,17listings;Bracer2020 category21,24listings. Selected item IDs must match every returned descriptor; mismatches quarantine the read connection. Offline auction/GiftBox suites pass208checks; equipment prices are reads, not purchase validation. One glove query timed out; it was not replayed on the quarantined connection, and a later fresh-session query succeeded.


## Creating seller listings (November 2)

The official 0.4.58 builder `50283c` and 0.4.59 builder `504468` send descriptor10 + total price4 (domain17/54; raw16/75 and raw14/74 respectively). There is no quantity field. The desktop sell form `73d8ed..73d946` uses the item publication's fixed lot: numeric byte75, loaded into item field62 at `65eb21..65eb29`, with a minimum lot of one. `73db3a` requires a total price of at least10. Current Cotton metadata independently decodes to20; Airguard Ring uses one. Item IDs, variants and lot sizes are not hardcoded into the UI.

My Listings uses domain80/54 (0458 builder502670, raw50/75; 0459 builder50429c, raw47/74), with a fixed zero char. The official record handler54a81c accepts both raw33 and raw50 with the same listing layout. The seller flow obtains a baseline before review, submits once, then reads My Listings on the same connection. Confirmation requires exactly one previously absent ID with the exact descriptor, lot and price, plus the authoritative inventory decrease. Inventory packet order does not matter. A missing/malformed/mismatched read or missing inventory confirmation does not cause a sale replay or an invented inventory deduction. These cases remain explicitly unconfirmed and require reconciling My Listings after reconnecting. A canceled unsent operation does not invalidate inventory.

The native market provides Sell (owned item → total lot price → explicit review) and Yours (read-only seller listings). Cancellation and proceeds collection are separate current0.4.59 operations described below; neither is inferred from the creation request. The server remains authoritative for item eligibility, limits and fees. Offline fixtures cover both wire versions, stale review snapshots, exact lot/price, packet order, malformed replies and timeouts. These are static protocol and synthetic-session checks, not evidence of a successful live sale. Outstanding native visual/live acceptance remains in the client backlog.

November2 offline validation: auction + cadence + render-visibility groups passed1,627checks; the final auction + publication metadata + inventory-containment + bank-control + equipment run passed1,179checks. Groups overlap and counts must not be added. iPhone compilation passed; simulator acceptance is blocked before app launch by iOS27 setup migration. No real listing was submitted during this work.

## Auction refusal messages and playtest seller consent (November 3)

Current official0459 dispatch54b376 handles raw23/74, normalized domain31/54. Its one-char discriminators0/1/2/3 select EDS dialogs235/238/239/243: query too fast, auction board closed, sales unavailable, and new listings closed. The shared handler retains code/length, surfaces these verified messages, and ends the affected pending operation. Sent seller mutations remain inventory-quarantined for fresh-session reconciliation; a refusal never fabricates returned items, cash or listing success. Other response codes are diagnostic only until their complete semantics are established.

Playtest now exposes `auction-own`, explicit `auction-selling` observations and `auction-sell`. Seller consent hashes exact descriptor bytes, full inventory identities/counts, scene and seller baseline. Fixed lots come from ItemCatalog into the existing shared AuctionLotSize callback. Keys are generated only for explicit seller observation, avoiding extra work in normal farming telemetry. Movement unchanged. Both wire versions have duplicate/stale/missing/variant consent tests and explicit server-closure fixtures. See tools/docs/PLAYTEST.md for the command contract. Live outcome is recorded separately in playthrough state; synthetic passes do not establish successful listing.

### November 3 live seller corrections

Creation sends an automatic market refresh and inventory-count update. Immediately sending My Listings on the same tick caused raw23/74 code0 (too fast), despite the item already leaving the bag. The writer now schedules exactly one own-list verification after3000ms; no mutation is retried. Inventory-count/snapshot handlers recheck the pending sale, supporting either response order. The additional scheduled read retains scene/life/inventory validation and existing uncertainty quarantine.

Nonempty My Listings records may omit their counterparty string. The official shared row handler accepts that form; `Parse(...,ownListings:true)` now allows it only in the authenticated own-list context. Public market rows still require a nonempty seller, and duplicate IDs, bad descriptors/counts/prices and malformed framing remain rejected. Live listing IDs and exact item deductions are reconciled in the private `playthrough/runs/surplus-listings-20261103.json` ledger. Ten fixed-lot listings were confirmed with zero listing fees during this check; this is not buyer/proceeds confirmation or native UI acceptance.

Final affected offline verification passed6suites/1218checks (auction, playtest and inventory-containment groups) and the host built cleanly. Successful and interrupted fixture cases cover both supported wire versions; scenario counts are not check counts.

November3 capacity acceptance:10ownlistings were confirmed; the next authorized listing received normalized31/54 discriminator6, body7bytes. Official0459 handler54bcc7 maps6 to EDS237 (listing limit, with supplied capacity). Freshown-list/inventory reconciliation confirmed noCrabScale/cashtransfer; no mutation replay. The Mac and iPhone display the supplied four-byte capacity for codes 5 and 6. This is server capacity, not permission to raise a client limit or sell other items instead.

## Delisting (0.4.59)

The seller confirmation dialog at 73fcec uses the English prompts at 87bb63 and 87bb6d. Accepting it calls 5045f0 from 4a647a, sending raw 22/74 with a one-byte selector and a four-byte listing identifier. The neighboring call from 73fcb3 sends raw 33/74 to collect a sold listing. Windows emits its local delisting notice after writing the packet; the notice alone cannot confirm that an item was returned. At 73f5f6 the selected row supplies the listing ID. At 73f608 the selector is read from offset 0x0e of the local item definition (the item type). The Mac client requires the current owned listing and bag snapshot, issues one reviewed delisting, and confirms success only when both the listing disappears and the exact descriptor quantity returns to inventory. Synthetic fixtures cover both event orders, a retained listing, and an absent return; no live listing was modified. Raw 52/74 formats a sale notification at 54c493. Raw 2/74 reports proceeds collection at 54c9ad. Neither packet reports a delisted item’s return.

## Collecting seller proceeds (0.4.59)

Windows opens the board by sending raw 28/74 then 15/74, each carrying a single zero char (73e2fc, 73e310). In the owned-listings tab, the branch at 73f641 checks the trailing name in the selected row. A nonempty name identifies a sale: it enters 73fc84 and sends raw 33/74 with the published item category and exact listing ID. An empty name takes the delisting branch. A raw 52/74 sale notice identifies an item, price and buyer; this alone never changes stock or cash. Raw 2/74 reports the collected amount and absolute Eons balance. Windows sets item 1 to that balance at 54c910 and formats the first number for its collection message.

The Mac presents the buyer, item and gross price before writing once. The action is confirmed only when the selected sale row disappears and the server reports positive net proceeds no greater than the gross price, with an absolute balance exactly equal to the pre-request balance plus that net amount. The server owns fees. November10 an800Eon feather sale paid784Eons; requiring gross-price equality had incorrectly left this successful collection unconfirmed. Reconnect reconciliation must retain that outcome and must not replay it. Fixtures cover both arrival orders, fee-deducted proceeds, an incorrect balance, a retained row and a missing receipt.


## Recent Auctions and native Mac board

The0459 opening handler73e240 sends50421c(raw28/74,zero) followed by
50431c(raw15/74,zero). The latter is the Recent Auctions read; the initial
controller selects no item (73e240 writes0 to+3c). The ordinary list reader at
54cf84 accepts raw30/74 and47/74 through the same row decoder73e608, with
47 selecting the own-list context. Recent replies may contain different item
IDs. Item-specific replies still must match their requested filter.

The Mac now registers the Recent read before writing the opening pair and
retains the resulting snapshot with RequestedItemId0. A targeted read cannot
start while that untagged response is pending. My Auctions is distinguishable
by its reply action and can coexist with Recent. Timeout/malformed handling
retains the existing no-replay quarantine. Purchases from a Recent snapshot
resolve the selected item's category from publication metadata and still require
the exact current snapshot, listing ID, whole-lot price review and confirmed
cash receipt. Unknown category metadata cannot authorize a purchase.

The Mac uses original gfx002/85:43704e loads resource185 and740e70 describes
its484×290 crop. The controller73bd64 places it at77,16, and73f4f0 indexes
37-pixel rows. The Mac retains original frame/woodwork while adapting the mode
selector and item/price entry to native controls. Listing cells are reused rather
than allocating one native button per result. Browse, Sell, My Auctions and Gift
Box retain the existing shared controller and confirmed transaction ownership.
These additions are verified using synthetic sessions and native offline previews;
no ordinary game account was used.


The type selector at742294..7423e7 invokes50439c with the selected type and
item short zero. Its ordered labels are the original73bd64 strings; empty
labels do not renumber later types. Type-only reads, item searches and Recent
remain distinct, serialized requests. Type-only replies are checked against
publication metadata. 73f4f0 looks up the selected item definition's type for
purchase even in Recent mode. The separate +0 Item Filters field is explicitly
unimplemented in the reference (73f9 region); it is not the type selector.

Raw28/74 at54cbc1 contains count4, another4 and two chars. The first value is
shown using EDS labels844/845 as the total number of listed items. This receipt
is not a cash or inventory update. Raw30/47 reads the row int at byte19
(54d290), then73e608 stores it at+50. 4d5acf passes it directly to73ddf4, which
formats remaining minutes as expired, days, hours and minutes. The Mac shows
this reported time without inventing a countdown or using it as purchase consent.

November10 live acceptance: collected six existing sold listings through the shared service after reconciling the first feather payout, with each exact net balance and row removal confirmed. The six net payouts totaled19,102Eons. Seven subsequent feather listings confirmed normally. The focused auction suite passed938checks.


### Collect-all latency (November 15)

The iPhone bulk action previously waited for the 3000ms own-list verification
following every sale, yielding roughly 30 seconds for ten rows. Bulk collection now
runs as one engine-owned transaction: one exact listing request is outstanding at
a time, and its positive net proceeds and exact absolute balance authorize the next
request. It never sends concurrent untagged claims or retries a mutation. After the
last payment, one own-list read verifies removal of every paid listing; only then
are completion revisions committed. The final read can begin immediately after the confirmed payments (see below),
without a per-row cooldown.

Closing/changing the market page cancels unsent claims while the in-flight receipt
and final listing verification still settle. Missing/mismatched receipts, retained
rows and session changes stop collection and retain uncertainty safeguards.
Synthetic ten-row, net-fee, cancellation, missing-receipt, incorrect-balance and
retained-row cases pass. This establishes elimination of the client-imposed
per-item delay, not live server throughput or a guaranteed one-second completion.


### Seller tab cache and receipt-driven verification

Sell/Yours navigation uses `EnsureOwnAuctions`: a settled snapshot is reusable for
15 seconds in the same scene. A sale notification or new seller mutation invalidates
it; pending/uncertain transfers cannot authorize a cached action. Explicit
`RequestOwnAuctions` remains a forced read. Expired snapshots refresh normally.

Seller mutations queue a read as soon as the exact transfer receipt arrives.
If the receipt has not arrived, the first read starts after a 400 ms grace period.
An unchanged snapshot allows one further read after 750 ms. An explicit
query-too-fast response to an outstanding verification read allows one read retry
after a 3000 ms backoff. The engine never retries a mutation or sends a second
read while an earlier reply is outstanding. Completion requires both the
matching listing change and the authoritative inventory or balance update.
Live server timing remains unverified.

Yours keeps the last listing snapshot visible while a transfer is pending or
inventory is unverified. A sale notice refreshes the open iPhone tab. A notice
that arrives after a read was sent remains pending unless that reply already
shows the named sale. A timed-out transfer can still be inspected through a
read-only refresh when the previous read has settled. A late own-list reply can
update the display, but it cannot confirm a discarded transfer or unlock
mutations. The offline missing-inventory fixture verifies that a sold listing
remains viewable after the listing transfer times out.


## Concurrent read-only automation

December2: the tools-only `market-read` lane shares the existing world session loop and writer while preserving the active farming command. Shared auction reads do not set `InventoryTransferBusy`; sale/purchase/claim mutations do. No shared engine readiness or uncertainty rule was relaxed. Reads return a fresh snapshot in one correlated response, avoiding an intervening observation behind combat. The farmer still services all reviewed transactions only at a safe break. Live My Listings and material browsing returned during native `fight`; no purchase, sale or collection was submitted. See tools/docs/PLAYTEST.md for the command/evidence boundary.

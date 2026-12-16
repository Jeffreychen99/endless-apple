# Current-server merchant protocol

Reference behavior comes from MonoGame `EOLib/Domain/Interact/MapNPCActions.cs`, `Domain/Interact/Shop`, and `PacketHandlers/Shop`. Reuse category selection, explicit quantity confirmation, and authoritative inventory handling. Its classic packet schemas cannot be copied into the current official protocol.

## Verified layouts

Evidence: local official Windows client v0.4.57, request handlers `0x5036ec`, `0x503c78`, `0x503dd0`, receive dispatcher `0x542c72`, and inventory setter `0x669eb4`. Numbers below use EO base-253 encoding; action precedes family.

- Open: `36/242`, NPC **instance** short, mode char 0. Current NPC types 5 and 6 dispatch here; type 15 uses quest talk. No automatic approach.
- Listing: `36/242`, FF-delimited header and trade sections followed by the recipe section. The final recipe section does **not** require a terminating FF. Header: session short, shop-kind char, Latin-1 name. Trade records: item short, buy price three bytes, sell price three bytes, maximum quantity char.
- Recipe records are 33 bytes: item short, two chars, two three-byte values, short, char, then four ingredient `(item short, amount three bytes)` pairs. The first three-byte value is the Eon cost: raw record +0x10 → shop row +0x34 → craft modal +0x68, checked/displayed at 0x6ef956 onward. Other metadata remains partially unresolved; do not infer eligibility or output quantity from it.
- Buy `34/242` and sell `33/242`: exact ten-byte item descriptor, quantity four bytes, shop session four bytes.
- Buy result body: descriptor ten bytes, acquired amount four bytes, **absolute** gold four bytes, weight short, capacity short.
- Sell result body: descriptor ten bytes, sold amount four bytes, remaining amount four bytes, sale value four bytes, **absolute** gold four bytes, weight short, capacity short. Apply remaining quantity to the exact variant.

Do not mutate inventory on send. Preserve the snapshot on malformed results, block further trading when reconciliation is uncertain, suppress duplicate submissions, and continue applying authoritative results after the shop closes. A timed-out transaction must not be automatically retried.

## Crafting

Current `16/242` request (`0x503b10`, called by `0x4a4c9c`) contains the **zero-based raw recipe index char**, output item short and shop-session int. The listing parser increments this index before eligibility filtering (`0x5431c8`); preserve ordering even when two recipes make the same item. It is not the recipe kind field.

The 18-byte acknowledgement body (`0x543a08..0x54418a`) contains descriptor[10], quantity char, effect char, an unresolved four-byte value, and weight short. Unlike MonoGame's `ShopCraftHandler`, it does not contain ingredient remaining counts. The inspected official handler shows the item notice/effect and updates weight; it does not add the result to the bag. Do not interpret the unresolved value as gold or apply the acknowledgement as another item award.

The Apple client sends only after explicit confirmation with sufficient current ingredients/Eon. It keeps a baseline and requires the acknowledgement **and** matching authoritative inventory changes (normal item awards, absolute stack updates or full snapshots) before completing. No predicted inventory changes, automatic retry or repeat submission. A missing/mismatched confirmation or incomplete reconciliation leaves trading unavailable until a fresh snapshot/reconnect. Closing the modal does not release an in-flight request. This reconciliation model is offline-tested in both packet orders; that evidence does not establish live crafting or additional recipe/result variants. Remaining transaction acceptance gaps are tracked in [TODO](../../TODO.md).

## Validation

The menu's sale count and sale rows use the same owned-stack projection: positive quantity, exact item descriptor and a positive resolved sell price. Separate variants remain separate actionable stacks. Missing inventory is displayed as unavailable rather than as an empty confirmed bag. This adapts MonoGame `ShopDialog`'s inventory-filtered sale list; the earlier native menu counted the merchant's entire purchasing catalogue even when the player owned none of those items.

October 12: authenticated read-only listings succeeded at Packer Paige (Packer Station, three recipes) and Mandy Magic (one trade offer, two recipes). Mandy is a merchant, not a quest-dialogue NPC. The character returned from map 32 to Aeven map 15. No purchase, sale or crafting action was performed against the live account.

Offline encrypted-session tests cover open request fields, quantity and owned-stack validation, exact descriptors/session IDs, buy/sell reconciliation, duplicate blocking and late confirmation after dismissal. Separate parser tests cover truncated replies, variants and missing inventory identity. Simulator menu, purchase controls and multi-quest dialogue were rendered and inspected; physical-phone checks remain pending.

Live transaction follow-up: Jimmy Bottle in Aeven Juice Shop (map 23) sold one unit of item 126 for 10 Eon and accepted that same confirmed unit for 1 Eon. The probe verified the exact descriptor stack returned to its baseline and the absolute currency balance changed by net −9. One buy and one sell response were received; no mutation was retried. `--shop-roundtrip` enforces a 50-unit purchase cap and sells only after confirming the purchased unit and balance. Capacity/refusal/crafting cases remain unverified.


## Published-value general sales

Official0.4.58 Gfx_shop681224..6812b9 reads the selected owned item through660058,
uses its positive unsigned short at item+64 as the initial price, then overrides
it with a matching shop trade row+34. The loader65eb2c..65eb3c reads that short
last in the current78-byte numeric item record (offset76). Selection via the
merchant sale list and inventory activation both enter this handler (684106..6841b3).
The existing quantity review and exact-descriptor sale serializer remain applicable.

`ItemAppearance.GeneralSellPrice` exposes this published value. `WorldShop.SellOffer`
is the shared resolution rule for menu rows, state request/dispatch guards and
playtest sales. A listed zero-price row does not fall back to a published price;
missing metadata, currency, invalid values, empty or identity-free stacks do not
produce sale rows. Variants remain separate and inventory still changes only from
accepted server results. A published value does not create a purchase offer.
The current catalog independently matches TeensyMeat764=17 and EatenBoots732=36.

`general-resale` covers catalog values and resolution; `WorldInteractionTests.RunRemainingAsync`
includes an encrypted-session sale after an unlisted item's published value becomes
the applicable offer. Native preview `--shop-general-sale-preview` uses an empty
merchant listing and an owned TeensyMeat stack. No real item sale is implied by
these offline checks; additional service-specific refusal remains server authority.

### Mac merchant board

The current Windows loader at `436e88` selects GFX002 resource 152
(graphic 52, 284×290). The list renderer at `4c5b9c` uses a 37-pixel
row pitch. The constructor at `68613c` starts at (49,13), and
`68a520` bounds the draggable origin to X 10–346 and Y 8–19.
Its Buy, Sell and Craft icons use columns 0, 1 and 4 of the
31-pixel GFX002/24 grid. The Mac uses that frame and icon grid, opens
the inventory beneath the merchant, and retains the exact-descriptor
quantity and price review. Long descriptions can expand their rows.
The current native preview uses `--hud-preview --shop-preview --shop-desktop-proof`.

The current peer-trade loader at `436b9c` selects GFX002 resource 150
(graphic 50, 550×290). The controller at `67d6a4` initializes its
origin to (49,13). The Mac uses the original two offer wells and
separate readiness labels. The merchant, trade and bank titles can
be dragged within their recovered viewport bounds. Trade keeps the explicit two-stage confirmation
and a separate inventory selection view for adding an offer.

The merchant's recipe selection at `68951a–689670` opens the craft
board. Loader `436c20` selects GFX002 resource 174 (graphic 74), and
`6f75e8` places ingredient sockets and the output. The Mac draws the
original frame and sockets, displays owned and required counts, and
requires an explicit craft from that board. The reviewed recipe and
current inventory are rechecked before any write. Crafting retains the
existing one-request reconciliation path.

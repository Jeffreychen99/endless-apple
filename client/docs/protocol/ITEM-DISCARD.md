# Permanent item discard

Discard removes an explicitly selected owned descriptor and quantity permanently. It is separate from ground Drop. Shared iPhone/Mac inventory UI uses a quantity selection followed by a final irreversible-action review; Cancel sends nothing. Playtest `discard` requires a fresh inventory key, item ID and positive quantity.

## Evidence and wire layout

Existing local official 0.4.58 disassembly: builder `0x50455c` serializes descriptor10 followed by quantity3; receive branch `0x51e79d` reads descriptor10, removed3, remaining4, weight2, capacity2. Builder comparison maps it to 0.4.59 `0x506188`. Domain identifiers45/100 use the existing version adapter; 0.4.58 raw38/13 becomes 0.4.59 raw35/14. Proprietary disassembly is not part of this document or repository.

Normalized receipt is23bytes: header2, descriptor10, removed3, remaining4, weight2, capacity2. Currency is refused. Receipt identity, amount, exact remainder and scene must match the pending consent. No optimistic removal or ground item is created. Pending discard excludes other inventory writes; timeout, malformed or mismatched receipts after transmission lock further inventory changes until reconciliation. Never automatically replay uncertain removal.

November11 official-server acceptance: Rare Rock864×7 removed with matched receipt and fresh inventory absence; cash stayed73,756. No other item was discarded. The initial request to a previously running old host was rejected as Unknown action before transmission; after rebuilding/reconnecting, one supported discard succeeded. Scrubbed personal receipt: `playthrough/runs/cleanup-discard-final-20261111.json`.

Validation: transfer/playtest selection passed707checks across4suites; both iPhone simulator and Mac app builds passed. Offline UI test covers control placement, quantity/final review, cancellation and confirmed count. Its simulator run failed during installation before test execution (NSMachError−308); visual acceptance remains in platform backlogs.

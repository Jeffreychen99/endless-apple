# iPhone and playtest audit — October25,2026

Scope: current repository paths, historical verification notes, actual Apple compilation/resource imports, official0.4.58 artwork/executable, and offline scene/UI regressions. No game login or phone deployment was performed. This is a source/fixture audit, not a promise that every historical live symptom is resolved on hardware.

| Area | Actual path and finding |
| --- | --- |
| Player/NPC tile anchors | Both use `WorldRenderer` → `SceneCompositor`; iPhone goes through `WorldFrameRenderer`. The earlier player/rat/pirate correction was already compiled into iPhone. A further shared defect remained: original NPC placement metadata was absent, and iPhone did not package it. Fixed with per-graphic metadata instead of another global shift. Sky Fox from the supplied screenshot is included in native fixtures. |
| Spell and quick-cast artwork | Skills, quick-cast and trainer share the icon reader. Its creature-atlas lookup was incorrect in both shared tests and native UI. Corrected to official gfx002/6 and exact crop rules, with pixel-identity tests for Dash. |
| Scenery/resources, elevation, stepping stones, depth, picking | Shared world renderer/appearance/map rules already execute on iPhone. Native rendering preserves scale/camera and uses original packed graphics. NPC placement now also affects the textured overview. |
| Movement prediction, joined walking, correction handling, attack-after-move scheduling | iPhone binds directly to shared `RechargedWorldState` and session scheduling; `WorldFrameRenderer` consumes local prediction, destination/via/facing and correction revision. These are not missing ports. Physical latency/feel remains a device check; no new movement rules were invented for this audit. |
| Effects, NPC status/poses, quest markers, ranged traces, speech | Shared scene inputs are forwarded by native session snapshots and frame input. Native speech is intentionally a UIKit overlay; spectator speech is composited into its image. Both receive renderer-derived placement. |
| Rendering optimizations/refactors | Native uses the shared terrain/scenery/pose caches, culling, immutable source catalogs and renderer facade, plus native-only cadence, obsolete-frame rejection and bounded retained-image buffers. It already avoids the spectator’s PNG encode/decode path. No duplicate renderer port was needed. |
| HUD/footer, inventory drag versus scrolling, quick-cast | Native-specific views/layout and gesture fixes are already in shared Apple presentation sources. Browser dashboards do not supply these UIKit controls. The supplied screenshot shows the new compact Sit/quick-cast row; current simulator coverage remains the validation boundary. |
| Resource inspection | iPhone receives shared resource amounts for rendering, Map inspection and normal node taps. Tap information and Map details now share original item names and reported count/capacity formatting; missing counts stay unknown and initial display zeros do not deny ordinary gathering. |
| Existing live-state investigations | Owned-skill refresh timeouts, a reported Dash confirmation timeout and Adviser dialogue remain documented shared investigations in the client backlog. This offline audit does not establish their server-side causes or reclassify them as missing iPhone ports. |
| Auto-miner/farmer dashboard, baiting/retreat, redemption, watchdogs and free ports | Tools-only runner/dashboard behavior. These do not belong in the interactive iPhone game engine. iPhone reuses the underlying protocol/state recovery where applicable. |

## Guarding against recurrence

Original NPC metadata is immutable and shared through `WorldAssetStore`, decoded once rather than per frame. Rendering, culling and feedback share the same placement calculation. NPC collision and scene identity remain separate from artwork offsets. Official spell artwork is decoded by one helper used by all Apple spell surfaces. Native-worker/direct-render comparisons now cover Skywonder with the reported Sky Fox, every facing and several scales; prior tests only checked loose foot ranges for two NPCs and whether arbitrary icon pixels were colored. Those checks could not establish correct artwork identity or per-graphic alignment.

Remaining client work and unresolved validation stay in [TODO.md](../../TODO.md). Durable evidence belongs in the relevant protocol or performance document; completed checks remain in test artifacts and Git history.

## Reproduce the focused checks

Run `client/scripts/test.sh --suite npc-placement --suite skills --suite scenery --suite scene-culling --assets .local/official-0458` from the repository root. `npc-placement` exercises both stationary and walking NPCs through the actual native rendering worker; it does not log in. Native simulator tests are `testSkyFoxTileAnchorWithPackedGraphics`, `testNpcTileAnchorsWithPackedGraphics` and `testOfficialDashArtwork` through the existing iPhone UI test launcher.

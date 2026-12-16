# Short gameplay reference notes

Reviewed October 9, 2026. Presentation evidence only; the current official server remains the product target.

## User-supplied clip

[Endless Online Nostalgia — Reaper Boss Guide](https://www.youtube.com/watch?v=UPjlciRclzg), channel Endless Nostalgia. YouTube displayed **1:52**. The title/description identify Nostalgia, not a verified recording of the current official client/server. Method: brief playback and sampled visible frames at 0:00, approximately 0:14, 0:30, 1:00, 1:30, 1:40 and 1:50. This was not a frame-by-frame timing analysis or uninterrupted full viewing. No video downloaded; timestamps link to the original.

| Sample | Directly visible | Useful implication |
| --- | --- | --- |
| [0:00](https://www.youtube.com/watch?v=UPjlciRclzg&t=0s) | Large dark enemy sprites around a smaller purple-clad figure; compact overhead health bar and MISS text; grass, rocks and openings share the isometric scene | Preserve relative actor scale and compact world-space feedback; this frame cannot establish who caused a hit or its rules |
| [0:14](https://www.youtube.com/watch?v=UPjlciRclzg&t=14s), [0:30](https://www.youtube.com/watch?v=UPjlciRclzg&t=30s) | Outdoor path/trees/sign; lower inventory lattice and side icon rails remain visible | Inventory can coexist with the world rather than replacing it; outdoor silhouettes and paths need visual clarity |
| [1:00](https://www.youtube.com/watch?v=UPjlciRclzg&t=60s) | Rail-lined ground with character above the same lower inventory shell | Different map scenery should not introduce another HUD theme |
| [1:30](https://www.youtube.com/watch?v=UPjlciRclzg&t=90s), [1:40](https://www.youtube.com/watch?v=UPjlciRclzg&t=100s) | Gray rocky/cave-like terrain, water/void edges and creatures; unchanged inventory structure | Maintain recognizable UI framing across environments; do not fill genuine map voids with invented tiles |
| [1:50](https://www.youtube.com/watch?v=UPjlciRclzg&t=110s) | Creator's end card | Not a client screen or styling reference |

The clip has guide captions, watermark, cropping and a decorative side treatment that differs from the user's desktop references. Do not port those into the app. Inventory coexistence across samples is visible; camera behavior during menu opening, exact movement smoothness, playback/editing speed, attack cadence, NPC dialogue, chest use, equipment mutations and portal semantics were **not verified**. No claims about current official-server functionality follow from this clip.

## Resulting design decisions

Use the user's eleven saved desktop captures as the primary material/layout reference. Use this clip for contextual world/HUD coexistence and scale only. Warm classic frames plus updated official status sprites remain the chosen style; do not copy a whole variant-client skin. The [gameplay guide](../design/GAMEPLAY.md) records mobile interaction requirements and official-server verification separately.

Reference evidence includes title, channel, duration, exact observed timestamps and server/version uncertainty. Edited or sped-up footage does not establish timing constants. Research tasks belong in [TODO.md](../../TODO.md#deferred-presentation-and-platforms).

October 9, 4:01 follow-up: reopened the linked 1:52 clip and sampled playback at 0:24 (outdoor path/inventory). This sample did not resolve equipped attack layers, and the browser session expired before further combat inspection. Animation fixes in this pass are grounded in the local desktop sprite-calculator/property-renderer source and current asset contact sheets, not a claim of verified video attack timing.


## Player interaction / trade reference — October 10

[Endless-online Trade](https://www.youtube.com/watch?v=MZIMvDcrDvE), Blood4lyfeMSB, 0:35. Sampled the actual video in the browser at 0:05, 0:15, 0:20 and 0:25. At 0:25, a wood-framed trade dialog has two equal recessed offer lists, participant names and Trading status above, item icon/name/quantity rows, side scrollbars, and original OK!/Cancel plaques below. Inventory remains visible beneath the dialog. Earlier samples show party and inventory panels using the same fixed lower HUD shell. This is an old classic-client presentation reference; it does not verify current-server packets or trade confirmation semantics. Context-menu row geometry instead comes from the desktop ContextMenuRenderer and original classic gfx002/41.

## Stat arrow reference — October 15

Opened and sampled actual browser playback of [Seventh Marcus: Leveling up faster](https://www.youtube.com/watch?v=gTr1LSJEGp8) near 0:02 and [MacKa PacKa: Basic Beginner’s Guide](https://www.youtube.com/watch?v=cGLLXARLTCw) near 0:10 and 1:45. These samples show the lower HUD but not a clear active stat-allocation sequence; they do not verify the triangle animation or exact official-client timing. No video was downloaded. The implemented triangles and dim/bright behavior instead follow the original classic gfx002/27 frames and the retained MonoGame StatsPanel plus its exact XNAControls 2.3.1 dependency: alternate out/over every 500 ms. See [implementation source notes](../design/DESKTOP-UI-IMPLEMENTATION.md#stats-point-outline-and-original-increase-triangles).

## Recharged combat presentation — October20

Reviewed actual browser playback and paused samples of [Endless Online Recharged - Pirate Attack World Event](https://www.youtube.com/watch?v=4pEJS6nP-f4), **EO Guides**, displayed4:11 (the referring gallery rounds to4:12). YouTube lists it as11months old. At [1:47](https://www.youtube.com/watch?v=4pEJS6nP-f4&t=107s), a crowded paved waterfront encounter shows red/pink damage numbers, narrow green/yellow overhead health bars, white impact flashes and character speech bubbles over fully rendered entities. At [1:57](https://www.youtube.com/watch?v=4pEJS6nP-f4&t=117s), pink MISS labels, several health bars and blue/white and orange effects coexist with character equipment layers. These are sampled observations, not an uninterrupted timing analysis. The title identifies Recharged; exact executable version and equivalence to0.4.58 are unconfirmed. No attack rate, projectile trajectory, effect identity, sound mapping or network rule is derived from these edited samples.

Also sampled [Endless Online Recharged - How to get to Sandfang Sting Duo](https://www.youtube.com/watch?v=FIztaUWeTTw), EO Guides,2:11 (gallery2:12), listed10months old. At approximately1:51 the character moves through textured cave scenery with a bright overhead effect; at2:01 two long encounter bars appear at the top right while scorpion-like creatures overlap the character. This supports maintaining world rendering beneath effects and separate encounter feedback, but does not establish a missing projectile or precise combat timing. Neither video was downloaded. The scene shake/jitter implementation is grounded in the executable addresses in the scene evidence document, not these combat clips.

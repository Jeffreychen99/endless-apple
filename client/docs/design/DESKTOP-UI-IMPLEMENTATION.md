# Desktop UI implementation study

Historical iPhone artwork study. The classic community-source observations below are not a behavioral reference for the current Mac client. Current Mac implementation evidence comes from the official Recharged0.4.59 executable and shipped data, documented in [the current protocol study](../protocol/PROTOCOL-0459.md).

Source inspection, October 9, 2026. This repository's desktop source describes the classic client implementation; it is evidence for layout and asset assembly, not proof that current official-server protocol or every updated binary behaves identically.

## Login

`.local/reference/monogame/EndlessClient/ControlSets/LoginPromptControlSet.cs` composes gfx001/2 with separate editable fields. The panel is at (266,291); fields at (402,322) and (402,358), 140 pixels wide. Text has four pixels of left padding, separate edge/interior/cursor artwork, ordered keyboard focus and Enter submission. Connect/Cancel use 91×29 regions of gfx001/15, at (361,389)/(453,389). Button states are separate atlas columns. A pending login task gates duplicate submissions.

Consequences: preserve a dark input interior with breathing room inside a real wood frame, and keep action lettering independent of target size. iPhone uses always-visible fields, Remember me at left and Connect at right. Desktop legacy input limits are not imposed on the current server.

`InitialControlSet.cs` selects splash graphics 41–44 and positions the figure at (229,70). The user's page-entry-only refresh rule governs mobile. The scene and foreground illustration are separate layers; foreground must stay inside the enclosing frame.

## Character selection

`.local/reference/monogame/EndlessClient/UIControls/CharacterInfoPanel.cs` uses the complete 276×123 gfx001/11 image at (334,36+index×124). It does not stretch the decorated center. The name occupies (165,26,89,22); level starts at (29,99). A CharacterControl renders the real appearance; Login/Delete are separate controls at (161,57)/(161,85), with pending-task protection.

This explains the former mobile defect: nine-slicing the complete card distorted its painted portrait/name wells, seam positions and caption. The mobile card now retains one aspect ratio and overlays dynamic content in those original regions. Its portrait uses the existing feet-anchored renderer. Latest mobile preference intentionally replaces the desktop column with one centered card and previous/next arrows. Delete is omitted. Smaller splash artwork sits below.

## Gameplay shell

`.local/reference/monogame/EndlessClient/HUD/Controls/HudBackgroundFrame.cs` assembles several original resources: gfx002/1 main frame, /21 top-left, /22 sidebar, /23 topbar. Topbar starts at (49,7), sidebar at (7,53), with a separate right strip at (629,53), plus explicit gap filling. The desktop effect comes from layered, naturally scaled edges, not one stretched brown background.

Mobile preserves stable world projection and control placement, adds tiled classic honey-wood perimeter strips and a transparent-centered control surround, and retains updated status sprites. Expanded menus overlay the world; opening one must not refit the camera. Further rounded-corner fidelity can reuse dedicated corner resources without stretching scene content.

## Reusable rules

- Distinguish whole decorated panels from blank frame pieces.
- Keep source-coordinate content wells and original lettering proportions.
- Tile grain at edges; preserve corner thickness and believable seams.
- Grow touch targets without growing bitmap letterforms.
- Gate pending actions, and stop held actions on modal input capture.
- Preview images verify layout only; live protocol behavior requires separate bounded evidence.

## Custom Check Connection lettering

Generated with the built-in image-generation tool, using the original gfx001/13 action sheet as a visual reference. This is custom matching lettering, not recovered EO artwork. Saved unchanged as `client/apps/resources/Assets/check-connection-lettering.png`, bundled on an original wood plaque. Graphic files remain ignored under the project asset policy.

Prompt: “Create ONE small game UI lettering asset, transparent background, exact text 'Check Connection'. Match reference classic Endless Online hand-lettered fantasy bitmap menu words (Create Account, View Credits). Tall condensed brush-script letters, strongly leaning right, cream/pale yellow fill, thin black/dark-brown outline and dark offset shadow. Narrow chunky strokes, connected handwritten lowercase, capital C each word. Not modern sans/typeset italic. One horizontal line, tightly bounded modest transparent padding. NO wooden plaque/screws/additional text. Laid over actual original wooden button resource. Rough pixel-era edges and narrow expressive proportions.”

The full generated image is preserved locally; source/reference resources and generated graphics are not added to Git.

## Material follow-up

### Compact sword footer

The October 15 revision uses 32 extra points plus existing bottom safe-area padding, below the first three navigation columns. The two lower-right columns hold Nearby Players and Map. The rounded stone well sits inside the enclosing wood with visible margins on all four sides and a dark upper/left cut plus a quiet lower/right catchlight; the sword retains its original proportions within that space. `DecorativeSwordFooter` extracts the original classic gfx002/1 sword from (18,338,36,124), keys the warm stone away from the cool metal in the native sprite adapter, trims transparent margins and rotates the resulting 118×28 sprite with its hilt to the left. Its aspect ratio stays intact. The native adapter traces the original metal’s alpha silhouette to create a fitted two-source-pixel stone cavity around the blade, guard and hilt, with a dark upper/left cut and pale lower/right lip. This custom contour shading is composited behind the unchanged metal pixels, with four transparent padding pixels for the lip. The stone floor has a quiet recessed edge rather than an amber button rim; the sword itself keeps the fitted recess. It is not rendered as a raised plaque. No decorated panel or sword is stretched through a nine-slice.

The custom pale stone material is saved at `client/apps/resources/Assets/sword-footer-stone.png`, generated with the built-in imagegen tool. It is bundled for native presentation; the original reference files and client archive remain local reference data. The empty material is cropped to fill the well; the original sword is composited independently.

Final generation prompt: “Use case: ui-mockup / material texture asset. Generate ONE empty pale golden stone texture, a very wide horizontal strip, for the background of a small retro Endless Online HUD footer. These references explain the material: image 1 is the preferred original cloudy yellow stone; image 2 is the rejected overly dark, high-contrast marbling. Output ONLY the flat stone MATERIAL, no sword, no wood, no frame, no borders, no text, no icons, no gradients or perspective. The finished app will add a thin recessed bevel separately, so DO NOT bake any bevel or lighting edges into this texture. Warm light ivory / pale honey / muted sandy gold, clearly lighter and a little less saturated than the game's orange-brown wood. Very subtle diffuse cloud-like mottling, soft irregular mineral patches just a slightly lighter/darker shade, low contrast. Not dramatic marble veins, not sharp dark polygons, not wood grain, not photoreal glossy stone. Soft low-resolution pixel-era game texture in the original reference's restrained style. Fill the entire image edge-to-edge with the same subdued material. Wide landscape strip approximately 4:1.”

Classic gfx002/1 supplies the small amber navigation plaque at (60,330,37,20) and the pale HUD surround at (110,454,400,14). gfx002/28 supplies the quiet amber panel interior. The current gfx002/17 equipment sheet supplies the compact sword category glyph (5,31,16,16); dark backing is keyed out for placement on the amber attack plaque. The earlier 8-pixel plank-strip fill and dark header-well button crop were inappropriate for large control surfaces. Login retains the classic gfx001/23 perimeter with a clean amber interior instead of stretching its painted inner bands.


## Original inventory artwork and footprint metadata

The current item table's nonreserved records are 78 bytes. Inventory graphic is the EO short at offset 1; the size char is at offset 74. The size mapping agrees with upstream `EOLib.IO/ItemSize.cs`: width = size / 4 + 1, height = size % 4 + 1 for values 0–7. gfx026 uses resource `inventoryGraphic * 2`. Checked all 1,501 nonreserved installed records: every referenced inventory graphic exists. Reserved short records retain safe unknown-art/1×1 fallbacks.

Item art is drawn at a shared 26-source-pixels-per-cell scale, bounded by its footprint; a small placeholder inside a large footprint must not be stretched into a giant icon. Quantities overlay quietly, and names appear on selection. This is read-only inventory presentation; item action packets require independent verification.

## Native presentation and input review

World buffers are opaque RGBA. The iPhone now wraps that buffer in an sRGB CGImage/UIImage, retaining its data provider, instead of running a PNG compression/decompression cycle per animation frame. PNG remains the export format for offline artifacts. A colored-corner fixture compares native and PNG presentation for orientation/channel fidelity.

Held controls schedule timers in common run-loop modes to remain active during touch tracking. The Xcode test runner exercises actual press/release as well as synthetic layout checks. The HUD is an accessibility modal region so VoiceOver cannot reach login controls behind the active world.

Splash size is calculated after the control stack finishes arranging hidden/visible states. Controller-level layout callbacks alone were too early for the selection transition and allowed Back to cover the illustration.

## Attack anchor correction (October 9 afternoon)

Current executable 0x5ac3ea–0x5ac963 composes melee poses on the same canvas as standing (body standing x34, y19+gender; world-relative origin x43, y19+gender). Wind-up body x30−gender and strike x32+gender yield −13−gender / −11+gender. Boots retain the standing resource for wind-up; strike uses +10 (0x5ac5ae–0x5ac66f). Head x28 becomes x26 on front strike, or x26+2×gender on rear strike; front y12−gender, rear y8. These differ from the former centered body, always-striking boots and −4 head shift. Body, armor and weapon frame selection use one actor pose snapshot; no independent equipment timer is introduced. Offline equipped contact sheets cover both genders, four directions and both attack phases. This is visual alignment evidence, not confirmed combat damage.

Classic gfx002/1 contains the rounded top corners at (0,0,64,54) and (576,0,64,54), the inventory bag glyph at (69,334,20,12), and the character/paperdoll head glyph at (599,374,20,12). Black is keyed transparent in the frame aperture. Original corner cap sizes must survive resizing; cutting a rectangular transparent hole destroys them.

### October 9, 3:40 feedback corrections

- Login scene gfx001/30: extend only rows 200–469 as backdrop. Rows 470–479 are the complete bottom wood band and are rendered once in front of the splash. The prior 472–479 overlay left two stretched wood rows behind the art, making the figures appear to overlap the frame.
- Desktop `InventoryPanel.cs` locates Paperdoll at gfx002/27 `(39,385,88,19)` with its surrounding panel gfx002/44. Mobile trims that title to `(51,388,65,13)` so its opaque padding cannot cover the rim, then uses those original title pixels plus the double-rim region `(380,0,98,35)` of graphic 44, separated so the title is not stretched with the border. The right control column has Paperdoll above a wider held-Attack button; the disabled Use action is omitted.
- Top chrome extends to screen coordinate zero, including time/Wi-Fi/battery. Rounded desktop corners belong at that upper edge; the viewport below the status tracks uses straight side pieces. Do not put a second rounded arch immediately above/below the tracks.

## Nearby Players and Map

Native NearbyPlayersView consumes the existing current-scene actor snapshot, excludes self, orders names, preserves rows through position-only updates and opens the existing correlated read-only Paperdoll flow. No online-roster protocol is inferred.

MapOverviewView adapts MonoGame MiniMapRenderer’s marker roles and isometric proportions to a transparent UIKit overlay above the existing game frame. Opening retains the current camera and zoom; ordinary following continues until an explicit map pan or pinch. `WorldView` projects the same 64×32 scene coordinates, supplies inverse projection, and preserves pinch anchors. A map inspection request overrides camera/scale on the existing single scene worker, artwork cache and motion state. Closing removes that request and restores gameplay's own camera/zoom. Visibility/map epochs reject stale frames across toggles/transitions. Gesture requests may advance while a previous frame renders: present that completed frame with its matching projection, retain the newer canonical request, and coalesce the next render. This avoids starving presentation during a drag. Both modes use `WorldZoom` for the same 0.25×–2.5× visible range and viewport-derived raster density, capped at 640 pixels wide. Scale below 0.5× draws into the bounded buffer instead of growing it. The Fit action is removed; Attack clears inspection in either mode, retains zoom and resumes interpolated player following. Current character coordinates appear in the legend independently of the inspection center. Camera scale is converted with raster width, so changing density never changes visible zoom. No overview timer, second renderer, duplicate actor cache or extra scene image remains. Gameplay destination brackets hide while Map is open. Full sprites, doors, terrain and scenery share gameplay rendering; combat feedback stays legible and its anchors follow scaled sprite positions.

The overlay consumes the actual presented camera/scale and UIImage aspect-fill geometry, so grid and tiles match the displayed pixels. Projection coefficients are cached on camera/resize changes, avoiding native Bounds access per tile. Scaled sprite blits calculate clipped bounds once and reject fully offscreen sprites before their row loops. Actor animation alone reuses the overlay layer. Offscreen restricted tiles, markers and accessible targets are culled; visible marker geometry/name updates avoid redundant native setters. Markers come from the current scene only; players/NPCs are never invented. Self and current actors are rendered by the normal scene worker, not a separate map snapshot.

Classic gfx002/45 supplies nine 27×14 cells: 4 green player, 5 red creature, 6 orange self, 7 blue exclamation, 8 purple NPC. Each original cell and its 28×14 tile backing are precomposed once into a reusable image; one 50%-opacity blit replaces temporary per-marker transparency layers. Nearest-neighbor sampling preserves pixel edges. Ore/wood use custom tile diamonds, with hollow depletion and opaque cream self/selection outlines retained. The current graphic 45 is unrelated button artwork. Image ownership remains with the overlay.

Markers retain accessible targets covering their artwork with a 44-point minimum. Accessibility proxy buttons pass ordinary touches to the canvas, whose diamond hit test prefers visible artwork over neighboring padding; VoiceOver activation resolves the named marker. Overlapping markers are grouped near the nearest hit. Inspection remains a bounded scrolling amber well, with live identity updates, destination-name caching and read-only behavior. Blank taps, camera gestures, hiding and scene changes clear selection. The quiet half-point grid uses alpha 70/255.

Icons: classic gfx002/1 quill at (66,433,28,13) now belongs to Stats; current gfx002/24 journal at (190,35,23,25) belongs to Quests, and group at (4,35,23,25) to Players. Their original well colors are keyed out exactly as for the posture glyphs. Map uses classic gfx002/1 house (69,353,24,13), Skills its wizard (66,373,29,13), and Chat its bubbles (66,414,28,12). Crops include the roof tip/hat/wand and stop before the source button’s lower frame row. All retain aspect ratios, source outlines and accessible labels.

### October 15 border and icon palette refinement

Shared DesktopHudArt.Button retains the classic amber interior/bevel and adds a one-source-pixel black outline with clipped corners, preserved by its resizing caps. D-pad keys use that same edge without an overlaid brown border. Gameplay drawers have thin black boundaries. The HUD perimeter and wood joins have black ink paths above their texture pieces, while the sword inlay uses an embedded cut instead of a raised button border.

All gameplay action glyphs use the same native GoldIcon adaptation: alpha is unchanged, dark source tones remain dark ink, and each icon’s 95th-percentile highlight anchors a common brown → gold → cream ramp. This replaces independent brightness multipliers and grey attack metal; decorative sword metal, text, state marks and item sprites remain original. House and wizard come from the user’s classic HUD reference, not generated replacements. All seven bottom glyphs are trimmed to visible alpha bounds and sized to Inventory’s visible ink area at 32 points wide, with 44×28 point limits and unchanged aspect ratios. Current sizing replaces the earlier 36/32/28 point boxes.

### Rail occlusion and inlay alignment

The screen wood is above navigation and decoration, so the old x=3 Inventory button and x=8 sword panel lost their left borders beneath its ten-point rail. Use a common five-column layout inside both rails, with three-point button gutters; align the inset’s upper edge with the footer actions and its right edge with the first three navigation columns. Keep the rounded well three points beyond the side rail and four points above the inner bottom rail, so its left/bottom corners remain visible. Footer actions stay in columns four/five. Keep world projection and control-row geometry unchanged.

DesktopWoodFrame’s opt-in black outline layer is applied only to the gameplay screen/control frames. Trace the original classic corner’s transparency boundary for its rounded inner contour, and draw both rail edges, the aperture and wood joins without covering texture. Cutscenes omit the hidden control-row joins. Login framing retains its existing treatment. The stone well rounds all four corners at six points, with its floor inset 1.5 points. Its dark upper/left cut and subdued lower/right catchlight give the panel depth, and the sword silhouette depression is preserved.

### Stats point outline and original increase triangles

`StatPointBorder` replaces the corner + badge with a noninteractive, clipped-corner 2.5-point pale yellow-gold stroke and a small warm halo. It shares a common-mode 500 ms timer with all six `StatIncreaseButton` controls. This matches `StatsPanel`'s `FlashSpeed = 500` and XNAControls 2.3.1 `OnUnconditionalUpdateControl`, which swaps out/over rectangles each interval; it is a discrete two-state flash, not an opacity fade. The common clock derives its phase from elapsed monotonic time and continues through movement and scroll tracking, stops on background/detach/cutscene, and becomes steady under Reduce Motion. Confirmed positive stat points control the navigation outline; zero/unknown hides it. Accessibility retains the point count.

Classic gfx002/27 supplies out (215,386,19,15) and over (234,386,19,15). The upward triangle occupies local (4,4,11,7). `DesktopHudArt.StatIncrease` removes only the surrounding wood using its original silhouette, explicitly restores opaque black ink, and adapts the source shading to a dim bronze fill / pale yellow-gold frame. UIKit displays this at 20×15.64 with nearest-neighbor sampling and a small yellow halo on the bright frame. The source proportions are deliberately narrower and taller at the user’s request; the invisible 44×44 target and lack of an amber button background are unchanged. `CanOfferStatPoint` preserves presentation availability during in-flight movement, while `CanSpendStatPoint` and socket-dispatch validation still wait for the movement acknowledgement. Triangle artwork/halo follow availability and the common phase independently of native button readiness; unavailable points/data or a pending allocation remain dim. Repeated readiness setters are ignored when unchanged, and frame/halo swaps disable implicit Core Animation actions. Artwork ownership stays with the HUD image collection.

Source: retained MonoGame `HUD/Panels/StatsPanel.cs`, and [XNAControls source at the installed package commit](https://github.com/ethanmoffat/XNAControls/blob/7ab1d99390b1ddc5a81322173c68cdee63fedcd1/XNAControls/XNAButton.cs). Browser video samples did not establish allocation animation; see [reference limitations](../references/VIDEO-NOTES.md#stat-arrow-reference-october-15).

### Two-column Stats drawer

`CharacterStatsView.Summary` places Level/XP and both point balances in four equal text columns below the Stats title, aligned with the ruled table’s bounds and center line. Muted 12.375-point pixel captions sit above larger 16.5-point cream numbers, with full accessible labels and no character-name subtitle. This fixed sibling of the scroll view retains its values while the attribute grid scrolls. `AttributeRows` contains the three upgradeable attribute pairs; `DerivedRows` contains the four vitals/combat pairs. Each group has its own heading, ruled amber table and dark outline, with twelve points of wood between the groups in a shared scroll view. Header values preserve their original identifiers and server data semantics. Each grid cell places its value immediately below its label; training cells retain a separate 44×44 triangle touch area. Confirmation remains full width above the ruled grid. Default hints/spacers stay omitted. Only selection confirmation or unavailable point data receives an inline header; all training status messages use the same world popup as pickups. `NoticeSource.Training` deduplicates updates, preserves unrelated notices, holds pending feedback and expires completed messages after five seconds. The grouped region is 388 points, excluding the fixed summary. The summary uses the same eight-point text insets as the table, with a small gap before the first ruled row. Permanent world/control geometry is stable when menus change; the four-point footer increase is intentional.

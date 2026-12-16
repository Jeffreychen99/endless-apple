# Shared iPhone UI style

Design contract distilled from user feedback through November 13, 2026. This specifies the target, not completed functionality. Track implementation and verification in [TODO](../../TODO.md).

## Core direction

The app should feel like the original Endless Online desktop client reorganized for an iPhone. Keep the iPhone client portrait-only, including when the device turns sideways. Preserve the desktop's illustration, textured wood, beveled frames, pixel artwork and lettering; adapt placement, proportions and touch targets. Full desktop HUD parity is not required.

The latest explicit user feedback wins over this document. Shared rules live here; screen-specific rules live in [HUD](HUD-STYLE.md), [login](LOGIN-STYLE.md), and [character selection](CHARACTER-SELECT-STYLE.md). Do not treat existing placeholder UI as the design reference. The native Mac host reuses these components; desktop window/input acceptance remains separate from iPhone visual approval.

## Consistency and spacing

Consistency and balanced spacing are primary acceptance criteria across the client. Related controls share icon palette, pixel density, button treatment and alignment. Use UI glyphs for navigation, not inventory item artwork. Avoid one-off descriptions beneath an otherwise uniform action menu. Size panels around their content, avoid duplicate identity labels, and keep inspection/detail updates from resizing their main content. Propose replacement HUD icons for user selection before adopting them.

## Visual patterns distilled from the reference set

See the [annotated reference library](../references/README.md). The consistent identity is warm, handmade fantasy cabinetry surrounding a lively illustrated/pixel world. The UI feels like a wooden board with fitted compartments: materially rich at its edges, orderly and quiet where information must be read.

| Observed pattern | Implication for the iPhone client |
| --- | --- |
| Honey-colored perimeter planks, visible seams and rounded upper world corners | Treat the screen as one enclosing frame, not a collection of unrelated floating cards. Carry texture around joins and preserve the characteristic world aperture. |
| Repeated light rim → dark outline → inset edge → content surface | Build a shared frame hierarchy. Nested wells should feel recessed, with modest bevels rather than soft modern drop shadows. |
| Light outer wood, medium amber panel boards, deep brown text/input wells | Use contrast by surface role. Wood surrounds readable dark wells; do not put strong grain behind every line of text. |
| Cream/slightly yellow lettering with dark edging; decorative italic action words; compact upright data text | Separate display/action lettering from body/data typography. Do not make chat, quantities or tables ornate just because the buttons are. |
| Mostly quiet tan/brown chrome; saturated colors in characters, item sprites and status marks | Let art and state carry the color. Avoid recoloring every control with bright modern accent colors. |
| Small metal screws, seams, ruled divisions and hard-edged bevels | Use original details at believable scale; do not enlarge screws, border thickness or grain with an oversized panel stretch. |
| Large outlined, softly shaded splash illustration; much smaller crisp in-world sprites | Preserve both scales of art. Login is an illustrated scene; gameplay is a pixel scene. Do not flatten them into one generic illustration or icon style. |
| The same shell holds chat, settings, inventory and tables | Reuse frames, wells, scrollbars and button states; change content organization rather than inventing a new visual system per panel. |

### Combining the two visible design families

The classic examples favor brighter honey wood, parchment/landscape backgrounds, screw-ended rectangular menu plaques and inset grid panels. The updated examples show more olive/dark-brown wells, clipped/beveled button ends, stronger outlined splash art and pictorial heart/status tracks. Both use framed boards and cream action lettering.

Chosen direction follows the user's preferences: **warm classic wood and framing, updated status sprites, original current-client art, and a coherent button family within each screen**. Do not mix a dark newer Credits plaque, a generic system Check Connection button and an unrelated classic sign-in button. Shared treatment matters more than copying whichever crop is easiest to find. Screenshot tones are qualitative references, not calibrated color samples; inspect source assets before choosing transformations.

### Shared component vocabulary

- **Outer frame:** textured wood surround and physical seams. Most visible at screen/viewport edges.
- **Panel:** framed medium-wood board grouping related controls. Use one clear primary boundary rather than repeated oversized nesting.
- **Content well:** darker recessed region for text, lists, credentials or portraits. Less texture contrast than the outer frame.
- **Action plaque:** original beveled wood with cream action lettering. Consistent proportions and darkened pressed state. Pair related actions on a common baseline.
- **Icon button:** compact amber inset tile with original dark/gold glyph; enlarge the glyph enough to read while retaining edge space.
- **List/table:** shared well with fine dividers, aligned rows, compact headings and an edge scrollbar. Avoid independent card styling for every row.
- **Modal:** same frame/well system over the still-visible world; title well, content well and anchored footer actions. It must not recenter the camera.

These are reuse boundaries for implementation, not new framework requirements. Shared frames and button rendering should serve all three screen types.

## Composition, depth and attention

The reference set is cohesive because its hierarchy stays consistent across very different content. Preserve these rules when an exact desktop layout cannot fit:

1. **One scene, one enclosing shell.** Login/selection use an illustrated backdrop; gameplay uses the world. The wood enclosure connects them. A new feature should inhabit that scene, not introduce another visual theme.
2. **Three surface depths.** Outer light wood encloses medium panel boards; dark wells receive editable/readable content. Fine rims explain depth. Reserve nested frames for a real grouping (portrait, name, list), not every label.
3. **Decoration belongs at boundaries.** Grain, screws, corner joins and bevels supply character. Text and item regions stay comparatively quiet. Do not apply noisy wood uniformly behind all content or replace the perimeter with a flat color.
4. **Hierarchy through placement and contrast.** Faces, equipped sprites, status marks and selected items are focal. Supporting captions and weight/level values are smaller and quieter. A bright blue system button must not become the strongest element in a warm EO scene.
5. **Consistent axes within asymmetry.** Art can be off-center and irregular; form labels, card edges, action baselines and list columns should align precisely. Asymmetry is planned negative space, not arbitrary offsets.
6. **Density by content type.** Inventory is spatial; chat is linear; stats are tabular; choices are short lists. Share their shell without forcing them into one generic card layout.

### Layer and state rules

- Gameplay order: world and actors → world-anchored markers/balloons → permanent HUD → open menu/dialog → modal input capture. A modal covers the world without altering its projection. Exact occlusion between world sprites belongs to [gameplay](GAMEPLAY.md).
- A button's pressed darkening is transient. A selected tab/item needs a separate persistent inset/highlight treatment; disabled and pending controls must also be distinguishable. Prefer verified desktop state assets; do not claim a screenshot establishes unseen hover/press behavior.
- Keep panel geometry stable through empty, loading, populated and failed states. Put feedback inside the panel it concerns, and retain useful previous data when it is safe to do so.
- Artwork style has two intentional scales: expressive outlined splash figures and crisp small world/item sprites. Both belong together through common colors/materials; neither should be resampled into blurry background decoration.

### Fidelity and adaptation boundary

Preserve source texture scale, border logic, lettering proportions, recognizable icons and item silhouettes. Adapt safe-area padding, content scrolling, touch targets and screen arrangement. Never copy video captions, watermarks, compression artifacts or sample character data as client UI. The [video notes](../references/VIDEO-NOTES.md) separate observed presentation from uncertain gameplay mechanics.

## Materials, frames and color

- Use actual desktop wood-panel artwork for buttons, frames and panels. Grain must be visible; a flat brown fill is not an adequate substitute. Carry the material through intended top/bottom chrome and safe-area extensions.
- Aim for the warm golden/honey wood of the user's classic desktop references, with darker inset wells and crisp dark edging. Prefer original matching resources. If a tonal adjustment is needed, preserve the grain and apply it consistently to related components.
- Use crisp thin black outlines around gameplay plaques and wood framing, including inner/outer rail edges, rounded top corners, the world aperture and horizontal joins, preserving the amber bevel and grain inside. Keep complete controls inside the rails so wood cannot cover their edges. Keep corners, bevels, edge thickness and texture scale consistent. Use edge-preserving slices and tiled interiors where appropriate. Do not stretch an entire decorated panel or button to fill arbitrary bounds.
- Distinguish intentional wood framing from accidental opaque rectangles underneath controls. Do not cover the world or illustration with a backing slab merely to fill unused space.
- A screen must look like one set of desktop controls: consistent material, border treatment, lettering scale, pressed state and spacing.

## Artwork and text

- Source production art from the original desktop resources. Prefer originals over generic system symbols. User update: matching custom pixel art is permitted for D-pad keys and other UI cosmetics where it improves the mobile port; preserve the palette, crisp edges and bevel vocabulary, and record which assets are custom. Latest user feedback permits replacing the attack sword with a suitable original combat icon.
- The compact decorative footer uses the original classic gfx002/1 sword matching the supplied screenshot, rotated with its proportions intact. Its lighter stone texture is custom matching artwork. The carved indentation follows the sword silhouette, not the rectangular panel; keep the sword separate from the attack button and other controls.
- Keep sprite and bitmap-text aspect ratios intact. Preserve pixel edges with nearest-neighbor sampling where appropriate. Scaling a touch target must not stretch its lettering.
- Give gameplay action/navigation glyphs one brown/gold/cream palette with dark outlines and preserved source shading, including Attack. Preserve the decorative sword’s original metal colors, the stat-increase triangles’ source shading adapted to a bronze/yellow flash, and the original lettering/status colors. Prefer sufficiently large original icons for compact gameplay controls; avoid redundant text. Retain accessibility labels even when visible labels are omitted.
- When visible text is needed, use the desktop's original lettering/font where available. For dynamic text without a recovered font, use a consistent readable fallback, document the limitation, and do not present it as an exact match. Georgia/system fonts in current code are not a permanent design decision.
- Preserve intended transparency/color keys. Logos and illustrations must blend into their background without a visible mismatched rectangular patch.

## Composition and interaction

- Plan the artwork region and control region together. Use intentional asymmetry on login. The latest selection design deliberately centers one carousel card and smaller artwork below. Keep important faces, poses and focal artwork clear of buttons.
- Respect phone safe areas and keyboard space. Controls must remain usable on small phones and with longer character/item names. Scroll content when needed rather than shrinking controls until unreadable.
- Use at least 44-point touch targets as the working mobile baseline, with visible separation. This is an implementation baseline, not a requirement to enlarge the source bitmap itself.
- Buttons darken slightly while pressed and restore on release/cancel. Do not change their geometry or move neighboring controls during a press.
- Keep feedback subtle and in the desktop style. Show real state: unavailable stats must not look full, an outgoing request is not confirmed success, and fake preview values must remain confined to explicit previews.
- Keep technical diagnostics out of normal gameplay. User-facing errors should be concise and actionable.

## Resource starting points

Paths below are local source resources, not permission to commit/distribute the client archives. Graphic numbers are the IDs used by `EgfArchive.Bitmap`, not raw Windows resource IDs. Inspect crops before use; this is not an exhaustive atlas.

| Source | Use |
| --- | --- |
| `.local/official/gfx/gfx001.egf` | Login/selection background, splash art, panels and word buttons |
| gfx001 graphics 30–36, 41–44 | Background variants and foreground illustrations |
| gfx001 graphics 2, 11, 13, 14, 19, 23 | Login/character panels, button sheets and frame resources; inspect for intended role |
| `.local/official/gfx/gfx002.egf` | Gameplay HUD resources |
| gfx002 graphics 1, 28, 50, 51, 58 | Viewport frame, wood, buttons, panel frame and updated status tracks |
| `client/apps/resources/Assets/attack-sword-crop.png` | User-approved exact sword crop |

Record archive/graphic/crop and any transformation near the asset code when adding a resource. Reuse shared rendering/components where the visual rules are shared.

## Review checklist

For visual revisions in an ongoing mockup review, always include an updated screenshot/mockup with the response, even for small color or shading adjustments. Do not make the user ask again. Do not repeatedly regenerate full-screen mockups: this degrades unrelated artwork. Prefer native renders or focused icon previews from original references while keeping the rest of the screenshot intact. Clearly distinguish illustrative mockups from native app captures.

Compare the actual rendered result with the saved reference and the applicable screen guide. Check texture continuity, bitmap proportions, state changes, readable icons, pressed feedback, safe areas, keyboard layout, and unintended overlap. Use screenshots as review evidence, not as proof that server actions work. Keep any remaining mismatch in the TODO.

## Typography and material correction (October 9 review)

Two distinct roles are required: cream/light-yellow, dark-edged cursive bitmap titles/actions; upright pixel body text for names, levels, credentials, chat and values. Do not substitute Georgia or system sans as the permanent style. Original classic resources are available in `.local/packages/endlessclient.binaries/1.4.0.2/build/net462/client/gfx`: gfx001/15 has Login/Delete, gfx001/11 has Character, gfx001/13 has View Credits. Use lettering without stretching its aspect ratio. Original classic gfx002 provides the requested brighter orange wood; current gfx002/58 remains the status sprite source.

The repository's `.local/reference/monogame/EndlessClient/ContentPipeline/BitmapFonts/sans_11px` atlas is an un-smoothed Microsoft Sans Serif bitmap font. `client/scripts/build-ui-font.py` adapts those existing glyph pixels to local native outlines for UIKit input, maintaining the pixel shapes; this is a desktop-repository source, not a claim of recovering the current official binary's embedded font. Generated font resides in ignored `.local/ui-fonts`. Prefer whole/half pixel multiples and verify readability on device.

Historical implementation used Carter One and recovered word sprites. The current action-button target is the unified custom lettering specified below; original sprites are shape references, not an exception allowing inconsistent peer buttons.


### Decorated panels versus frame pieces

A complete decorated panel is not a generic nine-slice: preserve its aspect ratio and position dynamic contents in its source-coordinate wells. Build expandable shells from actual blank edge strips with tiled grain. Never stretch a caption, name well or portrait well as part of a frame center. The [desktop implementation study](DESKTOP-UI-IMPLEMENTATION.md) records source evidence and the chosen mobile adaptations.

### Material scale and second-pass review

Do not repeat a narrow perimeter strip across broad panels: it exposes plank joins as a noisy grid. Perimeter wood, quiet amber panel material, and inset navigation plaques have different jobs. Inspect all three in fresh renders, then do a separate second pass against user feedback before reporting completion (AGENTS.md).

When refining an existing title image, preserve its established letter shapes, proportions, slant, cream fill and dark outline. Use a conservative definition cleanup from the original reference, retaining pixel-style edges; do not substitute a new decorative font or turn it into polished HD lettering. Paperdoll uses this treatment on the same amber plaque as adjacent controls.


### Action lettering consistency — November 13

Text commands use the shared outlined decorative action lettering across login,
account/character forms, player actions, More, confirmations and service panels.
Use the shared action helper so changed captions retain the same typography and
disabled labels stay muted. Use original word artwork as visual reference. Names,
item rows, numeric values, descriptions and inputs retain the readable desktop
body font. Do not mix plain body lettering with decorative lettering for peer
commands such as Paperdoll, Trade and party actions. The iPhone player menu uses
the same generated lettering for all four commands, replacing the two word
sprites there to honor the user’s consistency request.


### Current button design contract — November 13

The latest lettering direction is **G3 refined, with screws removed**. Wood color
is governed by the existing client frames and HUD, not the orange G3 mockup. This supersedes D6A,
F outline experiments, and the earlier G variants. See [button reference and
provenance](../references/buttons/README.md) and the saved mockup. This specifies
the target; it does not claim that the runtime font already matches it.

- Use simple framed wood buttons without screws, rivets or screw holes, following
  the original character-card Login/Delete controls. The screenshot's lower
  Create/Password plaques have screws; those are not the chosen treatment.
- Use full, soft hand-painted strokes, a forward lean, open counters, and small
  irregularities within a steady overall rhythm. Preserve character across
  repeated letters through stable contextual variants; never randomize on redraw.
- Capital **L** has a softly curved slanted stem, rounded top and short rounded
  foot. It fits the word naturally: no tall geometric block L, enclosed loop,
  sweeping swash or underline. Lowercase **l** retains its narrow script loop.
  Spell **Login** with a capital L.
- Lettering is slightly fuller than the earlier G3 comparison, with a tiny visible
  bitmap stepping on its edges. Keep the wood at its original resolution. Avoid
  coarse pixelation, distressed noise, smooth modern calligraphy and exaggerated
  cartoon flourishes.
- Keep opaque muted cream/parchment text and a restrained dark warm-brown outline.
  F's palette was preferred over the lighter F2/F3 experiments. No transparent
  fill, white highlights, extrusion, bevel or drop shadow on the letters. The
  outline must remain visible at actual iPhone size without dominating the fill.
- Treat wood, text fill, outline color, outline thickness and letter shapes as
  independent properties. A request to change one must not alter the others.
  Generated mockups can drift; compare against saved references before adoption.
- Use one shared action treatment across login, character/account creation,
  menus and service actions. Body text, inputs, quantities and detailed rows
  retain readable upright typography. Preserve text aspect ratios and touch targets.

Use shared HudButton/EoTypography helpers for production changes. EO Hand Painted
Pixel version 2 now uses G3 source contours, a matching full alphabet, and actual
approved L/l shapes on a 48-pixel cap grid. Eight case-sensitive word ligatures
preserve approved captions; contextual alternates give other words stable small
variations. The latest material authority is the existing original wood frames
and HUD. Source button/panel material from that same family, preserving visible
grain, inset bevels and a modest black edge. Do not retint the existing UI toward
the generated orange button palette. Do not flatten the texture or replace a
framed plaque with a borderless brown rectangle. Outer plank rails, interior
boards and recessed wells can keep their distinct structural roles while sharing
one palette. Use shared material helpers so newly added menus cannot drift.
Preserve the accepted lettering, its fill, its outline and its sizing. Captions are cached transparent images:
rasterize the shaped letters with a 10%-of-font-size centered contour, then paint
the opaque fill over it, leaving about 5% outside the glyph. Fit that single image
as a unit; never fit outline and fill independently or let an inward stroke thin
the cream. Normal fill is RGB222/196/144 and outline RGB55/32/8. These
implementation details do not substitute for visual acceptance. Judge fresh native captures at actual
phone size, including long labels and disabled states. Keep implementation and
visual acceptance status in the applicable TODO, not inferred from this mockup.

The November13 iPhone screenshot exposed differences missed by the earlier large
AppKit proof. Verify actual HudButton UIKit renders at phone dimensions, including
short/long captions, normal/disabled/selected states and attributed-only actions.
The offline `--button-style-preview` diagnostic exercises those exact controls.

For material changes, verify the complete iPhone composition: login frame and
buttons, HUD header/footer and controls, More, a nested service form, and account/
character forms. Inspect actual iPhone simulator captures with an independent
second pass. A Mac UIKit component proof alone does not establish that the
surrounding iPhone paneling matches.

### Full HUD material coherence — November 14

Use the [approved full-HUD target](../references/buttons/full-hud-wood-target.png)
for the shared material relationship: textured boards, thin inset bevels, small
symmetric clipped corners and matching action/icon control surfaces. Its gameplay
is fictional. Preserve the accepted G3 lettering rather than reproducing incidental
AI text shadows, script character names or a text replacement for the More icon.

Blank material is sourced from the original glyph-free gfx001/23 board, never
reconstructed from captioned gfx001/15. The broad board and a joint-free individual
plank serve different surface roles while retaining the same original palette.
`DesktopLoginArt.WoodSurface`, `WoodBoard`, `CleanPanel` and `BlankPlaque` are the
shared entry points. HUD/control backing, header, chat toolbar, panels and action
plaques must not silently return to different material sources. Texture must retain
natural scale on large controls; review repetitions and seams in actual native
captures. Original perimeter silhouettes and palette stay consistent; rail surfaces follow the textured timber rules below. Mac retains its original
current-client board palette, while iPhone uses its classic honey-wood sources.

Use `DesktopHudArt.ControlButton()` / `BlankPlaque(control:true)` for tall attack,
movement, quick-cast and icon controls. Their square source face preserves grain
proportions; text actions use the wide plaque source. Both share the same original
material, thin bevel and edge-preserving resizing. Do not stretch a shallow text
plaque into a tall attack tile.

### Action-letter spacing

Use the action font's optical pair kerning, including contextual variants. Italic
capitals must not leave isolated gaps before lowercase letters (for example,
“Invite to party,” “Forgot Password,” and “Trade”). Preserve approved whole-word
contours and natural word spaces; never fix a loose pair by applying negative
tracking to every caption. `check-action-font.swift` verifies native kerning and
unchanged approved word widths.

The shared `CleanPanel()` uses a complete 384×512 original-wood board with fixed
ten-pixel perimeter caps and stretch resizing. Do not restore UIKit tiled cap
images: native review showed they omitted the trailing/bottom rail. The larger
canonical board avoids stretching a shallow login crop through tall service
panels; preserve all four rails and inspect both short and tall native renders.

Square material also applies to carousel arrows, inventory tabs, emote choices,
quantity steppers, compact close controls and character-appearance choices. Keep
their existing symbols and data lettering. Close controls use a simple upright
× rather than a decorative action letter. Wide text commands retain the accepted
caption shapes and wide plaque source.

### Panel frame ownership and content insets

`CleanPanel()` artwork owns its complete outline and bevel. Apply
`WoodPanelStyle.Apply(container)` when installing that frame; do not add a second
layer border or corner treatment on top. The same rule applies to framed button
artwork. Keep input/list/content-well borders: they describe separate recessed
regions. `DesktopWoodFrame` owns the enclosing viewport rails and their explicit
outline, which is a different structural role and must not be removed. Original
character cards and paperdoll panels retain their authored wells and proportions.

Keep labels, close buttons and content at least 12 points inside panel bounds,
clear of the ten-point rail. Existing 14/16-point spacing may remain. Close controls
retain a 44-point target. Compact panels must scroll their inner content rather
than push titles or controls into the frame. Map inspection and nested auction
sale review use the same framed shell as More and other service overlays.

### Action lettering versus selectable data

Decorative lettering belongs to short action commands. Player names, destinations,
item names, classes and target rows use the body font, even when tappable. Set
`HudButton.IsTextAction = false` before assigning their titles so the caption
renderer does not replace the body font. NPC prose choices use left-aligned,
underlined body text with multiline wrapping and no automatic shrinking; keep
short footer commands such as Cancel and OK in the approved action style.
Phone service data rows use `PhoneServiceForm.DataButton`, which measures wrapped
body text at the available width and preserves the minimum touch target. Do not
route destination/price or package-option rows through the action-caption helper.

### Compact content and state indicators

Keep footer commands outside scrolling content and above the keyboard. Measure
long descriptions and data rows at their actual available width; scroll the
content instead of forcing a minimum panel height beyond the available area.
Reset detail scroll positions when selecting a different item or decision.

Numeric appearance choices use the body font. Character-mode checkboxes use
separate original body-font glyphs beside decorative captions: do not send
checkbox symbols through the action font, which lacks those glyphs. Expose the
On/Off state to accessibility as well as visibly.

Decorative headings use `ActionTitleLabel`, sharing `ActionCaption.Render` with
`HudButton`. Both render the outline and then an opaque cream fill. Do not assign
outlined action text directly to a plain UILabel: its single stroke pass made
headings look dark and hollow in native review. Plain body headings remain UILabel.

### Offline native review without the iPhone simulator

The Debug Mac host can render the actual phone-only forms with classic assets:
`--phone-forms-native-preview`, `--phone-auction-native-preview`, and
`--compact-panels-preview`. These bounded diagnostic launches exit after writing
PNGs under `/tmp/eo-*.png`; synthetic content never connects to the server.
The auction and service probes check content/footer geometry as well as rendering.
This is component-level UIKit evidence, not full iPhone safe-area, keyboard or
physical touch acceptance. Keep remaining device checks in the platform backlog.

### Login perimeter and button contrast — latest refinement

The iPhone login and character-selection perimeter uses the gameplay HUD's
original wood-frame geometry and outline treatment. Keep illustration, logo,
credential panels and character cards separate from that perimeter.

Button faces receive a subtle six-percent brightness lift over the original
sampled wood. Preserve hue, grain, thin border/bevel and approved lettering;
frame rails and panel backgrounds retain their existing colors.

### Textured timber framing — November 15

Use the [user-supplied original HUD reference](../references/classic-hud-wood-reference.png)
as the authority for wood construction and texture. This is an original-client
reference screenshot, not a generated mockup. The framing should look like small
pieces of timber assembled around the interface, with restrained pixel detail.

- **Quiet broad surfaces:** classic/iPhone panel backgrounds use the original
  gfx002/1 HUD backing (blank rectangle x110,y330,470×118), preserving hue with
  the shared brightness hierarchy below and no mirrored plank/chevron motifs. Keep approved button faces separate. Preserve
  authored character-card artwork rather than painting over its wells.
- **Fine, uneven grain:** retain thin streaks, small tonal variations and subtle
  natural flecks from original unlettered wood. Avoid smooth flat strips, large
  repeated knots, synthetic noise, scattered black dots and distressed grime.
- **Continuous framing:** never insert periodic dark cuts across rails. Grain may
  suggest timber construction, but borders must remain uninterrupted. Adjacent
  rail and corner pieces overlap by one physical pixel to prevent hairline gaps.
  Solid rectangular boards and rails must be opaque, including black ink: the
  archive sprite transparency convention must not punch holes in their borders.
- **Directional construction:** grain runs lengthwise along horizontal rails and
  vertical posts. Keep broad panel interiors quieter so labels remain readable.
- **Shallow carving:** consistent thin dark outer/inner edges and restrained warm
  highlights define the frame. Preserve wood hue; no orange boost, glossy shine,
  heavy black slabs, exaggerated depth or broad drop shadows.
- **Small irregularities within a steady rhythm:** use the original grain's
  variation while keeping frame thickness, joins and corners
  orderly. Texture must be stable across redraws; never randomize it per frame.
- **One system:** login, character selection, HUD and service panels use the same
  rail vocabulary. Keep authored rounded-corner silhouettes and decorated card
  wells intact. Buttons remain slightly brighter than the wood panel interior;
  this framing change must not alter lettering, button geometry or input wells.

`WoodFrameTexture` samples the original gfx001/23 frame cross-section, standardizes
its narrow warm boundary and shallow highlight, transposes the grain for posts, and retains continuous clean grain without
inserted seam columns. `CleanPanel` uses those panel rails. Classic `DesktopWoodFrame` instead uses
original gfx002/1 perimeter strips with that same asset’s rounded corners; do not
substitute credential-panel bevels around the outer screen. The safe-area surround
also uses original perimeter timber (`WoodSurround`), never the quiet panel backing.
Its taller tile uses fixed grain offsets to prevent short motifs stacking into
vertical seams; inspect the full safe-area cap, not just an eight-pixel sample.
Outer rails tile at their natural scale; framed panel images retain complete fixed caps
and stretch resizing because UIKit tiled cap images previously lost bottom rails.
Inspect both compact and tall panels for repetition, seam strength and all four
edges. These are adapted original-asset constructions, not newly recovered game
art. Retain the existing platform palette.


### Button/background brightness hierarchy

Enabled wood button faces must be lighter than the surrounding panel backing.
The shared material compares actual texture luminance, keeping faces at least
12% brighter on average than the backing; panel backing receives a restrained
8% shade reduction. Preserve grain, hue, lettering and the existing thin borders.
Apply this through shared text/square plaques and panel materials, not screen-specific
tints. Authored character-card wells and outer timber framing retain their artwork.


On iPhone, tapping exposed gameplay/backdrop outside a wood panel invokes that
panel's existing Close/Cancel action and consumes the tap. Never treat panel padding,
content or nested-dialog controls as outside, bypass a disabled close action, or
forward the dismissal tap to movement/attack. Expanded HUD drawers collapse on a
world tap before world interaction. Compact full-screen service forms follow the same rule.

Glyph extraction must retain the full painted contour, including overhangs beyond
nominal alphabet-grid cells. The capital B extends beyond its cell on the right;
include that curve rather than clipping it into a flat edge.

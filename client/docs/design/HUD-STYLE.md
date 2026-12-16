# iPhone gameplay HUD

Read [shared UI rules](UI-STYLE.md) first. This is the intended design; [TODO](../../TODO.md) records unfinished behavior.

Gameplay state, targeting, transitions and verification are defined in [GAMEPLAY](GAMEPLAY.md). This file owns their visual arrangement. [Video notes](../references/VIDEO-NOTES.md) provide limited contextual evidence, not official-server mechanics.

Shop and dialogue modals have a44-point top-right X, separated from the title. It dismisses the entire window from any nested page; Back retains its page-navigation role. Keep shop footer actions at least18 points above the panel bottom, with a clean dark outer frame and no transparent seams showing the world through the panel edge.

Shop pages fit their visible rows and footer instead of reserving a full-height empty list. Reserve the quantity row only for a selected buy/sell item; cap long pages to the available safe-area height and scroll their list. Keep the world camera unchanged and do not resize the panel merely for a pressed state.

Closing Map retains an inspected camera position and zoom. Merely hiding the overlay must not recenter the world; Attack still explicitly restores player follow.

## What the desktop examples establish

Study [chat](../references/desktop-hud-chat.png), [stats](../references/desktop-hud-stats.png), [settings](../references/desktop-hud-settings.png), [player list](../references/desktop-hud-player-list.png), and [updated inventory](../references/desktop-hud-inventory-updated.png).

Across these examples, a large upper world window sits in a continuous wood surround. Thin status tracks are attached to its top edge. A horizontal divider leads into a compact lower board, flanked by narrow navigation rails. The content changes, but the outer geometry, frame vocabulary and navigation remain recognizable. On mobile, preserve that continuity with a stable viewport, fixed action controls and a drawer; do not copy the desktop's many tiny controls or require its wide proportions.

The newer inventory/player-list captures show the requested heart and other pictorial status elements. Use those for status styling; the older lettered HP/TP/SP/TNL tracks explain hierarchy and placement, not the final sprite choice.

### Content-specific patterns

- **Inventory:** a recessed amber lattice, thin dark cell divisions, and item art at varying footprints. Swords and clothing can span multiple cells; the examples are not a grid of uniformly shrunken app icons. Keep silhouettes readable and derive footprint/layout from verified item metadata. On phone, scroll the item region and separate selection/detail actions from the grid; avoid covering items with permanent verbose labels. Weight is secondary information in its own small inset well. The [shop example](../references/desktop-shop-inventory.png) separates Paperdoll/weight/Drop/Junk from item storage; do not add unimplemented/destructive actions merely to fill that space.
- **Chat:** dense but readable lines in one inset log, with compact speaker/channel cues, a narrow scroll gutter and channel selection near the composer. Preserve the connected log rather than using large messenger-style cards. In-world speech balloons remain a separate light neutral treatment with dark text.
- **Stats/player list:** aligned rows and columns with fine shared rules, modest headings and minimal decoration. Mobile can reduce columns or scroll; preserve label/value alignment and hierarchy instead of squeezing the full desktop table to illegibility.
- **Settings:** compact paired label/value rows with inset choices, not a pile of unrelated large switches. Touch targets may be enlarged while the surface styling remains the same.
- **Target feedback:** the [updated inventory/world reference](../references/desktop-hud-inventory-updated.png) shows small pale-gold corner/bracket marks around a ground target. Use that visual vocabulary for the requested destination indicator, projected to the isometric tile and quiet enough not to obscure sprites; exact source-sprite identity is not established by the screenshot.

### NPC and interaction dialogs

Study [shop](../references/desktop-shop-inventory.png), [quest](../references/desktop-dialog-quest.png), and [options](../references/desktop-dialog-options.png). They share a wood outer frame, narrow dark title strip, recessed content, edge scrollbar and footer actions. The quest view places a small NPC sprite alongside compact text/underlined responses; the shop uses icon-led choices; options use small square checks and aligned prices.

On iPhone, use the same dialog family for NPC speech, chests, billboards and resource prompts as appropriate. Keep title/content/actions structurally separate, allow the content to scroll and keep dismiss/confirm actions reachable above safe areas. Preserve visible world context without moving the camera. An interaction dialog can temporarily capture input, but must stop held movement/attack and must not leave those controls repeating underneath it. A dialogue choice is a real action, not decorative underlined text.

## World and camera

Coordinate-targeted spells use the learned skill's existing Use action. Keep the Skills drawer visible, change that row to Cancel/Choose a tile, and let the next world tap select a tile before ordinary player/NPC/object interaction. Show the existing quiet world target bracket and a shared wood Cast review naming the spell and coordinates. Cancel, another control, closing Skills, a scene change or backgrounding discards unsent selection. After Cast, a prepared spell uses the same Preparing/Cancel row as self-use; the world remains live. Bound-slot activation retains this same tile choice and review; never infer a hit, resource cost or effect from sending.

- Portrait-only. The world should fill most of the upper screen at a useful play scale, rather than fitting the entire map into a miniature overview.
- Follow the character smoothly and keep it centered during normal movement. Natural map boundaries/walls may leave edges visible; do not invent off-map scenery.
- Opening, closing or switching inventory/chat/skills/stats must not change camera angle, zoom, world placement or character screen position. Use a stable world projection and reveal panels as overlays. Menu toggles must not trigger a new camera fit.
- Keep the original textured wood viewport frame. Avoid extra opaque backing rectangles around the movement and attack region.

## Status and menus

- Include HP, TP/mana, SP/stamina and TNL/experience at the top. Prefer the updated desktop hearts and other status sprites from gfx002/58 over recreating older plain bars.
- Display the character's actual current values and server updates. Distinguish unknown values from zero; never display synthetic/full values in a real session. Make the meaning of TNL/progress consistent with the decoded data.
- Maintain a dedicated, stable movement/action area and a separate collapsible menu area for Inventory, Chat, Skills, Stats, etc.
- Inventory/menu content starts minimized. Expansion and tab switches must not shift the movement/action controls or world camera. Keep icons large enough to recognize, with minimal visible text and accessible names.
- Inventory uses original inset wood/grid styling and original item art. Names/quantities are real data. Chat needs readable history and a keyboard-aware composer. Neither panel should impersonate a completed action while its protocol is unavailable.
- Chat uses a short inset log and composer in the released action-control space. Hide D-pad, Attack, posture and Paperdoll while Chat is open; retain the navigation row, inset sword and Map/More footer actions in their normal positions until typing starts. During typing, hide channel/navigation/footer rows and anchor the compact log/composer immediately above the keyboard, leaving the centered character and speech visible without changing the world projection. Whisper puts its recipient and message fields on the same row while typing. Both fields and Send must remain above the actual Done/status accessory row after channel or field changes; a keyboard notification that excludes that row must not let it cover the composer. On very small screens the log can hide, with status feedback beside Done on the keyboard toolbar. Done restores channels/navigation/footer, and leaving Chat restores the normal controls without replaying held actions. Other drawers retain their normal control arrangement.
- While Chat covers the normal action region, move the visible aperture outline and horizontal seams to the chat boundary. Do not draw the old action/footer divisions through its log or input wells; this changes framing only, not the rendered world projection.
- A log already following recent messages must stay at the newest line after keyboard/status resizing. Preserve deliberate scrolling into older history; changing the well height must not silently reset its visible messages.

## Movement and targets

- D-pad keys use crisp wood-panel frames with cream/gold pixel arrows, not rounded system-style buttons. Custom matching pixel cosmetics are permitted by the latest user feedback.
- Keep arrow glyphs large and high-contrast within the existing key frames; changing their artwork must not change hit targets, direction mapping or hold behavior.
- Four-way X-shaped D-pad aligned with the isometric directions, not an upright Cartesian joystick.
- Hold a direction for continuous walking. Coordinate animation, interpolation and repeat cadence: avoid sped-up feet and stop/start motion between consecutive steps. Stop on release/cancel; honor authoritative movement and collisions.
- Pressing a direction while the confirmed character is seated shows “Stand up to move.” The posture button remains the explicit Stand action; never predict standing or replay the blocked step.
- Direction input also changes facing when the adjacent tile is blocked by terrain, NPCs or players. Turning is independent of advancing and must remain synchronized with the server.
- A normal tile tap routes toward that tile. Show a small, restrained marker on the selected square, projected onto the map. Update or clear it on replacement, arrival, cancellation or an unreachable target.
- Tapping an NPC requests its dialogue immediately without automatic movement. Other interactable tiles may require approach: chests, billboards, berries/resources, etc. Do not route through an occupied target tile or send an unrelated generic action.

## Attack and action controls

- Use an original desktop combat glyph on an amber action plaque for attack. Keep the separate decorative sword below navigation, outside every action target. Preserve clear, non-overlapping attack, movement and secondary-action targets.
- Sample Attack and D-pad holds together on display updates while a control is held; no independent repeating input timer. After a walk has started, one sampled held direction may be retained by the engine until the current360ms dispatch boundary or matching reply. The sole writer uses a one-shot deadline for that already-sampled continuation, instead of waiting for another display callback after readiness. It must not create further steps without a fresh held sample; release/cancel clears the unsent continuation. Hold attack to repeat at the permitted cadence; release/cancel/backgrounding/leaving the world stops repetition. Avoid accumulating queued attacks. An explicit press during a pending step can retain one brief input intent until its matching acknowledgement, as defined in [gameplay](GAMEPLAY.md#explicit-attack-at-movement-completion--october20).
- Use original attack sprites and transitions. An animation/request alone is not evidence of server damage or a successful hit.
- All controls receive the shared slight darkening when held. Remove the unintended dark brown rectangle under D-pad/attack while retaining intentional textured wood framing.

## Verification

Check minimized/expanded menus and chat keyboard without camera/control jumps; sustained walking in each direction; blocked turning against each obstacle type; tap marker alignment during camera motion; interaction targets; held/released attacks; original frames and item/status accuracy. Inspect small-phone hit regions. Confirm live actions separately from offline visual previews.

Existing diagnostic preview: `--hud-preview`, optionally `--expanded`, uses synthetic state and no credentials. It is a layout aid, not live-game verification.


### Frame assembly

Retain a visible continuous honey-wood perimeter and a separate thin surround for the fixed control area. Tile original edge grain at natural scale; keep the middle transparent so the D-pad/attack region does not acquire an opaque brown backing slab. Desktop implementation uses separate main, top and side resources rather than stretching decorated panel contents. See [source study](DESKTOP-UI-IMPLEMENTATION.md).

Use the desktop main HUD navigation plaque style for controls. The broad controls area uses quiet amber panel material, not repeated outer-frame planks. Retain continuous warm outer framing.


Inventory uses original variable footprints and scrolls within the drawer. Keep enough expanded height for several cell rows on compact phones; the expansion remains an overlay. Stats show verified values in quiet ruled rows, with an explicit unavailable state for undecoded values. The HUD captures accessibility navigation while active so hidden login controls are not reachable behind it.

### October 9, 3:05 PM control refinements

Open drawer buttons stay darkened/selected; tapping the same button closes its drawer and restores the button. Switching tabs transfers selection. The dedicated hide button is removed. Inventory uses the original bag glyph. The footer exposes Map and More; Audio and Players are available from More. The existing player-list component has separate Nearby, Online and Party tabs. Nearby retains Paperdoll selection; Online is a read-only snapshot with manual refresh, without fabricated map positions or Paperdoll IDs. The Players drawer shares the taller Skills/Quests height and keeps tab/refresh actions on one row.

Latest layout: D-pad left, original Paperdoll plaque above Sit/Stand in the center, and tall Attack on the right. Remove the unused Use-item action. Show the actual equipped appearance and known item names; expose only supported server-confirmed equipment actions. Reuse classic gfx002/1 rounded corners at the very top of the full screen, not beneath the status safe area. Fill the time/Wi-Fi/battery region and the space above the stat tracks with one broad wood-panel crop. Never repeat an eight-pixel perimeter strip over this large surface. Use straight viewport sides beneath the tracks; do not add another rounded cap there. Check screen curves and status-track overlap in a rendered phone screenshot.

Pinch the world to zoom from 0.25× to 2.5× around the character. HUD bounds remain fixed; tile picking and destination marks use the camera of the displayed frame. Attack availability must not flicker with movement-pending updates; the protocol still rejects attacks during an in-flight step. Quest button opens the active server journal with an underlined quest-name heading above each objective and its progress. Resolve names by explicit quest ID from the original current-client catalog; preserve pixel body lettering. The journal preserves scrolling and shows loading/retry feedback; completed history remains unfinished.

Broad status and home-indicator fills use the quiet original gfx002/28 interior, not the planked credential panel or repeated eight-pixel edge art. Keep the classic gfx002/1 corner cutouts visible next to time/battery; hardware clipping must not erase them. Quest glyph uses the complete scroll/pen crop and a modest tone reduction, preserving its highlights.



Latest revision: navigation runs Inventory → Quests → Stats → Chat → Skills. Place a compact decorative sword below the first three navigation columns, with Nearby Players and Map in the two lower-right columns. Reuse bottom safe-area padding and add 38 points, raising the navigation and movement/action rows by 38 points on phones with bottom safe-area space. Home-button phones reserve extra height as needed to retain 44-point footer buttons. The footer provides breathing room around the original sword without stretching it. Keep at least 18 points of home-indicator/perimeter clearance below the inset so the sword and Map button clear rounded screen corners. Use the original classic gfx002/1 sword at its own aspect ratio, with a lighter, softly mottled golden stone backing. The indentation follows the sword’s blade, guard and hilt silhouette: leave a small fitted stone cavity around the metal, with a dark upper/left cut and a pale lower/right lip. Keep the stone boundary quiet; a bevel around the panel does not satisfy this detail. Hide this decoration during cutscenes, retaining wood framing. [Artwork source and custom texture](DESKTOP-UI-IMPLEMENTATION.md#compact-sword-footer).

Paperdoll shares the ordinary amber navigation plaque and uses the user-selected original torso UI glyph (option A, current gfx002/17 at5,57,16×16), extracted and recolored through the same shared brown/gold/cream palette as Attack. Preserve its original pixel geometry with nearest-neighbor scaling; retain its original16px canvas in a centered26-point image view so its visible torso and pixel scale stay proportionate to adjacent glyphs. Use the warm Sit palette with restrained contrast against the amber plaque: a small upper-left light accent, solid amber-gold fill and a uniform thin dark outline, with no bevel, extruded side or cast shadow; preserve source detail without chunky added edging. Match Sit’s flat, solid-color lighting regions without grain, speckling or textured highlights. Keep the small torso silhouette; avoid uniform bright fill, all-around heavy edging, gradients or gloss. Inventory and Quest icons retain dark outlines over transparent backgrounds.

One-finger drag detaches the camera at the displayed map position; subsequent player movement leaves it fixed. Clamp inspection coordinates to the map rectangle, not a radius around the player; two-finger pinch in both normal gameplay and Map uses the same 0.25×–2.5× range (starting at 1×). Neither changes HUD bounds or moves the player. Attack resets the offset and resumes centered follow. Drawers preserve the current camera.

## Paperdoll and player interactions

The [October 10 Paperdoll reference](../references/desktop-paperdoll-layout-2026-10-10.png) establishes equipment wells arranged around a subtle body silhouette, with original item sprites and a neighboring stack of dark recessed character-information fields. Preserve thin layered amber borders and pixel body text. Fit the complete board within the popup; the Paperdoll stays fixed and does not scroll. Use actual server data and never copy sample player details. Self and inspected-player Paperdolls should share this presentation.

Tapping another player opens a wood-framed options menu; current scope is **Paperdoll** and **Trade**. NPC taps open the appropriate original-style dialogue and quest-response interface. Combat feedback should include monster health, damage numbers, death fade and visible server-reported drops without obscuring the world. These are requested targets, not implemented-feature claims; see client/TODO.md and the [reference index](../references/README.md).

Style and Equipment are mutually exclusive board layouts. Style hides the complete ordinary equipment background, including its wells and body silhouette; it displays a separately framed cosmetic grid beside the unchanged profile fields. Never patch cosmetic slots over the ordinary board. Slot labels, item art and touch regions share one grid geometry.

### Paperdoll source layout

Use classic gfx002/49, 380×290 per gender, with source-coordinate equipment wells and recessed information fields. Preserve the board aspect ratio while fitting its width and height above the status caption, without scrolling or bouncing. Item art is current gfx026, `InventoryGraphic * 2`, centered without filling every slot. Use each full equipment well as its icon’s touch area, including the space around thin artwork; keep the artwork at its original scale. During an owned-item drag, show the icon only beneath the finger and leave its original well empty. Canceled/interrupted drags restore the icon; actual equipment changes still await server confirmation. Remote Paperdolls remain read-only. The original OK plaque closes the drawer. Opening or closing the taller drawer must leave world projection and action controls unchanged.

The source layout follows Ethan Moffat's `EquipLocationExtensions` and `PaperdollDialogItem`, but the current server slot enum differs from classic. Map named current slots to the original rectangles explicitly. Show unavailable data distinctly from empty equipment; never infer a character's guild, class or other profile fields from appearance.


Player options reuse the original classic gfx002/41 Paperdoll/Trade lettering (rows y=11 and y=67), on the shared clean panel and 44-point amber plaques. A tap outside dismisses without triggering the underlying world/control. Stop held input when opening the menu; close it when its target disappears. Use a frame-matched visible-pixel identity surface so movement interpolation, camera pan, and foreground scenery agree with selection. Keep remote profile replies correlated to the requested identity; never fill another player's slots from the local inventory.

### Combat feedback sprites

Use the bundled **classic** gfx002/58 combat region: 40×7 health-bar background at (0,28), fill rows y=35/42/49 for >=50%, >=25%, and lower health; damage digits at (40+9×digit,28), size 8×11. These are the coordinates in Ethan Moffat's `HealthBarRenderer`. Current gfx002/58 has a different layout and must not use these crops. Keep pixels crisp, the bar above the actor, and damage numbers above it. Server outcomes supply values; sprite reuse does not prove current-server timing or every combat event is implemented.

Quest conversations open a modal only when actual dialogue arrives. Initial requests leave controls usable; movement does not cancel them, and a matching later reply can still open the conversation. Ordinary NPC openings do not show a generic loading or retry banner when the NPC is silent. A valid different NPC opening or an accepted skill replaces an unanswered initial opening; duplicate taps remain suppressed, and a real conversation or submitted answer retains its exclusive correlation. Explicit quest selection retains its waiting feedback; received dialogue is displayed immediately. Waiting feedback clears on explicit dismissal, scene change or response without erasing newer unrelated notices. Timeouts and server refusals use brief HUD notices, like item/EXP feedback. A timeout means no response, not proof that the NPC has nothing to say. If a linked quest is confirmed completed and absent from the known active journal, show a quiet “Completed: [quest title]” notice instead of a loading/retry error. Active repeatable quests override historical completion. Still send the normal opening request, and let any matching server dialogue replace the notice immediately; do not infer availability or suppress other offered quests. Creature taps never send conversation requests.

Routine HUD notices use a compact dark well above the open drawer, or above the controls when drawers are closed. Leave drawer titles, content and footer instructions clear. Pending action notices remain until their state changes; clear or replace them immediately on confirmation, and never let clearing one action erase an unrelated newer notice. Completed feedback expires after five seconds. Preserve world/control geometry. If space above a tall drawer cannot hold both an action notice and a map-name announcement, action feedback temporarily takes priority. Routine notices stay out of cutscene captions.

Quest availability uses a small original gold exclamation mark centered above the NPC head, anchored to the same interpolated position and elevation as its sprite. Preserve crisp pixels and a small gap; remove on death/despawn. Show it only for an eligible available quest, not every NPC supporting conversations. A server-confirmed per-quest repeat-limit refusal suppresses that offer; keep the marker only if another eligible offer remains. Missing dialogue alone does not prove unavailability. The original current effects sheet contains a matching glyph; [source and remaining protocol work](../protocol/QUESTS-CURRENT-PROTOCOL.md#overhead-quest-markers). Check zoom, moving NPCs, foreground occlusion and neighboring health/name feedback before delivery.

Area transitions use a persistent horizontally centered “Loading area…” notice in pixel body text with a dark inset and thin amber border. Keep the last confirmed health visible and controls disabled until the destination is ready; this notice sits below the stat bars, clear of expanded drawers, and must not expire with ordinary pickup/EXP messages.

Quest conversations show the original current NPC standing sprite beside scrolling speech and responses. The header separates NPC name and quest title onto two lines; a blank server title uses the matching catalog name, then an explicit quest-ID fallback.

Quest journal rows keep the underlined quest name, objective, progress and rewards visible together. Place the objective directly beneath the title, with a blank gap between objective/progress and rewards. Reserve the right-hand control column alongside the title and objective so the X does not create an empty line beneath the title. Distinguish EXP, additional EXP, possible items and chance items. A small right-aligned X opens an inline “Abandon?” confirmation above Yes/No plaques in the same right-hand space. Keep 44-point touch targets without full-width action rows. Preserve the entry while pending and after refusal; only a confirmed journal update removes it.

Quests follows Inventory in the navigation row, with Stats immediately after Quests; nearby Players is no longer in that row. Sit/Stand occupies the former center quest button. Use the original gfx002/24 gold resting figure for Sit and crouching/rising figure for Stand, centered on the shared amber plaque. The icon names the next action and changes only after confirmed posture; keep accessible Sit/Stand labels. Movement-pending readiness must not flash this button as disabled or selected; guard dispatch separately. Darken it only while actually held. Keep server posture and pending state authoritative; current interaction defects remain in TODO. Tapping TNL opens a compact dark-well dropdown below the track with EXP remaining to the next level, without changing the camera or control layout.

### Equipment gestures

On your own Paperdoll, double-tap an equipped item or drag it outside the Paperdoll to return it to the bag. Releasing inside or cancelling retains the item. Inventory double-tap equips into an empty compatible ordinary slot, choosing the first empty paired slot for rings, armlets and bracers; it must not silently replace an occupied slot. A selected item's Equip plaque provides an explicit alternative. Preserve exact item variants and show pending status until server confirmation; never hide or duplicate items speculatively.

Another player's Paperdoll is read-only. Disable item selection, double-tap and drag interactions on its item views, and separately guard action dispatch by ownership. Closing remains available. Do not show own-equipment gesture hints on remote profiles.

Quest dialogue reserves a narrow gutter beside the scrolling content for small gold up/down cues. Each cue hides at its corresponding edge, and neither overlaps speech, portraits, choices, or the footer. Transport services use the same wood modal family: select a destination, then explicitly confirm Travel. Aeven Airliner 121 accepts a live-confirmed Air Ticket; keep other paid destinations unavailable until their payment is verified. Show pending travel and bounded timeout feedback without inventing a balance change.


Supported healing items, teleport scrolls, transformation melts and hair dyes share the inventory action position with Equip: selection shows Use, and double-tap activates the same action. Disable repeat input while awaiting confirmation; show confirmed quantity/effects only after the server reply. Other special-use items stay unavailable until their specific input and confirmation flows are supported. Scrolls keep input blocked until consumption and destination arrival are confirmed. Stats use two separate ruled tables, Attributes and Vitals & combat, in one scrolling region with readable fixed-height rows; display confirmed stamina and ordinary attributes, and preserve a dash for unavailable values rather than inventing zeros.

## Cutscene mode

During cutscenes and local replays, hide the D-pad, attack, Sit/Stand, Paperdoll, navigation tabs and other interactive HUD panels. Keep HP, mana, stamina and XP bars visible and updating; keep the logout button visible and usable. Hide the XP detail tap target while retaining its bar. Close open drawers/popovers and stop held input when entering this mode. Expand the scene into the released control area while preserving the original wood perimeter and safe-area framing. Restore the normal HUD and viewport when playback ends. Live scenes and replays use the same presentation mode.

## Map entry announcement

After world entry or a server-confirmed map transition is ready and the player's authoritative arrival is available, show the map's saved name in a compact centered dark well directly below the stat bars. Use cream pixel body lettering, a thin amber border and a five-second lifetime. The popup passes touches through, preserves the viewport/camera and announces each entry once; routine movement/vital updates do not restart it. Clear it during loading. Re-entering the same named map may announce it again; omit empty names.


### Stat-point controls

Below the Stats title, show Level, XP, Stat pts and Skill pts in one evenly spaced four-column text strip, without table cells or a character-name subtitle. Align the strip with the table edges, with the first and third columns following the table’s two text axes. Use smaller muted captions above larger cream pixel numbers to make progression values read as player statistics. Keep these values fixed and visible while the table scrolls; preserve full accessible labels and unknown/zero distinctions. Split the scrolling content into two distinct recessed tables with their own outlines and headings, separated by a wood gap. Attributes contains Strength / Intelligence, Wisdom / Agility and Constitution / Charisma. Vitals & combat contains HP / TP, Stamina / Weight, Damage / Accuracy and Evade / Armor. Both use the same two-column alignment. Keep each label directly above its value, with fine shared row and center dividers. Each attribute cell reserves a 44-point touch area with an original desktop upward triangle beside its label/value; preserve full stat names on compact screens. The allocation confirmation stays full width above the Attributes table. Level uses the explicit progression snapshot when available, otherwise the same verified EXP threshold calculation as the HUD. Keep unknown point balances as a dash and confirmed zero as zero. Use the original classic gfx002/27 triangle frames beside STR/INT/WIS/AGI/CON/CHA, without a surrounding amber plaque. Display each triangle at 20×15.64 points inside its separate 44-point touch target. This intentionally narrower, slightly taller adaptation follows the latest user feedback; retain the source black ink, shading and nearest-neighbor edges. Adapt its source shading to a dim bronze fill and a pale yellow-gold bright frame with a small halo. Trainable triangles alternate dim/bright frames every 500 ms; unavailable controls remain dim and disabled. In-flight walking steps may disable training dispatch but must preserve the triangle’s shared glow phase and brightness. Point exhaustion, invalid data and a pending allocation still dim unavailable controls. Omit the initial training hint and its spacer. Reserve inline space for the allocation confirmation or unavailable point data. Show training progress and outcomes in the existing pickup-style world popup above the drawer, never as table rows. Pending feedback stays until completion; completed messages expire after five seconds. Repeated state refreshes must not revive old messages or clear unrelated newer notices. An inline confirmation at the top names the stat, current → proposed value and one-point cost, with Cancel / Train controls from the existing plaque family. Pending, confirmed and unconfirmed feedback uses that popup; values and balances stay server-confirmed. Opening/closing confirmation may scroll drawer contents but must not move the viewport or permanent controls.

Outline the Stats navigation plaque with a 2.5-point pale yellow-gold border and a restrained halo when the confirmed stat-point balance is positive, with the count available to accessibility. Replace the former corner `+` badge entirely. Switch the outline between bright and dim in sync with the desktop triangles every 500 ms, giving one full cycle per second without moving the glyph or button; use a steady bright outline and triangle frame when Reduce Motion is enabled. Walking and repeated state refreshes must not restart the shared clock or force individual triangles dim. Use elapsed monotonic time for the common phase, with no implicit layer fades when swapping frames. Stop the pulse while inactive, detached or in cutscene mode. Keep it while points remain, including after opening Stats; hide it for confirmed zero or unknown balances. Skill points alone do not show this indicator. Do not infer new points from a level-up animation.

## Nearby Players and wireframe Map

Object inspection names verified roles such as quest device, quest exit, shared chest, personal locker and notice board, with a short instruction for interacting in the world after closing Map. Unknown roles remain explicitly unidentified. Quest-device descriptions may explain that quest progress can be required; they must not invent eligibility, contents, rewards or a successful server response. Inspecting a map marker never sends the object's interaction automatically.

Tapping a quest device in the world gives a subtle local clue about its unfamiliar purpose after dispatch, even when the server supplies no visible response. Use the normal timed HUD notice, not a blocking dialog or an invented activation/reward. Map inspection remains read-only.

The two footer actions use the same amber plaques as navigation. Players opens a scrolling list of other characters in the current server snapshot, sorted by name; each 48-point row opens that character’s read-only Paperdoll. Remove rows when characters disappear, keep scrolling stable through movement updates, and show an explicit empty state. This is a nearby list, not a server-wide online roster.

On Mac, the Map button can cycle the world overlay, corner radar and closed state, or use either map by itself. Options remembers the radar corner and coordinate visibility. Both displays reuse the confirmed map and entity markers; the radar is read-only and follows the player independently of camera inspection. Opening the map preserves the lower drawer.

The desktop paperdoll is a movable equipment window above the world. Opening your own paperdoll opens the inventory when AutoOpenInventory is enabled. Dropping an owned item onto a matching ordinary or cosmetic well uses that specific slot; inspecting another player never authorizes equipment changes.

On Mac, Options remembers map tile grid and icon artwork preferences. The 0.4.59 defaults are grid off and icons on. Disabling the artwork keeps colored locations available for inspection.

Map overlays its white wireframe and markers directly on the existing gameplay frame within the world aperture. Opening it preserves the displayed camera, zoom and controls, and continues ordinary camera following until an explicit map pan or pinch. Map inspection uses a separate view request on the same renderer; closing restores the normal gameplay view. Use the desktop 28×14 isometric tile proportions and quiet half-point grid edges at roughly 27% opacity, with translucent obstacle shading that preserves the visible artwork. Use one scene render and one artwork/motion cache, sharing gameplay layer order. Both modes share the same visible 0.25×–2.5× magnification limits and viewport-derived render density (at most 640 pixels wide and 1536 high); a farther zoom-out scales into that bounded buffer. Keep sprite picking, ground taps, drag distances, destination marks and combat-feedback anchors consistent with the actual presented scale. Do not run a second whole-map renderer, timer or texture pipeline. Bind the transparent overlay projection to the camera/scale of the actual presented frame; reject frames from a previous map/visibility state. During continuous gestures, display completed frames with their own matching overlay projection while retaining newer input requests. Draw full current character/NPC/monster sprites in the shared depth-sorted world scene beneath the grid and live markers, including self and equipped appearance. Refresh received positions, poses, attacks, deaths and removals while the map is visible; do not invent unseen actors. Keep the underlying gameplay view visible while artwork loads and show a clear loading/error caption instead of a blank black panel. Hide gameplay destination brackets while the map is open. Never fit automatically on opening, resizing or reopening. Pinch to zoom and drag to inspect; there is no Fit button. Attack restores smooth character following in either mode while preserving that mode’s zoom. Show the character’s current server coordinates in the legend, refreshed while moving; panning never changes the displayed character coordinates. Orange marks self, green other players, red creatures, purple other NPCs, blue interactive tiles (including chest/object locations) and exits, cyan ore, and brown wood locations. Reuse the original classic gfx002/45 minimap sprites scaled with the grid to fill their occupied tile: green/red/orange/purple portraits on diamonds for players/creatures/self/NPCs, and the blue exclamation diamond for objects/exits. Preserve original pixel edges, white portrait outlines, colors and black transparency. Fill the full tile diamond with the source color and center its unchanged-proportion portrait inside; source cells are 27×14 against the 28×14 grid. Precompose each original marker with its tile backing once, then draw it at 50% opacity so full sprites and terrain remain visible without an offscreen transparency layer per marker. Cull offscreen markers and restricted-tile shading. Cache projection geometry per camera/resize and reuse the overlay layer while only actor animation changes; preserve live marker position updates. Self and selection keep a fully opaque thin cream tile outline. Ore/wood use full-tile cyan/brown diamonds; the desktop sheet has no specific resource glyphs. Resource locations remain visible; a hollow node indicates reported depletion. Each marker has a tap target that covers its artwork and is at least 44 points in each dimension. Taps inside the visible diamond take priority over nearby padded targets. Tapping opens a bounded, scrolling amber detail well with name/type and coordinates, placed above lower markers so the selected location remains visible. Use current catalog names, known local map names for exit destinations (map ID as fallback), and reported resource availability; do not invent specific ore/wood names or contents. Overlapping nearby markers appear together in a short scrollable list. Close, blank-map taps, panning, pinching, hiding the overview and map changes dismiss inspection; live updates refresh selected identities and remove disappeared entities. Marker inspection is read-only and cannot dispatch movement, dialogue, harvesting or travel. Only display entities received in the current scene, and clear the old scene while loading. The map is for viewing; gestures must not send world movement/interactions. Opening it stops held input and cancels an unsent route. Both footer actions and the overview hide during cutscenes.

Stats uses the original classic quill/scroll previously used for Quests; Quests now uses the current-client rolled journal glyph. Players uses the original group glyph and Map the classic house glyph. Skills uses the original classic wizard with outstretched arms. See the [minimap reference](../references/README.md#wireframe-map) and [source notes](DESKTOP-UI-IMPLEMENTATION.md#nearby-players-and-map).

### Black outlines and unified action glyphs

Use thin black outlines on navigation/action plaques, D-pad keys, expanded drawers and the HUD wood framing; retain the original amber bevel within button edges. Outline both sides of the perimeter rails, the rounded upper contour, world aperture and horizontal wood joins. Keep navigation and footer actions inset beyond the ten-point side rails so both left and right button edges stay visible. Shared gameplay plaque artwork carries the outline at stable thickness through resizing. Preserve the fitted sword-shaped indentation separately.

Inventory, Quests, Stats, Chat, Skills, Players, Map, Attack and Sit/Stand use one brown/gold/cream ramp, retaining original alpha, dark ink and relative shading. Remove prior per-icon brightness adjustments and normalize the upper source tones before applying the common palette; original sheets differ between gold, olive and grey. Do not recolor inventory items, character art, status marks, Paperdoll lettering or the decorative metal sword. Size all seven bottom navigation glyphs against Inventory’s visible artwork at 32 points wide, rather than comparing their transparent image canvases. Trim blank margins and match visible ink area while preserving aspect ratios, with 44-point width / 28-point height limits. Wide sparse glyphs such as the Stats quill and wizard grow; dense tall scroll/group glyphs shrink. The unspent-point outline surrounds Stats without covering its art. Keep every navigation touch target at least 44 points wide.

The sword sits in a rounded stone well inside the HUD wood. Keep a three-point side margin beyond the wood rail and four points of wood below so all four six-point rounded corners remain visible. Align the stone well’s outer bounds with the first three navigation columns and the footer actions; the normal footer adds 38 points, including six points of extra lower-edge clearance. Use a dark upper/left cut and a quiet lower/right catchlight to recess the panel itself, preserving the separate sword-shaped indentation. Center the metal within the well and keep the original sword proportions. It has no raised amber button bevel, pressed state or action target. The two footer actions align with the final two navigation columns.


## Trading and drop confirmation

Player options enable Trade only for a currently available target and ready local state. Invitations use the same framed modal family; Accept and Decline are explicit. The trade panel keeps two independently scrollable offer wells, participant names/stages, original inventory sprites and quantities. Select an owned offer to remove it. Add item opens the original inventory grid and quantity selection; a changed offer cancels any unsent final review. After both sides accept, Review trade shows the exact lists before a separate Confirm trade action. Change offer withdraws acceptance before editing, including when both players have accepted. Pending requests disable duplicate mutations while retaining cancellation where supported.

Inventory selection exposes Drop alongside supported Use/Equip. Drop and Offer share a top-positioned quantity panel with a number-pad field, 44-point minus/plus/All targets, and Cancel/Continue. Continue reveals the exact item/quantity and a separate final Drop/Offer action; dropping also explains that others can pick up the item. A changed stack or scene cancels the unsent choice. Keep quantity controls and footer above the keyboard on compact phones. Use original wood, amber plaques, bitmap data text and original item artwork; maintain the world projection beneath all transfer modals. Pending/results must reflect shared authoritative state, with a pickup-style drop notice and actionable unconfirmed feedback.


## Personal locker and EXP-item use

Tap an adjacent physical vault to open Personal locker. Keep the world projection stable beneath the framed modal. Locker/Inventory tabs share the original item grid and 44-point controls; selection shows the real item name/count. Bank Eons is informational, separate from item transfer. Bag weight remains server-owned. Withdraw and Deposit send single items directly; stacks use the shared quantity chooser with one Deposit/Withdraw action and no second review. Hold an item and drag it onto the opposite Locker/Inventory tab for the same transfer. Keep normal swipes available for scrolling, hide the source artwork while dragging and restore invalid/cancelled drops. Selecting or beginning a drag shows cached catalog base stats on the right below Inventory, aligned across from the item name/count; retain exact item identity for the transfer. A remote view clearly says Read only and cannot enable either mutation. Pending transfers disable edits; Close may hide the panel while a sent transfer is still being confirmed. Changed source counts, loss of physical authorization, transition or interruption cancel unsent quantity choices.

EXP compensation items use the existing inventory Use/double-tap affordance, followed by a one-item confirmation with Cancel/Use. Do not offer a bulk quantity or display a predicted reward. Consumption and independent EXP/level/point updates remain separate server confirmations. Ordinary supported consumables retain their existing activation behavior.


### Native chat composer

Use bold pixel lettering for sender names in the chat log. Keep message text, timestamps, delivery labels and system lines in regular weight.

Chat uses one compact, dark amber log with Local, Global, Whisper, Guild and Party tabs, an explicit recipient field for Whisper, a plain pixel-font message field and Send. Keep history bounded in memory, preserve older scroll position when messages arrive, and scroll to new content when already at the bottom. Keep a separate draft for each channel after validation failure or app interruption; clear only after accepting an explicit send request, so switching from Whisper cannot publish its draft to another channel. Keep message text out of diagnostics and persistent storage by default. The Mac offers a separate opt-in for a local transcript. A successful connection write means sent to server; recipient refusals belong in the log/status. The keyboard raises/resizes only the Chat drawer, retaining the world projection and fixed HUD geometry. On short keyboards, temporarily hide channel controls and the log when needed to keep both fields and Send reachable; Done restores them. Done dismisses it; focus stops held actions/routes and disables world, map and action input until typing ends. Opening a game modal, loading, cutscene or app interruption dismisses the keyboard without resuming a hold. Global selection explicitly subscribes and loads recent messages; selecting another channel unsubscribes. Hiding the drawer retains the selected channel. Tapping Global again refreshes its recent history. Distinguish loading, confirmed empty history and unavailable history without clearing the retained log. Party composition requires confirmed own membership and at least two members; retain drafts but disable sending when membership is unavailable. Players keeps Nearby, Online and Party as separate views. Party lists confirmed names and a reviewed Leave action; nearby context actions offer reviewed Invite/Ask to join requests. Incoming party requests use an explicit wood confirmation with the requesting player’s name and Join/Allow plus Cancel. Cancel sends nothing; membership changes only after a valid server roster update.


### Known skills

The existing132-point action band uses four columns: Paperdoll above Sit on the left; the full-height four-key D-pad at center-left; full-height Attack at center-right; spell slot1 above spell slot2 on the right. Keep both frequent controls inward without moving the camera, five navigation tabs, decorative sword or Map/More footer. Secondary actions retain at least44-point touch targets; the selected original torso UI glyph replaces the generated armor artwork. The D-pad keeps its existing108-point footprint and input behavior.

Each supported learned spell has separate **Assign to slot1** and **Assign to slot2** buttons beside its ordinary Use action; an assigned action becomes **Clear slot1/2**. Both HUD buttons center the actual assigned spell icon horizontally and vertically, with corner badges independent of the icon position, a small slot number, shared eligibility feedback and their own cooldown badge. An empty slot opens Skills. Both slots reuse ordinary target selection/review, preparation, authoritative cooldowns and the existing Dash handoff; do not add another movement or casting scheduler. Assignments are independent and saved on this device per server and stable character ID. Slot1 keeps the original quick-cast preference key; slot2 uses its own key. Confirmed roster removal clears only affected assignments, while loading or failed refresh does not. Binding the same spell to both slots shares its actual cooldown; it never creates a second spell charge. Closing the drawer precedes quick-cast preparation so the close cannot cancel the new cast. A closed drawer maintains one timer only while either bound spell cools down.

Use the shared drawer shell and one dark list well. Align original current gfx002/6 spell icons with skill names, a quiet cooldown line and the catalog description when present. Keep refresh/status above the list on a common baseline, preserving the world/camera and adjacent controls. Open immediately from the last confirmed roster, including a confirmed empty list; only request automatically when no roster is available. Refresh remains explicit. Unknown/loading, retained data after failure and a confirmed empty list must be distinct. Offer Use/Cancel only for supported shared-state activation modes; other entries remain informational. Learning belongs to the trainer interface. Do not imply that the roster's cooldown field is a skill level.


### Quest pages and Cure Potion review

The Quests drawer has shared Active / Completed tabs and a 44-point refresh action. Keep page status above one dark scroll well, preserving world/camera and control frames. Completed entries show the catalog name and Completed status, with no abandonment or reward action. Preserve prior completed data on a failed refresh; unknown and confirmed empty are separate. Switching pages cancels an unsent abandonment choice.

Cure Potion's one-item review explicitly says that cursed equipment will be removed. Keep the same quantity-review shell and actions; a generic consumption message alone does not explain this effect. Its result is pending until authoritative equipment and appearance refreshes arrive.

On Mac, speech artwork is sized against the 624-pixel world aperture in the 640-pixel board. Options remembers speech-balloon visibility and speaker names, both enabled by default in the official configuration. These preferences affect overhead display only.

Local player chat uses the retained desktop ChatBubble corner/edge/nub artwork and upright sans_11px glyphs, with pale translucent fill and dark text. Draw above scenery and below the permanent HUD, leaving room above active combat feedback. Anchor to the interpolated speaker and elevation; retain the same crisp lettering size relative to the viewport while zoom changes. iPhone speech is a noninteractive overlay with renderer-derived anchors, independent of the world's lower-resolution zoom buffer. At the horizontal edges, keep the body readable and move its nub toward the speaker. Hide off-screen/dead speakers and suppress ordinary chat balloons during cutscenes. Show one replaceable balloon per speaker, at most32 speakers; bound lifetime and display to four lines/160 characters with an ellipsis. The full message remains in Chat. Private/global/guild messages never become local balloons. Cache body, text and nub so walking does not rebuild artwork or reset expiry.


Chests reuse the existing wood modal and item-grid treatment with Chest/Inventory tabs and explicit Take/Deposit actions. Whole-stack Take goes directly to a fixed-quantity review; deposits retain quantity entry and shared-storage warning. Notice boards use a framed dark reading well over the visible world, a bounded scrollable notice list, post text and Back/Close actions. Opening or reading must not resize/recenter the world camera. Pending/empty/error states retain the same controls and do not imply a confirmed mutation.

Illustrated inventory documents use their original `gfx030` pages, preserving opaque black lettering. Read opens a separate explicit confirmation. After a confirmed read, present a wood modal with the original aspect ratio, pinch zoom/pan for small text, and a44-point Close action. Dismiss the reader on map loading, cutscene or app interruption; duplicate results must not reopen a closed page.

The playtest spectator uses original-size speech lettering and artwork rather than scaling balloons with desktop browser width. Its player/NPC anchors and combat gaps stay in the same pixel coordinates as the rendered world; the iPhone retains its separate overlay sizing.

NPC speech uses the existing original balloon family above the NPC sprite head, independent of player IDs and with the same zoom behavior. Explicitly requested NPC log lines use Local and catalog names. Cutscenes suppress ordinary player/NPC chat balloons; scripted spoken lines use the same bubble artwork anchored to their scene speaker. Only narration without a speaker and actionable scene errors use the caption panel; do not repeat spoken lines or routine scene status at the bottom. Incoming skill chants also use this world speech layer and do not add chat-history lines or new controls.

Shadow Guide chat uses a conditional sixth Guides tab in the existing chat drawer. Grant sending only from the verified server capability; a received Guide message may expose read-only history without granting composition. Keep those messages private to Guides. Ordinary accounts with no Guide history retain five tabs. Use one consistent smaller pixel label size when six tabs are visible, independent drafts, normal keyboard isolation and ordinary Send feedback. This channel needs no extra approval modal. See [protocol evidence](../protocol/PROTOCOL-0458.md#shadow-guide-chat-composition).

Prepared self-use skills keep their original icons/description in the existing Skills list. During the local countdown, the selected row shows Preparing and its amber Use button becomes Cancel; Refresh and other uses are disabled. Closing/hiding the Skills drawer cancels unsent preparation. Keep the world aperture, stat bars and control positions stable through these states. Sending and refreshed cooldowns are distinct from confirmed spell outcomes.

Area and party skills use the same Skills-row Use/Cancel controls. Group skills show “Party required” when confirmed membership is unavailable; cooldowns retain priority. Enabling Use or refreshing a cooldown must never imply that healing, buffs or other effects occurred.

Supported player-heal, regeneration and support skills open a wood target list with character names and a separate named Cast review. Back returns to the list; Cancel closes without casting. Keep the existing world aperture and adjacent HUD unchanged. The chooser closes on control/lifecycle interruption and cannot silently select a replacement player.

Medikit Use reviews the name of the player directly in front, with Cancel / Use in the existing wood confirmation. Closing or interruption discards consent. Keep the patient and own health unchanged until an independent confirmed update; an item count reply is not a healing animation or revival.

Creature-targeted spells use the same original wood choice and separate Cast review as player support. Label equal-name creatures with their selected coordinates and bind consent to their presence, retaining the target through ordinary movement. Service NPCs and unavailable creatures are excluded from this mobile damage subset. Do not choose a creature implicitly or predict damage in the HUD.

Support spells offer players and eligible creatures in the same named target list. Preserve player names and distinguish creatures by selected coordinates; retain the named Cast review and independent target identity. Discover uses the creature list for a local result and needs no Cast confirmation.


Party membership uses the existing Players drawer's Party tab and dark list well. Show “Leader” only from confirmed roster/role updates. For the local leader, place a44-point Remove plaque beside other members and keep Leave party separate below the list. Removal opens the shared wood confirmation naming the member; Cancel sends nothing. Disable duplicate actions while pending and preserve membership until confirmation. The confirmation's original textured frame has an opaque underlay so drawer text cannot leak through transparent source-edge pixels.


Verified ordinary damage spells use the same combined named actor chooser as support spells, retaining the separate Cast review. Player choices subject to combat-map eligibility must be rechecked when selected and while preparing. Both bound spell slots retain that explicit target chooser and review; neither infers a target. Basic attacks with a bow lacking equipped arrows show a short ordinary HUD notice; do not open a modal or auto-equip items.


While a spell actor chooser/review is visible, suppress the underlying Skills title/list text without moving its drawer or world camera. Restore it on Back/Cancel/dispatch/interruption. Keep an opaque amber underlay beneath the original modal frame so source-edge transparency never exposes unrelated text inside the decision panel.

The bank teller opens an original wood panel with confirmed bank and wallet Eons, Deposit/Withdraw and Close. Use one quantity action with bank-specific wallet/bank wording, without a second confirmation. A single available Eon transfers directly. Holding and dragging Carrying onto Bank deposits; the reverse withdraws. Keep both balance targets at least44 points tall and retain the ordinary action buttons. Do not describe the bank as an item locker. No optimistic balance change is shown. A dismissed sent transfer stays tracked in the shared session and cannot reopen the panel automatically.

Quest class choices reuse the class selection list and review panel, with the current class disabled and explicit quest-choice wording. They must not show the item-reset consumption message. Back returns to choices; Cancel discards the offer, and only the final action submits. Class identity still comes from confirmed server state.

Skill rows show nonzero TP and stamina costs using the existing description typography. Readiness names the missing resource (including confirmed zero); unknown resources stay unavailable. Resource eligibility never refills a bar or spends locally.

Within Inventory, hold an item briefly and drag to rearrange its local grid position. Leave its original footprint empty while the icon follows the finger. Preserve current multi-cell artwork sizes; empty destinations move the item, and an occupied destination swaps only when both complete footprints fit without displacing neighbors. Invalid/outside/cancelled drops restore the prior layout. Rearranging never equips, uses, drops, trades or changes quantities. Retain exact-descriptor positions across quantity updates and drawer reopen within the current character session; new stacks fill free space without repacking retained stacks. Other grids keep their existing behavior. An immediate swipe scrolls even when it begins on an item; a stationary hold of about200ms begins rearranging. Item buttons must allow scroll cancellation, and finger travel before the hold must release the drag recognizer promptly. Scrolling remains available before/after a drag, and interrupted drags restore it. Double-tap activation remains separate.

## In-game audio preferences

The Audio entry in More opens music/sound-effects preferences. Keep the Map/More footer geometry and44-point targets; do not add another permanent Audio button. Open the shared wood modal over the still-visible world, with independent persistent music/effects toggles and volume sliders. Opening stops held actions and dismisses the keyboard without changing camera projection or selected drawer; Done/outside dismissal restores the existing HUD. Backgrounding, map loading, cutscenes and leaving the HUD dismiss the modal. Selection has no audio controls.

Current cursed equipment is identified by verified metadata, independent of its name or artwork. Show Cursed in the inventory selection detail and Paperdoll item label. Double-tap/drag attempts on owned cursed slots explain that ordinary removal is unavailable, preserving the icon and sending no unequip. Remote equipment remains read-only. Do not automatically use a cure or unequip unrelated items.


Skills retain confirmed roster order. Rows expose Use/Cancel and separate Assign/Clear actions for spell slots1 and2; no Pin control or separate local sorting preference remains.


## Inventory organization tabs

The main Inventory drawer has three numbered local tabs in one row of original amber plaques above its grid, each at least44 points tall. Selected tabs retain the standard pressed/inset shading. Tap switches the visible group; holding an item and releasing it onto another tab assigns that exact stack to that group and opens it. This uses the existing drag icon and leaves no duplicate artwork. Empty pages show a short empty-page message. Local page assignment and positions survive authoritative quantity updates and drawer reopen within the character HUD session; new or reacquired descriptors start in tab1. All tabs share the same confirmed bag, weight, quantities and item actions. Other service inventories continue showing the whole bag. The extra tab row preserves the previous grid height where screen space allows, without moving movement controls or changing world projection.


## Resource, skill and recovery feedback — October25

Tapping a resource shows its original item name and the reported remaining/capacity count in the existing world notice. Missing amounts read “Availability unknown”; a reported zero is labelled as a report, not inferred depletion. Tool prerequisites can accompany this information. A visible inspection refreshes with new counts, survives lighting-only map updates and clears on map replacement. Map details reuse the same naming/count formatter.

Quick cast retains its original spell icon and adds a small seconds badge during cooldown. Unavailable assignments remain tappable with readable artwork and a compact prerequisite badge: tapping explains resource, posture, cooldown, target or busy-state restrictions and sends no cast. That prerequisite notice clears when readiness returns or casting starts. Scene locks still disable the control. Skill rows and quick cast consume the same read-only eligibility/cooldown feedback; Dash’s locally reserved cooldown does not depend on roster refresh.

Named player/creature spell review uses a lower panel above the controls, leaving the upper world visible. Temporary review framing places the selected actor in the unobscured upper viewport and restores the prior camera when selection ends. A gold ground marker tracks the selected actor’s rendered position; the world caption names the spell and target. Back, Cancel, stale identity, target disappearance, scene changes and background cancellation clear selection feedback. Existing explicit Cast consent and server revalidation remain intact. Compact screens may fall back to the safe-area modal layout when a lower panel cannot fit.

The navigation destination remains visible through the final confirmed step’s visual settlement, then clears on arrival. Cancellation/failed routing clears it; no additional blocked-route message is introduced. Travel and spell markers share the existing projected gold-bracket view and scale/camera calculation.

A separate compact recovery notice shows “Checking position…” only while the existing movement snapshot recovery is active. Authoritative reconciliation clears it. Uncertain position/item states explain when reconnection is needed. It is independent of temporary action notices and does not introduce automatic reconnect or retry behavior. Map-name notices yield to target/recovery feedback.

### Status-bar update ownership

HP, TP and stamina use server-derived values without smoothing or guessed damage. Their dedicated status component applies fill geometry immediately when a value changes, before broad panel/scene adaptation; a status-only update does not request full HUD layout or wait for a world frame. Resize and safe-area changes lay out the component independently. Unknown and zero remain distinct.

### Shop and paperdoll item details — October27

Shop buy/sell/recipe rows include cached catalog base stats for items that have
them, alongside the existing name, price and availability. These are base stats,
not a claim about unreceived item-specific rolls. Tapping an equipped item shows
its name and base stats in a scrollable paperdoll footer. Other players' equipment
can be inspected but remains read only; owned double-tap/drag actions retain their
existing confirmation rules. Keep the original board and Style/Close controls
visible when details expand.

At distant zoom, use a single quiet, noninteractive “Faraway NPCs may not be shown”
line at the bottom of the world. Do not obscure terrain with haze or a coverage
rectangle. The line follows the displayed camera's entity drawing range, stays
clear of controls and hides in Map/cutscene views. Update visibility/geometry only
when changed; no per-frame root layout or warning animations.


## Read-only information

Server information uses a bounded wood modal with a title, scrolling text well and
one local Close button. It stops held controls without changing the world camera.
Repeated HUD updates must not reopen a dismissed message. Closing information
never sends a quest response, password or inferred callback. The audio panel's
Privacy & licenses action reuses this text presentation for local facts and bundled
notices, with a public-policy link only when a valid owner-approved URL is configured.


### More menu and footer navigation — October29

Keep the decorative sword footer. Map occupies the former Audio position, immediately to the right of the sword; More occupies the far-right former Map position. Keep Inventory, Quests, Stats, Chat and Skills as the five main tabs. More is a compact wood-framed modal for occasional tools: item lookup, nearby coordinates, player lists and Audio (including local privacy/licenses). It stops held controls, captures touches, dismisses on outside tap/close, background and scene replacement, and leaves camera and control geometry unchanged. Both lookup commands and menu entries use the same lookup flow. The small three-dot More glyph is custom matching pixel artwork, not a claimed official auction icon.

Auction Market is accessible anywhere according to the user's official-client observation. Its More entry opens Browse and Collect. Search by item name/ID, review the entire listing quantity, seller and total price before Buy, and collect confirmed gifts through a separate review. Equipment listings are read-only pending purchase verification. My Listings and selling remain unavailable until their protocol is verified. Future real auction collection/sale notices may badge this entry and More only from confirmed server state; do not invent unread counts or poll per frame. Never infer delivery from payment or retry uncertain transactions. The subsequent approved inward-control layout below the world replaces the wide Paperdoll plaque; footer geometry stays unchanged.


### Control feedback and retained panels — October29

Held buttons use stronger inset shading than selected tabs, restoring immediately on release or cancellation without changing hit geometry or input cadence. Spell icons retain their contrast: cooldowns show seconds, missing TP/stamina shows TP/STA, other restrictions show an exclamation badge, and empty slots show a plus. Tapping still provides the existing full reason; no badge changes cast eligibility.

The main Inventory, Skills, Quests, Stats, Players, Paperdoll and Chat drawers share a top-right44-point Close action. It uses existing dismissal/cancellation paths, preserves world projection and leaves selected tabs and browsing positions intact. Chat uses the header for channel buttons beside Close, with weighted speaker names and a small paragraph gap in its taller log; while typing, Close sits beside the narrower history well to preserve character visibility and composer space. Keyboard Done remains a separate keyboard-dismissal action.

Keep browsing state within the character HUD session. Inventory retains its selected exact descriptor through quantity refreshes, clears it if the stack disappears, and keeps independent scroll positions for its three pages. Skills retains its scroll offset through drawer close/reopen; completed quest refreshes retain their browsing position. Never retain pending transaction consent or unsent cast preparation as browsing state.

Manual Refresh world in More submits the shared rate-limited request only when settled. Report a request as requested, never as a completed world replacement; do not poll or infer resource replenishment.

Shop selling uses a whole-item quantity slider from one to the owned stack count, with the selected count and maximum alongside it. Show “You receive” and the total quoted Eons for that quantity above the slider. Disable quantity changes while a sale is pending; only server confirmation changes the wallet or bag. Buying retains its existing quantity controls.

### Harvest activity feedback — November4

Use a compact, noninteractive amber-framed notice with a gold activity spinner while a harvest is pending. Distinguish waiting for the challenge, harvesting, and confirming the result. The spinner is a native activity indicator adapted to the HUD palette, not original desktop artwork. Do not show a completion percentage: elapsed client time cannot establish server success. Clear activity on cancellation, timeout or receipt; only confirmed inventory rewards produce the gathered-item notice. Repeated taps on the same resource preserve its approach and pending harvest; choosing another target retains normal cancellation.

### iPhone auction selling and removal — November 10

Sell shows eligible inventory lots, highlights the selected item and reviews the total Eon price before listing. Lot sizes follow the item publication. My listings opens a removal confirmation for active listings and a proceeds confirmation for sold listings. Both reuse shared receipt and inventory/balance reconciliation. Changing tabs or closing the market dismisses review.


### iPhone auction collection — November 13

Yours uses **Collect all** for sold listings, with one review of the count and gross
Eon total before market fees. Submit each collection only after the previous
balance receipt and listing removal are confirmed. Show progress; stop the
remaining batch on a changed session/listing or uncertain response. Closing or
changing tabs cancels the remaining queue, without resending an in-flight request.
Keep existing rows visible but noninteractive during requests, preserve scroll
position within a page, and reuse unchanged rows for status-only updates. Retain
the verified server readback cooldown rather than shortening it speculatively.

Auction Browse on iPhone filters the local item catalog as text changes, showing
up to 20 matching names/IDs with artwork. A suggestion tap dismisses the keyboard
and requests that item's listings. Empty input clears suggestions. Typing sends
no market requests; Search/keyboard submission remains available.

While seated, a movement or Attack press requests standing through the existing
posture handler. Wait for server confirmation before movement or attacks; the
initial movement press stands up, and a direction still held after confirmation
continues walking. Releasing/canceling during standing prevents movement. Attack
continues to stand on its first seated press.


The iPhone More menu omits Active effects and Nearby coordinates. Equipment
loadouts is accessed from your own Paperdoll beside Style and opens a compact
centered wood panel over the visible world, with a Close
button and a separate confirmation before switching; it does not use a native
full-page sheet.


### Consistent iPhone More destinations — November 13

Every More destination uses a bounded wood overlay over the visible world.
Fast travel and Event schedule share the compact service panel, with scrollable
content and a pinned Close button. Players uses a centered wood panel with an
outside-tap dismissal surface, header Close and its existing tabs. Refresh world acts immediately, stays in More, and shows its ten-second cooldown
as a disabled grey button with a bottom progress bar. No confirmation is shown.
Auction Market, Bank, Item lookup and Audio retain their existing wood overlays.
Neither service sheets nor full-width Players drawers are used for these entries.

### Standard drawer frame clearance

Phone drawers keep their 44-point close control 12 points inside the top/right
wood rails. Content begins below the close target, with a 12-point lower inset;
inventory and stats retain their separate aligned action rows. Paperdoll and
normal chat preferred heights include the frame clearance so their content does
not shrink merely to reveal the border. Keyboard limits, world projection and
fixed gameplay-control geometry remain independent of these drawer insets.

### Shared timber texture

Apply the [textured timber framing rules](UI-STYLE.md#textured-timber-framing--november-15):
lengthwise fine grain, continuous opaque borders, consistent shallow edges and stable
small irregularities. Use shared rail rendering; preserve this screen's layout,
artwork and readable content wells.

### Square gameplay timber frame

The iPhone gameplay HUD uses a square opening with straight, continuous rail
joins. Extend natural-scale timber through the top safe area, ending its narrow
bottom rail immediately above the status band. Keep status icons inside the side
rails and use the existing frame colors and grain without stretching.

Login and character selection retain their improved curved opening: one tiled
timber surface and a shared curved mask/outline, without stepped corner joins.
The square gameplay preference does not apply to those screens.

The top timber rail retains its 8pt lift; the meters sit 5pt below it. A continuous
8pt timber divider separates it from gameplay without moving the world viewport.
Use a matching square wood Leave world button with a 44pt target, inset from the
side rail; reserve its column so it cannot overlap the four status tracks.

### Approved phone status meters — November 16

Use the [approved HUD close-up](../references/buttons/hud-status-approved.png)
as the visual target (AI-generated design reference, not an official screenshot).
The square status band uses continuous original timber grain, with five points
of breathing room above and below the two-row meter group and six points inside
the outer side rails. The world viewport stays fixed.

PhoneStatusMeter keeps original red hearts, blue mana marks, stamina artwork and
XP arrows. Extract icons and fill marks without their baked rectangular backing;
draw one shallow dark recess with a quiet lower highlight, never nested outlined
boxes. Repeat individual marks at a stable readable height, with fewer marks on narrow
phones; do not compress a whole strip to fit. Only the inner fill clips, leaving
icons/borders intact at zero or full.

The Leave world control is a 44pt wood button centered beside both rows with a
clear right inset. Its custom pixel-art return arrow points RIGHT, with an
upturned stem on the LEFT, pale cream-gold fill and a modest brown outline like
the former X. This deliberately mirrors the official icon direction. Preserve
the existing leave-world behavior and accessible name. Native proofs must use
the production meter/artwork helpers and current gfx002/58, not classic substitutes.

### Status panel clarity refinement

The stat area uses the same quiet recessed WoodBoard backing as the control panels,
contrasted with the existing timber cap, side rails and gameplay divider. Do not
fill it with the outer WoodSurround material. Rasterize repeated stat marks at
the display density and use nearest-neighbor magnification and minification;
oversized tiles must not be linearly downsampled into blurred symbols.

The four leading stat icons must use the original current-client gfx002/58 artwork,
including its exact shapes, proportions, shading and palette. Custom redraws were
rejected. A restrained boundary-only refinement may trim at most one ninth of an
exposed source pixel; preserve the dark contour and visibly pixelated look. Matching diagonal color
junctions may refine one ninth of a source pixel. Restore the sword’s missing
lower/right contour with a single subpixel of original dark outline color.
Do not use broad smoothing or Scale2x contour changes. Repeating progress symbols
also retain the original artwork and crisp display-density rendering.

### Auction navigation and listing

Browse, Sell, Yours and Collect stay in the fixed auction header. The search
field, status and results scroll below them; footer actions remain fixed. The
iPhone price form defaults to one fixed-size lot with an empty price per lot.
Max uses the selected stack and any listing limit the server has reported.
Show item quantity and the combined asking price before fees. List item or
List N lots submits directly. Keep the fixed footer and scroll the form when
the keyboard reduces its height. Confirm each listing and inventory change
before sending the next lot. Closing the market stops unsent lots. Server-confirmed stock transfer allows
immediate listing verification; retain a delayed read fallback for missing
receipts or explicit read throttling, never an automatic mutation retry.

Auction Yours glows immediately on a valid server sale notification and while confirmed sold listings have uncollected proceeds. An authoritative listings refresh reconciles that attention. Show sold listings first (stable order within sold/active groups), with a lighter muted-brown row background and explicit Sold/collect text; do not rely on color alone.

Opening the iPhone auction board must fetch/reuse the own-listings snapshot in the background, even while Browse is selected, so sales predating the session light Yours without a tab tap.

iPhone crafting shows owned/required quantities for every aggregated ingredient and Eons cost. A blocked craft names the actual shortage (for example, Missing 1 Soft Leather), rather than implying currency is missing when a material is short. Additional shortages remain visible in the recipe rows.

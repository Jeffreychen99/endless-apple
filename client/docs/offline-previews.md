# Offline checks and synthetic previews

All commands run from the repository root. These fixtures do not sign into the game.

Focused offline transaction checks (from the repository root):

```sh
client/scripts/dotnet-local.sh run --project client/tests/protocol -- --locker-session-only
client/scripts/dotnet-local.sh run --project client/tests/protocol -- --special-items-only
client/scripts/dotnet-local.sh run --project client/tests/protocol -- --locker-render-only --assets .local/official
```

These use synthetic sessions/local assets, without signing into the game. Unresolved live/device validation belongs in [TODO](../TODO.md).

Local-world speech checks: `client/scripts/dotnet-local.sh run --project client/tests/protocol -- --speech-only --assets .local/official`. The offline `--hud-preview --speech-preview` renders original desktop balloons; Attack resets the synthetic messages so zoom/expiry can be reviewed. `client/scripts/build-world-speech.py` regenerates the compact shared font/balloon resources from retained source assets using Python/Pillow.

Chat offline checks: `client/scripts/dotnet-local.sh run --project client/tests/protocol -- --chat-only`. The simulator-only `--hud-preview --chat-preview` shows synthetic Local/Global/Whisper/Guild history and send results; it does not connect. Select Global to load its fake recent messages; `--global-chat-empty-preview` and `--global-chat-failure-preview` exercise empty/unavailable history.

Offline world-object fixtures: `client/scripts/dotnet-local.sh client/tests/protocol/bin/Debug/net8.0/Endless.Protocol.Tests.dll --objects-only --assets .local/official` (after building the protocol tests). Simulator previews use `--hud-preview --chest-preview` or `--hud-preview --board-preview`; both are synthetic and do not sign in.

Additional offline previews: `--hud-preview --quest-exit-preview`; `--hud-preview --item-use-preview --knowledge-book-preview`; `--hud-preview --item-use-preview --stat-reset-preview`; `--hud-preview --quest-journal-preview --quest-text-preview`. Focused checks use `--knowledge-items-only` and `--reset-items-only`. All previews use synthetic outcomes and no login.

Current weapon coverage: `--weapon-standing-only --assets .local/official-0458 --previews .local/artifacts/weapon-standing-current`; simulator `--hud-preview --lasergun-preview`. The focused test checks the female sequence repair and unchanged male/shooting/neighboring frames.

Current shooting-pose checks: `--shooting-poses-only --assets .local/official-0458`, optionally `--previews PATH`. Offline simulator `--hud-preview --shooting-preview` cycles Bow/Bb Gun/Lasergun/Violin using Attack, with original pose art and no connection. This preview freezes the first pose; it does not establish projectile or attack-timing parity.

Class reset preview: `--hud-preview --class-reset-preview`; special chest details: `--hud-preview --chest-preview --chest-information-preview`; skill learning: `--hud-preview --skill-trainer-preview`. Focused checks include `--class-reset-only`, `--trainer-only`, `--quest-dialogue-only`, and `--objects-only --assets PATH`. These use synthetic outcomes without an account.

Offline HUD previews also include `--hud-preview --text-item-preview` (add `--love-item-preview` for recipient entry) and `--hud-preview --chat-preview --chat-moderation-preview`. They use synthetic state and never connect to an account.

`--hud-preview --board-preview` includes offline notice composition; add `--board-moderation-preview` to inspect a synthetic privileged deletion flow. The flag does not grant access in a real session.

`--hud-preview --online-players-preview` provides a synthetic Nearby/Online tab switch and populated/empty roster refresh for offline UI checks.

`--hud-preview --chat-preview --party-chat-preview` adds a synthetic joined-party conversation; ordinary `--chat-preview` leaves Party sending unavailable for membership checks.

Offline party prompt previews: `--hud-preview --party-invitation-preview`; add `--party-join-request-preview` to show Allow instead of Join party. Cancel sends nothing; Attack reopens the fictional prompt.

Offline outgoing-party preview: `--hud-preview --party-controls-preview`. Attack opens the fictional nearby player’s context menu; Invite or Ask to join opens a review. The Players → Party tab lists the synthetic members and a reviewed Leave action.

Offline illustrated item preview: `--hud-preview --document-preview`. Read the original Berry handguide after review, then pinch/pan the page; Cancel leaves the synthetic stack unchanged.

Offline quest requirement preview: `--hud-preview --quest-dialogue-preview --quest-requirements-preview`.

Offline completion popup preview: `--hud-preview --quest-notification-preview`; Attack replays the synthetic completion, and turning shows a quest EXP reward.

Fairysoda preview: `--hud-preview --item-use-preview --fairysoda-preview`; focused consumption checks: `--fairysoda-only`. Incoming named-message preview: `--hud-preview --chat-preview --server-chat-preview`; focused checks: `--server-chat-variants-only`. NPC balloons: `--hud-preview --npc-speech-preview`; player preparation: `--hud-preview --speech-preview --skill-chant-preview`. Attack resets the fictional speech. Focused parser/state/render checks: `--npc-speech-only --assets PATH`, `--skill-chants-only`, `--ground-appearance-only` and `--npc-attack-variants-only`. All are offline; none logs into an account.

Map dictionary checks: `--map-dictionary-only`; reproducible synthetic allocation/timing comparison: `--map-dictionary-benchmark --benchmark-output PATH`. This optimizes local decompression, not the still-pending large-download framing.

Original custom sounds: `--hud-preview --scene-sound-preview` exercises actual native one-shot playback and Home/resume without credentials; `--hud-preview --item-use-preview --sound-box-preview` reviews Ghost Box consumption. Focused checks: `--scene-sounds-only --assets PATH`, `--sound-box-only`, `--inventory-containment-only`. Quest start/refusal popups: `--hud-preview --quest-state-notification-preview` (Attack cycles the three notices). Quest NPC balloons: `--hud-preview --quest-npc-speech-preview`. Decoder checks: `--quest-notifications-only --assets PATH`. All are offline.

Shadow Guide chat preview: `--hud-preview --chat-preview --guide-chat-preview` grants a fictional capability; `--hud-preview --chat-preview --server-chat-preview` includes a received-only Guide message alongside server notices. Focused offline checks: `--guide-chat-only` and `--server-chat-variants-only`. No message is sent to a real player.

Local scene item preview: `--hud-preview --scene-item-preview`, with original item artwork and client91 sound. Shared parser/timeline/original-render checks: `--scene-items-only --assets PATH`. The sprite is presentation-only; exact falling/particle animation remains TODO.

Quest-limit notices: `--hud-preview --quest-limit-preview` cycles daily/weekly/overall and named per-quest refusals. Shared checks: `--quest-limits-only --assets PATH`. No quest choice, completion, counter reset or request is sent.

Offline focused checks: `--scene-effects-only --assets .local/official-0458`, `--tile-effects-only --assets .local/official-0458`, and `--core-models-only` (the standalone protocol/graphics vectors, excluding asynchronous session suites). Optional `--previews PATH` on scene-effect checks exports original-art frames. Native offline previews use `--hud-preview --scene-effect-preview` or `--hud-preview --world-effect-preview`; `--scene-effect-later`, `--scene-effect-falling` and `--scene-effect-lighten` select fixed art variants without a server connection.

Instant self-use checks: `--self-skills-only --assets .local/official-0458`. Native synthetic preview: `--hud-preview --skills-preview --self-skill-preview`, optionally `--self-skill-refusal-preview`. This exercises the UI without signing in or spending real resources.

Terrain viewport coverage: `--terrain-viewport-only`. Original-map pixel parity and synthetic CPU timing: `--terrain-viewport-benchmark --assets PATH --write-baseline PATH`, then rerun with `--baseline PATH` after a change. These commands do not connect to the game.

Prepared self-use offline checks: `client/scripts/dotnet-local.sh client/tests/protocol/bin/Debug/net8.0/Endless.Protocol.Tests.dll --prepared-self-skills-only --assets .local/official-0458`. The synthetic `--hud-preview --skills-preview --prepared-self-skill-preview` shows original Cooking Station/Mount rows, cancellation and confirmed-roster cooldown without an account connection.

NPC status offline checks: `client/scripts/dotnet-local.sh client/tests/protocol/bin/Debug/net8.0/Endless.Protocol.Tests.dll --npc-status-only --assets .local/official-0458`. Synthetic preview: `--hud-preview --sleeping-npc-preview` (Attack changes the reference direction/frame only; no server command).

The synthetic `--hud-preview --idle-npc-preview` cycles original continuous-idle front/rear base/alternate reference frames with Attack. `--npc-motion-only` checks the incoming-only attack-pose message without a game connection or fabricated damage.

Area/party/special skill checks: `--area-party-skills-only --assets .local/official-0458`. Synthetic preview: `--hud-preview --skills-preview --area-party-skill-preview`; Attack toggles synthetic party membership. It exercises Warcry/Groupheal availability and separate cooldowns without logging in.
 Add `--special-skill-preview` to the synthetic area/party preview for the original Puppet row and unsupported coordinate-target skill.

Named player-heal checks: `--player-heal-skills-only --assets .local/official-0458`. Synthetic preview: `--hud-preview --skills-preview --player-heal-skill-preview`; the two named choices and Cast review use synthetic identities and never connect to a server.

Skill resource mapping: `--skill-vitals-only` checks raw2/80 mode0 TP and mode1 SP(stamina), preserving HP. Synthetic native preview: `--hud-preview --skill-resources-preview`; Attack cycles reduced TP, reduced stamina after appearance refresh, and confirmed full stamina.

Map cache/download checks: `--map-downloads-only`. Validated bundled/cached maps may exceed64,003 bytes (bounded by the three-byte metadata size); missing large maps still stop before a transfer request because a larger wire protocol has not been verified.

Medikit checks: `--medikit-only --assets .local/official-0458`. Synthetic preview: `--hud-preview --item-use-preview --medikit-preview`; add `--medikit-no-target-preview` for disabled Use. Recipient review, Cancel, confirmed count and background cancellation never consume a real item.

Occasional NPC idle checks: `--npc-idle-only --assets .local/official-0458`. Synthetic preview: `--hud-preview --occasional-idle-npc-preview`; Attack cycles original front/rear standing/alternate poses for current styles2,3,4 with deterministic fixture timing. Live rendering uses separate100ms random-start clocks, not the fixture's forced sequence.

Player-attached effect checks: `--player-effects-only --assets .local/official-0458`. Synthetic preview: `--hud-preview --player-effect-preview`; Attack cycles original first/later frames, two overlapping effects, an actor position change and expiry. No cast, health change or account connection is simulated as a confirmed gameplay outcome.

Visual-potion checks: `--aura-potions-only`. Synthetic preview: `--hud-preview --item-use-preview --aura-potion-preview`; it supplies an explicit synthetic effect ID, rather than deriving one from the potion name or effect-target field. The real session uses the server's confirmed effect short and original metadata lifetime.

Coordinate spell checks: `--tile-skills-only --assets .local/official-0458`. Synthetic preview: `--hud-preview --skills-preview --tile-skill-preview`; choose Boulders or Small Earth, tap a world tile, review Cast, and cancel or complete preparation. It never connects, spends actual resources or predicts damage.

NPC-attached effect checks: `--npc-effects-only --assets .local/official-0458`. Synthetic preview: `--hud-preview --npc-effect-preview`; Attack advances original first/later/two-effect, moved NPC and expired frames. It never connects or predicts damage.

Creature spell checks: `--npc-skills-only --assets .local/official-0458`. Synthetic preview: `--hud-preview --skills-preview --npc-skill-preview`; choose one of two coordinate-labelled Goats, review Cast, cancel or see the synthetic cooldown. No login, real cast, damage prediction or account resources are involved.

Local Discover checks: `--discover-skills-only --assets .local/official-0458`. Synthetic preview: `--hud-preview --skills-preview --discover-skill-preview`; select a labelled creature to view the original weakness/no-weakness result. The positive preview is synthetic: every retained current NPC definition reports zero. Inspection sends no cast or cooldown request and changes no resources.

NPC combat outcome checks: `--npc-combat-outcomes-only`. These cover opaque zero/full-short NPC keys, the original health clamp, packed critical flags, atomic invalid batches, death/collision/fade and late outcomes entirely offline.

Creature-support preview: `--hud-preview --skills-preview --npc-support-skill-preview`; Minor Heal can choose either named player or the labelled Goat. `--npc-skills-only` also covers support casting on NPCs, mixed-target rejection and no predicted healing.


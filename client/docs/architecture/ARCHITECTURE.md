# Apple client architecture

The native iPhone client uses a current-server protocol adapter, a shared CPU world renderer and UIKit presentation. The optional classic C#/MonoGame desktop source is an implementation reference, not the source of the current official Windows client or a proven iOS rendering backend.

- `client/engine/protocol`: framing, initialization, authentication, authoritative world state, commands and bounded session scheduling/recovery. Shared by the iPhone app and playtest host.
- `client/engine/world`: current asset/map decoding, desktop-derived sprite rules, projection, collision/pathfinding, interpolation and CPU rendering. `WorldFrameRenderer` consumes immutable frame inputs without UIKit dependencies.
- `client/apps/presentation`: shared UIKit views, touch controls and presenters. `WorldHudPresenter`, `WorldInteractionRouter` and `WorldRenderCoordinator` separate presentation, input and render ownership from session orchestration.
- `client/apps/host`: shared session controllers, synthetic previews and diagnostic adapters.
- `client/apps/platform/apple`: Apple lifecycle/bootstrap and device-only Keychain storage.
- `client/apps/resources`: shared artwork, audio, fonts, resource manifest and graphics packaging for both Apple hosts.
- `client/apps/iphone`: iPhone project, manifest and icons; imports shared hosting, presentation and resources.
- `client/tests/protocol`: offline model, wire-format, fragmented-stream, asset and rendering regressions. `client/tests/iphone-ui` covers native interactions and synthetic previews.
- `tools/playtest/host`: explicit shared-engine playtesting and a local spectator; tools do not own a separate client protocol implementation.
- `client/apps/mac`: Catalyst project and manifest; imports the same neutral host, Apple platform adapters and presentation. Shared source does not establish full Mac visual parity.

Session state remains server-authoritative. Render workers receive snapshots rather than live dictionaries. Native images retain pooled pixels until the native provider releases them. [Performance boundaries](PERFORMANCE.md) document ownership, caches and reproducible measurements; [engine reuse](ENGINE-REUSE.md) records source compatibility and adaptations.

Initialization, authentication, character selection and world entry are distinct states; a successful connection or write is not proof of a successful gameplay action. Credentials use device-only secure storage, never profiles, diagnostics, arguments or backups. Server lengths and records validate before allocation or state mutation. No hosted game proxy is required.

## Original artwork

World rendering uses original desktop sprites, tiles and character/equipment layers with current asset strides and resource identities. UI composition adapts original artwork to portrait safe areas and touch targets; the [shared style guide](../design/UI-STYLE.md) records the permitted custom cosmetic artwork. Pixel edges, transparency, frame timing and depth remain rendering contracts.

All implementation tasks and future-work plans belong in [TODO.md](../../TODO.md). Keep unresolved validation there too; completed work is available through Git history and test artifacts.

## Session work selection and request bookkeeping — October 21

`SessionWorkScheduler` owns the reusable ready-task slots and fair selection cursor.
It does not read/write packets, mutate authoritative state or invoke feature policy.
The existing sole session loop awaits its `Task.WhenAny` directly, avoiding an
additional asynchronous wrapper task per iteration. Named work kinds replace numeric
slot comparisons. `TickSessionAsync` preserves feature expiry/callback order separately
from the selector and packet/input processing. The feature partials still share one
world state; this is not a second session or a new concurrent state owner.

Bank, locker and chest use `PendingWorldAction<TCommand>` for queued command identity, sent
state and deadline reset/clear. Eligibility, scene/generation checks, stale baselines,
dismissal and authoritative outcomes remain in each feature. In particular, closing
a sent transfer cannot erase its unresolved outcome or authorize an automatic replay.
Other multi-phase operations retain their specialized lifecycle rather than being
forced into this helper. Bank cash lookup now scans once while retaining duplicate-stack
ambiguity and unknown-inventory semantics.


Hunt target orchestration names four responsibilities: retaining a committed target,
selecting the primary route, choosing an eligible secondary fallback, and considering
a bounded detour. Selection still finishes with attack-position A* when required;
helper extraction does not add FSM states or cross-decision caches. Python commands
own their executable import adapters, with shared idempotent job-local setup in
`playthrough/automation/bootstrap.py`. Ordinary common modules have no search-path setup
side effects, and namespace-qualified imports identify their ownership explicitly.

## Apple session responsibility boundaries — October26

`WorldNavigationController` advances the session-owned `WorldInteractionIntent` through injected collision/interaction adapters. It has no timers, UIKit, socket or login ownership. Existing approach/route cadences and bounded progress handling remain unchanged. `WorldSessionAudio` owns the scene/music players and drains every cue stream, including when inactive; host lifecycle fields borrow these handles only during that session. `WorldFramePresenter` owns the displayed native image and camera/picking identity; replacing a frame disposes its predecessor, and teardown detaches the final image. The render coordinator drains before that presenter releases native output. `WorldHudPresenter` remains responsible for durable UI projections.

HUD teardown first stops input/review controls while their children are still valid, then releases images and child views. Session teardown detaches presentation/intent callbacks and profiler subscriptions, cancels animation, and drains renderer work even when the animation task faults. Offline diagnostics use the same owners. `ScreenAwakeLease` holds the foreground idle timer for gameplay or a bounded diagnostic, restores its prior value on completion/cancellation, and never changes the user's system Auto-Lock setting. Login and character selection do not acquire it.

## Feature bindings and HUD change gates — October26

The Apple session orchestrator owns entry/map preparation, animation, snapshots and teardown. `WorldInventoryController` owns item/equipment/posture input and its immediate readiness refresh; `WorldSkillController` owns spell metadata/eligibility/target dispatch; `WorldDialogueBindings` connects quest and merchant/travel replies; `WorldTransferController` refreshes trade/storage/trainer/board panels; `WorldSocialBindings` connects party/chat/emotes. Each binds one session HUD once. Their delegates live with that HUD; they create no sockets, concurrent state owners, timers or global registry. Shared protocol state remains authoritative. Clearing a destination is separate from canceling unsent actions, preserving each control's existing intent semantics.

Action eligibility is evaluated on every refresh, while a typed value gate suppresses unchanged native item-action writes. Only button visibility changes request root layout. Paperdoll appearance compares typed context and snapshotted equipment values, avoiding string keys while still noticing mutable equipment contents, ownership and cosmetic-mode changes. Native teardown has its own readable lifecycle partial, with controls stopped before child views and images are released.

### Session coordination compilation boundary (October 26)

`apps/session-core/Endless.SessionCore.csproj` contains the platform-independent
render coordinator, session frame cadence/ownership and navigation intent controller.
It references the world engine; UIKit views and Apple lifecycle code remain in the
source-shared presentation and host directories. Both Apple executables and the
protocol test executable reference this library rather than compiling copies of
its sources. Its types remain internal, with explicit friend access for those
three consumers; the historical namespace is retained. No algorithms, scheduling,
commands or visual behavior changed during extraction. Managed reuse fingerprints
include the entire new project, and native reuse already fingerprints all apps.

This reduces repeated compiler input for the extracted code and isolates its
incremental rebuild boundary. It does not promise a smaller installed app or a
measured build-time improvement; platform AOT/linking still processes dependencies.

### Ordered packet domains and presentation refresh ownership (October 26)

`RechargedSession` retains framing, sequence counters and encoding ownership;
partial files group unchanged builders into Entry, Actions, Items, Exchange and
Interactions. These are source organization boundaries, not independent sessions
or assemblies. `RechargedWorldState.Packets` remains the ordered dispatcher, with
contiguous transition/resource/combat/NPC/actor handlers extracted into partials.
Domain helpers return nullable Boolean: null means unhandled, while false means
a handled packet without an applied update. Do not replace this with a Boolean
chain: false results must not fall through to another overlapping packet family.
The public Apply reconciliation still runs once after dispatch.

Exchange refresh methods belong to the transfer controller. Network-driven listing
refreshes keep their original place before final action-readiness reconciliation;
user actions retain immediate, feature-specific feedback. Durable presentation
values and live readiness checks keep their existing contracts.

Map inspection compares typed visible fields rather than formatting temporary
signatures. Accessibility projection reuses bounded lists and a key set; marker
labels update only when name/detail changes. Geometry remains live on every refresh.
There is no global marker cache, spatial index, extra assembly or background worker.
The DEBUG-only allocation fixture retains the former target-projection loop solely
for a paired measurement on the same visible map. Ordinary Release excludes it.

### Final session-binding cleanup (October 26)

The HUD presenter is constructed for one RechargedWorldState rather than accepting
a potentially different state on every update. Its skill predicate and the transfer
controller's trainer predicate are retained once for that session. These are live
method callbacks, not cached eligibility results; cooldown, inventory and party
changes still take effect on the next invocation. The skill input bindings likewise
retain their roster predicate. This removes repeat callback construction without
introducing a global cache or new service layer. Chat input feedback and packet
updates use one shared projection argument list while preserving the existing
revision/readiness gate.

InstallationIdentity centralizes the existing preference key, generation range
and nil-only creation rule used by connection checks and sign-in. It preserves
existing values, including legacy empty values. Verification uses an isolated
UserDefaults suite and never prints or changes the real installation identifier.

### Display refresh and pipeline timing ownership (October 26)

The Apple session callback applies every update in order and immediately publishes
vitals, control readiness, modal locks and event notices. It still submits world
snapshots immediately to the existing bounded renderer, preserving motion ingestion.
Only replaceable panel state is deferred to the next display opportunity.
`WorldHudPresenter.UpdateImmediate` and `UpdatePanels` make this distinction explicit;
the full `Update` entry point remains available to standalone offline fixtures.
Dialogue and cutscene values have typed change gates so an unchanged packet does
not repeatedly stop controls, reorder an unchanged dialogue, or request cutscene
layout. Live eligibility predicates are still evaluated; class-reset refreshes also
depend on inventory/item-use state and deliberately are not gated only by class ID.

`DisplayRefreshQueue` in session-core is a single-owner dirty latch, independent of
UIKit. It clears before invoking a refresh, preserving reentrant invalidation.
`WorldDisplayRefresh` adapts it to a session-owned CADisplayLink, paused when idle
or inactive, resumed with the newest pending state, and canceled on teardown.
It does not batch commands, drop protocol events, or create a second state owner.
Action handlers retain their immediate feedback and protocol-side eligibility checks.

`WorldFramePresenter` records optional native presentation timing. A paired native
color-space reuse experiment did not demonstrate a benefit, so the original
per-image color-space/provider/buffer ownership is retained. Native image fixtures live under host/diagnostics rather than in the production
image factory. Vitals profiling also belongs to host/diagnostics.

`EoWire.ReadFrameAsync` assembles bytes without capturing the UI context; session
state still resumes on its original owner. Map downloads retain exclusive stream
ownership and there is no competing read or prefetch. Optional receipt notification
runs only after a complete frame has been assembled, including fragmented frames.
`WorldPipelineTimings` records at most 128 payload-free monotonic samples, keyed by
local sample ID. State application and complete processing/notification are separate
stamps. Latest panel/frame presentation can represent several packets; superseded
samples retain null presentation stages rather than fabricated timings. Timing IDs
are excluded from render invalidation and do not cause extra frames.

In DEBUG builds, `--pipeline-profile` enables this recorder and the existing bounded
movement/attack input-to-write/confirmation timings. Final reports are saved once
in the app's private PipelineProfiles directory. No packet bodies, character names,
credentials or account IDs are included. The native HP profiler can consume actual
frame-assembly timestamps rather than treating Decode entry as network receipt.
Image assignment is a presentation stage, CADisplayLink is a display opportunity,
and neither proves physical pixel scanout or measures server latency by itself.


### Native receive/presentation ownership — October28

`WorldReceivePumpStream` owns the native session's only underlying socket read and
bounded ordered byte queue. Map downloads consume that same stream; they do not
open another reader. Writes remain on the original sole session writer. Packet
decoding and world mutation stay on one serialized owner context; background
receive does not make the world dictionaries concurrently readable. Buffered bursts
yield after16 packets. Native immediate vitals remain per-update, while a scoped
`WorldDisplayRefresh` coalesces heavy world presentation. This reduces UI work per
packet without claiming that the complete state machine moved off the UI thread.

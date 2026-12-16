# Client development instructions

## Scope and continuity

- The native iPhone and Apple Silicon Mac clients target the current official Endless Online server. For Mac implementation and parity decisions use the official Recharged Windows client. No Wine dependency.
- Read `playthrough/state/progress.md` only when the task depends on the character’s current quest, location, inventory or live session. UI-only and offline implementation work do not require character progress. Update confirmed gameplay outcomes there; keep missing client functionality/shared-engine defects in `client/TODO.md` and unfinished validation in the same backlog. Tooling/autofarming and personal hunt/progression work share the consolidated `playthrough/TODO.md` backlog. Consult the relevant section of `tools/docs/PLAYTEST.md` when using or changing playtest controls.
- Keep all client implementation tasks and future-work plans, including code/performance improvements, in `client/TODO.md`. Documents under `client/docs/` describe design, architecture, protocol evidence and completed measurements; link to the backlog instead of embedding task lists. Organize the backlog into game features, client improvements, confirmed bugs (Investigating or RCA complete / ready to fix), and reported bugs not yet reproduced.
- Read `client/TODO.md` before continuing implementation. Work from its current priorities and keep its status accurate. Remove completed tasks and superseded feedback instead of accumulating checkpoint logs; use Git history and test artifacts for completed work. Keep concrete unresolved validation in client/TODO.md, alongside the relevant unfinished feature or bug. Preserve unique reusable evidence in the appropriate technical document; do not maintain a separate completed-work checklist.
- Do not install/update the physical phone without a user request for that update. Simulator checks are part of normal implementation.

## Required UI design references

Before creating, editing, or reviewing any UI, layout, styling, artwork, camera/HUD behavior, or touch interaction:

1. Read `client/docs/design/UI-STYLE.md` for shared visual and interaction rules, including the current button design contract and its saved reference. Apply it whenever adding or changing a button; older implementation and mockups do not override it.
2. Read each applicable screen guide:
   - Gameplay screen, controls, camera, menus: `client/docs/design/HUD-STYLE.md`; also read `client/docs/design/GAMEPLAY.md` when changing interaction or gameplay behavior, rather than artwork/typography alone.
   - Login, credentials, splash artwork: `client/docs/design/LOGIN-STYLE.md`
   - Character cards and selection: `client/docs/design/CHARACTER-SELECT-STYLE.md`
3. Inspect the relevant saved reference images linked from those guides. Read the actual affected UI, not only the named control; preserve adjacent controls, keyboard behavior, safe areas, and collapsed/expanded states.
4. Before reporting a major checkpoint complete, do a separate second-pass review after implementation and the first verification. Inspect fresh rendered screenshots of every changed screen against the latest user feedback and desktop references; check adjacent controls, texture repetition, color seams, artwork centering/edge alignment, typography, spacing, and touch-target overlap. Fix findings and re-render affected screens. Compilation and a first glance are not sufficient. Record unresolved cases honestly in client/TODO.md.

These guides describe the intended design, not the current implementation. Existing code and historical screenshots may contain known defects and must not override the guides. Use the user's newest explicit feedback over older rules. If feedback establishes a reusable rule, update the shared guide or relevant screen guide and link the concrete work from `client/TODO.md`; avoid contradictory copies of the same rule.

## Desktop engine reuse

- Read `client/docs/architecture/ENGINE-REUSE.md` before expanding gameplay/rendering systems. For Mac parity use the current official Recharged executable, bundled assets/help, and observed behavior as the authority. The older community client is historical engine background only. Separate iPhone UI/platform concerns from reusable game rules; document concrete current-server or dependency incompatibilities when direct reuse is not possible. Do not equate the open-source desktop client with the current official client source, or claim a MonoGame iOS migration without a working proof.

## Gameplay changes

Before changing movement, combat, world entry, entity lifecycle, inventory/equipment, interactions or session behavior, read `client/docs/design/GAMEPLAY.md` even when no UI file changes. Consult its evidence notes before treating a reference video as proof of official-server mechanics.

## Assets and account data

- Reuse original desktop artwork, textures, sprite sheets and button lettering. Follow the shared guide's sourcing and scaling rules; prefer original assets. The user now permits custom matching pixel art for D-pad keys and other UI cosmetics; follow client/docs/design/UI-STYLE.md and identify custom artwork honestly.
- Keep reference images under `client/docs/references`, with their source/purpose documented. Do not commit proprietary client archives, build output, credentials, or authenticated packet captures as references.
- iPhone auto-login is opt-in and uses device-only Keychain storage. Never place credentials in code, preferences, logs, screenshots, or test fixtures. Use synthetic accounts for storage tests.
- Keep observed protocol behavior separate from guesses. Use bounded tests, validate packets before changing state, and never claim gameplay compatibility from a successful build or connection alone.

## Maintainability

- Prefer the smallest coherent change, shared domain rules and existing helpers. Keep UI, protocol and game rules separate; avoid duplicated state, speculative abstractions, unexplained constants and unrelated refactors. Preserve established gameplay behavior and validate the affected paths.

## Repository layout

- Keep SDK/package configuration scoped under `client/` and `tools/`; app-specific SDK pins live with their app projects. Only README.md and AGENTS.md belong at the visible repository root. Put caches, downloaded resources, test artifacts and optional upstream checkouts under ignored `.local/`; do not recreate root `packages/`, `artifacts/`, `reference/` or `bin/`. Project-local `bin/obj` output is expected.

## Live playtesting

- Minimize token use during playtesting. Whenever a repeatable task does not require LLM judgment, offload it to a reusable script or macro instead of issuing each action through the chat. Prefer bounded automation for routine movement, gathering, and other straightforward loops, with compact progress reports and server-confirmed outcomes. Use the selected runner’s documented recovery for supported conditions; return to agent judgment for unsupported state, failed reconciliation or decisions outside the authorized objective. Do not blindly replay unconfirmed actions.
- Show the live spectator in the app browser whenever running a playtest so the user can watch. Give concise progress updates during active testing, including confirmed outcomes and blockers.
- Prefer the compact shared-engine headless host in [tools/docs/PLAYTEST.md](../tools/docs/PLAYTEST.md) for state/action testing. Keep agent command transport and JSON observations under tools, out of iPhone runtime dependencies.
- Retain simulator/XCUITest checks for touch, animation, appearance and major UI milestones. Headless action success does not establish visual parity or completed quests; verify server-confirmed outcomes and rewards.

All backtick paths above are repository-relative; Markdown links below this directory must resolve from their containing document.

## Platform ownership

Platform-specific implementation and validation tasks belong in client/apps/iphone/TODO.md or client/apps/mac/TODO.md. Shared engine/protocol/performance tasks remain in client/TODO.md. Read the applicable platform backlog with the shared backlog. Platform-only host and presentation files live under their app directory; common UIKit infrastructure, session coordination and engine logic remain shared.

# Endless Apple workspace instructions

## Scope and entry points

- Active products: the iPhone client and native Apple Silicon desktop client for the current official Endless Online server. Use the official Recharged Windows client as the desktop reference. No Wine runtime dependency.
- For development, read [client instructions](client/AGENTS.md) and [client TODO](client/TODO.md). These instructions also apply when shared gameplay behavior is changed through tools.
- For testing/control tools, read [tool instructions](tools/AGENTS.md); consult the relevant section of [playtest controls](tools/docs/PLAYTEST.md) when using or changing that interface.
- For character progression, read [playthrough instructions](playthrough/AGENTS.md), [progress](playthrough/state/progress.md), and [play entry point](playthrough/guide/PLAY.md). This personal directory is intentionally Git-ignored and may be absent in a fresh clone.
- Keep client functionality/shared-engine defects in client/TODO.md. Keep all playthrough work—including reusable tooling/autofarming and personal hunt/progression tasks—in playthrough/TODO.md. Confirmed character progress and farming recommendations stay in playthrough/. Do not confuse successful builds with live gameplay validation.

## Shared constraints

- Do not install/update a physical phone without the user's request. Simulator verification is part of normal development.
- Never store credentials in code, logs, screenshots, fixtures or committed files. Preserve device-only Keychain semantics. Keep proprietary client archives and authenticated captures out of Git.
- Preserve unrelated working changes. Keep unknown observations distinct from confirmed zero and server-confirmed outcomes distinct from attempted actions.
- A single authorized game session owns the character. Do not start a competing login. Show the spectator during live playtesting; favor bounded reusable automation and concise checkpoint reports.
- Only README.md and AGENTS.md are visible root files. Keep client code/docs/build scripts under client/, native reusable controls under tools/, tracked gameplay automation under playthrough/automation/, personal gameplay under ignored playthrough/ siblings, and license texts under licenses/.
- SDK and NuGet configuration belongs to the client/tools subtrees; iPhone and Mac have their own app SDK pins. Use the documented wrappers from the repository root.
- Keep downloaded resources, toolchains, caches and optional upstream source under ignored .local/. Existing cache paths remain stable. Project-local ignored bin/obj output is expected.

## Platform ownership

Platform-specific implementation and validation tasks belong in client/apps/iphone/TODO.md or client/apps/mac/TODO.md. Shared engine/protocol/performance tasks remain in client/TODO.md. Read the applicable platform backlog with the shared backlog. Platform-only host and presentation files live under their app directory; common UIKit infrastructure, session coordination and engine logic remain shared.

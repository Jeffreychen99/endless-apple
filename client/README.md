# Client development

- `apps/iphone`: iPhone app and platform-specific host/presentation code; `apps/mac`: Mac app and platform-specific host/presentation code.
- `apps/host`, `apps/presentation`, `apps/platform/apple`: shared controllers, UIKit views and Apple adapters; `apps/resources`: common artwork, audio, fonts and packaging.
- `engine/protocol`: current-server wire/state handling; `engine/world`: map, artwork and rendering; `engine/source-assets`: retained source inputs.
- `tests/protocol`: offline protocol/world/controller assertions; `tests/iphone-ui`: simulator UI suite; `tests/assets`: asset-audit checks.
- `scripts`: build, test, install, setup and asset utilities.
- `docs/design`, `docs/protocol`, `docs/architecture`, `docs/references`: organized development references.

Start with [instructions](AGENTS.md), [setup](docs/setup.md), and [implementation backlog](TODO.md). Character progress belongs in the separate [personal playthrough](../playthrough/README.md). Reusable gameplay controls live under [tools](../tools/README.md).


See the [offline checks and preview reference](docs/offline-previews.md) for focused commands and synthetic fixtures. Use [validation](docs/setup.md#offline-validation) for suite selection.

Shared Apple controllers live in `apps/host`, UIKit presentation in
`apps/presentation`, and lifecycle/Keychain adapters in `apps/platform/apple`.
Each app compiles its own platform files and imports common host/presentation infrastructure. Shared protocol, rendering and session coordination stay reusable.

Backlogs: [iPhone](apps/iphone/TODO.md), [Mac](apps/mac/TODO.md), and [shared engine/protocol/performance](TODO.md).

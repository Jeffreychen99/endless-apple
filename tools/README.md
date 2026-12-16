# Shared development and gameplay tools

- `playtest/host`: Endless.Probe session host and live spectator.
- `playtest/controller`: tools-only action controller, routing and retreat behavior; reuses the client's engine.
- [automation](../playthrough/automation/README.md): routing, farming, planning, shared tests and route catalogs.
- [diagnostics](diagnostics/README.md): standalone protocol utilities and the compiled `probe` project.
- `../playthrough/automation/tests`: offline Python orchestration tests. Controller assertions remain with the client protocol test executable.

For launch/stop/status procedures use [automation operations](../playthrough/automation/OPERATIONS.md).

Read [instructions](AGENTS.md), [playthrough and tooling tasks](../playthrough/TODO.md) and [controls](docs/PLAYTEST.md). From the repository root, build with `client/scripts/dotnet-local.sh build tools/playtest/host` and run Python checks with `python3 -m unittest discover -s playthrough/automation/tests -v`.

The native host/controller remain development tools. Gameplay automation source and tests are tracked under `playthrough/automation/`; personal configs, progression and reports remain ignored.

Optional offline upstream checks: `python3 tools/diagnostics/protocol-reference.py` verifies the pinned reference trees and compares independent synthetic codec fixtures. It does not start a game session or require a Python runtime dependency in either client. See [setup](../client/docs/setup.md#optional-pinned-source-checks).

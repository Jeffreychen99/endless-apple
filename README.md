# Endless Apple

Independent iPhone and Apple Silicon Mac clients for Endless Online Recharged, with a shared session and world engine. Build the desktop app with `client/scripts/build-mac.sh` and launch it with `client/scripts/run-mac.sh`. The official Windows release is the reference for desktop functionality.

## Find your work

| Area | Contents | Start here |
|---|---|---|
| Client | iPhone/Mac apps, shared protocol and renderer, tests, design and development docs | [Client overview](client/README.md) · [Setup](client/docs/setup.md) · [TODO](client/TODO.md) |
| Tools | Headless host, spectator, action controller and diagnostics | [Tools overview](tools/README.md) · [Playtest controls](tools/docs/PLAYTEST.md) |
| Gameplay automation | Reusable farmer, miner, router and offline tests | [Automation](playthrough/automation/README.md) — tracked source |
| Personal playthrough | Character progress, level-45 strategy, farming configuration and run reports | [Playthrough](playthrough/README.md) — local and Git-ignored |
| Launchers | Developer convenience launchers | [Update iPhone](tools/Update%20iPhone.command) — installs only when explicitly run |
| Licenses | Preserved license texts and attribution | [License index](licenses/README.md) |

Double-click **playthrough/autofarm.command** to launch your personal farmer. It opens Terminal and a live display; closing either requests a stop. A validated hunt profile is required. Personal gameplay files are absent from a fresh clone.

## Development

Read [AGENTS.md](AGENTS.md), then the instructions for the area being changed. From this directory:

```sh
client/scripts/test.sh
client/scripts/build-ios.sh
client/scripts/dotnet-local.sh build tools/playtest/host
```

SDK/package configuration is scoped under client/ and tools/, with app-specific SDK pins for iPhone and Mac. The wrappers select the appropriate local SDK. Hidden Git/editor configuration remains at the repository root.

Downloaded game archives, fonts, toolchains, caches, captures and optional upstream source stay under ignored `.local/`; project build outputs stay in ignored bin/obj directories. Original assets must be supplied locally. See [setup](client/docs/setup.md).

The engine retains small inputs from [Ethan Moffat's EndlessClient](https://github.com/ethanmoffat/EndlessClient); see [source attribution](client/engine/source-assets/README.md) and the preserved [MIT notice](licenses/LICENSE). Original game artwork is separate from source-code licensing.

## Local build inputs

This source snapshot excludes official EO resources, captures, bitmap fonts,
graphics and sound banks. Supply licensed inputs locally before building the apps.
See client/docs/setup.md and the project manifests for asset paths.

## Before committing

Run `sh .githooks/install` once per clone. Install Gitleaks before committing.
The hooks scan staged files and outgoing history. New files are ignored by
default. Review them before adding an exact !/path entry to .gitignore,
including !/parent/ entries for any new directories. Review the staged diff for
private data and locally generated assets before publishing.

For optional automation set EO_LOGIN_FILE to a private credential file path. The default is `.local/credentials.txt`. Never commit credentials.

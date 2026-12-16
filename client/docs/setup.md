# Client setup

Run these commands from the repository root. For current implementation status, see [TODO](../TODO.md), [architecture](architecture/ARCHITECTURE.md), and [playtest controls](../../tools/docs/PLAYTEST.md).

## Local setup

The checkout is `path/to/endless-apple`. Source starts at upstream revision `c68891c2b81cb971aa22ce570d976f7066a4d7d0` on local branch `codex/apple-client`.

```sh
cd path/to/endless-apple
# SDKs are already installed here. For a fresh Apple Silicon checkout:
client/scripts/bootstrap.sh
client/scripts/test.sh
```

The iPhone build requires the official 0.4.61 world asset set under
`.local/official-0461` (or an explicit `OfficialAssetsRoot` pointing to that
release). Keep graphics, maps, and publication tables from the same release.

All SDKs, downloads, reference checkouts, generated assets, configuration and reports are ignored by Git. Original licensing and attribution remain in place. Source-code licensing does not grant rights to redistribute official game assets.

## Offline validation

`client/scripts/test.sh` builds the protocol runner once, runs the broad default and all three Python collections, and retains complete logs under ignored `.local/artifacts/validation-*/`. It prints concise stage results; failures include a focused log tail. `suites.json` records per-suite checks/time and failed/unrun suites; `stages.json` includes build and collection costs. Checks include cheap parameter/pixel comparisons and are not scenario counts.

```sh
client/scripts/test.sh --reuse-build-if-current --profile quick
client/scripts/test.sh --reuse-build-if-current --profile feature --suite quest-dialogue,history
client/scripts/test.sh --reuse-build-if-current --profile p0
client/scripts/test.sh --reuse-build-if-current --profile p1 --assets .local/official-0458
client/scripts/test.sh --suite p2 --assets .local/official-0458
client/scripts/test.sh --profile full --assets .local/official-0458
client/scripts/test.sh --no-build --suite quest-dialogue,history --plan
```

`--reuse-build-if-current` skips compilation only when a local content fingerprint matches source, project/configuration/restore metadata, managed SDK identity, build-related environment and the complete runner output tree. A source/configuration/output edit, missing output, changed SDK selection or missing proof rebuilds normally. Input edits during a build do not produce reuse proof. This flag does not skip tests. Proof and complete logs remain ignored under `.local/`. Use ordinary builds for external SDK/package modifications not represented by those inputs.

The `p0` and `p1` profiles collect the corresponding gameplay regression areas. They are coverage bundles, not evidence that every backlog defect is fixed. Combine them as `--suite p0,p1`; shared dependencies execute once. Use named feature suites during iteration and broaden after shared session/controller changes. Retain full checks for wider milestones.

The `p2` feature suite covers numeric quest repositories, eligibility/marker pixels, quest class choices and Eon bank transfers, using current original assets. Add `class-reset` and `quest-dialogue` when changing their shared UI/session boundaries.

Arguments target the protocol runner; add `--include-python` to include the Python collections. `--no-build` explicitly reuses an existing assembly and is appropriate only when it matches the current sources/configuration. Relative asset/output paths resolve from the repository root. `--list-suites` lists names; `--plan` shows selections without executing tests or requiring local assets. Unknown suites/options and missing required assets reject execution before any suite runs. Multiple named or legacy `--*-only` selections compose, with shared suites executed once. Default preserves the former broad coverage; full additionally includes every registered suite, including original-asset checks. Benchmark modes are separate invocations and reject mixed test selections.

## Connection diagnostic

```sh
client/scripts/dotnet-local.sh run --project tools/playtest/host -- --help
# Makes exactly one live initialization attempt, without account credentials:
client/scripts/dotnet-local.sh run --project tools/diagnostics/probe -- --official --json
# A compatible local classic server:
client/scripts/dotnet-local.sh run --project tools/playtest/host -- \
  --host 127.0.0.1 --port 8078 --version 0.0.28 --dialect classic --json
```

Exit codes: 0 = documented initialization accepted; 2 = response did not establish compatibility; 1 = invalid options, transport failure, timeout or malformed input. Even code 0 does not mean login or world entry works. The official profile is pinned to the downloaded 0.4.57 distribution and should only change alongside verified protocol evidence. No automatic retries, credential collection or account creation.

The older public-schema request was rejected. After comparing the current official executable, the corrected request now receives code 2 / 15-byte initialization data. The current response is not a classic challenge hash. Connection acknowledgement and authentication are now verified; world entry and bounded walking are now verified. See [initialization evidence](protocol/INIT-0457.md).


## Desktop baseline

```sh
client/scripts/build-mac.sh
client/scripts/run-mac.sh
# Optional local .app bundle in artifacts (keep it inside this checkout):
client/scripts/package-mac.sh
```

The commands above build and launch the native Apple Silicon client. Packaging creates a local Release archive at `.local/artifacts/Endless-Apple-arm64.zip`. Use `run-mac.sh --hud-preview` to open the offline world preview. Desktop behavior follows the official Recharged release and its bundled help/configuration.

## Optional pinned source checks

Normal tests embed synthetic upstream codec vectors and do not need downloaded libraries. With the four reviewed checkouts under ignored `.local/reference/reuse-audit-20261020`, run `python3 tools/diagnostics/protocol-reference.py` to verify pinned commits/file hashes and regenerate/compare the same vectors using eolib-python's actual pure helpers. `--references PATH` selects another snapshot directory. The manifest is `client/docs/references/upstream-sources.json`; review source/version differences before deliberately regenerating with `--write-fixture`. This tool does not use an account, connect to the game, install packages or decode/write official assets.

Shared Apple presentation sources live under `client/apps/presentation`; common bundled resources and packaging live under `client/apps/resources`; app host/build entry points remain unchanged. See [reuse boundaries](architecture/ENGINE-REUSE.md#october20-source-integration-boundary).

## iPhone shell

The iPhone target uses Xcode 27, an isolated .NET SDK 10.0.401, and iOS workload set 10.0.401.1 (Microsoft.iOS 27.0.10722). The native Mac app uses the same Apple SDK with the Mac Catalyst workload. `client/apps/iphone/global.json` and `client/apps/mac/global.json` pin the Apple SDK; `client/global.json` and `tools/global.json` retain the .NET 8 scope for engine/tools work.

```sh
# For a fresh checkout; installed in this workspace already:
client/scripts/bootstrap-apple.sh
# Review and accept Apple's license in Xcode, and finish its first-launch setup.
client/scripts/build-ios.sh
python3 client/scripts/run-ios.py
```

The build script uses `/Applications/Xcode.app/Contents/Developer` through `DEVELOPER_DIR`, without changing the system-wide developer directory. It never accepts Apple's license automatically. Override `DEVELOPER_DIR` if Xcode is elsewhere.

Physical-device installation requires existing signing configuration and an explicit user request. Double-click `tools/Update iPhone.command` only when an installation is intended. Simulator builds do not update the physical phone.

A previously Xcode-paired iPhone can receive app updates over Wi-Fi while it is reachable on the same network and unlocked. A USB cable is an optional, more reliable recovery path when wireless discovery or installation times out; use a data-capable cable and accept Trust if requested. A connection timeout does not mean wireless installation is unsupported. The updater checks Xcode's connection before building. It rechecks before installing after a long build; a successful check less than15seconds old can be reused after a short unchanged build. Cached device details alone do not establish availability. An unavailable connection gets three bounded checks; an explicit CoreDevice assertion error 4016 during installation gets one retry after another connection check. Other installation errors and uncertain timeouts stop without automatically reinstalling. If installation succeeds but opening fails, the updater reports that separately so you can open Endless manually. Existing `.local/iphone-signing.env` signing settings are reused; no certificates or provisioning profiles are created or revoked. For a persistently unavailable phone, inspect Xcode's Devices window and use USB to restore the connection if needed.

The updater reports connection, build, installation and launch durations, with an elapsed-time message every ten seconds during a long step. Timing-only JSON is saved under `.local/artifacts/iphone-update-*.json`; it contains no device identifier or signing settings. Graphics are packaged as cached lossless gzip archives, reducing transfer size while keeping original source files untouched. The first build prepares that cache; unchanged archives are not recompressed. This reduces the installation payload but does not guarantee a fixed wireless update time.

Offline updater checks: `python3 -m unittest discover -s client/tests/scripts -v`. These use synthetic device reports and never install an app or connect to a game account.

## Inspect supplied game files

```sh
python3 client/scripts/audit-assets.py .local/official > .local/artifacts/official-assets.json
```

The auditor only reads allowlisted asset types under data/gfx/sfx/mfx and emits relative paths, sizes, signatures and hashes. It excludes account/configuration files and symbolic links. The inventory is not a parser-compatibility claim.

### iPhone UI font/art prerequisites

Run `client/scripts/bootstrap-ui-fonts.sh` once to prepare the ignored local fonts. It adapts the existing desktop `sans_11px` bitmap atlas for native iPhone input and downloads the open-licensed Carter One fallback with its OFL notice. Builds remain offline. The classic login/HUD assets are read from the existing `.local/packages/endlessclient.binaries/1.4.0.2/build/net462/client/gfx` package; current status/sprite resources default to `.local/official-0458`. Neither archive is committed by these changes. Original bitmap action words are preferred over the fallback title font.

Credential-free review arguments: `--login-preview`, `--keyboard-preview`, `--selection-preview`, `--hud-preview`, `--hud-self-test`. These synthetic previews bypass saved-account sign-in. Never add a real credential to a preview.

### Simulator UI regression checks

With an iPhone simulator already booted, run `client/scripts/test-iphone-ui.sh SIMULATOR-UDID` (find its ID using `xcrun simctl list devices booted`). This builds/installs only the simulator app and runs the standalone Xcode UI tests; it does not touch physical-phone signing or certificates. Existing local asset/font prerequisites still apply. Append one or more exact Swift test method names to run only those methods, for example `testWaitingDialogueDoesNotStopHeldMovement testPacyDeviceTapGivesSubtleHint`. Unknown methods are rejected before any build/install. `--group hud-feedback`, `--group lifecycle` and `--group session` select reviewed, deduplicated method lists from `tests/iphone-ui/groups.json`. `--reuse-build` uses `test-without-building` and skips simulator-app installation only when the previous successful full run has a matching source fingerprint, output signatures and simulator identity. The runner builds only the selected simulator architecture (`ONLY_ACTIVE_ARCH=YES`), and changes to the launcher/build flags invalidate proof. Missing/stale proof fails before Xcode; rebuild without the flag. Input changes during a build/test cannot generate proof. A changed UI still requires a fresh independent second-pass screenshot review.

Tests use synthetic preview state and never submit credentials. They cover character navigation/artwork clearance, original inventory selection/scrolling, stable world/control placement, verified/unknown stats, login input, and actual held attack/release. After boot readiness, the runner detaches the selected simulator’s runtime hardware keyboard through a host-only CoreSimulator helper, allowing real software-key taps even with Xcode 27’s headless simulators. No saved Simulator/Device Hub preferences are edited. The small macOS helper is compiled once per source/SDK cache key under ignored `.local/simulator-tools`; it is never linked into the iPhone app. Unsupported APIs, an invalid UUID or an unbooted device fail the stage instead of skipping keyboard assertions. Both compact-chat and login keyboard tests require a visibly onscreen keyboard; this is not a substitute for physical-phone AutoFill/keyboard review. API signature reference: [idb SimDevice header](https://github.com/facebook/idb/blob/main/PrivateHeaders/CoreSimulator/SimDevice.h). Xcode result bundles and attachments stay under ignored `.local/artifacts/`.

`--hud-preview --expanded --hud-self-test` additionally checks three viewport sizes, repeat/cancel behavior, and native world-image color/orientation against the PNG path. Its conversion timing is a microbenchmark, not end-to-end frame rate. Review fresh screenshots separately before calling a UI checkpoint complete, as required by `AGENTS.md`.

## Build scopes and local resources

Use `client/scripts/dotnet-local.sh` for .NET 8 engine/tools commands and `client/scripts/dotnet-apple.sh` for Apple workloads. Shared engine projects isolate both `bin` and `obj` by the active SDK version, so Apple SDK10 and offline SDK8 builds do not concurrently write the same dependency/restore files. The SDK wrappers serialize build/restore/publish/clean commands within the same SDK family, preventing a simultaneous device/simulator or host/test build from writing its common engine files. Compiler servers do not inherit the lock; ordinary runtime and separately launched test execution do not hold it. App and test output locations remain unchanged. Both select a scoped SDK without a root global.json. NuGet package paths are configured relative to client/ and tools/ and share `.local/packages`. The app asset default is `.local/official-0458`; override OfficialAssetsRoot only with a compatible local asset directory. Existing cache/toolchain locations are deliberately unchanged.


Conservative change-based protocol selection and stage attribution:

```sh
client/scripts/test.sh --changed-path client/tests/protocol/SkillsTests.cs --assets .local/official-0458
client/scripts/test.sh --changed-from HEAD --assets .local/official-0458 --plan
client/scripts/test.sh --changed-from HEAD --profile full --assets .local/official-0458
client/scripts/test-iphone-ui.sh SIMULATOR-UDID --group lifecycle
client/scripts/test-iphone-ui.sh SIMULATOR-UDID --reuse-build testVitalsDisplayCallbackTiming
```

Shared or unmapped paths choose full coverage. Explicit selectors override inference. Relative changed paths are repository-relative; renamed/deleted/untracked files are included. This does not replace simulator checks for UI changes. Protocol/Python stage reports and UI build/install/startup/test reports are retained beside their complete local logs. Named deadline/preparation scenario costs appear under each suite in timing JSON. See [measurements and local review budgets](architecture/PERFORMANCE.md#deadline-fixtures-change-selection-and-local-review-budgets).

For an optimized offline simulator profiler (no account/session):

```sh
client/scripts/dotnet-apple.sh build Endless.iOS.csproj -c Release -r iossimulator-arm64 -p:EnableFrameProfiling=true
```

This diagnostic build automatically opens the synthetic preview; ordinary Release does not. A physical-phone install still requires the user's explicit update request.

### iPhone maintenance regression pass

Run `sh client/scripts/test-iphone-regressions.sh SIMULATOR-UDID` for the shared
`iphone-regressions` suite, Python asset/updater checks, and native inventory
scroll/drag, NPC grid alignment, portrait HUD/Paperdoll, held Attack release and
D-pad/delayed-walking cadence checks. This uses only
synthetic simulator previews and never updates the physical phone. Existing
validation and UI stage reports retain individual failures and elapsed times.

`python3 client/scripts/profile-iphone-build.py` measures two simulator builds
with MSBuild target/task timings. Add `--runtime ios-arm64` with existing signing
settings exported to measure signed device builds without installing. The first
run may compile changed sources; the second measures the immediately following
incremental build. Reports stay under `.local/artifacts/iphone-build-profile-*`.
Wall time includes waiting for the shared SDK build lock. Target and task timings
overlap, so do not sum them. Pair these with updater connection/install/open stage
timings when a physical update is requested. No fixed installation speed is implied.

### Allocation and unnecessary-work guard

Run `sh client/scripts/test-performance.sh` (or provide the local original asset directory) for the four offline render scenarios and saved allocation/work budgets. Reports stay under ignored `.local/artifacts/`. `python3 client/scripts/check-performance.py REPORT.json` checks an existing report against `client/tests/performance/budgets.json`; timings are informational. Native `--group hud-feedback` includes the unchanged-action/layout/readiness check; `--group session` includes actual feature-binding refusal/cancellation checks without entering a game session.


### Shared native Mac host

`client/scripts/build-native-mac.sh` builds the UIKit/Mac Catalyst host using the
same session, views, catalogs and resource manifest as iPhone. Launch offline with
`client/scripts/run-native-mac.sh --hud-preview`; `run-mac.sh` launches
the same native app. Native Mac arrow keys enter the same
D-pad hold/release path and engine readiness gate, rather than a second repeat
scheduler. Editing chat or opening a modal suspends gameplay keyboard handling;
backgrounding/window removal clears held controls. iPhone touch timing is unchanged.

Build success establishes shared compilation, not a complete Mac gameplay/visual
acceptance pass. Keep unfinished platform acceptance in TODO rather than inferring
parity from either desktop build.

On a new Mac, run `tools/Update iPhone.command --check` to check the configured Apple Development identity and iPhone connection without building or installing the app. The identity needs its private key in the Mac Keychain. The launcher supports an existing native uv Python and the `ENDLESS_PYTHON` override.

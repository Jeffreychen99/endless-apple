#!/bin/bash
# Simulator-only checks. No real credentials, signing changes, or phone install.
set -eu
ROOT=$(CDPATH= cd -- "$(dirname -- "$0")/../.." && pwd)
cd "$ROOT"
if [ "$#" -lt 1 ]; then
  echo "Usage: client/scripts/test-iphone-ui.sh SIMULATOR-UDID [--reuse-build] [--group NAME] [testMethod ...]" >&2
  exit 2
fi
SIMULATOR_ID=$1
shift
REUSE=0
PLAN=$(python3 "$ROOT/client/scripts/iphone-ui-plan.py" "$@")
SELECTIONS=()
while IFS= read -r method; do
  if [ -n "$method" ]; then SELECTIONS+=("-only-testing:EndlessUITests/EndlessUITests/$method"); fi
done <<< "$PLAN"
for selection in "$@"; do if [ "$selection" = "--reuse-build" ]; then REUSE=1; fi; done
mkdir -p "$ROOT/.local/artifacts"
RESULT="$ROOT/.local/artifacts/ui-tests-$(date +%Y%m%d-%H%M%S)-$$.xcresult"
TIMINGS="${RESULT%.xcresult}-stages.json"
DERIVED="${ENDLESS_UI_DERIVED_DATA:-$ROOT/.local/ui-test-build}"
stage() {
  local name=$1 category=$2
  shift 2
  python3 "$ROOT/client/scripts/validation-stage.py" "$TIMINGS" "$name" "$category" "$@"
}
ACTION=test
if [ "$REUSE" -eq 0 ]; then
  python3 "$ROOT/client/scripts/iphone-ui-proof.py" begin "$DERIVED" "$SIMULATOR_ID"
  stage build compilation client/scripts/dotnet-apple.sh build Endless.iOS.csproj -p:RuntimeIdentifier=iossimulator-arm64
  stage simulator-startup startup xcrun simctl bootstatus "$SIMULATOR_ID" -b
  stage install installation xcrun simctl install "$SIMULATOR_ID" client/apps/iphone/bin/Debug/net10.0-ios/iossimulator-arm64/Endless.iOS.app
else
  ACTION=test-without-building
  python3 "$ROOT/client/scripts/iphone-ui-proof.py" check "$DERIVED" "$SIMULATOR_ID"
  if [ ! -d "$DERIVED/Build/Products" ]; then
    echo "--reuse-build requires a previous UI build. Run without it first." >&2
    exit 2
  fi
fi
if [ "$REUSE" -eq 1 ]; then stage simulator-startup startup xcrun simctl bootstatus "$SIMULATOR_ID" -b; fi
stage simulator-keyboard startup python3 "$ROOT/client/scripts/simulator-software-keyboard.py" "$SIMULATOR_ID"
stage ui-tests simulator-tests xcodebuild "$ACTION" -project client/tests/iphone-ui/Endless.UITests.xcodeproj \
  -scheme EndlessUITests -destination "platform=iOS Simulator,id=$SIMULATOR_ID" \
  -derivedDataPath "$DERIVED" -resultBundlePath "$RESULT" \
  -parallel-testing-enabled NO -collect-test-diagnostics never ONLY_ACTIVE_ARCH=YES "${SELECTIONS[@]}"

if [ "$REUSE" -eq 0 ]; then python3 "$ROOT/client/scripts/iphone-ui-proof.py" record "$DERIVED" "$SIMULATOR_ID"; fi

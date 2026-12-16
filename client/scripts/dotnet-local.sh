#!/bin/bash
set -eu
ROOT=$(CDPATH= cd -- "$(dirname -- "$0")/../.." && pwd)
export DOTNET_CLI_HOME="$ROOT/.local/dotnet-home"
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1
# Resolve repository-relative arguments before selecting the tools SDK scope.
ARGS=()
for arg in "$@"; do
  if [[ "$arg" != /* && ( -e "$ROOT/$arg" || "$arg" == .local/* || "$arg" == client/* || "$arg" == tools/* || "$arg" == playthrough/* ) ]]; then ARGS+=("$ROOT/$arg"); else ARGS+=("$arg"); fi
done
cd "$ROOT/tools"
SDK_DIR="$ROOT/.local/dotnet"
if [ "${ENDLESS_DOTNET_ARCH:-arm64}" = "x64" ]; then SDK_DIR="$ROOT/.local/dotnet-x64"; fi
if [ -x "$SDK_DIR/dotnet" ]; then
  export DOTNET_ROOT="$SDK_DIR"
  export PATH="$DOTNET_ROOT:$PATH"
  DOTNET_EXECUTABLE="$DOTNET_ROOT/dotnet"
else
  DOTNET_EXECUTABLE=dotnet
fi
case "${ARGS[0]:-}" in
  build|restore|publish|clean|pack|msbuild)
    exec "$ROOT/tools/run-python.sh" "$ROOT/client/scripts/run-build-locked.py" "$ROOT/.local/build-locks/managed.lock" "$DOTNET_EXECUTABLE" "${ARGS[@]}" ;;
esac
exec "$DOTNET_EXECUTABLE" "${ARGS[@]}"

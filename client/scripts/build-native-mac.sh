#!/bin/sh
set -eu
ROOT=$(CDPATH= cd -- "$(dirname -- "$0")/../.." && pwd)
exec "$ROOT/client/scripts/dotnet-apple.sh" build "$ROOT/client/apps/mac/Endless.Mac.csproj" -p:RuntimeIdentifier=maccatalyst-arm64 "$@"

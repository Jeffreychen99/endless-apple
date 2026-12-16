#!/bin/sh
# Offline original-asset fixtures only. No socket, account, phone or signing access.
set -eu
ROOT=$(CDPATH= cd -- "$(dirname -- "$0")/../.." && pwd)
cd "$ROOT"
if [ "$#" -gt 1 ]; then echo 'Usage: sh client/scripts/test-performance.sh [LOCAL-ASSET-DIRECTORY]' >&2; exit 2; fi
ASSETS=${1:-.local/official-0459}
mkdir -p .local/artifacts
REPORT="$ROOT/.local/artifacts/performance-$(date +%Y%m%d-%H%M%S)-$$.json"
client/scripts/dotnet-local.sh run --project client/tests/performance -- --assets "$ASSETS" --samples 120 --warmup 30 --output "$REPORT"
python3 client/scripts/check-performance.py "$REPORT"
echo "Report: $REPORT"

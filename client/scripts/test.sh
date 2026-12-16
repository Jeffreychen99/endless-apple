#!/bin/sh
# No arguments preserves broad offline validation. Arguments target protocol suites;
# add --include-python for the three Python collections, or --no-build to reuse
# an explicitly current test assembly. All output is retained under .local/.
set -eu
ROOT=$(CDPATH= cd -- "$(dirname -- "$0")/../.." && pwd)
exec python3 "$ROOT/client/scripts/validate.py" "$@"

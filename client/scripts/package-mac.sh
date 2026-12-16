#!/bin/sh
set -eu
ROOT=$(CDPATH= cd -- "$(dirname -- "$0")/../.." && pwd)
"$ROOT/client/scripts/build-mac.sh" -c Release
APP="$ROOT/client/apps/mac/bin/Release/net10.0-maccatalyst/maccatalyst-arm64/Endless Apple.app"
python3 "$ROOT/client/scripts/extract-desktop-shaders.py" --executable "$ROOT/.local/official-0459/Endless.exe" \
  --output-dir "$ROOT/.local/official-0459/data/meta" \
  --verify-bundle "$APP/Contents/Resources/WorldAssets/data/meta"
cmp "$ROOT/.local/official-0459/data/data/dat007.eds" "$APP/Contents/Resources/WorldAssets/data/data/dat007.eds"
# Local Apple silicon distribution. Sign the completed resource bundle as well
# as its Mach-O contents so extracting the zip produces a verifiable app.
codesign --force --deep --sign - "$APP"
codesign --verify --deep --strict "$APP"
ARTIFACTS="$ROOT/.local/artifacts"
mkdir -p "$ARTIFACTS"
stage=$(mktemp -d "$ARTIFACTS/.mac-package.XXXXXX")
archive="$stage/Endless-Apple-arm64.zip"
trap 'rm -f "$archive"; rmdir "$stage"' EXIT
trap 'exit 1' HUP INT TERM
ditto -c -k --keepParent "$APP" "$archive"
unzip -tq "$archive"
mv -f "$archive" "$ARTIFACTS/Endless-Apple-arm64.zip"
echo "Packaged .local/artifacts/Endless-Apple-arm64.zip"

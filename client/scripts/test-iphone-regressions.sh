#!/bin/sh
# One offline entry point: engine/assets, updater scripts and native gestures/anchors.
set -eu
ROOT=$(CDPATH= cd -- "$(dirname -- "$0")/../.." && pwd)
if [ "$#" -ne 1 ]; then
  echo 'Usage: sh client/scripts/test-iphone-regressions.sh SIMULATOR-UDID' >&2
  exit 2
fi
cd "$ROOT"
client/scripts/test.sh --suite iphone-regressions --assets "$ROOT/.local/official" --include-python
client/scripts/test-iphone-ui.sh "$1" testInventoryItemRearrangement testInventorySwipeScrollDoesNotRearrangeItems testNpcTileAnchorsWithPackedGraphics testPortraitOnlyHudAndPaperdoll testHeldAttackStopsOnRelease testSessionMovementAndDash testDpadPhysicalHoldAndRelease

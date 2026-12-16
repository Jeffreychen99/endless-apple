#!/bin/sh
# Reuse existing signing assets; never create/revoke certificates or profiles.
set -eu
ROOT=$(CDPATH= cd -- "$(dirname -- "$0")/../.." && pwd)
case "${1:-}" in
  "") OPERATION=update ;;
  --check) OPERATION=preflight ;;
  -h|--help) printf '%s\n' 'Usage: Update iPhone.command [--check]'; exit 0 ;;
  *) printf '%s\n' 'Usage: Update iPhone.command [--check]' >&2; exit 2 ;;
esac
# Preserve explicit overrides before loading the local machine defaults.
DEVICE_OVERRIDE="${ENDLESS_IPHONE_UDID:-}"
IDENTITY_OVERRIDE="${ENDLESS_SIGNING_IDENTITY:-}"
PROFILE_OVERRIDE="${ENDLESS_PROVISIONING_PROFILE:-}"
if [ -f "$ROOT/.local/iphone-signing.env" ]; then . "$ROOT/.local/iphone-signing.env"; fi
DEVICE="${DEVICE_OVERRIDE:-${ENDLESS_IPHONE_UDID:?Set ENDLESS_IPHONE_UDID in .local/iphone-signing.env}}"
IDENTITY="${IDENTITY_OVERRIDE:-${ENDLESS_SIGNING_IDENTITY:?Set ENDLESS_SIGNING_IDENTITY in .local/iphone-signing.env}}"
PROFILE="${PROFILE_OVERRIDE:-${ENDLESS_PROVISIONING_PROFILE:?Set ENDLESS_PROVISIONING_PROFILE in .local/iphone-signing.env}}"
export ENDLESS_SIGNING_IDENTITY="$IDENTITY" ENDLESS_PROVISIONING_PROFILE="$PROFILE"
APP="$ROOT/client/apps/iphone/bin/Debug/net10.0-ios/ios-arm64/Endless.iOS.app"
exec "$ROOT/tools/run-python.sh" "$ROOT/client/scripts/iphone-device.py" "$OPERATION" --device "$DEVICE" --app "$APP"

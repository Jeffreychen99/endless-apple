#!/bin/sh
ROOT=$(CDPATH= cd -- "$(dirname -- "$0")/.." && pwd)
"$ROOT/client/scripts/update-iphone.sh" "$@"
RESULT=$?
if [ "$RESULT" -ne 0 ]; then
  printf '\n%s\n' 'The update stopped at the step shown above. Keep this window open to inspect the message. No certificates were created or revoked.'
fi
if [ "$#" -eq 0 ] && [ -t 0 ]; then
  printf '\n%s' 'Press Return to close… '
  read -r ANSWER
fi
exit "$RESULT"

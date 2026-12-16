#!/bin/sh
# Finder and migrated shell environments can resolve an unusable Intel Python.
set -eu

usable_python() {
    [ -n "$1" ] && [ -x "$1" ] &&
        "$1" -c 'import sys; sys.exit(sys.version_info < (3, 10))' >/dev/null 2>&1
}

if [ -n "${ENDLESS_PYTHON:-}" ]; then
    if ! usable_python "$ENDLESS_PYTHON"; then
        printf '%s\n' 'ENDLESS_PYTHON must point to a working Python 3.10 or later.' >&2
        exit 1
    fi
else
    for candidate in "$(command -v python3 || true)" /opt/homebrew/bin/python3 \
        "${UV_PYTHON_INSTALL_DIR:-$HOME/.local/share/uv/python}"/cpython-*-macos-aarch64-*/bin/python3 \
        /Library/Frameworks/Python.framework/Versions/Current/bin/python3 /usr/bin/python3
    do
        if usable_python "$candidate"; then
            ENDLESS_PYTHON="$candidate"
            break
        fi
    done
    if [ -z "${ENDLESS_PYTHON:-}" ]; then
        printf '%s\n' 'A working Python 3.10 or later is required. Install an Apple Silicon build or set ENDLESS_PYTHON to its executable.' >&2
        exit 1
    fi
fi

# Nested invocations must see the same interpreter, including build helpers.
PATH="$(dirname -- "$ENDLESS_PYTHON"):$PATH"
export PATH ENDLESS_PYTHON
exec "$ENDLESS_PYTHON" "$@"

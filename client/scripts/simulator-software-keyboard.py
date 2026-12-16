#!/usr/bin/env python3
"""Detach runtime simulator HID keyboard without editing saved preferences."""
import hashlib
from pathlib import Path
import subprocess
import sys
import tempfile
import uuid


def main():
    if len(sys.argv) != 2:
        raise SystemExit("Expected one simulator UUID.")
    try:
        device = str(uuid.UUID(sys.argv[1]))
    except ValueError:
        raise SystemExit("Expected a valid simulator UUID.") from None
    source = Path(__file__).with_suffix(".m").resolve()
    root = source.parents[2]
    developer = subprocess.check_output(["xcode-select", "-p"], text=True).strip()
    sdk = subprocess.check_output(["xcrun", "--sdk", "macosx", "--show-sdk-path"], text=True).strip()
    key = hashlib.sha256(source.read_bytes() + developer.encode() + sdk.encode()).hexdigest()[:16]
    cache = root / ".local" / "simulator-tools"
    cache.mkdir(parents=True, exist_ok=True)
    binary = cache / f"software-keyboard-{key}"
    if not binary.exists():
        with tempfile.TemporaryDirectory(dir=cache) as temporary:
            output = Path(temporary) / "software-keyboard"
            subprocess.run(["xcrun", "--sdk", "macosx", "clang", "-fobjc-arc", "-framework", "Foundation",
                            str(source), "-o", str(output)], check=True, timeout=90)
            output.replace(binary)
    subprocess.run([str(binary), developer, device], check=True, timeout=30)


if __name__ == "__main__":
    main()

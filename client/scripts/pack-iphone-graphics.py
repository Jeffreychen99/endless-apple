#!/usr/bin/env python3
"""Cache lossless gzip copies of iPhone EGF resources; leave source assets untouched."""
import argparse
import gzip
import hashlib
import json
import os
from pathlib import Path
import tempfile


def file_digest(path):
    # Warm builds verify every byte without allocating entire 79MB archives.
    digest = hashlib.sha256()
    with Path(path).open('rb') as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b''):
            digest.update(block)
    return digest.hexdigest()


def pack(source, destination):
    source, destination = Path(source), Path(destination)
    digest = file_digest(source)
    stamp = destination.with_suffix(destination.suffix + '.json')
    try:
        saved = json.loads(stamp.read_text())
        if saved.get('source') == digest and saved.get('packed') == file_digest(destination):
            return source.stat().st_size, destination.stat().st_size, False
    except (OSError, ValueError):
        pass
    raw = source.read_bytes()
    digest = hashlib.sha256(raw).hexdigest()
    compressed = gzip.compress(raw, compresslevel=6, mtime=0)
    if gzip.decompress(compressed) != raw:
        raise ValueError('Packed artwork did not preserve the original archive.')
    destination.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.NamedTemporaryFile(dir=destination.parent, delete=False) as output:
        temporary = Path(output.name)
        try:
            output.write(compressed)
            output.close()
            os.replace(temporary, destination)
        finally:
            temporary.unlink(missing_ok=True)
    stamp.write_text(json.dumps({'source': digest, 'packed': hashlib.sha256(compressed).hexdigest()}))
    return len(raw), len(compressed), True


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('manifest', type=Path)
    args = parser.parse_args()
    total = packed = changed = 0
    for line in args.manifest.read_text().splitlines():
        if not line.strip():
            continue
        source, output = line.split('\t')
        before, after, rebuilt = pack(source, output)
        total += before
        packed += after
        changed += rebuilt
    print(f'iPhone graphics: {total / 1048576:.1f} → {packed / 1048576:.1f} MB; {changed} archives repacked.')


if __name__ == '__main__':
    main()

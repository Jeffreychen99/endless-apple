#!/usr/bin/env python3
"""Extract version-pinned shader data into ignored/generated Mac resources."""
import argparse
import hashlib
from pathlib import Path
import struct

OFFICIAL_SHA256 = 'fd7717bb9cf3257db96137c0c499825d52c05e7eb894688f300ff6ad59b5c70b'
NOISE = 'recharged-shaders.bin'
BEAMS = 'recharged-beams.bin'
COLUMNS = 'recharged-columns.bin'


def extract(executable: bytes) -> dict[str, bytes]:
    if hashlib.sha256(executable).hexdigest() != OFFICIAL_SHA256:
        raise ValueError('Desktop shader extraction requires the verified official 0.4.59 executable.')
    pe = struct.unpack_from('<I', executable, 0x3c)[0]
    count = struct.unpack_from('<H', executable, pe + 6)[0]
    table = pe + 24 + struct.unpack_from('<H', executable, pe + 20)[0]
    sections = [struct.unpack_from('<IIII', executable, table + index * 40 + 8) for index in range(count)]

    def texture(address, width, height, storage=None):
        rva, length = address - 0x400000, 4 + width * (storage or height)
        for _, start_rva, size, offset in sections:
            if start_rva <= rva and rva + length <= start_rva + size:
                start = offset + rva - start_rva
                data = executable[start:start + length]
                if struct.unpack_from('<HH', data) != (width, height):
                    raise ValueError(f'Unexpected native shader dimensions at {address:x}.')
                return data
        raise ValueError(f'Native shader {address:x} is outside the executable sections.')

    # 5bdf00 transposes forty storage rows although the noise draw uses twenty.
    noise = b'EONS' + texture(0x828e24, 240, 20, 40)
    beams = b'EOBM' + texture(0x7fd514, 211, 359)
    columns = bytearray(b'EOCM')
    for kind, address, width, height in [(30, 0x820cb6, 125, 186), (32, 0x80fcfe, 184, 189),
                                         (33, 0x8184da, 184, 189), (45, 0x82678c, 18, 148),
                                         (50, 0x8271f8, 20, 120), (52, 0x827b5c, 20, 120),
                                         (53, 0x8284c0, 20, 120)]:
        columns.append(kind)
        columns.extend(texture(address, width, height))
    return {NOISE: noise, BEAMS: beams, COLUMNS: bytes(columns)}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--executable', type=Path, required=True)
    parser.add_argument('--output-dir', type=Path)
    parser.add_argument('--verify-bundle', type=Path)
    args = parser.parse_args()
    if args.output_dir is None and args.verify_bundle is None:
        parser.error('Choose --output-dir, --verify-bundle, or both.')
    for name, data in extract(args.executable.read_bytes()).items():
        if args.output_dir:
            path = args.output_dir / name
            if not path.exists() or path.read_bytes() != data:
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_bytes(data)
        if args.verify_bundle:
            path = args.verify_bundle / name
            if not path.is_file() or path.read_bytes() != data:
                raise ValueError('Mac bundle has missing or mismatched shader data: ' + name)


if __name__ == '__main__':
    main()

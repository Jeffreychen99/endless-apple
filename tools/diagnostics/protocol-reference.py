#!/usr/bin/env python3
"""Offline, pinned upstream comparison. No socket, account, pip install, or asset writes."""
import argparse
import hashlib
import importlib.util
import json
from pathlib import Path
import subprocess
import sys
import types

ROOT = Path(__file__).resolve().parents[2]


def load(name, path):
    spec = importlib.util.spec_from_file_location(name, path)
    module = importlib.util.module_from_spec(spec)
    sys.modules[name] = module
    spec.loader.exec_module(module)
    return module


def verify(references):
    manifest = json.loads((ROOT / "client/docs/references/upstream-sources.json").read_text())
    for project in manifest["projects"]:
        source = references / project["name"]
        commit = subprocess.check_output(["git", "-C", str(source), "rev-parse", "HEAD"], text=True).strip()
        if commit != project["commit"]:
            raise ValueError("Unexpected upstream revision: " + project["name"])
        for name, digest in project["files"].items():
            if hashlib.sha256((source / name).read_bytes()).hexdigest() != digest:
                raise ValueError("Modified upstream source: " + project["name"] + "/" + name)
    return manifest


def generate(references):
    manifest = verify(references)
    # Load only pure helpers; importing the SDK package would require generated protocol classes.
    for name in ("eolib", "eolib.data", "eolib.encrypt"):
        package = types.ModuleType(name)
        package.__path__ = []
        sys.modules[name] = package
    source = references / "eolib-python/src/eolib"
    load("eolib.data.eo_numeric_limits", source / "data/eo_numeric_limits.py")
    codec = load("eolib.data.number_encoding_utils", source / "data/number_encoding_utils.py")
    encryption = load("eolib.encrypt.encryption_utils", source / "encrypt/encryption_utils.py")
    strings = load("eolib.data.string_encoding_utils", source / "data/string_encoding_utils.py")
    reader_module = load("eolib.data.eo_reader", source / "data/eo_reader.py")
    rows = []
    for width in range(1, 5):
        for value in (0, 1, 2, 251, 252, 253, 254, 64008, 64009, 16194276, 16194277, 2147483647):
            if value >= 253 ** width:
                continue
            encoded = codec.encode_number(value)[:width]
            if codec.decode_number(encoded) != value:
                raise ValueError("Upstream valid-number round trip failed")
            rows.append(dict(width=width, value=value, hex=encoded.hex()))
    # Classic EDF keeps payload whitespace. Do not run the upstream batch writer on game assets.
    original = bytearray(b" AB ")
    encrypted = bytearray(original)
    encryption.interleave(encrypted)
    decrypted = bytearray(encrypted)
    encryption.deinterleave(decrypted)
    if decrypted != original:
        raise ValueError("Classic encryption round trip failed")
    texts=[]
    for raw in (b"",b" AB ",b"A\x00B",bytes(range(128,256)),b"\tline\r\n",bytes(range(256))):
        actual=reader_module.EoReader(raw).get_string()
        if actual!=raw.decode('windows-1252','replace'):raise ValueError('Upstream ANSI drift')
        encoded=bytearray(raw);strings.encode_string(encoded)
        decoded=bytearray(encoded);strings.decode_string(decoded)
        # The classic transform is not bijective for arbitrary control/extended bytes; retain actual output.
        texts.append(dict(hex=raw.hex(),encodedHex=encoded.hex(),decodedHex=decoded.hex(),upstreamText=actual,currentText=raw.decode('latin-1')))
    malformed=[]
    for raw in (b"\x00",b"\xff",b"\x02\xfe\x02",b"\xfd"*4):
        malformed.append(dict(hex=raw.hex(),upstreamValue=codec.decode_number(raw),strictReject=True))
    # EDF uses byte transforms, not the EO encoded-string transform above.
    edf=[]
    for raw in (b"",b" AB ",b"\xa0caf\xe9 ",b"1234567",b"\x07\x0eAZ"):
        encoded=bytearray(raw);encryption.swap_multiples(encoded,7);encryption.interleave(encoded)
        edf.append(dict(hex=raw.hex(),encodedHex=encoded.hex()))
    return dict(schemaVersion=2, sourceCommit=next(p["commit"] for p in manifest["projects"] if p["name"] == "eolib-python"), numbers=rows,latin1=texts,malformed=malformed,classicEdf=edf,
                classicWhitespace=dict(encodedHex=encrypted.hex(), decodedHex=decrypted.hex()))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--references", type=Path, default=ROOT / ".local/reference/reuse-audit-20261020")
    parser.add_argument("--write-fixture", type=Path)
    args = parser.parse_args()
    result = generate(args.references.resolve())
    fixture = ROOT / "client/tests/protocol/fixtures/protocol-reference-vectors.json"
    if args.write_fixture:
        args.write_fixture.parent.mkdir(parents=True, exist_ok=True)
        args.write_fixture.write_text(json.dumps(result, indent=2) + "\n")
    elif json.loads(fixture.read_text()) != result:
        raise ValueError("Pinned reference fixture drift; review before regenerating")
    print("PASS: four pinned source trees, %d number vectors, ANSI/Latin1 profile differences, encoded strings, malformed-policy differences and EDF transforms" % len(result["numbers"]))


if __name__ == "__main__":
    main()

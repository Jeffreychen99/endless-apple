"""Offline x87 (64-bit significand) reference for the recovered glow kernel.
No game assets or account data. Fractions keep each FPU rounding boundary explicit.
"""
import hashlib
import json
import math
import struct
from fractions import Fraction
from pathlib import Path


def f32(value):
    return struct.unpack('<f', struct.pack('<f', value))[0]


def x87(value):
    if not value:
        return value
    exponent = value.numerator.bit_length() - value.denominator.bit_length()
    if value < Fraction(2) ** exponent:
        exponent -= 1
    scale = Fraction(2) ** (63 - exponent)
    return Fraction(round(value * scale), 1) / scale


rows = []
for diameter in [0, 1, 2, 3, 10, 11, 80, 125, 170, 220, 250, 300]:
    size = min(diameter, 250)
    radius = size // 2
    distances = [(x-radius)**2 + (y-radius)**2 for y in range(size) for x in range(size)]
    ratios = {}
    for squared in set(distances):
        distance = Fraction(f32(math.sqrt(squared)))
        ratios[squared] = x87((radius-distance)/radius) if radius and distance <= radius else Fraction(0)
    for strength in [0, 1, 39, 50, 99, 100, 101, 200, 255]:
        intensity = Fraction(f32(float(Fraction(strength*255, 100))))
        amounts = {key: int(x87(ratio*intensity)) & 255 for key, ratio in ratios.items()}
        mask = bytes(amounts[key] for key in distances)
        rows.append({'diameter': diameter, 'strength': strength, 'sha256': hashlib.sha256(mask).hexdigest()})
output = Path(__file__).resolve().parents[1] / 'protocol/fixtures/desktop-glow-reference.json'
output.write_text(json.dumps(rows, indent=2) + '\n')
print(f'Wrote {len(rows)} independently rounded glow vectors.')

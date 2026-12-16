"""Pack retained MonoGame bitmap font/ChatBubble artwork for the shared CPU renderer.
No raster libraries are needed at runtime. Sources are the retained upstream MIT
ContentPipeline assets; see docs/architecture/ENGINE-REUSE.md and licenses/.
Run with a Python environment containing Pillow.
"""
from pathlib import Path
import struct
import xml.etree.ElementTree as ET
from PIL import Image

root = Path(__file__).resolve().parents[1] / 'engine/source-assets'
font = ET.parse(root / 'BitmapFonts/sans_11px.fnt').getroot()
atlas = Image.open(root / 'BitmapFonts/sans_11px_0.png').convert('RGBA')
chars = {int(c.get('id')): c for c in font.find('chars')}
data = bytearray(b'DPF1') + struct.pack('<HH', 224, 13)
for code in range(32, 256):
    c = chars.get(code, chars[63])
    n = lambda key: int(c.get(key))
    width, height = n('width'), n('height')
    assert width <= 16 and height <= 32
    data += struct.pack('<HBBBbb', code, n('xadvance'), width, height, n('xoffset'), n('yoffset'))
    for y in range(height):
        bits = sum(1 << x for x in range(width) if atlas.getpixel((n('x') + x, n('y') + y))[3] >= 128)
        data += struct.pack('<H', bits)
(root / 'BitmapFonts/sans_11px.glyphs').write_bytes(data)

data = bytearray(b'SBP1')
for name in ['TL', 'TM', 'TR', 'ML', 'MM', 'MR', 'RL', 'RM', 'RR', 'NUB']:
    im = Image.open(root / f'ChatBubble/{name}.png').convert('RGBA')
    data += struct.pack('<HH', *im.size) + im.tobytes()
(root / 'ChatBubble/desktop-bubble.rgba').write_bytes(data)
print('Packed 224 font glyphs and 10 original desktop balloon pieces.')

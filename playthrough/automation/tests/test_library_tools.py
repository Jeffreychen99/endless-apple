import importlib,json,unittest,shutil,subprocess
from pathlib import Path
ROOT=Path(__file__).resolve().parents[3]
def module(name):
    return importlib.import_module('tools.diagnostics.'+name)

class LibraryToolsTests(unittest.TestCase):
    def test_edf_pinned_vectors_and_strict_text(self):
        codec=module('classic_edf');fixture=json.loads((ROOT/'client/tests/protocol/fixtures/protocol-reference-vectors.json').read_text())
        for row in fixture['classicEdf']:
            raw=bytes.fromhex(row['hex']);encoded=bytes.fromhex(row['encodedHex'])
            self.assertEqual(codec.encode_line(raw.decode('latin-1')),encoded)
            self.assertEqual(codec.decode_line(encoded).encode('latin-1'),raw)
        for curse in (False,True):
            for n in range(256):
                if n in (10,13):continue
                text=' '+chr(n)+' '
                self.assertEqual(codec.decode_line(codec.encode_line(text,curse),curse),text)
        with self.assertRaises(UnicodeEncodeError):codec.encode_line('snowman: \u2603')
        with self.assertRaises(ValueError):codec.encode_line('a\nb')
    def test_schema_generator_rejects_overlaps_and_drift(self):
        gen=module('generate-packet-layouts');schema=json.loads((ROOT/'client/engine/protocol/schemas/shop-trade-0458.json').read_text())
        self.assertEqual(gen.generate(schema),(ROOT/'client/engine/protocol/ShopTradeLayout0458.Generated.cs').read_text())
        schema['variants'][0]['fields']['Gold']=[10,4]
        with self.assertRaises(ValueError):gen.generate(schema)

    def test_browser_visibility_and_frames(self):
        node=shutil.which('node')
        if not node:self.skipTest('Node unavailable')
        for name in ('test_dashboard_visibility.cjs','test_spectator_frames.cjs','test_dashboard_runtime.cjs'):
            result=subprocess.run([node,str(Path(__file__).with_name(name))],capture_output=True,text=True,timeout=15)
            self.assertEqual(result.returncode,0,result.stdout+result.stderr)

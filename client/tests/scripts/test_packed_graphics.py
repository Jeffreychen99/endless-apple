"""Lossless, incremental asset packaging; no device or proprietary fixture needed."""
import gzip
import importlib.util
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

SPEC=importlib.util.spec_from_file_location('pack_graphics',Path(__file__).resolve().parents[2]/'scripts/pack-iphone-graphics.py')
packer=importlib.util.module_from_spec(SPEC);SPEC.loader.exec_module(packer)


class PackedGraphicsTests(unittest.TestCase):
    def test_lossless_cache_and_changed_source(self):
        with tempfile.TemporaryDirectory() as folder:
            source=Path(folder)/'original.egf';out=Path(folder)/'cache/packed.egf'
            original=b'MZ'+bytes(range(256))*100;source.write_bytes(original)
            self.assertTrue(packer.pack(source,out)[2]);stamp=out.stat().st_mtime_ns
            self.assertEqual(gzip.decompress(out.read_bytes()),original)
            self.assertEqual(source.read_bytes(),original)
            self.assertFalse(packer.pack(source,out)[2]);self.assertEqual(out.stat().st_mtime_ns,stamp)
            source.write_bytes(original[:-1]+b'x')
            self.assertTrue(packer.pack(source,out)[2]);self.assertEqual(gzip.decompress(out.read_bytes()),source.read_bytes())

    def test_corrupted_or_missing_cache_repacks(self):
        with tempfile.TemporaryDirectory() as folder:
            source=Path(folder)/'original.egf';out=Path(folder)/'packed.egf';source.write_bytes(b'MZ'+b'a'*1024)
            packer.pack(source,out);out.write_bytes(b'broken')
            self.assertTrue(packer.pack(source,out)[2]);self.assertEqual(gzip.decompress(out.read_bytes()),source.read_bytes())
            out.unlink();self.assertTrue(packer.pack(source,out)[2])

    def test_warm_cache_verification_does_not_materialize_archives(self):
        with tempfile.TemporaryDirectory() as folder:
            source=Path(folder)/'original.egf';out=Path(folder)/'packed.egf'
            source.write_bytes(b'MZ'+b'a'*1048577)
            packer.pack(source,out)
            with patch.object(Path,'read_bytes',side_effect=AssertionError('Whole archive allocation')):
                before,after,rebuilt=packer.pack(source,out)
            self.assertFalse(rebuilt)
            self.assertEqual(before,1048579)
            self.assertEqual(after,out.stat().st_size)

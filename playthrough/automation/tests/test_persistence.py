"""Atomic writes survive failed serialization and concurrent presentation writers."""
from concurrent.futures import ThreadPoolExecutor
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
from playthrough.automation.common.persistence import atomic_json

class PersistenceTests(unittest.TestCase):
    def test_failed_serialization_preserves_previous_file_and_removes_temporary(self):
        with tempfile.TemporaryDirectory() as directory:
            p=Path(directory)/'state.json';atomic_json(p,{'old':1})
            for invalid in ({'value':float('nan')},{'value':object()}):
                with self.assertRaises((ValueError,TypeError)):atomic_json(p,invalid,durable=True)
                self.assertEqual(json.loads(p.read_text()),{'old':1})
                self.assertEqual(list(Path(directory).iterdir()),[p])

    def test_parallel_writers_use_distinct_temporaries(self):
        with tempfile.TemporaryDirectory() as directory:
            p=Path(directory)/'state.json'
            with ThreadPoolExecutor(max_workers=4) as pool:
                list(pool.map(lambda n:atomic_json(p,{'n':n}),range(40)))
            self.assertIn(json.loads(p.read_text())['n'],range(40))
            self.assertEqual(list(Path(directory).iterdir()),[p])

    def test_transaction_is_flushed_before_replacement_telemetry_can_skip_sync(self):
        with tempfile.TemporaryDirectory() as directory:
            p=Path(directory)/'state.json'
            with patch('playthrough.automation.common.persistence.os.fsync') as sync:
                atomic_json(p,{'intent':1},durable=True)
                self.assertEqual(sync.call_count,2)
                atomic_json(p,{'status':'waiting'})
                self.assertEqual(sync.call_count,2)

    def test_failed_flush_cannot_replace_the_previous_transaction(self):
        with tempfile.TemporaryDirectory() as directory:
            p=Path(directory)/'state.json';atomic_json(p,{'pending':'original'})
            with patch('playthrough.automation.common.persistence.os.fsync',side_effect=OSError('disk failure')):
                with self.assertRaises(OSError):atomic_json(p,{'pending':'replacement'},durable=True)
            self.assertEqual(json.loads(p.read_text()),{'pending':'original'})
            self.assertEqual(list(Path(directory).iterdir()),[p])

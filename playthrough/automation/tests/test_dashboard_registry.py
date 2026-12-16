import json
import os
from pathlib import Path
import tempfile
import unittest
import urllib.request
from playthrough.automation.common.dashboard import Display

class DashboardRegistryTests(unittest.TestCase):
    def test_discovery_has_private_permissions_and_removes_only_own_record(self):
        with tempfile.TemporaryDirectory() as folder:
            display=Display(12345,lambda: self.fail('Reporting must not stop the game'),lambda:dict(kills=7),page='<html></html>',registry_dir=folder)
            record=Path(folder)/'dashboard-12345.json'
            try:
                value=json.loads(record.read_text())
                self.assertEqual(value['pid'],os.getpid())
                self.assertEqual(record.stat().st_mode & 0o777,0o600)
                with urllib.request.urlopen(display.url+'/stats') as response:self.assertEqual(json.load(response),{'kills':7})
            finally:display.shutdown()
            self.assertFalse(record.exists())

    def test_old_dashboard_cannot_delete_replacement_record(self):
        with tempfile.TemporaryDirectory() as folder:
            display=Display(12345,lambda:None,page='<html></html>',registry_dir=folder)
            record=Path(folder)/'dashboard-12345.json'
            record.write_text(json.dumps({'pid':os.getpid(),'token':'replacement'}))
            display.shutdown()
            self.assertTrue(record.exists())

"""Persistence timing and acknowledged memory revisions, without a live session."""
from playthrough.automation.gathering import session
import json
import queue
import tempfile
import unittest
from pathlib import Path
from types import SimpleNamespace


from playthrough.automation.gathering.mining_history import MiningHistory
from playthrough.automation.gathering.tool_resources import ToolResourceJob as MiningJob
from playthrough.automation.routing import router


class MiningPersistenceTests(unittest.TestCase):
    def setUp(self):
        self.directory = tempfile.TemporaryDirectory()
        self.addCleanup(self.directory.cleanup)
        self.now = 0
        self.history = MiningHistory(Path(self.directory.name)/'state.json', lambda: self.now)

    def test_routine_changes_coalesce_but_hazards_flush_immediately(self):
        history = self.history
        history.pursuit_tile(368, 510, 64, 64, 10, 5, False)
        self.assertFalse(history.save(0, force=False))
        self.now = 5
        self.assertTrue(history.save(0, force=False))
        self.assertFalse(history.save(0, force=False))
        history.pursuit_tile(368, 510, 64, 64, 10, 5, True)
        self.assertTrue(history.save(0, force=False))
        self.assertEqual(json.loads(history.path.read_text())['pursuitMaps']['368:510']['bits'], history.pursuit_maps['368:510']['bits'])

    def test_final_save_flushes_routine_changes_before_interval(self):
        self.history.healing_hp = 10
        self.history.mark_dirty()
        self.assertTrue(self.history.save(0))
        self.assertEqual(json.loads(self.history.path.read_text())['healingHp'], 10)

    def test_failed_save_retains_dirty_evidence(self):
        self.history.path.write_text('parent is a file')
        self.history.path = self.history.path/'state.json'
        self.history.mark_dirty(critical=True)
        with self.assertRaises(OSError):
            self.history.save(0, force=False)
        self.assertTrue(self.history.dirty)
        self.assertTrue(self.history.critical)

    def test_memory_revision_only_advances_for_changed_bits_or_new_grid(self):
        history = self.history
        history.pursuit_tile(368,510,64,64,10,5,False)
        revision = history.pursuit_revision
        history.pursuit_tile(368,510,64,64,10,5,False)
        self.assertEqual(history.pursuit_revision,revision)
        history.pursuit_tile(368,510,64,64,10,5,True)
        self.assertGreater(history.pursuit_revision,revision)

    def test_rejected_memory_update_is_retried_and_unchanged_memory_is_skipped(self):
        sent = []
        accepted = False
        def request(*args, **kwargs):
            sent.append(kwargs)
            return dict(changes=dict(accepted=accepted))
        job = SimpleNamespace(map_id=368,history=self.history,last_rest_memory=None,request=request)
        with self.assertRaises(router.RouteError):
            MiningJob.sync_rest_memory(job)
        self.assertIsNone(job.last_rest_memory)
        accepted = True
        MiningJob.sync_rest_memory(job)
        MiningJob.sync_rest_memory(job)
        self.assertEqual(len(sent),2)
        self.history.pursuit_tile(368,510,64,64,10,5,True)
        MiningJob.sync_rest_memory(job)
        self.assertEqual(len(sent),3)

    def test_passive_telemetry_uses_coalesced_save_path(self):
        calls = []
        samples = queue.Queue()
        samples.put({})
        job = SimpleNamespace(map_id=368,telemetry=samples, pursuit=SimpleNamespace(observe=lambda sample: True),
                              save=lambda **kwargs: calls.append(kwargs))
        MiningJob.consume_telemetry(job)
        self.assertEqual(calls, [dict(force=False)])

    def test_guard_contact_and_larger_hit_bypass_routine_interval(self):
        history = self.history
        history.set_guarded(2, True)
        self.assertTrue(history.save(0, force=False))
        history.record_contact_distance(5)
        self.assertTrue(history.save(0, force=False))
        self.assertTrue(history.save(20, force=False))

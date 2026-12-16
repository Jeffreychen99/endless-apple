"""Optional route telemetry cannot terminate an autonomous job."""
import io
import json
import unittest
from unittest.mock import patch
from playthrough.automation.routing.router import emit


class RouteOutputTests(unittest.TestCase):
    def test_broken_reader_does_not_interrupt_work_or_replay(self):
        for stage in ('write', 'flush'):
            output = io.StringIO()
            with patch('sys.stdout', output), patch.object(output, stage, side_effect=BrokenPipeError):
                emit(dict(status='route-planned', source=15, destination=680))
                # A later diagnostic must remain harmless too.
                emit(dict(status='arrived', mapId=680))

    def test_normal_json_and_unrelated_failures_remain_visible(self):
        output = io.StringIO()
        with patch('sys.stdout', output):
            emit(dict(status='arrived', mapId=680))
        self.assertEqual(json.loads(output.getvalue()), dict(status='arrived', mapId=680))
        with self.assertRaises(TypeError):
            emit(dict(unsupported=object()))
        with patch('sys.stdout.write', side_effect=OSError('disk failure')):
            with self.assertRaises(OSError):
                emit(dict(status='arrived'))

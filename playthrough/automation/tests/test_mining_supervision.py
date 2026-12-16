"""Continuous recovery has no attempt-count cutoff; refusals remain terminal."""
from contextlib import contextmanager
import tempfile
import threading
import unittest
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import patch


from playthrough.automation.gathering import collect_resources as miner

class ContinuousSupervisorTests(unittest.TestCase):
    def test_more_than_three_classified_disconnects_can_recover(self):
        with tempfile.TemporaryDirectory() as directory:
            root=Path(directory);(root/'playthrough/runs').mkdir(parents=True)
            args=SimpleNamespace(goal=0,minutes=0,resource_profile=miner.resource_profiles.DEFAULT_RESOURCE,dashboard_url_file=root/'url')
            waits=[]
            class Stop:
                def is_set(self):return False
                def set(self):pass
                def wait(self,seconds):waits.append(seconds);return False
            class Display:
                url='http://127.0.0.1/fixture'
                def __init__(self,*args,**kwargs):pass
                def shutdown(self):pass
            @contextmanager
            def shutdown(root,args):
                args.safe_stop=Stop()
                yield
            effects=[miner.RetryableDisconnect('lost') for _ in range(6)]+['user']
            with patch.object(miner,'SafeShutdown',shutdown),patch.object(miner,'ROOT',root),patch.object(miner,'Display',Display),patch.object(miner.threading,'Event',Stop),patch.object(miner.time,'sleep'),patch.object(miner,'run_attempt',side_effect=effects) as attempt,patch('builtins.print'):
                self.assertEqual(miner.supervised_run(args),0)
            self.assertEqual(attempt.call_count,7)
            self.assertEqual(waits,[5,10,20,40,60,60])
            self.assertEqual(args.runtime.deadline,float('inf'))

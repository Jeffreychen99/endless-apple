"""Passive pursuit learning: movement evidence, not elapsed idle time alone."""
import tempfile
import unittest
from pathlib import Path


from playthrough.automation.gathering.mining_history import MiningHistory
from playthrough.automation.gathering.mining_pursuit import MiningPursuit

class PursuitTests(unittest.TestCase):
    def setUp(self):
        self.directory=tempfile.TemporaryDirectory()
        self.addCleanup(self.directory.cleanup)
        self.history=MiningHistory(Path(self.directory.name)/'state.json',lambda:0)
        self.tracker=MiningPursuit(self.history)

    def sample(self,t,y,**changes):
        value=dict(map=368,scene=1,observedMs=t,width=64,height=64,settled=True,damageAgeMs=10000,
                   player=dict(Id=9,X=10,Y=5,Hp=330,MaxHp=430),
                   guardians=[dict(Id=7,DefinitionId=510,X=10,Y=y,attackAgeMs=None,targetId=None)])
        value.update(changes)
        return self.tracker.observe(value)

    def stop_after_following(self,**changes):
        self.sample(0,12)
        self.sample(500,11)
        for t in range(1000,5500,500):self.sample(t,11,**changes)

    def test_retreat_or_ordinary_walk_can_learn_without_a_lure_command(self):
        self.stop_after_following()
        self.assertEqual(self.history.pursuit_avoid(368,510),[[10,5]])
        self.sample(5500,10)
        self.assertEqual(self.history.pursuit_avoid(368,510),[[10,5]])
        self.sample(6000,5)
        self.assertEqual(self.history.pursuit_avoid(368,510),[])

    def test_stationary_npc_without_previous_pursuit_does_not_mark(self):
        for t in range(0,10000,500):self.sample(t,11)
        self.assertEqual(self.history.pursuit_avoid(368,510),[])

    def test_attack_or_other_target_is_not_a_boundary(self):
        self.stop_after_following(damageAgeMs=0)
        self.assertEqual(self.history.pursuit_avoid(368,510),[])
        self.tracker=MiningPursuit(self.history)
        npc=dict(Id=7,DefinitionId=510,X=10,Y=11,attackAgeMs=None,targetId=88)
        self.stop_after_following(guardians=[npc])
        self.assertEqual(self.history.pursuit_avoid(368,510),[])

    def test_disappearance_or_scene_gap_breaks_pursuit_evidence(self):
        self.sample(0,12);self.sample(500,11)
        self.sample(1000,11,guardians=[])
        for t in range(1500,10000,500):self.sample(t,11)
        self.assertEqual(self.history.pursuit_avoid(368,510),[])
        self.tracker=MiningPursuit(self.history)
        self.sample(0,12);self.sample(500,11)
        for t in range(1000,10000,500):self.sample(t,11,scene=2)
        self.assertEqual(self.history.pursuit_avoid(368,510),[])

    def test_pending_player_move_cannot_mark_an_unsettled_endpoint(self):
        self.stop_after_following(settled=False)
        self.assertEqual(self.history.pursuit_avoid(368,510),[])

    def test_passive_snapshots_do_not_accumulate_in_command_response_queue(self):
        import io
        import json
        import queue
        import threading
        from playthrough.automation.routing import router
        from types import SimpleNamespace
        host=router.Host.__new__(router.Host)
        events=[dict(status='mining-observation'),dict(status='observed',id=4)]
        host.process=SimpleNamespace(stdout=io.StringIO(''.join(json.dumps(e)+'\n' for e in events)))
        host.events=queue.Queue()
        host.cancelled=threading.Event()
        host.world_ready=False
        host.terminal_event=None
        host.server_notice_seen=False
        seen=[]
        host.diagnostic_sink=lambda kind,value:seen.append(value)
        host.read()
        queued=[]
        while not host.events.empty():queued.append(host.events.get_nowait())
        self.assertTrue(any(e.get('status')=='mining-observation' for e in seen))
        self.assertFalse(any(e.get('status')=='mining-observation' for e in queued))
        self.assertTrue(any(e.get('id')==4 for e in queued))

    def test_server_attack_on_player_clears_boundary_but_other_target_does_not(self):
        self.stop_after_following()
        npc=dict(Id=7,DefinitionId=510,X=10,Y=11,attackAgeMs=100,targetId=88,targetKind=1)
        self.sample(5500,11,guardians=[npc])
        self.assertEqual(self.history.pursuit_avoid(368,510),[[10,5]])
        npc['targetId']=9
        self.sample(6000,11,guardians=[npc])
        self.assertEqual(self.history.pursuit_avoid(368,510),[])

    def test_attack_from_before_player_moved_cannot_clear_the_new_square(self):
        self.sample(0,12)
        self.history.pursuit_tile(368,510,64,64,11,5,True)
        npc=dict(Id=7,DefinitionId=510,X=10,Y=11,attackAgeMs=100,targetId=9,targetKind=1)
        self.sample(500,11,player=dict(Id=9,X=11,Y=5,Hp=330,MaxHp=430),guardians=[npc])
        self.assertEqual(self.history.pursuit_avoid(368,510),[[11,5]])

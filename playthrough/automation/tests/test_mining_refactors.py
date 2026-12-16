import unittest
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import Mock


from playthrough.automation.gathering.activities import BaitManeuver, BaitPhase
from playthrough.automation.gathering.mining_metrics import DamageLedger, compare_windows, summarize_window
from playthrough.automation.gathering.mining_lure import _lure_request, evade_before_wait


class MiningRefactorTests(unittest.TestCase):
    def test_focus_change_discards_follow_evidence(self):
        work=BaitManeuver(node=1,guardian=2,followed=True,last_guardian={'Id':2},awaiting_follow=0)
        work.select_guardian(3)
        self.assertFalse(work.followed)
        self.assertIsNone(work.last_guardian)
        self.assertIsNone(work.awaiting_follow)

    def test_phase_and_field_validation(self):
        work=BaitManeuver(node=1)
        with self.assertRaises(ValueError):work.set_phase(BaitPhase.VERIFY)
        with self.assertRaises(KeyError):work['typo']=1
        work.set_phase(BaitPhase.DRAW)
        self.assertEqual(work.stage,BaitPhase.DRAW)

    def test_damage_deduplicates_without_claiming_attacker(self):
        ledger=DamageLedger();event=dict(amount=30,scene=1,sequence=1,phase='escape')
        self.assertTrue(ledger.record(event));self.assertFalse(ledger.record(event))
        self.assertEqual(ledger.snapshot()['attribution'],{'unknown':30})
        self.assertEqual(ledger.snapshot()['total'],30)

    def test_comparable_windows_stay_and_clear_regressions_revert(self):
        base=dict(duration=300,ore=5,sampledDamage=100,deaths=0)
        self.assertTrue(compare_windows(base,dict(base,ore=4,sampledDamage=110))['keep'])
        self.assertFalse(compare_windows(base,dict(base,ore=2))['keep'])
        self.assertFalse(compare_windows(base,dict(base,sampledDamage=180))['keep'])
        self.assertFalse(compare_windows(dict(base,ore=1),dict(base,ore=0))['keep'])

    def fixture(self):
        guardian=dict(Id=2,X=6,Y=0)
        work=BaitManeuver(node=1,stage=BaitPhase.DRAW,guardian=2,awaiting_follow=0,last_guardian=guardian,last_player=dict(X=0,Y=0))
        state=dict(scene=1,map=368,player=dict(X=0,Y=0,Hp=430),pending={})
        sample=dict(settled=True,receivedAt=0,scene=1,map=368,player=state['player'].copy(),damageAgeMs=4000,guardians=[guardian])
        job=SimpleNamespace(clock=lambda:0,latest_telemetry=sample,dashboard=Mock(),report=Mock(),sleep=Mock())
        return job,work,state

    def test_follow_confirmation_uses_moving_pace_plan_without_sleep(self):
        job,work,state=self.fixture()
        job.host=Mock();job.host.request.return_value={'changes':{}}
        job.history=Mock();job.history.pursuit_avoid.return_value=[];job.map_id=368
        _lure_request(job,work)
        command=job.host.request.call_args.args[0]
        self.assertEqual(command['section'],'mining-lure-pace')
        self.assertIn([0,0],command['lureAvoidTiles'])
        job.sleep.assert_not_called()

    def test_unavailable_pace_reacquires_without_discarding_target(self):
        job,work,state=self.fixture()
        job.host=Mock();job.host.request.side_effect=[{'changes':{'available':False}},{'changes':{'available':True,'point':{'X':1,'Y':0}}}]
        job.history=Mock();job.history.pursuit_avoid.return_value=[];job.map_id=368
        self.assertTrue(_lure_request(job,work)['available'])
        commands=[call.args[0] for call in job.host.request.call_args_list]
        self.assertEqual([c['section'] for c in commands],['mining-lure-pace','mining-lure-approach'])
        self.assertEqual(commands[-1]['lureAvoidTiles'],[])
        self.assertEqual(work.node,1)
        job.sleep.assert_not_called()

    def test_window_summary_separates_healing_and_deduplicates_native_damage(self):
        samples=[dict(windowSeconds=0,have=10,hp=300,activitySeconds={'healing':0}),
                 dict(windowSeconds=150,have=11,hp=250,activitySeconds={'healing':20}),
                 dict(windowSeconds=300,have=12,hp=280,activitySeconds={'healing':60})]
        damage=dict(status='mining-damage',scene=1,sequence=1,amount=50,phase='mining')
        summary=summarize_window(samples,[damage,damage])
        self.assertEqual(summary['sampledDamage'],50)
        self.assertEqual(summary['sampledHealing'],30)
        self.assertEqual(summary['orePerNonHealingMinute'],.5)
        self.assertEqual(summary['nativeDamage']['total'],50)
        with self.assertRaises(ValueError):summarize_window(samples[:1],[])

    def test_strikes_are_grouped_by_node_and_confirmed_reward(self):
        samples=[dict(windowSeconds=0,have=10,hp=300,activitySeconds={}),dict(windowSeconds=300,have=11,hp=300,activitySeconds={})]
        events=[dict(status='mining-gather-summary',node=2,strikes=3,confirmedOre=0,reasonCode='health-low'),
                dict(status='mining-gather-summary',node=3,strikes=2,confirmedOre=0,outcome='unconfirmed'),
                dict(status='mining-gather-summary',node=2,strikes=4,confirmedOre=1,seconds=6)]
        gathering=summarize_window(samples,events)['gathering']
        self.assertEqual(gathering['strikes'],9)
        self.assertEqual(gathering['oreStrikes'],[dict(node=2,strikesThisAttempt=4,strikesSinceFirstObservedAttempt=7,secondsThisAttempt=6)])
        self.assertEqual(len(gathering['noRewardAttempts']),2)

    def test_respawn_without_player_dead_event_is_counted_once(self):
        samples=[dict(windowSeconds=0,have=10,hp=100,activitySeconds={}),
                 dict(windowSeconds=1,have=10,hp=0,activitySeconds={}),
                 dict(windowSeconds=2,have=10,hp=0,activitySeconds={}),
                 dict(windowSeconds=3,have=10,hp=50,activitySeconds={})]
        events=[dict(status='mining-damage',scene=1,sequence=4,amount=100,hpBefore=100,hp=0)]
        self.assertEqual(summarize_window(samples,events)['deaths'],1)
        self.assertEqual(summarize_window(samples,events+[dict(status='player-dead')])['deaths'],1)

    def test_close_pursuer_moves_before_follow_wait(self):
        job,work,state=self.fixture()
        state['player']['MaxHp']=430
        job.largest_hit=113;job.stand=Mock();job.request=Mock(return_value={'status':'arrived'});job.transition=Mock()
        info=dict(playerGuardianAttackSteps=2,available=True,point=dict(X=0,Y=1))
        self.assertTrue(evade_before_wait(job,work,state,info,work.last_guardian))
        job.request.assert_called_once();job.sleep.assert_not_called()
        self.assertEqual(work.last_destination,dict(X=0,Y=1))
        info['playerGuardianAttackSteps']=4
        self.assertFalse(evade_before_wait(job,work,state,info,work.last_guardian))

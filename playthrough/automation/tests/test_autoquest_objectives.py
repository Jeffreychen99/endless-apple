import unittest
from types import SimpleNamespace
from unittest.mock import Mock

from playthrough.automation.quests.catalog import ineligibility_reason, ready_to_claim, select_variant
from playthrough.automation.quests.job import QuestJob


class QuestObjectiveTests(unittest.TestCase):
    def setUp(self):
        self.contract = dict(id='cleanup', name='Cleanup', questId=154, quota=40,
                             returnStateIds=[1], huntProfile=dict(mapId=79))

    def test_completed_first_quest_and_repeat_level_cap_are_explained(self):
        task = dict(name='Grotto Cleanup', variants=[
            dict(questId=154, minimumLevel=30, maximumLevel=0, oneTime=True),
            dict(questId=155, minimumLevel=30, maximumLevel=36, oneTime=False, prerequisite=154)])
        state = dict(levelProgress=dict(Level=48), quests=dict(Entries=[]))
        self.assertIsNone(select_variant(task, state, [154]))
        reason = ineligibility_reason(task, state, [154])
        self.assertIn('level 48', reason)
        self.assertIn('one-time quest is already completed', reason)
        self.assertIn('repeatable quest accepts levels 30–36', reason)
        state['quests']['Entries'] = [dict(QuestId=155)]
        self.assertEqual(select_variant(task, state, [154])['questId'], 155)

    def test_only_verified_return_stage_replaces_kill_counter(self):
        self.assertTrue(ready_to_claim(self.contract, dict(QuestId=154, StateId=1, Current=0, Target=0)))
        self.assertTrue(ready_to_claim(self.contract, dict(QuestId=154, StateId=6, Current=40, Target=40)))
        for progress in (None, dict(QuestId=155, StateId=1),
                         dict(QuestId=154, StateId=2, Current=0, Target=0),
                         dict(QuestId=154, StateId=6, Current=39, Target=40)):
            self.assertFalse(ready_to_claim(self.contract, progress))
        self.assertFalse(ready_to_claim(dict(self.contract, returnStateIds=[]),
                                       dict(QuestId=154, StateId=1, Current=0, Target=0)))

    def test_guard_kill_does_not_block_the_next_supreme(self):
        row = {}
        progress = dict(QuestId=154, StateId=6, Current=0, Target=8)
        state = dict(quests=dict(Entries=[progress]))
        farmer = SimpleNamespace(kills=0, last_snapshot=state)
        job = QuestJob.__new__(QuestJob)
        job.context = SimpleNamespace(travel=Mock(), ledger=SimpleNamespace(row=lambda key: row, save=Mock()),
                                      refresh_journal=Mock(return_value=state))
        job.farmer = lambda: farmer
        job.report = Mock()
        job.retire_farmer = Mock()

        def run():
            farmer.on_confirmed_kill(dict(DefinitionId=838))
            farmer.kills += 1
            self.assertNotIn('creditPending', row)
            self.assertFalse(farmer.objective_complete(state))
            farmer.on_confirmed_kill(dict(DefinitionId=839))
            self.assertEqual(row['creditPending']['current'], 0)
            farmer.kills += 1
            progress['Current'] = 1
            self.assertFalse(farmer.objective_complete(state))
            self.assertNotIn('creditPending', row)

        farmer.run = run
        job.hunt(dict(self.contract, creditMonsterId=839, quota=8), dict(Current=0))

    def test_last_kill_return_stage_ends_hunt_and_clears_pending_credit(self):
        row = {'creditPending': dict(questId=154, current=39)}
        ledger = SimpleNamespace(row=lambda key: row, save=Mock())
        state = dict(quests=dict(Entries=[dict(QuestId=154, StateId=1, Current=0, Target=0)]))
        context = SimpleNamespace(travel=Mock(), ledger=ledger, refresh_journal=Mock(return_value=state))
        farmer = SimpleNamespace(kills=39, last_snapshot=state)

        def run():
            farmer.on_confirmed_kill({})
            farmer.kills = 40
            self.assertTrue(farmer.objective_complete(state))

        farmer.run = run
        job = QuestJob.__new__(QuestJob)
        job.context = context
        job.farmer = lambda: farmer
        job.report = Mock()
        job.retire_farmer = Mock()
        job.hunt(self.contract, dict(Current=39))
        self.assertNotIn('creditPending', row)
        context.refresh_journal.assert_called_once()
        job.report.assert_called_once_with('hunting', 'Cleanup: 40/40', current=40, target=40, questId=154)


if __name__ == '__main__':
    unittest.main()

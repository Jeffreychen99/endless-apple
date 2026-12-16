"""Level ordering is confined to menu presentation."""
from pathlib import Path
import tempfile
import unittest
from playthrough.automation.farming.menu import hunt_menu,hunt_label

class HuntMenuTests(unittest.TestCase):
    def test_descending_levels_and_unknown_last_without_mutating_hunts(self):
        hunts=[{'monsterName':'Low'},{'monsterName':'Unknown'},{'monsterName':'High'}]
        with tempfile.TemporaryDirectory() as folder:
            path=Path(folder)/'monsters.csv';path.write_text('name,level\nLow,2\nHigh,30\nInvalid,nan\n')
            menu=hunt_menu(hunts,path)
        self.assertEqual([entry[0]['monsterName'] for entry in menu],['High','Low','Unknown'])
        self.assertEqual([h['monsterName'] for h in hunts],['Low','Unknown','High'])
        self.assertEqual(menu[-1][1],[])

    def test_grouped_levels_and_stable_ties(self):
        a={'monsterName':'Group','mapName':'Ocean','primaryMonsters':[{'name':'A'},{'name':'B'}]}
        b={'monsterName':'B'}
        with tempfile.TemporaryDirectory() as folder:
            path=Path(folder)/'monsters.csv';path.write_text('name,level\nA,20\nB,30\n')
            menu=hunt_menu([a,b],path)
        self.assertIs(menu[0][0],a)
        self.assertEqual(hunt_label(menu[0]),'Group (Lv 20–30) / Ocean')

    def test_missing_reference_does_not_invent_levels_or_change_order(self):
        hunts=[{'monsterName':'A'},{'monsterName':'B'}]
        with tempfile.TemporaryDirectory() as folder:menu=hunt_menu(hunts,Path(folder)/'missing.csv')
        self.assertEqual([entry[0] for entry in menu],hunts)
        self.assertIn('level unknown',hunt_label(menu[0]))

"""Shared menu/list validation does not start domain work."""
import unittest
from io import StringIO
from contextlib import redirect_stdout
from unittest.mock import Mock, patch
import signal
from playthrough.automation.common.selection import select_target, choose

class TargetSelectionTests(unittest.TestCase):
    def test_menu_interrupt_restores_launcher_handler_and_does_not_stall(self):
        original=signal.getsignal(signal.SIGINT)
        def interrupt(_):signal.getsignal(signal.SIGINT)(signal.SIGINT,None)
        with patch('sys.stdin.isatty',return_value=True),redirect_stdout(StringIO()):
            with self.assertRaises(KeyboardInterrupt):choose(None,[('pearls','Pearls')],'--resource',input_fn=interrupt)
        self.assertEqual(signal.getsignal(signal.SIGINT),original)

    def select(self,entries,**kwargs):
        return select_target(None,entries,'--target',key=lambda e:e['id'],label=lambda e:e['name'],**kwargs)

    def test_list_displays_names_without_querying_or_launching(self):
        chooser=Mock(side_effect=AssertionError('List must not select'))
        output=StringIO()
        with redirect_stdout(output):self.assertIsNone(self.select([dict(id='43:309',name='Rooster')],list_only=True,chooser=chooser))
        self.assertEqual(output.getvalue(),'  1. Rooster\n')

    def test_invalid_catalog_entries_fail_before_selection(self):
        for entries in ([],[dict(id='',name='Target')],[dict(id='x',name=' ')],[dict(id='x',name='A'),dict(id='x',name='B')]):
            with self.subTest(entries=entries),self.assertRaises(ValueError):self.select(entries)

    def test_domain_selection_receives_original_identity(self):
        chooser=Mock(return_value='43:309')
        self.assertEqual(self.select([dict(id='43:309',name='Rooster')],chooser=chooser),'43:309')
        chooser.assert_called_once_with(None,[('43:309','Rooster')],'--target')

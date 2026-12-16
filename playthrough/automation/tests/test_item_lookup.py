"""Current desktop lookup transcript fixtures; no credentials or server connection."""
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

from playthrough.automation.lookup.details import parse_item_details
from playthrough.automation.lookup.item_lookup import main, matches
from playthrough.automation.lookup import bridge


def number(value, width=1):
    result = bytearray([254] * width)
    index = 0
    while index == 0 or value:
        result[index] = value % 253 + 1
        value //= 253
        index += 1
    return bytes(result)


def text(value):
    value = value.encode('latin1')
    return number(len(value)) + value


def transcript():
    # type; Found/Drop/Shared; one recipe; ingredient-for; sellers; quests;
    # gathering map/spot/chest totals. Independently transcribed desktop widths.
    return (number(1) + number(1) + number(12, 2) + number(250, 2)
            + number(0) + number(1) + number(13, 2) + number(10000, 2)
            + number(1) + text('Test Workshop') + number(123, 3) + number(456, 3)
            + number(1) + number(17, 2) + number(20, 3)
            + number(1) + number(19, 2) + number(1) + text('Test Merchant')
            + number(1) + text('Test Quest') + number(3, 2) + number(7, 2) + number(2, 2))


class ItemLookupTests(unittest.TestCase):
    def test_current_structured_reply(self):
        result = parse_item_details(transcript())
        self.assertEqual(result['found'], [dict(npcId=12, percent=2.5)])
        self.assertEqual(result['shared'][0]['percent'], 100)
        self.assertEqual(result['recipes'], [dict(shop='Test Workshop', eons=123, gold=456,
            ingredients=[dict(itemId=17, amount=20)])])
        self.assertEqual(result['ingredientFor'], [19])
        self.assertEqual(result['soldBy'], ['Test Merchant'])
        self.assertEqual(result['questRewards'], ['Test Quest'])
        self.assertEqual(result['gathering'], dict(maps=3, spots=7, chests=2))

    def test_every_truncation_and_extension_fails_atomically(self):
        payload = transcript()
        for size in range(len(payload)):
            with self.subTest(size=size), self.assertRaises(ValueError):
                parse_item_details(payload[:size])
        with self.assertRaises(ValueError):
            parse_item_details(payload + number(0))

    def test_empty_sections_are_an_authoritative_empty_reply(self):
        result = parse_item_details(number(1) + number(0) * 7 + number(0, 2) * 3)
        self.assertEqual(result['recipes'], [])
        self.assertEqual(result['gathering']['spots'], 0)

    def test_invalid_type_numeric_padding_percentage_and_labels(self):
        for value in (number(2) + transcript()[1:], b'\x00' + transcript()[1:],
                      number(1) + number(1) + number(12, 2) + number(10001, 2),
                      number(1) + number(1) + b'\xfe\x02',
                      number(1) + number(0) * 3 + number(1) + text('\x1b[2J')):
            with self.subTest(value=value), self.assertRaises(ValueError):
                parse_item_details(value)

    def test_matching_never_silently_selects_ambiguous_name(self):
        items = [dict(id=1, name='Dagger'), dict(id=2, name='Strong Dagger'), dict(id=3, name='Dagger')]
        self.assertEqual(len(matches('dagger', items)), 2)
        self.assertEqual(matches('2', items), [items[1]])
        self.assertEqual(matches('Strong', items), [items[1]])
        with self.assertRaises(ValueError):
            matches(' ', items)

    def test_failed_server_call_does_not_accept_partial_details(self):
        import subprocess
        process = subprocess.CompletedProcess([], 1, json.dumps(dict(status='item-details')), '')
        with patch.object(bridge.subprocess, 'run', return_value=process), self.assertRaises(ValueError):
            bridge.call([], 'item-details')

    def test_ambiguous_and_search_requests_never_login(self):
        catalog = dict(items=[dict(id=1, name='Test'), dict(id=2, name='Test')], npcs=[])
        with patch.object(bridge, 'prepare'), patch.object(bridge, 'catalog_fingerprint', return_value='test'), \
             patch.object(bridge, 'load_catalog', return_value=catalog), patch.object(bridge, 'fetch') as fetch, \
             patch('builtins.print'):
            self.assertEqual(main(['Test']), 2)
            self.assertEqual(main(['Test', '--search']), 0)
            fetch.assert_not_called()

    def test_offline_reads_never_login_or_mislabel_local_data(self):
        catalog = dict(items=[dict(id=1, name='Test', baseStats='HP +1')], npcs=[])
        with tempfile.TemporaryDirectory() as directory, patch.object(bridge, 'ROOT', Path(directory)), \
             patch.object(bridge, 'prepare'), patch.object(bridge, 'catalog_fingerprint', return_value='test'), \
             patch.object(bridge, 'load_catalog', return_value=catalog), patch.object(bridge, 'fetch') as fetch, \
             patch('builtins.print') as output:
            self.assertEqual(main(['Test', '--offline', '--json']), 0)
            self.assertEqual(json.loads(output.call_args.args[0])['source'], 'local-publication-only')
            fetch.assert_not_called()

    def test_server_id_mismatch_rejected(self):
        with patch.object(bridge, 'attached', return_value=None), patch.object(bridge, 'prepare'), patch.object(bridge, 'call', return_value=dict(itemId=2)), self.assertRaises(ValueError):
            bridge.fetch(dict(id=1), {}, Path('unused'))

class AttachedLookupTests(unittest.TestCase):
    def test_active_session_is_preferred_without_login(self):
        import base64
        event = dict(status='item-details', itemId=960, receivedUtc='2026-10-27T12:00:00Z',
                     payload=base64.b64encode(transcript()).decode())
        catalog = dict(items=[dict(id=17, name='Ingredient')], npcs=[dict(id=12, name='Test NPC')])
        with patch.object(bridge, 'attached', return_value=event), patch.object(bridge, 'call') as login:
            result = bridge.fetch(dict(id=960, name='Dagger'), catalog, Path('not-needed'))
            self.assertEqual(result['details']['found'][0]['name'], 'Test NPC')
            self.assertEqual(result['transport'], 'attached-playtest')
            login.assert_not_called()

    def test_failed_attachment_never_falls_back_to_login(self):
        with patch.object(bridge, 'attached', side_effect=ValueError('timeout')), patch.object(bridge, 'call') as login:
            with self.assertRaises(ValueError):
                bridge.fetch(dict(id=960), {}, Path('not-needed'))
            login.assert_not_called()

    def test_range_never_builds_or_logs_in(self):
        with patch.object(bridge, 'attached', return_value=dict(status='range', text='Preview (1, 2)')), \
             patch.object(bridge, 'prepare') as prepare, patch.object(bridge, 'fetch') as login, patch('builtins.print') as output:
            self.assertEqual(main(['--range']), 0)
            output.assert_called_once_with('Preview (1, 2)')
            prepare.assert_not_called();login.assert_not_called()

class AttachmentCompatibilityTests(unittest.TestCase):
    def test_older_host_without_digest_accepts_unchanged_files_and_old_request_schema(self):
        import socket
        import threading
        import os
        import time
        with tempfile.TemporaryDirectory(dir='/tmp') as directory:
            root = Path(directory);assets = root/'assets';pub = assets/'data/pub';pub.mkdir(parents=True)
            (pub/'dat_items001.epf').write_bytes(b'fixture');os.utime(pub/'dat_items001.epf', (time.time()-10, time.time()-10))
            (root/'.local').mkdir();address = str(root/'lookup.sock')
            listener = socket.socket(socket.AF_UNIX, socket.SOCK_STREAM);listener.bind(address);listener.listen(1);listener.settimeout(3)
            owner = dict(version=1, pid=123, assets=str(assets), token='fixture-token', socket=address)
            (root/'.local/item-lookup-session.json').write_text(json.dumps(owner))
            received = []
            def serve():
                with listener:
                    connection,_ = listener.accept()
                    with connection:
                        received.append(json.loads(connection.recv(512)))
                        connection.sendall(b'{"status":"item-details","itemId":960}\n')
            thread = threading.Thread(target=serve);thread.start()
            try:
                with patch.object(bridge, 'ROOT', root):
                    event = bridge.attached(960, assets)
                self.assertEqual(event['itemId'], 960)
                self.assertEqual(received, [dict(itemId=960, token='fixture-token')])
            finally:
                thread.join(timeout=4)
            self.assertFalse(thread.is_alive())

    def test_changed_digest_fails_before_connecting(self):
        with tempfile.TemporaryDirectory() as directory:
            root=Path(directory);(root/'.local').mkdir();assets=root/'assets';pub=assets/'data/pub';pub.mkdir(parents=True)
            (pub/'dat_items001.epf').write_bytes(b'new-publications')
            (root/'.local/item-lookup-session.json').write_text(json.dumps(dict(version=1, assets=str(assets), catalogFingerprint='different')))
            with patch.object(bridge, 'ROOT', root), patch.object(bridge.socket, 'socket') as connect:
                with self.assertRaisesRegex(ValueError, 'changed'):
                    bridge.attached(960, assets)
                connect.assert_not_called()

class PublicationCatalogCacheTests(unittest.TestCase):
    def test_warm_catalog_needs_no_subprocess(self):
        from playthrough.automation.lookup import publications
        catalog=dict(items=[dict(id=1,name='Test',baseStats='HP +1')],npcs=[dict(id=1,name='Test NPC')])
        with tempfile.TemporaryDirectory() as root:
            build=unittest.mock.Mock(return_value=catalog)
            self.assertEqual(publications.load_catalog(root,'fixture',build),catalog)
            self.assertEqual(publications.load_catalog(root,'fixture',build),catalog)
            build.assert_called_once()

    def test_different_publications_and_invalid_cache_rebuild(self):
        from playthrough.automation.lookup import publications
        catalog=dict(items=[dict(id=1,name='Test',baseStats='')],npcs=[dict(id=1,name='NPC')])
        with tempfile.TemporaryDirectory() as root:
            build=unittest.mock.Mock(return_value=catalog)
            publications.load_catalog(root,'old',build)
            publications.load_catalog(root,'new',build)
            cached=Path(root)/'.local/item-lookup-catalog/new.json';cached.write_text('{broken')
            self.assertEqual(publications.load_catalog(root,'new',build),catalog)
            self.assertEqual(build.call_count,3)
            data=json.loads(cached.read_text());data['catalog']['items'][0]['id']=7;cached.write_text(json.dumps(data))
            self.assertEqual(publications.load_catalog(root,'new',build),catalog)
            self.assertEqual(build.call_count,4)

    def test_catalog_write_failure_does_not_block_lookup(self):
        from playthrough.automation.lookup import publications
        catalog=dict(items=[dict(id=1,name='Test',baseStats='')],npcs=[dict(id=1,name='NPC')])
        with tempfile.TemporaryDirectory() as root, patch.object(publications,'atomic_json',side_effect=OSError):
            self.assertEqual(publications.load_catalog(root,'fixture',lambda:catalog),catalog)

    def test_publication_change_during_catalog_build_is_not_cached(self):
        with tempfile.TemporaryDirectory() as root, patch.object(bridge, 'ROOT', Path(root)), \
             patch.object(bridge, 'prepare'), patch.object(bridge, 'call', return_value={}), \
             patch.object(bridge, 'catalog_fingerprint', return_value='changed'):
            with self.assertRaisesRegex(ValueError, 'changed while loading'):
                bridge.load_catalog(root, 'original')
            self.assertFalse((Path(root)/'.local/item-lookup-catalog/original.json').exists())

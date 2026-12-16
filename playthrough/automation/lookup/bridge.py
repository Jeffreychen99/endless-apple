"""Bounded subprocess adapter. Authentication remains in the existing .NET login."""
import base64
import json
from pathlib import Path
import subprocess
import socket

from playthrough.automation.lookup.details import add_names, parse_item_details
from playthrough.automation.lookup import publications
from playthrough.automation.lookup.publications import catalog_fingerprint

ROOT = Path(__file__).resolve().parents[3]
PROJECT = ROOT / 'tools/playtest/item-lookup'
WRAPPER = ROOT / 'client/scripts/dotnet-local.sh'
DLL = PROJECT / 'bin/Debug/net8.0/Endless.ItemLookup.dll'


def prepare():
    result = subprocess.run([str(WRAPPER), 'build', str(PROJECT), '--nologo', '-v:q'],
                            cwd=ROOT, capture_output=True, text=True, timeout=120)
    if result.returncode:
        raise ValueError('Item lookup bridge failed to build. Run its build command for details.')


def call(arguments, expected):
    try:
        result = subprocess.run([str(WRAPPER), str(DLL), *arguments], cwd=ROOT,
                                capture_output=True, text=True, timeout=65)
    except subprocess.TimeoutExpired as error:
        raise ValueError('Lookup timed out; no request will be replayed.') from error
    events = []
    for line in result.stdout.splitlines():
        try:
            value = json.loads(line)
        except ValueError:
            continue
        if isinstance(value, dict):
            events.append(value)
    match = next((event for event in events if event.get('status') == expected), None)
    if result.returncode or match is None:
        reason = next((event.get('reason') for event in events if event.get('status') == 'lookup-unavailable'), None)
        messages = {
            'session-busy': 'A playtest, miner, farmer, or another lookup owns the game session. It was left running. Use --offline for cached facts.',
            'io-error': 'A local file or server connection could not be read.',
            'verification-required': 'Game verification requires attention; the lookup disconnected.',
            'timeout-or-cancelled': 'Lookup timed out or was cancelled; no request was replayed.',
        }
        raise ValueError(messages.get(reason, 'Server lookup unavailable; no local facts were substituted for a live reply.'))
    return match


def load_catalog(assets, fingerprint):
    def build():
        prepare()
        catalog = call(['--catalog', str(Path(assets).resolve())], 'catalog')
        if catalog_fingerprint(assets) != fingerprint:
            raise ValueError('Publication files changed while loading; retry with the current catalog.')
        return catalog
    return publications.load_catalog(ROOT, fingerprint, build)


def attached(item_id, assets, *, operation="item", fingerprint=None):
    manifest = ROOT / '.local/item-lookup-session.json'
    if not manifest.exists():
        return None
    try:
        owner = json.loads(manifest.read_text())
        if not isinstance(owner, dict):
            raise ValueError('Invalid session discovery file.')
        if owner.get('version') != 1 or Path(owner['assets']).resolve() != Path(assets).resolve():
            raise ValueError('Active session uses another asset catalog; refusing to mix item IDs.')
        recorded = owner.get('catalogFingerprint')
        if recorded is not None:
            if recorded != (fingerprint or catalog_fingerprint(assets)):
                raise ValueError('The local publication files changed since this session started; refusing to mix item IDs.')
        else:
            # Earlier attachment-capable hosts have no digest. Absence is not a
            # mismatch: accept the same asset root only if its publications have
            # not been modified since that host published its discovery file.
            paths = publications.publication_paths(assets)
            if not paths or any(path.stat().st_mtime_ns > manifest.stat().st_mtime_ns for path in paths):
                raise ValueError('This older host cannot verify publication files changed after startup. Restart it to load the current catalog.')
        if operation == 'range' and 'range' not in owner.get('operations', []):
            raise ValueError('This running host predates coordinate-list attachment; it will become available on its next restart.')
        with socket.socket(socket.AF_UNIX, socket.SOCK_STREAM) as connection:
            connection.settimeout(22)
            connection.connect(owner['socket'])
            request = dict(itemId=item_id, token=owner['token'])
            if operation != 'item':
                request['op'] = operation
            connection.sendall((json.dumps(request) + '\n').encode())
            data = bytearray()
            while not data.endswith(b'\n'):
                chunk = connection.recv(8192)
                if not chunk:
                    raise ValueError('The active session closed the lookup without a reply.')
                data.extend(chunk)
                if len(data) > 100000:
                    raise ValueError('Oversized session lookup reply.')
        event = json.loads(data)
        if not isinstance(event, dict):
            raise ValueError('Invalid session lookup reply.')
        if event.get('status') != ('range' if operation == 'range' else 'item-details'):
            raise ValueError('Active session lookup unavailable: ' + str(event.get('reason', 'unknown')))
        return event
    except (FileNotFoundError, ConnectionRefusedError):
        return None  # Stale discovery; the normal ownership lock still gates login.
    except (OSError, KeyError, TypeError) as error:
        raise ValueError('Could not communicate with the active lookup session; no second login attempted.') from error


def fetch(item, catalog, login_file, assets=None, *, fingerprint=None):
    event = attached(item['id'], assets or ROOT / '.local/official-0459', fingerprint=fingerprint)
    transport = 'attached-playtest' if event is not None else 'standalone'
    if event is None:
        prepare()
        event = call(['--lookup', str(item['id']), '--login-file', str(Path(login_file).resolve())], 'item-details')
    if event.get('itemId') != item['id']:
        raise ValueError('Lookup identity mismatch.')
    try:
        payload = base64.b64decode(event['payload'], validate=True)
    except (KeyError, ValueError) as error:
        raise ValueError('Invalid lookup bridge response.') from error
    return dict(source='official-server', transport=transport, protocol='0.4.58', receivedUtc=event['receivedUtc'],
                item=item, details=add_names(parse_item_details(payload), catalog))

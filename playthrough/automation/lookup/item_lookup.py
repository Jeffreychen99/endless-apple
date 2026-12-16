#!/usr/bin/env python3
"""Look up a current official-server item without changing the iPhone client."""
import argparse
import json
from pathlib import Path
import sys
from subprocess import TimeoutExpired

if __package__ in (None, ''):
    sys.path.insert(0, str(Path(__file__).resolve().parents[3]))

from playthrough.automation.common.paths import login_path
from playthrough.automation.common.persistence import atomic_json
from playthrough.automation.lookup import bridge


def matches(query, items):
    query = query.strip()
    if not query:
        raise ValueError('Enter an item name or ID.')
    if query.isdecimal():
        return [row for row in items if row['id'] == int(query)]
    exact = [row for row in items if row['name'].casefold() == query.casefold()]
    return exact or [row for row in items if query.casefold() in row['name'].casefold()
                     and row['name'] != 'Unknown item']


def render(result):
    item = result['item']
    lines = [f"{item['name']} (#{item['id']})", f"Source: {result['source']}"]
    if result.get('transport') == 'attached-playtest':
        lines.append('Connection: existing playtest session')
    if result.get('receivedUtc'):
        lines.append('Server receipt: ' + result['receivedUtc'])
    lines.append('Local publication base stats: ' + (item.get('baseStats') or 'No base bonuses listed'))
    details = result.get('details')
    if details is None:
        return '\n'.join(lines + ['No server acquisition details available.'])
    for section in ('found', 'drops', 'shared'):
        for row in details[section]:
            lines.append(f"{section.title()}: {row['name']} (NPC #{row['npcId']}), {row['percent']:g}%")
    for recipe in details['recipes']:
        ingredients = ', '.join(f"{row['amount']}× {row['name']} (#{row['itemId']})" for row in recipe['ingredients'])
        lines.append(f"Craft: {recipe['shop']} — {recipe['eons']} Eons, {recipe['gold']} Gold; {ingredients}")
    for row in details['ingredientFor']:
        lines.append(f"Ingredient for: {row['name']} (#{row['itemId']})")
    for label, key in (('Sold by', 'soldBy'), ('Quest reward', 'questRewards')):
        lines.extend(f'{label}: {value}' for value in details[key])
    gathering = details['gathering']
    lines.append(f"Gathering: {gathering['maps']} maps, {gathering['spots']} spots, {gathering['chests']} chests")
    return '\n'.join(lines)


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('query', nargs='?', help='Exact item name, ID, or unambiguous name fragment')
    parser.add_argument('--assets', type=Path, default=bridge.ROOT / '.local/official-0459')
    parser.add_argument('--login-file', type=Path, default=login_path())
    parser.add_argument('--range', action='store_true', help='Read a coordinate list from the active playtest; never log in')
    parser.add_argument('--search', action='store_true', help='Search local names only; never log in')
    parser.add_argument('--offline', action='store_true', help='Read matching cached server details, otherwise local base stats; never log in')
    parser.add_argument('--json', action='store_true', help='Machine-readable output with source and receipt time')
    args = parser.parse_args(argv)
    try:
        if args.range:
            result = bridge.attached(0, args.assets, operation='range')
            if result is None:
                raise ValueError('No attachment-capable playtest is running. Restart the host once to enable session sharing.')
            print(json.dumps(result, ensure_ascii=False) if args.json else result['text'])
            return 0
        if args.query is None:
            raise ValueError('Enter an item name or ID, or use --range.')
        fingerprint = bridge.catalog_fingerprint(args.assets)
        catalog = bridge.load_catalog(args.assets, fingerprint)
        candidates = matches(args.query, catalog['items'])
        if args.search or len(candidates) != 1:
            result = dict(source='local-publication-search', matches=candidates)
            print(json.dumps(result, ensure_ascii=False) if args.json else '\n'.join(
                f"{row['id']}: {row['name']}" for row in candidates) or 'No matching items.')
            return 0 if args.search else 2
        item = candidates[0]
        cache = bridge.ROOT / 'playthrough/state/item-lookups' / fingerprint / f"{item['id']}.json"
        if args.offline:
            if cache.exists():
                result = json.loads(cache.read_text())
                if result.get('catalogFingerprint') != fingerprint or result.get('item') != item:
                    raise ValueError('Cached lookup does not match the current catalog.')
                result = dict(result, source='cached-official-server')
            else:
                result = dict(source='local-publication-only', item=item, catalogFingerprint=fingerprint)
        else:
            if not args.login_file.is_file() and not (bridge.ROOT / '.local/item-lookup-session.json').exists():
                raise ValueError('Private login file missing. Use --login-file PATH, --offline, or --search.')
            result = bridge.fetch(item, catalog, args.login_file, args.assets, fingerprint=fingerprint)
            result['catalogFingerprint'] = fingerprint
            atomic_json(cache, result, indent=2)
        print(json.dumps(result, ensure_ascii=False) if args.json else render(result))
        return 0
    except (OSError, ValueError, TimeoutExpired) as error:
        print('Item lookup: ' + str(error), file=sys.stderr)
        return 1


if __name__ == '__main__':
    raise SystemExit(main())

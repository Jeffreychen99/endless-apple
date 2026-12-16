"""Publication identity and disposable name/base-stat catalog cache."""
import hashlib
import json
from pathlib import Path

from playthrough.automation.common.persistence import atomic_json

# Bump when the catalog projection changes. Server details are cached separately.
CATALOG_SCHEMA = 1


def publication_paths(assets):
    folder = Path(assets) / 'data/pub'
    return sorted(folder.glob('dat_items*.epf')) + sorted(folder.glob('dat_npcs*.epf'))


def catalog_fingerprint(assets):
    paths = publication_paths(assets)
    if not paths:
        raise ValueError('Current item/NPC publication files are missing.')
    digest = hashlib.sha256()
    for path in paths:
        digest.update(path.name.encode())
        digest.update(path.read_bytes())
    return digest.hexdigest()


def valid_catalog(value):
    if not isinstance(value, dict):
        return False
    for section in ('items', 'npcs'):
        rows = value.get(section)
        if not isinstance(rows, list) or not 0 < len(rows) <= 64008:
            return False
        for expected, row in enumerate(rows, 1):
            if (not isinstance(row, dict) or row.get('id') != expected
                    or not isinstance(row.get('name'), str) or len(row['name']) > 512):
                return False
            if section == 'items' and not isinstance(row.get('baseStats'), str):
                return False
    return True


def load_catalog(root, fingerprint, build):
    """Cache public metadata only; corruption regenerates rather than blocking lookup."""
    path = Path(root) / '.local/item-lookup-catalog' / f'{fingerprint}.json'
    try:
        if path.stat().st_size <= 16 * 1024 * 1024:
            cached = json.loads(path.read_text())
            if (isinstance(cached, dict) and cached.get('schema') == CATALOG_SCHEMA
                    and cached.get('fingerprint') == fingerprint and valid_catalog(cached.get('catalog'))):
                return cached['catalog']
    except (OSError, ValueError):
        pass
    catalog = build()
    if not valid_catalog(catalog):
        raise ValueError('Invalid publication catalog returned by the lookup bridge.')
    # Cache persistence is optional; a read-only checkout still supports lookups.
    try:
        atomic_json(path, dict(schema=CATALOG_SCHEMA, fingerprint=fingerprint, catalog=catalog))
    except OSError:
        pass
    return catalog

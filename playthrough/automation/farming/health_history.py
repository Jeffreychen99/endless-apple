"""Read conservative prior damage bounds without importing old run counters."""
import json
from pathlib import Path


def previous_damage(report_path):
    report_path = Path(report_path)
    try:
        report = json.loads(report_path.read_text())
        evidence = Path(report['healthEvidence'])
        if not evidence.is_absolute():
            # Existing receipts use repository-relative paths.
            evidence = report_path.parents[2] / evidence
        evidence = evidence.resolve()
        evidence.relative_to(report_path.parent.resolve())
        rows = json.loads(evidence.read_text())['trials']
        if not isinstance(rows, list):
            return []
        result = []
        for row in rows:
            loss, hit = row.get('liveMaxDamageHp'), row.get('liveLargestHitHp')
            if (type(row.get('mapId')) is int and isinstance(row.get('build'), dict)
                    and type(loss) is int and type(hit) is int and 0 <= hit <= loss):
                result.append(dict(mapId=row['mapId'], build=row['build'],
                                   liveMaxDamageHp=loss, liveLargestHitHp=hit,
                                   damageEvidence=str(evidence)))
        return result
    except (OSError, ValueError, KeyError, TypeError, AttributeError):
        return []


def inherit_damage(trial, history):
    for row in history:
        if row['mapId'] == trial['mapId'] and row['build'] == trial['build']:
            for key in ('liveMaxDamageHp', 'liveLargestHitHp'):
                trial[key] = max(trial.get(key, 0), row[key])
            trial['damageEvidence'] = row['damageEvidence']

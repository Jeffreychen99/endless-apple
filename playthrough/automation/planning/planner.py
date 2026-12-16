#!/usr/bin/env python3
"""Offline comparison of explicitly supplied whole-trip leveling candidates."""
import argparse
import json
import math
from pathlib import Path


def number(value, name, positive=False):
    if type(value) not in (int, float) or not math.isfinite(value) or value < 0 or (positive and value == 0):
        raise ValueError(f'{name} must be a finite {"positive" if positive else "nonnegative"} number')
    return value


def rank(data):
    remaining = number(data['remaining_xp'], 'remaining_xp')
    baseline = number(data['baseline_xp_per_min'], 'baseline_xp_per_min', True)
    endpoint = data['endpoint']
    if not isinstance(endpoint, str) or not endpoint:
        raise ValueError('endpoint must identify a common useful destination')
    rows = []
    seen = set()
    for c in data['candidates']:
        ident = c['id']
        if not isinstance(ident, str) or not ident or ident in seen:
            raise ValueError('candidate IDs must be nonempty and unique')
        seen.add(ident)
        if c.get('eligible') is not True or c.get('runner_validated') is not True:
            continue
        if c.get('endpoint') != endpoint:
            raise ValueError(f'{ident}: include onward travel to the common endpoint')
        # Components are additive and must not overlap; shared travel appears once.
        times = c['minutes']
        if not isinstance(times, dict) or not times:
            raise ValueError('minutes must contain named non-overlapping time components')
        cost = sum(number(v, k) for k, v in times.items())
        xp = number(c['xp'], 'xp')
        rate = number(c.get('subsequent_xp_per_min', baseline), 'subsequent_xp_per_min', True)
        extra_cash_time = number(c['funding_minutes'], 'funding_minutes')
        total = cost + extra_cash_time + max(0, remaining-xp)/rate
        rows.append({'id': ident, 'estimated_minutes': round(total, 3),
                     'bundle_minutes': round(cost+extra_cash_time, 3),
                     'remaining_xp_after_bundle': max(0, remaining-xp)})
    rows.sort(key=lambda r: (r['estimated_minutes'], r['id']))
    return {'status': 'ranked' if rows else 'no-feasible-plan',
            'selected': rows[0]['id'] if rows else None, 'candidates': rows,
            'basis': 'supplied estimates, not measured or independently verified'}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('input', type=Path)
    args = parser.parse_args()
    try:
        result = rank(json.loads(args.input.read_text()))
    except (ValueError, KeyError, TypeError, OSError) as error:
        parser.exit(2, f'Invalid plan input: {error}\n')
    print(json.dumps(result, separators=(',', ':'), allow_nan=False))


if __name__ == '__main__':
    main()

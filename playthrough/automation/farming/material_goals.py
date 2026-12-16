"""Inventory goals for bounded material runs; no pickup or combat decisions."""

from playthrough.automation.common.inventory import inventory_counts

def parse_goal(value):
    try:
        item, amount = map(int, value.split(':'))
        if item <= 0 or amount <= 0:
            raise ValueError()
        return item, amount
    except (ValueError, TypeError):
        raise ValueError('Use a positive ITEM_ID:TOTAL_IN_BAG.') from None


def goal_progress(snapshot, goals):
    if not goals:
        return []
    totals=inventory_counts(snapshot)
    if totals is None:return None
    return [{'itemId':item,'have':totals.get(item,0),'goal':amount} for item,amount in goals]


def goals_reached(snapshot, goals):
    progress=goal_progress(snapshot,goals)
    return None if progress is None else bool(progress) and all(p['have']>=p['goal'] for p in progress)

"""Task handlers delegate transactions and combat to their existing owners."""
from playthrough.automation.common.inventory import inventory_counts
from playthrough.automation.gathering.pearl_redemption import PearlRedemption
from playthrough.automation.routing import router


def pearls(context,task,inspect=False):
    if inspect:
        return dict(status='inspected',supplies=(inventory_counts(context.scene()) or {}).get(676),dailyLimit=task['dailyLimit'])
    exchange=PearlRedemption(context)
    before={e['transaction'] for e in context.exchange.usage.events}
    result=exchange.run()
    uses=sum(e['quest']==task['questId'] and e['transaction'] not in before for e in context.exchange.usage.events)
    if result=='daily-limit':return dict(status='server-limited',confirmedUses=uses,note='Server refused another exchange; reset time unknown.')
    if result in ('pending','waiting'):return dict(status='pending' if exchange.record else 'waiting',confirmedUses=uses,note=exchange.last_error or 'Saved exchange needs reconciliation.')
    if uses>=task['dailyLimit']:return dict(status='complete',confirmedUses=uses)
    stock=inventory_counts(context.scene())
    if stock is None:raise router.RouteError('Daily pearl inventory unavailable.')
    return dict(status='needs-supplies',confirmedUses=uses,have=stock.get(676,0),needed=10,note='No automatic gathering; run automine for the shortfall.')


def quest_route(context,task,inspect=False):
    from playthrough.automation.dailies.quest_route import run
    return run(context,task,inspect)


HANDLERS={'pearl-exchange':pearls,'quest-route':quest_route}

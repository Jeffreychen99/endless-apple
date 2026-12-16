"""Accept/resume a daily quest and route the player to its manual objective."""
from playthrough.automation.common.inventory import inventory_counts
from playthrough.automation.quests.conversation import Conversation, matches_quest
from playthrough.automation.routing import router



def confirm_reward(context,task,attempt):
    state=context.scene();stock=inventory_counts(state)
    if stock is None:raise router.RouteError('Daily reward inventory unconfirmed.')
    xp=(state.get('experience') or {}).get('Total')
    if stock.get(task['rewardItem'],0)<attempt['rewardBefore']+task['rewardAmount'] or type(xp)is not int or xp<attempt['xpBefore']+task['rewardExperience']:
        return False
    context.exchange.usage.confirmed(attempt['id'],task['questId'],daily=True)
    context.ledger.resolve(task['id'])
    context.ledger.row(task['id']).pop('attempt',None);context.ledger.save()
    return True


def run(context,task,inspect=False):
    q=task['questId'];key=task['id'];conversation=Conversation(context,task)
    if task['prerequisite'] not in context.history():return dict(status='prerequisite',note='Complete the prerequisite quest first; no unrelated quest accepted.')
    row=context.ledger.row(key)
    if not inspect and row.get('attempt') and confirm_reward(context,task,row['attempt']):
        return dict(status='complete',confirmedUses=1,reconciled=True)
    d=conversation.open()
    if inspect:return dict(status='inspected',dialogue={k:v for k,v in (d or {}).items() if k!='key'},journal=context.journal(q))
    if d is None:return dict(status='server-limited',note='Server daily refusal; next eligibility unknown.')
    baseline=inventory_counts(context.scene());xp=(context.scene().get('experience') or {}).get('Total')
    if baseline is None or type(xp)is not int:raise router.RouteError('Daily reward balances unconfirmed.')
    if not row.get('attempt'):
        row['attempt']=dict(id=uuid.uuid4().hex,rewardBefore=baseline.get(task['rewardItem'],0),xpBefore=xp)
        context.ledger.save()
    attempt=row['attempt']
    pending=row.get('pending')
    if pending:
        if context.journal(q)!=pending.get('state'):
            context.ledger.resolve(key)
        else:return dict(status='pending',note='Previous reply outcome unconfirmed; no replay.')
    seen=set()
    while True:
        context.check()
        if confirm_reward(context,task,attempt):
            return dict(status='complete',confirmedUses=1,rewardItem=task['rewardItem'])
        entry=context.journal(q)
        if entry and entry.get('Target')==task['quota'] and entry.get('Current',0)<entry['Target']:
            context.command('close',mapId=task['npcMap'])
            context.travel(task['huntMap'])
            return dict(status='ready-for-player',current=entry['Current'],target=entry['Target'],
                        note='Quest accepted. Routed to '+task['huntName']+'; complete the kills manually, then run dailies again for the turn-in.')
        if not d:
            d=conversation.open()
            if d is None:return dict(status='server-limited')
        if not matches_quest(d,task):raise router.RouteError('Daily dialogue identity changed.')
        if d['key'] in seen:raise router.RouteError('Daily dialogue did not progress; no repeated reply.')
        seen.add(d['key'])
        choices=d.get('Choices') or []
        if choices:
            matches=[v for v in choices if v['Text'].strip() in task['acceptChoices']]
            if len(matches)!=1:raise router.RouteError('Unconfigured daily choice: '+repr([v['Text'] for v in choices]))
            target=matches[0]['Id']
        else:target=None
        d=conversation.reply(d,target)

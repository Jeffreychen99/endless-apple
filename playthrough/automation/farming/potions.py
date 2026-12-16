"""Opt-in safe recovery consumables, with durable no-replay reconciliation."""
import json
import time
from pathlib import Path
from playthrough.automation.common.paths import ROOT
from playthrough.automation.common.persistence import atomic_json
from playthrough.automation.common.inventory import inventory_counts
from playthrough.automation.farming.outcomes import SessionRefreshNeeded
from playthrough.automation.routing.errors import ResponseTimeout


def has_pending(policy, file=None):
    file=Path(file or ROOT/'playthrough/state/automation/farming-potion.json')
    try:receipt=json.loads(file.read_text())
    except FileNotFoundError:return False
    return bool(policy and receipt.get('status')=='pending'
                and receipt.get('itemId')==policy['itemId']
                and type(receipt.get('before')) is int and receipt['before']>0)


def observe_recovery_stock(farmer, state):
    """Report changes in available doses without logging inventory keys."""
    policy = farmer.profile.get('healingPotion')
    if not policy or not farmer.profile.get('restPotionCooldownSeconds'):
        return
    stock = inventory_counts(state)
    count = None if stock is None else stock.get(policy['itemId'], 0)
    evidence = (policy['itemId'], count)
    if getattr(farmer, '_rest_stock', None) != evidence:
        farmer._rest_stock = evidence
        farmer.host.diagnostic('rest-potion-stock', dict(itemId=policy['itemId'], count=count,
            status='unknown' if count is None else 'empty' if count == 0 else 'available'))


def restore(farmer, state, target_health, *, transit_seat=None):
    cooldown = farmer.profile.get('restPotionCooldownSeconds', 0)
    if cooldown and (transit_seat is not None or state.get('map') != farmer.profile['mapId']):
        return None
    if farmer.profile.get('combatPotionStock'):
        return None
    return restore_owned(farmer.host, farmer.profile.get('healingPotion'), state, target_health,
                         lambda: farmer.state(at_hunt=False, allow_low_health=True),
                         cooldown=cooldown, max_health_percent=farmer.profile.get('restPotionMaxHealthPercent'),
                         transit_seat=transit_seat, receipt_file=getattr(farmer,'potion_intent_path',None),
                         minimum_restore=farmer.profile.get('restPotionMinHpGain') if target_health == state.get('player',{}).get('MaxHp') and transit_seat is None else None)


def restore_owned(host, policy, state, target_health, observe, *, transit_seat=None, receipt_file=None, combat_target=None, minimum_restore=None, cooldown=0, max_health_percent=None):
    """Confirm the consumed inventory unit before considering any further potion."""

    if not policy:return None
    player=state.get('player') or {}
    on_seat = (transit_seat is not None and player.get('Sitting') is True
               and (state.get('map'),player.get('X'),player.get('Y')) == transit_seat)
    if (not state.get('ready') or player.get('Hp',0)<=0
            or player['Hp']>=target_health
            or player.get('MaxHp',0)-player['Hp']<(minimum_restore or policy['restoreHp'])
            or combat_target is None and not on_seat and (state.get('safety') or {}).get('immediateDanger') is not False):
        return None
    pending=state.get('pending') or {}
    if (pending.get('controllerActivity')!='Idle' or pending.get('controllerAction') is not None
            or any(pending.get(k) is not False for k in ('MovePending','TransitionPending','PosturePending','EquipmentPending'))):
        return None
    stock=inventory_counts(state)
    if stock is None:return None
    file=Path(receipt_file or ROOT/'playthrough/state/automation/farming-potion.json')
    try:receipt=json.loads(file.read_text())
    except FileNotFoundError:receipt={}
    if receipt.get('status')=='pending':
        # An unchanged count is not proof that a timed-out use was never sent.
        if stock.get(receipt['itemId'],0)!=receipt['before']-1:return None
        receipt = dict(receipt, status='confirmed', confirmedAt=time.time())
        atomic_json(file, receipt, durable=True)
    # Reconcile an earlier use even if its healing put us over the ceiling.
    if max_health_percent is not None and player['Hp'] * 100 > player['MaxHp'] * max_health_percent:
        return None
    item_id=policy['itemId']
    # Persist the time of confirmation, including delayed reconciliation.
    # A relaunch cannot reset the interval. Never block the recovery loop.
    if (cooldown and receipt.get('itemId') == item_id and receipt.get('status') == 'confirmed'
            and time.time() - (receipt.get('confirmedAt') or file.stat().st_mtime) < cooldown):
        return None
    items=[i for i in state['inventory']['items'] if i.get('id')==item_id and i.get('Amount',0)>0 and i.get('key')]
    if len(items)!=1:return None
    receipt=dict(status='pending',itemId=item_id,before=stock[item_id],mapId=state['map'])
    atomic_json(file,receipt,durable=True)
    try:
        command = dict(op='use-heal',mapId=state['map'],key=items[0]['key'])
        if combat_target:
            command.update(target=combat_target['Id'],primaryDefinitions=[combat_target['DefinitionId']])
        result=host.request(command)
        if result.get('status')=='skipped' and result.get('reasonCode')=='combat-heal-unavailable':
            atomic_json(file,dict(receipt,status='unsent'),durable=True)
            return None
    except ResponseTimeout as error:
        raise SessionRefreshNeeded('Potion response timed out; retain its intent and reconcile after reconnect.') from error
    fresh=observe()
    after=inventory_counts(fresh)
    if result.get('status')!='confirmed' or after is None or after.get(item_id,0)!=stock[item_id]-1:
        raise SessionRefreshNeeded('Potion use is unconfirmed; reconcile inventory after reconnect without replaying it.')
    atomic_json(file,dict(receipt,status='confirmed',confirmedAt=time.time()),durable=True)
    host.diagnostic('potion-confirmed',dict(itemId=item_id,count=1,
        hp=fresh['player']['Hp'],mapId=fresh['map']))
    return fresh

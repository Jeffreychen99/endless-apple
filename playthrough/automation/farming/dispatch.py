"""Command execution and confirmation; never select the next farming task."""

from playthrough.automation.farming.loadout import equipped_bow_range
from playthrough.automation.farming.runtime_support import Error, route
from playthrough.automation.farming.health import uses_health_limits
from playthrough.automation.farming.outcomes import ActionError, SessionRefreshNeeded, engine_busy
from playthrough.automation.farming.recovery import has_pending
from playthrough.automation.farming.combat import record_result


ACTION_ACTIVITIES = {"walk": "moving", "pickup": "looting", "fight": "fighting"}


def apply_action_health(farmer, command):
    """Use fresh limits for each permitted dispatch, including busy retries."""
    if uses_health_limits(farmer.profile) and command["op"] in ("walk", "fight"):
        limits = farmer.health_limits()
        command.update(minFightHp=limits["start"], combatReserveHp=limits["reserve"])
    if command['op'] in ('walk','fight') and farmer.profile.get('emergencyMelee'):
        loadout=farmer.profile['meleeLoadout']
        command.update(emergencyMeleeDefinitions=[*farmer.primary_monsters, *(m["id"] for m in farmer.profile.get("secondaryMonsters", []))],
                       recoveryMeleeLoadout=[loadout['Weapon'],loadout['Shield']])
    if command["op"] == "fight" and (farmer.kite or farmer.profile.get("combatMode") == "ranged"):
        attack_range = equipped_bow_range(farmer.last_snapshot or {})
        if attack_range is None:
            raise Error("Ranged combat requires a confirmed supported bow.")
        command.update(attackRange=attack_range, kite=farmer.kite)


def action(farmer, operation, accepted=("confirmed",), **fields):
    farmer.ensure_running()
    farmer.host.diagnostic_phase = farmer.phase
    farmer.last_action = {"phase": farmer.phase, "op": operation, **fields}
    command = {"op": operation, "mapId": farmer.profile["mapId"], **fields}
    busy_since = farmer.clock()
    while True:
        farmer.ensure_running()
        farmer.apply_action_health(command)
        category = ACTION_ACTIVITIES.get(operation, farmer.activity.current)
        if operation == "fight" and fields.get("approachOnly"):
            category = "moving"
        with farmer.activity.measure(category):
            farmer.publish()
            try:
                result = farmer.host.request(command)
            except route.PlayerDied as error:
                event = error.event or {}
                before = farmer.last_snapshot or {}
                player = before.get('player') or {}
                # Death can precede the command's final combat reply. Preserve
                # the observed life loss before that reply is drained as stale.
                if (operation == 'fight' and not fields.get('approachOnly')
                        and event.get('cause') == 'fight' and event.get('hp') == 0
                        and event.get('mapId') == before.get('map')
                        and event.get('maxHp') == player.get('MaxHp')
                        and type(player.get('Hp')) is int and player['Hp'] > 0):
                    target = next((npc for npc in before.get('nearby', {}).get('npcs', [])
                                   if npc.get('Id') == fields.get('target')), {})
                    record_result(farmer, operation, fields, dict(status='stopped', changes=dict(combat=dict(
                        definitionId=target.get('DefinitionId'), fightDamage=player['Hp'],
                        fightLargestHit=event.get('largestHit'), maxHp=event['maxHp'],
                        elapsedMs=max(0, round((farmer.clock()-busy_since)*1000))))))
                raise
        if not engine_busy(result):
            break
        # Busy means no dispatch occurred; settle ownership before a fresh request.
        while True:
            farmer.host.cancelled.wait(0.2)
            snapshot = farmer.state()
            if farmer.clock() - busy_since >= 150:
                raise SessionRefreshNeeded(
                    "Controller remained busy for 150 seconds; safely refresh without replaying the action."
                )
            pending = farmer.pending_state(snapshot)
            if not has_pending(pending):
                break

    record_result(farmer, operation, fields, result)
    if result.get("status") not in accepted:
        raise ActionError(operation, result)
    return result

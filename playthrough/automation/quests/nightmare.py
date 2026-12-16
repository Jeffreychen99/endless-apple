"""Navigate the sealed rooms between the Escaped Twinkle and the generators."""
from playthrough.automation.farming import potions
from playthrough.automation.farming.loadout import prepare_melee_loadout
from playthrough.automation.routing import local_travel
from playthrough.automation.routing.costs import CostModel
from playthrough.automation.routing.errors import RouteError
from playthrough.automation.routing.transition_intent import reconcile

HUB, PRISON, KEEP, GENERATOR = 1178, 1179, 1180, 1182
TWINKLE_APPROACH = (45, 5)
GENERATOR_EXITS = {1181: ((29,15),(29,14)), 1182: ((14,14),(14,13)), 1183: ((14,36),(14,35))}
TRAVEL_GEAR = dict(Weapon=1004, Shield=1158)


def travel(context, destination):
    if destination not in (PRISON, GENERATOR):
        raise RouteError("Unknown Bogo Nightmare destination.")
    host = context.host
    host.disable_dash = True
    host.local_emergency_policy = dict(emergencyMeleeDefinitions=[838, 839],
                                       recoveryMeleeLoadout=[TRAVEL_GEAR["Weapon"], TRAVEL_GEAR["Shield"]])
    model = CostModel()
    potion_policy = context.job.runner.task['huntProfile'].get('healingPotion')

    def heal(state, seat=None):
        return potions.restore_owned(host, potion_policy, state, state['player']['MaxHp'],
                                     host.farm_state, transit_seat=seat)

    while True:
        context.check()
        state = context.scene()
        mid, p = state['map'], state['player']
        origin = p['X'], p['Y']
        needs_safe_equip = (mid == GENERATOR and destination == GENERATOR
                            and context.job.runner.task['huntProfile'].get('meleeLoadout') == TRAVEL_GEAR
                            and not all(any(i.get('slot') == slot and i.get('id') == item
                                            for i in state.get('equipment', []))
                                        for slot,item in TRAVEL_GEAR.items())
                            and ((state.get('safety') or {}).get('immediateDanger') or p['Hp'] < .8*p['MaxHp']))
        if mid == GENERATOR and destination == GENERATOR and not needs_safe_equip:
            return
        if needs_safe_equip or (mid in GENERATOR_EXITS and mid != destination and p['Hp'] < p['MaxHp'] * .95):
            result = host.request(dict(op='recover', mapId=mid, recoveryIntent='exit', target=KEEP))
            if result.get('status') != 'recovering':
                raise RouteError('Generator exit was not confirmed; recheck current room.')
            while True:
                fresh = context.scene()
                if fresh['map'] != mid:
                    break
                if (fresh.get('pending') or {}).get('controllerActivity') != 'Recovery':
                    raise RouteError('Generator escape ended before the doorway; recheck position.')
                context.sleep(.3)
            continue
        # After a confirmed bed crossing the next doorway can be closer and
        # safer than searching an occupied room for somewhere to sit.
        exiting_hub = (mid == HUB and destination == PRISON and p['Hp'] >= .70*p['MaxHp']
                       and (56,10) in local_travel.reachable(model.metadata(HUB)[2], origin))
        entering_generator = mid == KEEP and destination == GENERATOR
        departure_hp = p['MaxHp'] if entering_generator else p['MaxHp'] * .95
        if p['Hp'] < departure_hp and not exiting_hub:
            # Recover on the respawn map as well as inside the nightmare.
            # A defeated character cannot even plan its inbound route at 50 HP.
            if mid == HUB:
                reconcile(host, state)
            if mid in (HUB, KEEP, GENERATOR) and p['MaxHp'] - p['Hp'] >= 200 and (state.get('safety') or {}).get('immediateDanger') is False:
                if heal(state) is not None:
                    context.sleep(3)
                    continue
            host.recover_travel_health(mid, full=entering_generator)
            continue
        if mid not in (HUB, PRISON, KEEP) and mid not in GENERATOR_EXITS:
            if (state.get('safety') or {}).get('immediateDanger') is False:
                prepare_melee_loadout(host, state, TRAVEL_GEAR)
            host.travel_to(mid, HUB)
            continue
        terrain = model.metadata(mid)[2]
        area = local_travel.reachable(terrain, origin)
        if mid == PRISON and destination == PRISON and TWINKLE_APPROACH in area:
            return
        reconcile(host, state)
        if mid == HUB:
            landing, portal, next_map = (((56,10),(56,9),PRISON) if destination == PRISON
                                         else ((4,19),(5,19),KEEP))
        elif mid == PRISON:
            landing, portal, next_map = (((41,36),(41,37),HUB) if TWINKLE_APPROACH in area
                                         else ((17,18),(18,18),KEEP))
        elif mid == KEEP:
            if destination == GENERATOR and context.job.runner.task['huntProfile'].get('meleeLoadout'):
                prepare_melee_loadout(host, state, TRAVEL_GEAR)
            landing, portal, next_map = (((13,38),(12,38),HUB) if destination == PRISON
                                         else ((56,53),(57,53),GENERATOR))
        else:
            landing, portal = GENERATOR_EXITS[mid]
            next_map = KEEP
        local_travel.travel(host, mid, landing, heal_on_seat=heal)
        host.route([dict(op='walk', mapId=mid, x=portal[0], y=portal[1],
                         arrivalMap=next_map, expectTransition=True)])
        if context.scene()['map'] != next_map:
            raise RouteError('Nightmare doorway arrival unconfirmed.')


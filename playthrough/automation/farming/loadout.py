"""Prepare the owned bow and arrows required by the ranged farming strategies."""

from playthrough.automation.farming.runtime_support import Error
from playthrough.automation.farming.outcomes import SessionRefreshNeeded


BOW_RANGES = {1117: 2, 1123: 3, 1124: 2}
PREFERRED_BOW = 1124
PREFERRED_QUIVER = 1191  # Ice Quiver
EQUIPMENT_SLOTS = {name: index for index, name in enumerate((
    "Weapon", "Shield", "Armor", "Hat", "Boots", "Gloves", "Accessory", "Belt",
    "Necklace", "Ring1", "Ring2", "Armlet1", "Armlet2", "Bracer1", "Bracer2"))}


def equipped_bow_range(state):
    weapon = next((item.get("id") for item in state.get("equipment", [])
                   if item.get("slot") == "Weapon"), None)
    return BOW_RANGES.get(weapon)


def owned_kite_weapon(state, preferred=PREFERRED_BOW):
    items = (state.get("inventory") or {}).get("items", [])
    return max((item for item in items if item.get("id") in BOW_RANGES
                and item.get("Amount", 0) > 0 and item.get("key")),
               key=lambda item: (item["id"] == preferred, BOW_RANGES[item["id"]]), default=None)


def require_attack_ready(state):
    restriction = state.get("attackRestriction")
    if restriction:
        raise Error("Kiting equipment cannot attack: " + str(restriction) + " No farming action was sent.")
    return state


def equip_owned(host, state, item, slot):
    if slot not in EQUIPMENT_SLOTS:
        raise Error(f"Unsupported hunting equipment slot: {slot}")
    result = host.request(dict(op="equip", mapId=state["map"], key=item["key"], index=EQUIPMENT_SLOTS[slot]))
    if result.get("status") == "unconfirmed":
        raise SessionRefreshNeeded(f"{slot} change needs fresh inventory and equipment after reconnect.")
    if result.get("status") != "confirmed":
        raise Error(f"{slot} equip was not confirmed: " + str(result.get("detail") or result.get("status")))
    refreshed = host.state(state["map"], allow_low_health=True)
    if not any(entry.get("slot") == slot and entry.get("id") == item["id"]
               for entry in refreshed.get("equipment", [])):
        raise SessionRefreshNeeded(f"Equipped item is absent from the refreshed {slot} slot; reconnect to reconcile.")
    return refreshed


def prepare_kite_weapon(host, state, preferred=PREFERRED_BOW):
    bow = owned_kite_weapon(state, preferred)
    preferred_equipped = any(item.get('slot') == 'Weapon' and item.get('id') == preferred
                             for item in state.get('equipment', []))
    preferred_owned = bow is not None and bow['id'] == preferred
    if equipped_bow_range(state) is None or preferred_owned and not preferred_equipped:
        if (state.get("inventory") or {}).get("unsupported"):
            raise Error("Kiting equipment cannot be changed while inventory is unverified.")
        if bow is None or not bow.get("key"):
            raise Error("Kiting requires an owned Frost Bow, Lotus Longbow or Broken Bow in the bag or weapon slot; no equipment was changed.")
        state = equip_owned(host, state, bow, "Weapon")

    inventory = state.get("inventory") or {}
    ammo = max((item for item in inventory.get("items", [])
                if item.get("bowAmmo") and item.get("Amount", 0) > 0 and item.get("key")),
               key=lambda item: (item.get("id") == PREFERRED_QUIVER, item.get("id") == 1192),
               default=None)
    preferred_equipped = any(item.get("slot") == "Shield" and item.get("id") == PREFERRED_QUIVER
                             for item in state.get("equipment", []))
    needs_arrows = state.get("attackRestriction") == "Equip arrows to use this bow."
    prefer_owned_ice = ammo is not None and ammo["id"] == PREFERRED_QUIVER and not preferred_equipped
    if needs_arrows or prefer_owned_ice:
        if inventory.get("unsupported"):
            raise Error("Kiting equipment cannot be changed while inventory is unverified.")
        if ammo is not None:
            state = equip_owned(host, state, ammo, "Shield")
    return require_attack_ready(state)


def prepare_melee_loadout(host, state, loadout):
    """Equip explicitly configured owned slots, reconciling each swap separately."""
    for slot, item_id in loadout.items():
        if any(e.get('slot')==slot and e.get('id')==item_id for e in state.get('equipment',[])):
            continue
        bag=state.get('inventory') or {}
        if bag.get('unsupported'):
            raise SessionRefreshNeeded('Melee equipment requires a verified inventory.')
        matches=[i for i in bag.get('items',[]) if i.get('id')==item_id and i.get('Amount',0)>0 and i.get('key')]
        if len(matches)!=1:
            raise Error(f'Melee setup requires owned item {item_id} for {slot}; no substitute equipped.')
        state=equip_owned(host,state,matches[0],slot)
    return require_attack_ready(state)

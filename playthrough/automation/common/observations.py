"""Shared interpretation of native action ownership, separate from status labels."""
PENDING_ACTIONS=(
    'MovePending','TransitionPending','PosturePending','EquipmentPending',
    'controllerAction','harvestPending','PendingPickup','ItemUsePending','StatSpendPending',
)


def has_pending(pending):
    return (pending.get('PendingPickup') is not None
            or any(pending.get(key) for key in PENDING_ACTIONS)
            or pending.get('controllerActivity') not in (None,'Idle'))

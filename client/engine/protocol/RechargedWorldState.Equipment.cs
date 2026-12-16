namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    private const int EquipmentWriteIntervalMilliseconds=500;
    private const int EquipmentReceiptHistoryLimit=8;
    private ItemDescriptor? pendingEquipmentItem, previousEquipmentItem;
    private int equipmentAmount, equipmentScene, equipmentMode,equipmentSnapshotMode;
    private long equipmentDeadline,nextEquipmentWrite;
    private bool equipmentSent, equipmentAcknowledged, equipmentRefresh, equipmentAppearance, equipmentProfile;
    private bool confirmedEquipmentProfileRefresh;
    private readonly Queue<byte[]> confirmedEquipmentReceipts=new();
    public bool EquipmentPending => pendingEquipmentItem is not null;
    public string? EquipmentStatus {get;private set;}

    private EquipmentSlot equipmentSlot;
    private bool removingEquipment;
    private int? ItemType(int id) => equipmentType?.Invoke(id) ?? (canEquipWeapon?.Invoke(id)==true?10:null);
    private bool EquipmentReady => !InventoryTransferBusy && Entered && !StatSpendPending && !CutsceneInputLocked && !ItemUsePending && !TransitionPending && !HumanVerificationRequired && !MovePending && !PosturePending
        && !Harvest.Pending && PendingPickup is null && !shopTradeInFlight && !ShopPending && shopNpc is null
        && dialogueNpc is null && Player is {Hp:>0,Downed:false} && !InventoryUnsupported && Inventory is not null
        && Equipment is {Mode:>=0 and <5,SlotDescriptors.Count:15};
    public EquipmentSlot? AvailableEquipmentSlot(ItemDescriptor item) => EquipmentReady && !EquipmentPending
        && Inventory!.Entries.Any(e=>e.Descriptor==item && e.Amount>0)
        ? EquipmentRules.EmptySlot(ItemType(item.ItemId)??0,Equipment) : null;
    public bool CanRequestUnequip(EquipmentSlot slot,ItemDescriptor item) => !EquipmentPending && CanChangeEquipment(item,slot,true);
    public bool CanRequestEquip(ItemDescriptor item) => EquipmentReady && !EquipmentPending
        && Inventory!.Entries.Any(e=>e.Descriptor==item && e.Amount>0)
        && EquipmentRules.Slots(ItemType(item.ItemId)??0).Any(slot=>Equipment!.Descriptor(slot) is {} current && current!=item);
    public bool CanRequestStyleEquip(ItemDescriptor item)=>EquipmentReady && !EquipmentPending && EquipmentRules.StyleSlot(ItemType(item.ItemId)??0) is {} slot && CanChangeEquipment(item,slot,false);
    public bool RequestStyleEquip(ItemDescriptor item)=>CanRequestStyleEquip(item) && BeginSlotEquip(item,EquipmentRules.StyleSlot(ItemType(item.ItemId)??0)!.Value);
    public bool RequestEquip(ItemDescriptor item) => RequestEquipOrdinary(item);
    public bool RequestEquipOrdinary(ItemDescriptor item, EquipmentSlot? selectedSlot=null)
    {
        if(!CanRequestEquip(item))return false;
        var slots=EquipmentRules.Slots(ItemType(item.ItemId)??0);
        if(selectedSlot is {} choice)
            return slots.Contains(choice) && BeginSlotEquip(item,choice);
        foreach(var slot in slots.Where(s=>Equipment!.Descriptor(s)?.ItemId==0))
            if(BeginSlotEquip(item,slot))return true;
        foreach(var slot in slots)
            if(BeginSlotEquip(item,slot))return true;
        return false;
    }
    private bool BeginSlotEquip(ItemDescriptor item,EquipmentSlot slot)
    {
        if(!CanChangeEquipment(item,slot,false))return false;
        var old=Equipment!.Descriptor(slot)!;
        if(old.ItemId==0)return BeginEquipment(item,slot,false);
        if(cursedEquipment?.Invoke(old.ItemId)==true){EquipmentStatus="Cursed equipment cannot be replaced normally.";return false;}
        // Equip receipts include the displaced descriptor. Keep replacement
        // atomic instead of removing usable gear in a separate transaction.
        return BeginEquipment(item,slot,false);
    }
    public bool RequestUnequip(EquipmentSlot slot,ItemDescriptor item)
    {
        if(Equipment?.Descriptor(slot)==item && cursedEquipment?.Invoke(item.ItemId)==true)
        {EquipmentStatus="Cursed equipment cannot be removed normally.";return false;}
        return CanRequestUnequip(slot,item) && BeginEquipment(item,slot,true);
    }
    // Preserve the explicit weapon-swap API used by the live playtest host.
    public bool CanRequestEquipWeapon(ItemDescriptor item) => !EquipmentPending && CanEquipWeapon(item);
    public bool RequestEquipWeapon(ItemDescriptor item) => CanRequestEquipWeapon(item) && BeginEquipment(item,EquipmentSlot.Weapon,false);
    private bool CanEquipWeapon(ItemDescriptor item) => CanChangeEquipment(item,EquipmentSlot.Weapon,false)
        && (Equipment!.SlotDescriptors![(int)EquipmentSlot.Weapon].ItemId==0 || cursedEquipment?.Invoke(Equipment.SlotDescriptors[(int)EquipmentSlot.Weapon].ItemId)!=true);
    private bool CanChangeEquipment(ItemDescriptor item,EquipmentSlot slot,bool remove) => EquipmentReady
        && Equipment!.Descriptor(slot) is not null && EquipmentRules.CanFit(ItemType(item.ItemId)??0,slot)
        && (remove ? cursedEquipment?.Invoke(item.ItemId)!=true && Equipment!.Descriptor(slot)==item
            : Equipment!.Descriptor(slot)!=item && Inventory!.Entries.Any(e=>e.Descriptor==item && e.Amount>0));
    private bool BeginEquipment(ItemDescriptor item,EquipmentSlot slot,bool remove)
    {
        CancelMovementIntent();
        previousEquipmentItem=Equipment!.Descriptor(slot);
        equipmentSlot=slot;removingEquipment=remove;
        equipmentAmount=Inventory!.Entries.FirstOrDefault(e=>e.Descriptor==item)?.Amount??0;
        equipmentScene=SceneRevision;equipmentSnapshotMode=Equipment.Mode;equipmentMode=(int)slot>=15 && ItemType(item.ItemId) is 12 or 13 or 14?5:Equipment.Mode;
        equipmentSent=equipmentAcknowledged=equipmentAppearance=equipmentProfile=false;
        equipmentDeadline=0;EquipmentStatus=remove?"Unequipping…":"Equipping…";
        pendingEquipmentItem=item;
        return true;
    }
    private async ValueTask<bool> AdvanceEquipmentAsync(Stream stream,RechargedSession session,CancellationToken token)
    {
        if(pendingEquipmentItem is not {} item)return false;
        var now=NowMilliseconds;
        if(equipmentScene!=SceneRevision || equipmentDeadline>0 && now>=equipmentDeadline)
        {
            FailEquipment();
            return true;
        }
        if(equipmentSent || now<nextEquipmentWrite)return false;
        if(!CanChangeEquipment(item,equipmentSlot,removingEquipment)
            || Equipment?.Mode!=equipmentSnapshotMode || Equipment.Descriptor(equipmentSlot)!=previousEquipmentItem
            || (Inventory?.Entries.FirstOrDefault(e=>e.Descriptor==item)?.Amount??0)!=equipmentAmount)
        {
            FailEquipment();
            return true;
        }

        CancelUnsentSkillUse();
        equipmentSent=true;
        equipmentDeadline=now+14000;
        // A short client-side interval keeps back-to-back taps and replacement writes
        // from reaching the server as a burst, even when the first reply is immediate.
        await stream.WriteAsync(session.ChangeEquipment(item,equipmentMode,EquipmentRules.SubLocation(equipmentSlot),removingEquipment),token);
        nextEquipmentWrite=NowMilliseconds+EquipmentWriteIntervalMilliseconds;
        return true;
    }

    private bool EquipmentMatches(WorldEquipment? equipment) => removingEquipment
        ? equipment?.Descriptor(equipmentSlot)?.ItemId==0
        : equipment?.Descriptor(equipmentSlot)==pendingEquipmentItem;

    private bool EquipmentAppearanceMatches(WorldActor actor)
    {
        var index=equipmentSlot switch {EquipmentSlot.Boots=>0,EquipmentSlot.Armor=>1,EquipmentSlot.Hat=>2,EquipmentSlot.Weapon=>3,EquipmentSlot.Shield=>4,EquipmentSlot.CosmeticArmor=>1,EquipmentSlot.CosmeticHat=>2,EquipmentSlot.CosmeticWings=>4,EquipmentSlot.CosmeticShoulderPet=>5,EquipmentSlot.CosmeticPet=>6,EquipmentSlot.CosmeticMount=>7,EquipmentSlot.CosmeticBoots=>0,_=>-1};
        var expected=removingEquipment?0:pendingEquipmentItem?.ItemId;
        if(removingEquipment && equipmentSlot is EquipmentSlot.CosmeticArmor or EquipmentSlot.CosmeticHat or EquipmentSlot.CosmeticWings or EquipmentSlot.CosmeticBoots)
            expected=Equipment?.ItemId(equipmentSlot switch {EquipmentSlot.CosmeticArmor=>EquipmentSlot.Armor,EquipmentSlot.CosmeticHat=>EquipmentSlot.Hat,EquipmentSlot.CosmeticBoots=>EquipmentSlot.Boots,_=>EquipmentSlot.Shield})??0;
        if(equipmentSlot is EquipmentSlot.Armor or EquipmentSlot.Hat or EquipmentSlot.Shield or EquipmentSlot.Boots && Equipment?.ItemId(equipmentSlot switch {EquipmentSlot.Armor=>EquipmentSlot.CosmeticArmor,EquipmentSlot.Hat=>EquipmentSlot.CosmeticHat,EquipmentSlot.Boots=>EquipmentSlot.CosmeticBoots,_=>EquipmentSlot.CosmeticWings}) is >0 and var overlay)expected=overlay;
        return index<0 || actor.Equipment.ElementAtOrDefault(index)==expected;
    }
    private void FailEquipment()
    {
        // A sent mutation cannot be replayed safely, even after a timeout.
        if(equipmentSent)InventoryUnsupported=true;
        pendingEquipmentItem=previousEquipmentItem=null;equipmentDeadline=0;
        equipmentRefresh=confirmedEquipmentProfileRefresh=false;
        EquipmentStatus=equipmentSent?"Equipment unconfirmed. Reconnect before changing items.":"Equipment changed. Select the item again.";
    }
    private void ApplyEquipmentAdd(ReadOnlySpan<byte> packet)
    {
        if(!equipmentSent || equipmentAcknowledged || pendingEquipmentItem is null || removingEquipment)return;
        try
        {
            var result=WeaponEquipResult.Parse(packet);
            if(result.PlayerId!=playerId)return;
            if(IsPreviousEquipmentReceipt(packet,result.Item,result.Mode,result.SubLocation))return;
            if(result.Item!=pendingEquipmentItem || result.Mode!=equipmentMode || result.SubLocation!=EquipmentRules.SubLocation(equipmentSlot)
                || equipmentScene!=SceneRevision || result.Remaining!=equipmentAmount-1
                || (previousEquipmentItem?.ItemId>0 ? result.Returned!=previousEquipmentItem : result.Returned is not null)
                || Inventory is null || InventoryUnsupported)
                throw new InvalidDataException("Equipment confirmation does not match pending weapon.");
            var updated=Inventory.SetAmount(new(result.Item,result.Remaining,result.Weight));
            if(result.Returned is {} old)updated=updated.Add(old,1,result.Weight,updated.Capacity);
            Inventory=updated;
            ConfirmEquipmentReceipt(packet,result.Item);
        }
        catch(InvalidDataException){FailEquipment();}
    }
    private void ApplyEquipmentRemove(ReadOnlySpan<byte> packet)
    {
        if(!equipmentSent || equipmentAcknowledged || pendingEquipmentItem is null || !removingEquipment)return;
        try
        {
            var result=EquipmentRemoveResult.Parse(packet);
            if(result.PlayerId!=playerId)return;
            if(IsPreviousEquipmentReceipt(packet,result.Item,result.Mode,result.SubLocation))return;
            if(result.Item!=pendingEquipmentItem || result.Mode!=equipmentMode || result.SubLocation!=EquipmentRules.SubLocation(equipmentSlot)
                || equipmentScene!=SceneRevision || Inventory is null || InventoryUnsupported
                || (Inventory.Entries.FirstOrDefault(e=>e.Descriptor==result.Item)?.Amount??0)!=equipmentAmount)
                throw new InvalidDataException("Unequip confirmation does not match pending item.");
            Inventory=Inventory.Add(result.Item,1,result.Weight,Inventory.Capacity);
            ConfirmEquipmentReceipt(packet,ItemDescriptor.Empty);
        }
        catch(InvalidDataException){FailEquipment();}
    }
    private bool IsPreviousEquipmentReceipt(ReadOnlySpan<byte> packet,ItemDescriptor item,int mode,int subLocation)
    {
        if(item==pendingEquipmentItem && mode==equipmentMode && subLocation==EquipmentRules.SubLocation(equipmentSlot))
            return false;
        foreach(var receipt in confirmedEquipmentReceipts)
            if(packet.SequenceEqual(receipt))return true;
        return false;
    }

    private void ConfirmEquipmentReceipt(ReadOnlySpan<byte> packet,ItemDescriptor slotItem)
    {
        if(confirmedEquipmentReceipts.Count==EquipmentReceiptHistoryLimit)confirmedEquipmentReceipts.Dequeue();
        confirmedEquipmentReceipts.Enqueue(packet.ToArray());
        equipmentAcknowledged=true;
        var appearance=packet.Slice(2,23);
        if(ApplyAppearanceChange(appearance,playSound:false) && Player is {} actor)
            equipmentAppearance=EquipmentAppearanceMatches(actor);
        // 0.4.59 applies the exact descriptor to the addressed slot directly
        // from the receipt. Fall back to a fresh profile if the accompanying
        // gear appearance cannot be verified.
        if(worldWireVersion==RechargedWireVersion.Current0459 && appearance[2]==2 && equipmentAppearance
            && Equipment is {} current && current.Mode==equipmentSnapshotMode
            && current.Descriptor(equipmentSlot)==previousEquipmentItem)
        {
            Equipment=current.WithConfirmedSlot(equipmentSlot,slotItem);
            if(Paperdoll?.PlayerId==playerId)
            {
                confirmedEquipmentProfileRefresh=Paperdoll.CombatStats is not null;
                Paperdoll=Paperdoll with {Equipment=Equipment};
            }
            equipmentProfile=true;
            ReconcileEquipment();
            return;
        }
        equipmentRefresh=true;EquipmentStatus="Refreshing equipment…";
    }
    private void ReconcileEquipment()
    {
        if(!equipmentAcknowledged || pendingEquipmentItem is null || !equipmentAppearance || !equipmentProfile)return;
        if(!EquipmentMatches(Equipment))
        {FailEquipment();return;}
        pendingEquipmentItem=previousEquipmentItem=null;equipmentDeadline=0;
        EquipmentStatus="Equipment updated.";
    }
}

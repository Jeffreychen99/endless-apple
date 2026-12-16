namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    public string? InventoryIssue {get;private set;}
    private bool InvalidInventory(ReadOnlySpan<byte> packet)
    {
        // Fixed schema metadata only; never item variants or packet contents.
        inventoryBaselineInvalid=true;InventoryIssue??=$"Unsupported inventory update {packet[0]}/{packet[1]} ({packet.Length} bytes).";
        if(PendingPickup is not null)PickupStatus="Pickup response could not be verified. Reconnect before changing items.";
        return true;
    }
    private bool InventoryBaselineAvailable()
    {
        if(Inventory is not null && !InventoryUnsupported)return true;
        if(Inventory is null){inventoryBaselineInvalid=true;InventoryIssue??="Inventory snapshot unavailable.";}return false;
    }
    private bool ApplyTicketCharge(ReadOnlySpan<byte> packet)
    {
        try
        {
            var charge=WorldTicketCharge.Parse(packet);
            if(ItemType(charge.Item.ItemId)!=43)throw new InvalidDataException("Ticket metadata does not match the charge.");
            if(!InventoryBaselineAvailable())return true;
            Inventory=Inventory!.SetAmount(new(charge.Item,charge.Remaining,charge.Weight));ReconcileCraft();ReconcileAuctionBuy();
        }
        catch(InvalidDataException){return InvalidInventory(packet);}
        return true;
    }
    private bool ApplyInventorySnapshot(ReadOnlySpan<byte> packet)
    {
        try{var snapshot=WorldInventory.Parse(packet);Inventory=snapshot;inventoryBaselineInvalid=false;InventoryIssue=null;ReconcileCraft();ReconcileAuctionBuy();ReconcileAuctionSelling();}
        catch(InvalidDataException){return InvalidInventory(packet);}
        return true;
    }
    private bool ApplyInventoryAward(ReadOnlySpan<byte> packet)
    {
        try
        {
            var award=WorldItemAward.Parse(packet);
            if(!InventoryBaselineAvailable())return true;
            var updated=Inventory!.Add(award.Descriptor,award.Amount,award.Weight,award.Capacity);
            Inventory=updated;LastItemAward=award;ReconcileCraft();ReconcileAuctionBuy();ReconcileQuestPickup(award);
            if(QuestJournal is not null)journalRefreshDue=NowMilliseconds+300;
            if(QuestHistory is not null)QuestHistoryStatus="Refresh for recent completions.";
        }
        catch(Exception error)when(error is InvalidDataException or OverflowException){return InvalidInventory(packet);}
        return true;
    }
    private bool ApplyQuestPickupAward(ReadOnlySpan<byte> packet)
    {
        try
        {
            // Current51c940..51d0bd: descriptor10, added quantity3, weight2.
            // Unlike14/100, this award does not transmit a capacity field.
            if(packet.Length!=17)throw new InvalidDataException("Unsupported quest pickup award.");
            if(!InventoryBaselineAvailable())return true;
            var descriptor=ItemDescriptor.Parse(packet.Slice(2,10));
            var amount=EoWire.Number(packet.Slice(12,3));
            if(descriptor.ItemId<=0 || amount<=0)throw new InvalidDataException("Invalid quest pickup award.");
            var award=new WorldItemAward(descriptor,amount,EoWire.Number(packet.Slice(15,2)),Inventory!.Capacity);
            Inventory=Inventory.Add(descriptor,amount,award.Weight,award.Capacity);
            LastItemAward=award;ReconcileQuestPickup(award);ReconcileCraft();ReconcileAuctionBuy();
            if(QuestJournal is not null)journalRefreshDue=NowMilliseconds+300;
        }
        catch(Exception error)when(error is InvalidDataException or OverflowException){return InvalidInventory(packet);}
        return true;
    }

    private bool ApplyInventoryCount(ReadOnlySpan<byte> packet)
    {
        try
        {
            var update=WorldInventoryUpdate.Parse(packet);
            if(!InventoryBaselineAvailable())return true;
            Inventory=Inventory!.SetAmount(update);ReconcileCraft();ReconcileAuctionBuy();ReconcileAuctionSelling();
        }
        catch(InvalidDataException){return InvalidInventory(packet);}
        return true;
    }
    private bool ApplyPickup(ReadOnlySpan<byte> packet)
    {
        try
        {
            var pickup=WorldItemPickup.Parse(packet);
            if(!InventoryBaselineAvailable())return true;
            // Validate the complete delta and resulting bag before removing its
            // ground identity or acknowledging this particular pending request.
            var updated=pickup.AddTo(Inventory!);
            Inventory=updated;
            if(groundItems.Remove(pickup.GroundId))Sound(20); // Original inventory-pickup cue, played on confirmation only.
            if(PendingPickup is null || PendingPickup==pickup.GroundId)
            {PendingPickup=null;PickupStatus=null;ConfirmedPickup=pickup;}
        }
        catch(Exception error)when(error is InvalidDataException or OverflowException){return InvalidInventory(packet);}
        return true;
    }
}

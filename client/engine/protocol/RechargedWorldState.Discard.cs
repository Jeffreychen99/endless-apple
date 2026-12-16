namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    private WorldCommand? discardCommand;
    private int discardBefore;
    private long discardDeadline;
    private bool discardSent;
    public bool DiscardPending=>discardCommand is not null;
    public string? DiscardStatus {get;private set;}
    public WorldItemDiscard? ConfirmedDiscard {get;private set;}
    public bool CanDiscard(ItemDescriptor item,int amount)=>TransferReady && !TradeBusy && !DropPending && item.ItemId>1
        && amount is >0 and <=16194276 && Inventory!.Entries.Any(e=>e.Descriptor==item && e.Amount>=amount);
    public bool RequestDiscard(ItemDescriptor item,int amount)
    {
        if(!CanDiscard(item,amount))return false;
        var command=new WorldCommand(CommandKind.Discard,0,Generation:SceneRevision,Item:item,Amount:amount);
        if(!moves.Writer.TryWrite(command))return false;
        CancelMovementIntent();discardCommand=command;discardSent=false;
        discardBefore=Inventory!.Entries.Single(e=>e.Descriptor==item).Amount;
        discardDeadline=NowMilliseconds+10000;ConfirmedDiscard=null;DropStatus=null;DiscardStatus="Discarding item…";
        return true;
    }
    private void FailDiscard()
    {
        if(discardSent)InventoryUnsupported=true;
        DiscardStatus=discardSent?"Discard not confirmed. Reconnect before changing items.":"Item changed. Select it again.";
        discardCommand=null;discardDeadline=0;
    }
    private bool DispatchDiscard(WorldCommand command,RechargedSession session,out byte[]? packet)
    {
        packet=null;
        // Use the base readiness because this exact command owns DiscardPending.
        if(command!=discardCommand || command.Generation!=SceneRevision || !TransferBaseReady || TradeBusy || DropPending
            || Inventory!.Entries.FirstOrDefault(e=>e.Descriptor==command.Item)?.Amount!=discardBefore)
        {FailDiscard();return false;}
        discardSent=true;packet=session.DiscardItem(command.Item!,command.Amount);return true;
    }
    private bool ApplyDiscard(ReadOnlySpan<byte> packet)
    {
        if(discardCommand is not {} command || !discardSent)return false;
        try
        {
            var result=WorldItemDiscard.Parse(packet);
            if(result.Item!=command.Item)return false;
            if(Inventory is null || InventoryUnsupported || command.Generation!=SceneRevision || result.Amount!=command.Amount
                || result.Remaining!=discardBefore-command.Amount)throw new InvalidDataException("Discard did not match consent.");
            var amount=Inventory.Entries.FirstOrDefault(e=>e.Descriptor==command.Item)?.Amount??0;
            if(amount!=discardBefore && amount!=result.Remaining)throw new InvalidDataException("Discard inventory changed.");
            Inventory=Inventory.SetAmount(new(result.Item,result.Remaining,result.Weight)) with {Capacity=result.Capacity};
            ConfirmedDiscard=result;discardCommand=null;discardDeadline=0;Sound(21);
            DiscardStatus=$"Discarded {result.Amount:N0} item{(result.Amount==1?"":"s")}.";return true;
        }
        catch(InvalidDataException){FailDiscard();return true;}
    }
}

namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    public bool ObserveGiftBox {get;set;}
    private long nextGiftObservation;
    private bool ObserveGiftAvailability()
    {
        if(!ObserveGiftBox || NowMilliseconds<nextGiftObservation || AuctionPending || OwnAuctionsPending || AuctionMutationPending)return false;
        if(!RequestGiftBox())return false;
        return true;
    }
    public WorldGiftBox? GiftBox {get;private set;}
    public bool GiftBoxPending {get;private set;}
    public bool GiftClaimPending {get;private set;}
    public string? GiftBoxStatus {get;private set;}
    public WorldGiftEntry? GiftClaimed {get;private set;}
    private bool giftSent,giftUncertain;
    private WorldCommand? giftCommand;
    private WorldGiftEntry? giftSelected;
    private int giftStock;
    private long giftDeadline;
    public bool RequestGiftBox()
    {
        if(!TransferBaseReady || InventoryTransferBusy || GiftBoxPending || giftUncertain)return false;
        var command=new WorldCommand(CommandKind.GiftBrowse,0,Generation:SceneRevision);
        if(!moves.Writer.TryWrite(command))return false;
        nextGiftObservation=NowMilliseconds+60000;GiftBoxStatus=null;GiftBoxPending=true;giftSent=false;giftCommand=command;giftDeadline=NowMilliseconds+15000;return true;
    }
    public bool RequestGiftClaim(WorldGiftBox box,ItemDescriptor item,int amount)
    {
        if(!ReferenceEquals(box,GiftBox) || !TransferBaseReady || InventoryTransferBusy || GiftBoxPending || giftUncertain || Inventory is null)return false;
        var entry=box.Entries.SingleOrDefault(x=>x.Item==item);
        var stock=Inventory.Entries.Where(x=>x.Descriptor==item).Sum(x=>(long)x.Amount);
        if(entry is null || amount<=0 || amount>entry.Amount || stock+amount>int.MaxValue)return false;
        var command=new WorldCommand(CommandKind.GiftClaim,0,Generation:SceneRevision,Item:item,Amount:amount);
        if(!moves.Writer.TryWrite(command))return false;
        GiftClaimed=null;giftSelected=entry;giftStock=(int)stock;GiftBoxStatus=null;
        GiftClaimPending=true;GiftBoxPending=true;giftSent=false;giftCommand=command;giftDeadline=NowMilliseconds+15000;return true;
    }
    private void EndGift(string reason)
    {
        if(!GiftBoxPending)return;
        giftUncertain|=giftSent;
        if(GiftClaimPending && giftSent)InventoryUnsupported=true;
        GiftClaimPending=false;GiftBoxPending=false;giftCommand=null;GiftBoxStatus=reason;
    }
    private bool ExpireGift()
    {
        if(!GiftBoxPending || NowMilliseconds<giftDeadline)return false;
        EndGift("Gift Box response unconfirmed; reconnect and reconcile before another request.");return true;
    }
    private bool DispatchGift(WorldCommand command,RechargedSession session,out byte[]? packet)
    {
        packet=null;if(giftCommand!=command || !GiftBoxPending || giftSent)return false;
        if(!Entered || TransitionPending || CutsceneInputLocked || HumanVerificationRequired || SceneRevision!=command.Generation
            || InventoryUnsupported || Player is not {Hp:>0,Downed:false})
        {EndGift("Session changed before Gift Box request.");return false;}
        packet=command.Kind==CommandKind.GiftBrowse?session.BrowseGiftBox():session.ClaimGift(command.Item!,command.Amount);
        giftSent=true;giftDeadline=NowMilliseconds+15000;return true;
    }
    private bool ApplyGift(ReadOnlySpan<byte> packet)
    {
        if(!GiftBoxPending || !giftSent || giftCommand is not {} command)return true;
        try
        {
            if(command.Kind==CommandKind.GiftBrowse && packet[0]==36)
            {
                if(packet.Length<4)throw new InvalidDataException();
                _=EoWire.Number(packet.Slice(2,2));GiftBox=WorldGiftBox.Parse(packet[4..]);
            }
            else if(command.Kind==CommandKind.GiftClaim && packet[0]==42)
            {
                if(packet.Length<19 || Inventory is null || giftSelected is null)throw new InvalidDataException();
                var item=ItemDescriptor.Parse(packet.Slice(2,10));var amount=EoWire.Number(packet.Slice(12,3));
                var weight=EoWire.Number(packet.Slice(15,2));var capacity=EoWire.Number(packet.Slice(17,2));
                var remaining=WorldGiftBox.Parse(packet[19..]);
                if(item!=command.Item || amount!=command.Amount || giftSelected.Amount-amount!=(remaining.Entries.SingleOrDefault(x=>x.Item==item)?.Amount??0)
                    || Inventory.Entries.Where(x=>x.Descriptor==item).Sum(x=>(long)x.Amount)!=giftStock)throw new InvalidDataException();
                var updated=Inventory.Add(item,amount,weight,capacity);
                Inventory=updated;GiftBox=remaining;GiftClaimed=giftSelected with {Amount=amount};ReconcileAuctionBuy();
            }
            else return true;
            GiftClaimPending=false;GiftBoxPending=false;giftCommand=null;GiftBoxStatus=null;
        }
        catch(InvalidDataException){EndGift("Unsupported Gift Box reply; reconnect and reconcile without replay.");}
        return true;
    }
}

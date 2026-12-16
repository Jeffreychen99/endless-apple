namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    public WorldAuctionSnapshot? Auction {get;private set;}
    public int? LastAuctionReplyCode {get;private set;}
    public int? LastAuctionReplyLength {get;private set;}
    public string? LastAuctionReplyMessage {get;private set;}
    public bool AuctionPending {get;private set;}
    public bool AuctionOverviewPending=>AuctionPending && auctionRecent;
    public string? AuctionStatus {get;private set;}
    private bool auctionSent,auctionUncertain,auctionRecent;
    public int? AuctionListingCount {get;private set;}
    private int auctionGeneration,auctionCategory,auctionItem;
    public bool AuctionMutationPending {get;private set;}
    public string? AuctionPurchaseStatus {get;private set;}
    public bool AuctionDeliveryConfirmed {get;private set;}
    public WorldAuctionListing? AuctionPurchased {get;private set;}
    private WorldAuctionListing? auctionBuying;
    private int auctionCash,auctionStock,auctionPurchaseScene,auctionBuyingCategory;
    private bool auctionBuySent,auctionCashConfirmed;
    private long auctionBuyDeadline;
    public bool RequestAuctionBuy(WorldAuctionSnapshot snapshot,int listingId,int maximumPrice)
    {
        if(snapshot.Category!=0 && worldWireVersion!=RechargedWireVersion.Current0459 || snapshot.Category is <0 or >252 || !ReferenceEquals(snapshot,Auction) || !TransferBaseReady || InventoryTransferBusy || AuctionPending || OwnAuctionsPending || auctionUncertain
            || AuctionMutationPending || AuctionPurchased is not null && !AuctionDeliveryConfirmed || BankCash is not {} cash || Inventory is null || maximumPrice<=0)return false;
        var listing=snapshot.Listings.SingleOrDefault(x=>x.Id==listingId);
        if(listing is null || listing.Price>maximumPrice || listing.Price>cash)return false;
        var category=snapshot.IsRecent?equipmentType?.Invoke(listing.Item.ItemId):snapshot.Category;
        if(category is null or <0 or >252)return false;
        var stock=Inventory.Entries.Where(x=>x.Descriptor==listing.Item).Sum(x=>(long)x.Amount);
        if(stock+listing.Amount>int.MaxValue)return false;
        var command=new WorldCommand(CommandKind.AuctionBuy,listing.Id,Generation:SceneRevision,Amount:maximumPrice);
        if(!moves.Writer.TryWrite(command))return false;
        auctionBuying=listing;auctionBuyingCategory=category.Value;auctionCash=cash;auctionStock=(int)stock;auctionPurchaseScene=SceneRevision;
        AuctionPurchased=null;AuctionDeliveryConfirmed=false;AuctionPurchaseStatus=null;AuctionMutationPending=true;auctionBuySent=false;auctionCashConfirmed=false;
        auctionBuyDeadline=NowMilliseconds+15000;return true;
    }
    private void InterruptAuctionBuy(string reason)
    {
        if(!AuctionMutationPending)return;
        if(auctionBuySent){InventoryUnsupported=true;auctionUncertain=true;}
        AuctionMutationPending=false;AuctionPurchaseStatus=reason;
    }
    private bool ReconcileAuctionBuy()
    {
        var listing=auctionBuying;
        if(listing is null)return false;
        if(auctionCashConfirmed && !AuctionDeliveryConfirmed && Inventory is not null && !InventoryUnsupported
            && Inventory.Entries.Where(x=>x.Descriptor==listing.Item).Sum(x=>(long)x.Amount)==(long)auctionStock+listing.Amount)
        {
            AuctionDeliveryConfirmed=true;AuctionPurchaseStatus="Purchase and inventory delivery confirmed.";return true;
        }
        if(AuctionMutationPending && NowMilliseconds>=auctionBuyDeadline)
        {InterruptAuctionBuy("Purchase unconfirmed. Reconnect and reconcile cash and Gift Box; never replay this purchase.");return true;}
        return false;
    }
    private WorldAuctionSnapshot? snapshotWithout(int id)=>Auction is {} s?s with {Listings=Array.AsReadOnly(s.Listings.Where(x=>x.Id!=id).ToArray())}:null;
    private bool DispatchAuctionBuy(WorldCommand command,RechargedSession session,out byte[]? packet)
    {
        packet=null;
        if(!AuctionMutationPending || auctionBuySent || auctionBuying?.Id!=command.Value)return false;
        if(!Entered || TransitionPending || CutsceneInputLocked || HumanVerificationRequired || SceneRevision!=auctionPurchaseScene
            || InventoryUnsupported || BankCash!=auctionCash || Player is not {Hp:>0,Downed:false})
        {InterruptAuctionBuy("Purchase canceled before sending; session changed.");return false;}
        packet=session.BuyAuction(command.Value,auctionBuyingCategory);auctionBuySent=true;auctionBuyDeadline=NowMilliseconds+15000;return true;
    }
    private long auctionDeadline;
    public bool RequestAuctionBrowse(int item,int category=0)=>item is >=1 and <=64008 && QueueAuctionRead(CommandKind.AuctionBrowse,item,category);
    public bool RequestRecentAuctions()=>worldWireVersion==RechargedWireVersion.Current0459 && QueueAuctionRead(CommandKind.AuctionBrowse,0,0,recent:true);
    public bool RequestAuctionCategory(int category)=>worldWireVersion==RechargedWireVersion.Current0459 && QueueAuctionRead(CommandKind.AuctionBrowse,0,category);
    private bool QueueAuctionRead(CommandKind kind,int item,int category,bool recent=false)
    {
        if(category is <0 or >252 || !TransferBaseReady || InventoryTransferBusy || AuctionPending ||
            OwnAuctionsPending && !recent || auctionUncertain || HumanVerificationRequired)return false;
        var command=new WorldCommand(kind,item,Generation:SceneRevision,Amount:category,IntentGeneration:++auctionGeneration);
        if(!moves.Writer.TryWrite(command))return false;
        auctionCategory=category;auctionItem=item;auctionRecent=recent;Auction=null;AuctionStatus=null;AuctionPending=true;auctionSent=false;auctionDeadline=NowMilliseconds+15000;return true;
    }
    private void EndAuction(string message)
    {
        if(!AuctionPending)return;
        auctionUncertain|=auctionSent;AuctionPending=false;auctionDeadline=0;AuctionStatus=message;
    }
    private bool ExpireAuction()
    {
        if(!AuctionPending || NowMilliseconds<auctionDeadline)return false;
        EndAuction("Auction response unconfirmed; reconnect before another query.");return true;
    }
    private bool ApplyAuction(ReadOnlySpan<byte> packet)
    {
        if(ApplyAuctionSellerNotice(packet))return true;
        if(packet[0]==36 && worldWireVersion==RechargedWireVersion.Current0459)
        {
            // Native54cbc1: board count4, another4 and two flags. Only the count
            // has a verified meaning (labels844/845); none are a wallet receipt.
            if(packet.Length!=12)return true;
            try
            {
                var count=EoWire.Number(packet.Slice(2,4));EoWire.Number(packet.Slice(6,4));
                EoWire.Number(packet.Slice(10,1));EoWire.Number(packet.Slice(11,1));
                AuctionListingCount=count;
                AddChat(new(++chatId,WorldChatChannel.System,"Auction",$"Welcome to auction house, {count:N0} items listed."));
            }
            catch(InvalidDataException){} // Optional board notice; preserve confirmed count.
            return true;
        }
        // Official0459 handler54b376 reads the auction response discriminator.
        // Retain it for diagnosis without guessing success/refusal semantics or changing inventory.
        if(packet[0]==31)
        {
            LastAuctionReplyCode=packet.Length>=3?EoWire.Number(packet.Slice(2,1)):null;
            LastAuctionReplyLength=packet.Length;
            // Official0459 54b413/54b4ea/54b5c1/54b698 and EDS dialogs235/238/239/243.
            // Explicit refusal is surfaced, but sent writes still require stock reconciliation.
            LastAuctionReplyMessage=packet.Length==3?LastAuctionReplyCode switch
            {
                0=>"Auction queries are too fast. Wait before requesting again.",
                1=>"The auction board is closed. Come back later.",
                2=>"Auction sales are temporarily unavailable. Come back later.",
                3=>"The auction board is closed for new listings.",
                _=>null
            }:null;
            // 0.4.59 handler 54ba2e / 54bcc7: discriminator followed by an
            // EO four-byte capacity. The two bytes preceding it are the header.
            if(packet.Length==7 && LastAuctionReplyCode is 5 or 6)
            {
                var limit=EoWire.Number(packet.Slice(3,4));
                if(LastAuctionReplyCode==6)AuctionOwnListingLimit=limit;
                LastAuctionReplyMessage=LastAuctionReplyCode==5
                    ? $"The auction house is full (capacity {limit})."
                    : $"Your auction listing limit is {limit}.";
            }
            if(LastAuctionReplyMessage is {} refusal)
            {
                if(LastAuctionReplyCode==0 && packet.Length==3 && RetryThrottledSellerRead())return true;
                // A throttle before the verification read is sent can only
                // reject the create when it is the sole outstanding request.
                if(LastAuctionReplyCode==0 && !AuctionPending && !AuctionMutationPending)
                {
                    if(AuctionSalePending && auctionSaleSent && !ownAuctionsSent && !auctionReadbackRetried &&
                        !auctionStaleReadRetried && delisting is null && !SellerTransferConfirmed &&
                        ReferenceEquals(Inventory,auctionSaleInventory))
                    {
                        auctionSaleSent=false;
                        AuctionListingThrottled=true;
                    }
                    else if(!AuctionSalePending && OwnAuctionsPending)ownAuctionsSent=false;
                }
                EndAuctionSelling(refusal);
                if(AuctionPending)EndAuction(refusal);
                if(AuctionMutationPending)InterruptAuctionBuy(refusal);
            }
            return true;
        }
        if(ApplyAuctionSelling(packet))return true;
        if(packet[0]==34)
        {
            if(!AuctionMutationPending || !auctionBuySent || auctionBuying is not {} listing)return true;
            try
            {
                if(packet.Length!=10 || EoWire.Number(packet.Slice(2,4))!=listing.Id || Inventory is null)
                    throw new InvalidDataException("Purchase identity mismatch.");
                var cash=EoWire.Number(packet.Slice(6,4));
                if(cash!=auctionCash-listing.Price || BankCash is not {} existing || existing!=auctionCash && existing!=cash)
                    throw new InvalidDataException("Purchase cash mismatch.");
                var currency=Inventory.Entries.SingleOrDefault(x=>x.ItemId==1)?.Descriptor??WorldBank.Eons;
                var entries=Inventory.Entries.Where(x=>x.ItemId!=1).Append(new InventoryEntry(1,cash){Descriptor=currency}).ToArray();
                Inventory=Inventory with {Entries=Array.AsReadOnly(entries)};auctionCashConfirmed=true;
                AuctionPurchased=listing;Auction=snapshotWithout(listing.Id);AuctionMutationPending=false;
                AuctionPurchaseStatus="Purchase confirmed; inventory delivery requires collection.";ReconcileAuctionBuy();
            }
            catch(InvalidDataException){InterruptAuctionBuy("Unsupported purchase reply; reconcile before spending.");}
            return true;
        }
        if(packet[0]!=38 || !AuctionPending || !auctionSent)return true;
        try
        {
            var parsed=WorldAuctionSnapshot.Parse(packet[2..]);
            if(auctionItem!=0 && parsed.Listings.Any(x=>x.Item.ItemId!=auctionItem))
                throw new InvalidDataException("Auction item does not match the requested filter.");
            if(auctionItem==0 && !auctionRecent && parsed.Listings.Any(x=>equipmentType?.Invoke(x.Item.ItemId)!=auctionCategory))
                throw new InvalidDataException("Auction item does not match the requested category.");
            Auction=parsed with {Category=auctionCategory,RequestedItemId=auctionItem,IsRecent=auctionRecent};
            AuctionPending=false;auctionDeadline=0;AuctionStatus=null;
        }
        catch(InvalidDataException e){EndAuction($"Unsupported auction reply ({packet.Length-2} payload bytes; short={(packet.Length<=10?Convert.ToHexString(packet[2..]):"omitted")}; {e.Message}); reconnect before another query.");}
        return true;
    }
}

namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    public Func<int,int?>? AuctionLotSize {get;init;}
    public WorldAuctionSnapshot? OwnAuctions {get;private set;}
    public bool OwnAuctionsPending {get;private set;}
    public long AuctionProceedsRevision {get;private set;}
    public bool AuctionSalePending {get;private set;}
    public string? AuctionSaleStatus {get;private set;}
    public WorldAuctionListing? AuctionCreated {get;private set;}
    public int? AuctionOwnListingLimit {get;private set;}
    private int listingBatchTotal,listingBatchConfirmed;
    private bool listingBatchCanceled;
    public bool AuctionListingThrottled {get;private set;}
    private bool combatCompatibleAuctionSale;

    public int MaxAuctionSaleLots(InventoryEntry entry)
    {
        if(AuctionLotSize?.Invoke(entry.ItemId) is not (>0 and var lotSize) || OwnAuctions is not {} own)return 0;
        var available=entry.Amount>0?Math.Max(1,entry.Amount/lotSize):0;
        return AuctionOwnListingLimit is {} limit?Math.Min(available,Math.Max(0,limit-own.Listings.Count)):available;
    }
    public bool RequestAuctionSaleBatch(WorldInventory inventory,WorldAuctionSnapshot own,WorldAuctionSale sale,int lots)
    {
        if(sale.Item is null || inventory.Entries.SingleOrDefault(e=>e.Descriptor==sale.Item) is not {} entry
            || lots<1 || lots>MaxAuctionSaleLots(entry) || !RequestAuctionSale(inventory,own,sale))return false;
        if(lots>1)
        {
            listingBatchTotal=lots;listingBatchConfirmed=0;listingBatchCanceled=false;
            AuctionSaleStatus=$"Listing lot 1 of {lots:N0}…";
        }
        return true;
    }
    public void CancelAuctionListingBatch()
    {
        if(listingBatchTotal>0)listingBatchCanceled=true;
    }

    private void ContinueAuctionListingBatch(WorldAuctionSale sale,WorldInventory inventory)
    {
        if(listingBatchTotal==0)return;
        listingBatchConfirmed++;
        if(listingBatchConfirmed==listingBatchTotal)
        {
            AuctionSaleStatus=$"Listed {listingBatchConfirmed:N0} of {listingBatchTotal:N0} lots.";
            listingBatchTotal=0;
            return;
        }
        if(!listingBatchCanceled && OwnAuctions is {} own &&
            (AuctionOwnListingLimit is null || own.Listings.Count<AuctionOwnListingLimit) &&
            RequestAuctionSale(inventory,own,sale))
        {
            AuctionSaleStatus=$"Listed {listingBatchConfirmed:N0} of {listingBatchTotal:N0} lots. Listing next lot…";
            return;
        }
        FinishAuctionListingBatch(listingBatchCanceled?"Remaining lots canceled.":"Check Yours before listing more.");
    }

    private void FinishAuctionListingBatch(string message)
    {
        AuctionSaleStatus=listingBatchTotal>0?$"Listed {listingBatchConfirmed:N0} of {listingBatchTotal:N0} lots. {message}":message;
        listingBatchTotal=0;
    }
    private bool ownAuctionsSent,auctionSaleSent,auctionSellingUncertain,auctionOwnReplyUncertain;
    private long ownReadNoticeRevision;
    private long auctionSellingDeadline,auctionOwnReadDue;
    private bool auctionOwnReadQueued;
    private const int AuctionFirstPollDelay=400;
    private const int AuctionStalePollDelay=750;
    private const int AuctionThrottleBackoff=3000;
    private long ownAuctionsConfirmedAt=long.MinValue;
    private int ownAuctionsScene;
    private bool auctionReadbackRetried,auctionStaleReadRetried;
    public bool EnsureOwnAuctions()
    {
        if(OwnAuctionsPending)return true;
        if(OwnAuctions is not null && ownAuctionsConfirmedAt!=long.MinValue &&
            NowMilliseconds-ownAuctionsConfirmedAt<15000 && ownAuctionsScene==SceneRevision &&
            TransferBaseReady && !InventoryTransferBusy && !auctionSellingUncertain && !HumanVerificationRequired)return true;
        return RequestOwnAuctions();
    }
    // Viewing Yours must remain possible when an inventory mutation cannot be verified.
    private bool OwnReadOnlyReady=>Entered && !TransitionPending && !HumanVerificationRequired
        && !InventoryTransferBusy && !AuctionPending && !AuctionSalePending;
    public bool EnsureOwnAuctionsForDisplay()
    {
        if(!auctionSellingUncertain && !InventoryUnsupported)return EnsureOwnAuctions();
        if(OwnAuctionsPending)return true;
        if(auctionOwnReplyUncertain || !OwnReadOnlyReady)return false;
        if(OwnAuctions is not null && ownAuctionsScene==SceneRevision && ownAuctionsConfirmedAt!=long.MinValue
            && NowMilliseconds-ownAuctionsConfirmedAt<15000)return true;
        return QueueOwnAuctions();
    }
    private bool SellerTransferConfirmed=>collectingSale?proceedsConfirmed:
        auctionSale is {} sale && Inventory is {} inventory && !InventoryUnsupported &&
        inventory.Entries.Where(x=>x.Descriptor==sale.Item).Sum(x=>(long)x.Amount)==
            auctionSaleStock+(delisting is not null?sale.Amount:-sale.Amount);
    private bool RetryThrottledSellerRead()
    {
        // Only the outstanding verification read is retried. The transfer
        // still needs its own receipt and the mutation is never sent again.
        if(!AuctionSalePending || !auctionSaleSent ||
            !OwnAuctionsPending || !ownAuctionsSent || auctionReadbackRetried)return false;
        auctionReadbackRetried=true;ownAuctionsSent=false;auctionOwnReadQueued=false;
        auctionOwnReadDue=NowMilliseconds+AuctionThrottleBackoff;
        auctionSellingDeadline=NowMilliseconds+AuctionResponseBudget;
        return true;
    }
    private int auctionSellingGeneration,auctionSellingScene;
    private long auctionSaleStock;
    private WorldAuctionSale? auctionSale;
    private WorldAuctionListing? delisting;
    private bool delistReadback;
    private bool collectingSale,proceedsConfirmed;
    private int proceedsBaseline;
    public bool RequestDelist(WorldAuctionSnapshot own,WorldAuctionListing row)=>
        row.Seller.Length==0 && RequestSellerAction(own,row,false);
    public bool RequestSaleProceeds(WorldAuctionSnapshot own,WorldAuctionListing row)=>
        row.Seller.Length>0 && BankCash.HasValue && RequestSellerAction(own,row,true);
    private bool RequestSellerAction(WorldAuctionSnapshot own,WorldAuctionListing row,bool collect)
    {
        if(worldWireVersion!=RechargedWireVersion.Current0459 || !ReferenceEquals(OwnAuctions,own) || !own.Listings.Any(x=>ReferenceEquals(x,row)) || Inventory is not {} inventory ||
            !TransferBaseReady || InventoryTransferBusy || AuctionPending || OwnAuctionsPending || auctionSellingUncertain ||
            HumanVerificationRequired || equipmentType?.Invoke(row.Item.ItemId) is not (>=0 and <=252))return false;
        if(!moves.Writer.TryWrite(new(CommandKind.AuctionSell,0,Generation:SceneRevision,IntentGeneration:++auctionSellingGeneration)))return false;
        auctionSellingScene=SceneRevision;
        ownAuctionsConfirmedAt=long.MinValue;auctionReadbackRetried=auctionStaleReadRetried=false;
        auctionProceedsQueue=null;auctionProceedsCollected=null;
        combatCompatibleAuctionSale=false;
        collectingSale=collect;proceedsConfirmed=false;proceedsBaseline=BankCash??0;
        auctionSale=new(row.Item,row.Amount,row.Price);delisting=row;delistReadback=false;AuctionCreated=null;
        auctionSaleInventory=inventory;auctionSaleStock=inventory.Entries.Where(x=>x.Descriptor==row.Item).Sum(x=>(long)x.Amount);
        AuctionSalePending=true;auctionSaleSent=ownAuctionsSent=false;auctionSellingDeadline=NowMilliseconds+AuctionResponseBudget;
        AuctionSaleStatus=collect?"Collecting the sale proceeds…":"Returning your listing to inventory…";return true;
    }
    private WorldInventory? auctionSaleInventory;
    private HashSet<int>? auctionExistingIds;
    private const int AuctionResponseBudget=15000;

    public bool RequestOwnAuctions()
    {
        if(!TransferBaseReady || InventoryTransferBusy || AuctionPending && !AuctionOverviewPending || OwnAuctionsPending || auctionSellingUncertain || HumanVerificationRequired)return false;
        return QueueOwnAuctions();
    }
    private bool QueueOwnAuctions()
    {
        if(!moves.Writer.TryWrite(new(CommandKind.AuctionOwn,0,Generation:SceneRevision,IntentGeneration:++auctionSellingGeneration)))return false;
        auctionProceedsQueue=null;auctionProceedsCollected=null;
        OwnAuctionsPending=true;ownAuctionsSent=false;auctionSaleSent=false;
        if(!auctionSellingUncertain)AuctionSaleStatus=null;
        auctionSellingDeadline=NowMilliseconds+AuctionResponseBudget;return true;
    }
    public bool RequestAuctionSale(WorldInventory inventory,WorldAuctionSnapshot own,WorldAuctionSale sale,bool allowCombat=false)
    {
        if(!ReferenceEquals(inventory,Inventory) || !ReferenceEquals(own,OwnAuctions) || !TransferBaseReady || InventoryTransferBusy
            || AuctionPending || OwnAuctionsPending || auctionSellingUncertain || HumanVerificationRequired
            || sale.Item is null || sale.Item.ItemId<=1 || cursedEquipment?.Invoke(sale.Item.ItemId)==true || sale.Price<WorldAuctionSale.MinimumPrice || sale.Amount<=0 || AuctionLotSize?.Invoke(sale.Item.ItemId) is not (>0 and var lotSize))return false;
        var entry=inventory.Entries.SingleOrDefault(x=>x.Descriptor==sale.Item);
        if(entry is null || sale.Amount!=Math.Min(entry.Amount,lotSize))return false;
        if(!moves.Writer.TryWrite(new(CommandKind.AuctionSell,0,Generation:SceneRevision,IntentGeneration:++auctionSellingGeneration)))return false;
        auctionSellingScene=SceneRevision;
        ownAuctionsConfirmedAt=long.MinValue;auctionReadbackRetried=auctionStaleReadRetried=false;
        auctionProceedsQueue=null;auctionProceedsCollected=null;
        ownAuctionsSent=false;delisting=null;delistReadback=false;collectingSale=proceedsConfirmed=false;auctionSale=sale;auctionSaleInventory=inventory;auctionSaleStock=entry.Amount;
        auctionExistingIds=own.Listings.Select(x=>x.Id).ToHashSet();AuctionCreated=null;
        AuctionListingThrottled=false;
        combatCompatibleAuctionSale=allowCombat;
        AuctionSalePending=true;auctionSaleSent=false;AuctionSaleStatus="Submitting listing…";
        auctionSellingDeadline=NowMilliseconds+AuctionResponseBudget;return true;
    }
    private bool DispatchAuctionSelling(WorldCommand command,RechargedSession session,out byte[]? packet)
    {
        packet=null;
        if(command.IntentGeneration!=auctionSellingGeneration)return false;
        if(command.Kind==CommandKind.AuctionOwn)
        {
            if(!OwnAuctionsPending || ownAuctionsSent)return false;
            var verifyingSale=AuctionSalePending && auctionSaleSent && auctionOwnReadQueued;
            if(HumanVerificationRequired || command.Generation!=SceneRevision
                || (verifyingSale ? !Entered || TransitionPending || InventoryUnsupported || Player is not {Hp:>0,Downed:false}
                    : auctionSellingUncertain || InventoryUnsupported ? !OwnReadOnlyReady
                    : !TransferBaseReady || InventoryTransferBusy))
            {EndAuctionSelling("Session changed before loading your listings.");return false;}
            packet=session.BrowseOwnAuctions();ownAuctionsSent=true;ownReadNoticeRevision=AuctionSaleNoticeRevision;
        }
        else
        {
            if(!AuctionSalePending || auctionSaleSent || auctionSale is not {} sale)return false;
            if(listingBatchTotal>0 && listingBatchCanceled)
            {EndAuctionSelling("Remaining lots canceled.");return false;}
            if(!Entered || TransitionPending || CutsceneInputLocked || HumanVerificationRequired || command.Generation!=SceneRevision
                || InventoryUnsupported || !ReferenceEquals(Inventory,auctionSaleInventory) || Player is not {Hp:>0,Downed:false})
            {EndAuctionSelling("Listing canceled before sending; inventory or session changed.");return false;}
            if(delisting is {} row)
            {
                if(session.WireVersion!=RechargedWireVersion.Current0459 || OwnAuctions?.Listings.Any(x=>ReferenceEquals(x,row))!=true ||
                    equipmentType?.Invoke(row.Item.ItemId) is not {} category || category is <0 or >252)
                {EndAuctionSelling("Your listing changed. Refresh before delisting.");return false;}
                packet=collectingSale?session.CollectAuctionSale(row.Id,category):session.DelistAuction(row.Id,category);
            }
            else packet=session.CreateAuction(sale.Item,sale.Price);
            auctionSaleSent=true;
            // Inventory/proceeds confirmation releases the read immediately. Keep a
            // bounded fallback when no receipt arrives; never resend the mutation.
            OwnAuctionsPending=true;ownAuctionsSent=false;auctionOwnReadQueued=false;
            if(auctionProceedsCollected is not {Count:>0})
                auctionOwnReadDue=NowMilliseconds+AuctionFirstPollDelay;
        }
        auctionSellingDeadline=NowMilliseconds+AuctionResponseBudget;return true;
    }
    private void EndAuctionSelling(string message)
    {
        if(!OwnAuctionsPending && !AuctionSalePending)return;
        auctionOwnReplyUncertain|=ownAuctionsSent;
        auctionSellingUncertain|=ownAuctionsSent || auctionSaleSent || auctionProceedsCollected is {Count:>0};
        if(auctionSaleSent || auctionProceedsCollected is {Count:>0})InventoryUnsupported=true;
        OwnAuctionsPending=false;AuctionSalePending=false;ownAuctionsSent=false;auctionSaleSent=false;FinishAuctionListingBatch(message);
        auctionProceedsQueue=null;
        auctionSaleInventory=null;auctionExistingIds=null;delisting=null;delistReadback=collectingSale=proceedsConfirmed=false;
    }
    private bool ReconcileAuctionSelling()
    {
        if(!OwnAuctionsPending && !AuctionSalePending)return false;
        if(AuctionSalePending && auctionSellingScene!=SceneRevision)
        {EndAuctionSelling("Scene changed before listing verification. Check your listings before trying again.");return true;}
        if(AuctionSalePending && auctionSaleSent && AdvanceAuctionProceedsBatch())return true;
        if(auctionProceedsQueue is null && AuctionSalePending && auctionSaleSent && OwnAuctionsPending && !ownAuctionsSent && !auctionOwnReadQueued
            && (NowMilliseconds>=auctionOwnReadDue || !auctionReadbackRetried && !auctionStaleReadRetried && SellerTransferConfirmed)
            && NowMilliseconds<auctionSellingDeadline)
        {
            auctionOwnReadQueued=moves.Writer.TryWrite(new(CommandKind.AuctionOwn,0,Generation:SceneRevision,IntentGeneration:auctionSellingGeneration));
        }
        if(AuctionSalePending && (AuctionCreated is not null || delistReadback) && auctionSale is {} sale &&
            Inventory is {} inventory && !InventoryUnsupported && (collectingSale?proceedsConfirmed:
                inventory.Entries.Where(x=>x.Descriptor==sale.Item).Sum(x=>(long)x.Amount)==auctionSaleStock+(delistReadback?sale.Amount:-sale.Amount)))
        {
            if(collectingSale)AuctionProceedsRevision+=auctionProceedsCollected?.Count??1;
            AuctionSalePending=false;auctionSaleSent=false;
            AuctionSaleStatus=collectingSale?"Sale proceeds and balance confirmed.":delistReadback?"Listing removed and item return confirmed.":"Listing and inventory transfer confirmed.";
            delisting=null;delistReadback=collectingSale=proceedsConfirmed=false;auctionSale=null;auctionSaleInventory=null;auctionExistingIds=null;
            ContinueAuctionListingBatch(sale,inventory);
            return true;
        }
        if(NowMilliseconds<auctionSellingDeadline)return false;
        var message=!auctionSaleSent?"Your listings could not be refreshed. Reconnect to try again."
            : collectingSale?"Sale proceeds could not be verified. Reconnect before collecting again."
            : delisting is not null?"The item return could not be verified. Reconnect before delisting again."
            : AuctionCreated is not null?"Listing found. The inventory transfer could not be verified. Reconnect before listing again."
            : "The new listing could not be verified. Reconnect before listing again.";
        EndAuctionSelling(message);return true;
    }
    private bool PollSellerSnapshotAgain()
    {
        if(auctionStaleReadRetried || NowMilliseconds+AuctionStalePollDelay>=auctionSellingDeadline)return false;
        auctionStaleReadRetried=true;
        OwnAuctionsPending=true;auctionOwnReadQueued=false;
        ownAuctionsConfirmedAt=long.MinValue;
        auctionOwnReadDue=NowMilliseconds+AuctionStalePollDelay;
        return true;
    }
    private bool ApplyAuctionSelling(ReadOnlySpan<byte> packet)
    {
        if(packet[0]!=80 || (!OwnAuctionsPending || !ownAuctionsSent) && !auctionOwnReplyUncertain)return false;
        if(AuctionSalePending && auctionSellingScene!=SceneRevision)return ReconcileAuctionSelling();
        try
        {
            var own=WorldAuctionSnapshot.Parse(packet[2..],ownListings:true);
            OwnAuctions=own;ownAuctionsScene=SceneRevision;OwnAuctionsPending=false;ownAuctionsSent=auctionOwnReplyUncertain=false;
            // If the sale was already present in the reply, no extra read is needed.
            var noticesSinceRead=AuctionSaleNoticeRevision-ownReadNoticeRevision;
            var latestNoticeVisible=noticesSinceRead==1 && latestAuctionSaleNotice is {Buyer.Length:>0} notice &&
                own.Listings.Any(row=>row.Item.ItemId==notice.Item && row.Price==notice.Price &&
                    string.Equals(row.Seller,notice.Buyer,StringComparison.OrdinalIgnoreCase));
            auctionSaleNoticePending=noticesSinceRead>0 && !latestNoticeVisible;
            ownAuctionsConfirmedAt=auctionSaleNoticePending?long.MinValue:NowMilliseconds;
            if(AuctionSalePending && delisting is {} row)
            {
                if(own.Listings.Any(x=>x.Id==row.Id || auctionProceedsCollected?.Contains(x.Id)==true))
                {
                    if(!PollSellerSnapshotAgain())
                        EndAuctionSelling("The listing remains on the board. Check your balance, inventory and listings after reconnecting.");
                    return true;
                }
                delistReadback=true;AuctionSaleStatus=collectingSale?"Listing removed; waiting for the proceeds receipt.":"Listing removed; waiting for the returned items.";ReconcileAuctionSelling();
            }
            else if(AuctionSalePending && auctionSale is {} sale)
            {
                var matches=own.Listings.Where(x=>!auctionExistingIds!.Contains(x.Id) && x.Item==sale.Item && x.Amount==sale.Amount && x.Price==sale.Price).ToArray();
                if(matches.Length!=1)
                {
                    if(matches.Length!=0 || !PollSellerSnapshotAgain())
                        EndAuctionSelling("Listing not confirmed in My Listings. Reconnect and check before trying again.");
                    return true;
                }
                AuctionCreated=matches[0];AuctionSaleStatus="Listing confirmed; waiting for inventory update.";
                ReconcileAuctionSelling();
            }
            else if(!auctionSellingUncertain)AuctionSaleStatus=null;
        }
        catch(InvalidDataException e){EndAuctionSelling($"Unsupported My Listings reply ({packet.Length-2} bytes; {e.Message}); reconnect before listing items.");}
        return true;
    }
}

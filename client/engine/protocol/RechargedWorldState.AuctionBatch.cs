namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    private Queue<WorldAuctionListing>? auctionProceedsQueue;
    private int auctionProceedsScene;
    private HashSet<int>? auctionProceedsCollected;
    public int AuctionBatchCollectedCount=>auctionProceedsCollected?.Count??0;

    public bool RequestAllSaleProceeds(WorldAuctionSnapshot own)
    {
        var sold=own.Listings.Where(row=>row.Seller.Length>0).ToArray();
        if(sold.Length==0 || sold.Any(row=>equipmentType?.Invoke(row.Item.ItemId) is not (>=0 and <=252)) ||
            !RequestSaleProceeds(own,sold[0]))return false;
        auctionProceedsScene=SceneRevision;auctionProceedsQueue=new(sold.Skip(1));auctionProceedsCollected=[];
        return true;
    }
    // Closing the market stops unsent claims. The in-flight claim still reconciles.
    public void CancelAuctionProceedsBatch()=>auctionProceedsQueue?.Clear();

    public void InterruptSaleProceedsForRecovery()
    {
        if(AuctionSalePending && collectingSale)
            EndAuctionSelling("Collection was interrupted for recovery. Check your balance and listings after reconnecting.");
    }

    private bool AdvanceAuctionProceedsBatch()
    {
        if(auctionProceedsQueue is not {} queue || !proceedsConfirmed || delisting is not {} completed)return false;
        auctionProceedsCollected!.Add(completed.Id);
        if(queue.Count==0){auctionProceedsQueue=null;return false;}
        var next=queue.Peek();
        if(SceneRevision!=auctionProceedsScene || !Entered || TransitionPending || CutsceneInputLocked || HumanVerificationRequired || InventoryUnsupported ||
            Player is not {Hp:>0,Downed:false} || Inventory is not {} inventory || BankCash is not {} balance)
        {EndAuctionSelling("Collection stopped because the session changed. Reconcile your listings before collecting again.");return true;}
        if(!moves.Writer.TryWrite(new(CommandKind.AuctionSell,0,Generation:SceneRevision,IntentGeneration:++auctionSellingGeneration)))
        {EndAuctionSelling("Collection could not continue. Reconcile your listings before collecting again.");return true;}
        queue.Dequeue();
        // Exactly one untagged proceeds receipt is outstanding. No guessed balance,
        // no concurrent claims, and no own-list cooldown between confirmed receipts.
        delisting=next;auctionSale=new(next.Item,next.Amount,next.Price);
        auctionSaleInventory=inventory;proceedsBaseline=balance;proceedsConfirmed=false;
        auctionSaleSent=false;ownAuctionsSent=false;auctionOwnReadQueued=false;
        auctionSellingDeadline=NowMilliseconds+AuctionResponseBudget;
        return true;
    }
}

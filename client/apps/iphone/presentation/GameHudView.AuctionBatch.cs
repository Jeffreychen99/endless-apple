using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private bool marketBatchActive;
    private long marketBatchRevision;
    private int marketBatchScene,marketBatchTotal;
    private string? marketBatchNotice;
    private void ReviewAllProceeds(RechargedWorldState state,WorldAuctionSnapshot own)
    {
        var sold=own.Listings.Where(row=>row.Seller.Length>0).ToArray();
        if(sold.Length==0)return;
        auctionReview.Show("Collect all proceeds",$"Collect {sold.Length} sold listings, totaling {sold.Sum(row=>(long)row.Price):N0} Eons before market fees? Each sale is confirmed separately.","Collect all",()=>
        {
            if(!ReferenceEquals(marketState,state) || !ReferenceEquals(state.OwnAuctions,own) ||
                !state.RequestAllSaleProceeds(own))
            {auctionView.SetStatus("Listings or balance changed. Reopen Yours before collecting.");return;}
            marketBatchNotice=null;marketBatchScene=state.SceneRevision;marketBatchTotal=sold.Length;
            marketBatchActive=true;
            marketBatchRevision=state.AuctionProceedsRevision;marketMessage=null;
            UpdateMarket();
        },()=>{});
        BringSubviewToFront(auctionReview);
    }
    private void AdvanceMarketBatch(RechargedWorldState state)
    {
        if(!marketBatchActive)return;
        if(state.AuctionSalePending || state.OwnAuctionsPending)return;
        if(state.SceneRevision!=marketBatchScene || state.AuctionProceedsRevision!=marketBatchRevision+marketBatchTotal || state.InventoryUnsupported)
        {marketBatchActive=false;marketBatchNotice="Collect all stopped. "+state.AuctionSaleStatus;return;}
        marketBatchActive=false;marketBatchNotice=$"Collected all {marketBatchTotal} sold listings.";
    }
}

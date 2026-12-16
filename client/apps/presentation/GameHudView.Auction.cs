using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private AuctionMarketView auctionView=null!;
    private WorldConfirmationView auctionReview=null!;
    private RechargedWorldState? marketState;
    private int? marketItem;
    private bool marketCollectActive;
#if !MACCATALYST
    private bool marketAttentionRefreshPending;
    private int? deferredMarketItem;
    private long marketSeenSaleNotice;
#endif
    private InventoryEntry? marketSelling;
    private WorldInventory? marketSellingInventory;
    private object? marketSnapshot;
    private string? marketMessage;
#if MACCATALYST
    private bool marketMustOpen,marketWaitStep;
    private void LoadMarketCategory(int category)
    {
        auctionReview.Hide();marketSnapshot=null;marketMessage=null;marketWaitStep=false;
        var queued=marketState?.RequestAuctionCategory(category)==true;
        marketItem=queued?0:null;auctionView.SetRows([]);
        auctionView.SetStatus(queued?"Loading category…":"Finish the current market request before filtering.");
    }
    private void LoadRecentMarket()
    {
        if(marketState is not {} state)return;
        var ready=state.AuctionOverviewPending || (marketMustOpen?state.RequestAuctionOpen():state.RequestRecentAuctions());
        marketWaitStep=!ready && state.MovePending && !state.TransitionPending;
        marketItem=ready || marketWaitStep?0:null;
        if(ready)marketMustOpen=false;
        auctionView.SetRows([]);
        auctionView.SetStatus(ready?"Loading recent auctions…":marketWaitStep?"Finishing the current step…":
            "Recent auctions unavailable. Finish the current request before refreshing.");
    }
#endif
    internal void BindMarket(RechargedWorldState state)=>marketState=state;
    private void SetupAuction()
    {
        auctionView=new(worldChoiceWood,worldChoiceButton,ClientBundle.WorldAssets,itemCatalog);auctionReview=new(worldChoiceWood,worldChoiceButton,"auction-review");
        AddSubviews(auctionView,auctionReview);
#if MACCATALYST
        auctionView.InventoryPassThrough=point=>DesktopTransferInventoryPoint(point,auctionView);
#endif
        auctionView.Closed+=()=>{
#if MACCATALYST
            marketWaitStep=false;
#endif
#if !MACCATALYST
            marketState?.CancelAuctionProceedsBatch();marketState?.CancelAuctionListingBatch();marketBatchActive=false;marketAttentionRefreshPending=false;deferredMarketItem=null;
#endif
            auctionReview.Hide();marketItem=null;marketSnapshot=null;marketSelling=null;marketSellingInventory=null;};
        auctionView.PageChanged+=page=>
        {
#if !MACCATALYST
            marketState?.CancelAuctionProceedsBatch();marketBatchActive=false;marketBatchNotice=null;deferredMarketItem=null;auctionView.SetBusy(false);
#endif
            auctionReview.Hide();marketItem=null;marketSnapshot=null;marketMessage=null;
#if MACCATALYST
            marketWaitStep=false;
#endif
            marketSelling=null;marketSellingInventory=null;
            var collect=page==AuctionMarketPage.Collect;
            if(page is AuctionMarketPage.Sell or AuctionMarketPage.Own)
            {
#if MACCATALYST
                if(page==AuctionMarketPage.Sell)ShowInventory();
#endif
                if((page==AuctionMarketPage.Own?marketState?.EnsureOwnAuctionsForDisplay():marketState?.EnsureOwnAuctions())!=true)auctionView.SetStatus("Your listings are unavailable. Finish the current action or reconnect if it was unconfirmed.");
                return;
            }
#if MACCATALYST
            if(page==AuctionMarketPage.Browse && marketState is not null)
            {marketCollectActive=false;LoadRecentMarket();return;}
#endif
            marketCollectActive=collect && marketState?.RequestGiftBox()==true;
            if(collect && !marketCollectActive)auctionView.SetStatus("Gift Box unavailable. Finish the current action or reconnect if a previous response was unconfirmed.");
        };
#if MACCATALYST
        auctionView.CategoryRequested=LoadMarketCategory;
#endif
#if !MACCATALYST
        auctionView.QueryChanged=query=>
        {
            deferredMarketItem=null;
            auctionReview.Hide();marketItem=null;marketSnapshot=null;marketMessage=null;
            auctionView.SetBusy(false);
            if(string.IsNullOrWhiteSpace(query))
            {auctionView.SetRows([]);auctionView.SetStatus("Type an item name or ID.");return;}
            var matches=WorldLookupText.Search(itemCatalog,query);
            auctionView.SetStatus(matches.Count==0?"No matching item.":"Tap an item to see its listings.");
            auctionView.SetRows(matches.Select(x=>new AuctionMarketRow(x.Name+" · #"+x.Id,()=>BrowseMarket(x.Id),x.Id)).ToArray());
        };
#endif
#if MACCATALYST
        auctionView.ReviewSale=text=>ReviewSale(text,1);
#else
        auctionView.ReviewSale=ReviewSale;
#endif
        auctionView.Search=query=>
        {
#if !MACCATALYST
            deferredMarketItem=null;
#endif
            auctionReview.Hide();marketItem=null;marketSnapshot=null;marketMessage=null;
#if MACCATALYST
            marketWaitStep=false;
            if(string.IsNullOrWhiteSpace(query))
            {
                if(auctionView.SelectedCategory is {} type)LoadMarketCategory(type);else LoadRecentMarket();
                return;
            }
#endif
            var matches=WorldLookupText.Search(itemCatalog,query);
            if(matches.Count==1){BrowseMarket(matches[0].Id);return;}
            auctionView.SetStatus(matches.Count==0?"No matching item.":"Choose an item.");
            auctionView.SetRows(matches.Select(x=>new AuctionMarketRow(x.Name+" · #"+x.Id,()=>BrowseMarket(x.Id),x.Id)).ToArray());
        };
    }
    private void OpenAuction()
    {
#if MACCATALYST
        if(auctionView.Hidden)marketMustOpen=true;
#endif
        PrepareModal();CancelItemChoices();auctionView.Show();BringSubviewToFront(auctionView);
#if !MACCATALYST
        // Sales made before this session have no live notification. Discover
        // pending proceeds when opening the board, not only after tapping Yours.
        marketAttentionRefreshPending=true;
        UpdateMarket();
#endif
    }
    private void BrowseMarket(int id)
    {
#if !MACCATALYST
        auctionView.FinishSearchInput();
        if(marketState is {AuctionSalePending:false,AuctionMutationPending:false} state && (state.OwnAuctionsPending || state.AuctionPending))
        {
            deferredMarketItem=id;marketItem=null;
            auctionView.SetRows([]);
            auctionView.SetStatus("Loading listings…");
            return;
        }
        deferredMarketItem=null;
#endif
        auctionView.SetRows([]);
        if(marketState?.RequestAuctionBrowse(id,itemCatalog.Find(id)?.Type??0)!=true)
        {auctionView.SetStatus("Market unavailable. Finish the current action or reconnect if a previous response was unconfirmed.");return;}
        marketItem=id;marketSnapshot=null;marketMessage=null;auctionView.SetStatus("Loading listings…");
#if MACCATALYST
        if(itemCatalog.Find(id) is {} item)auctionView.ShowItemFilter(item.Name,item.Type);
#endif
    }
    internal void UpdateMarket()
    {
        if(marketState is not {} state)return;
#if !MACCATALYST
        // A movement/transfer may briefly prevent reads. Retain the one-shot
        // intent until accepted; EnsureOwnAuctions coalesces in-flight reads.
        if(!auctionView.Hidden && auctionView.Page==AuctionMarketPage.Browse && deferredMarketItem is {} requested &&
            !state.OwnAuctionsPending && !state.AuctionPending)
            BrowseMarket(requested);
        if(!auctionView.Hidden && auctionView.Page==AuctionMarketPage.Own && !state.OwnAuctionsPending &&
            marketSeenSaleNotice!=state.AuctionSaleNoticeRevision)
        {
            marketSeenSaleNotice=state.AuctionSaleNoticeRevision;
            marketAttentionRefreshPending=true;
        }
        if(!auctionView.Hidden && deferredMarketItem is null && marketAttentionRefreshPending &&
            (auctionView.Page==AuctionMarketPage.Own?state.EnsureOwnAuctionsForDisplay():state.EnsureOwnAuctions()))
            marketAttentionRefreshPending=false;
#endif
        UpdateCollectionAttention(state.AuctionCollectionAvailable);
#if !MACCATALYST
        auctionView.SetCollectionAttention(state.GiftBox?.Entries.Count>0 || state.AuctionPurchased is not null && !state.AuctionDeliveryConfirmed,
            state.AuctionProceedsAvailable);
#endif
        if(auctionView.Hidden)return;
#if MACCATALYST
        if(marketWaitStep)
        {
            if(state.MovePending)return;
            marketWaitStep=false;LoadRecentMarket();
        }
#endif
        if(auctionView.Page is AuctionMarketPage.Sell or AuctionMarketPage.Own){UpdateMarketSelling(state);return;}
        var collecting=auctionView.Collecting;
        if(collecting ? !marketCollectActive : marketItem is null)return;
        object? snapshot=collecting?state.GiftBox:marketItem is {} id && state.Auction is {} available && MarketSnapshotMatches(available,id)?available:null;
        var pending=collecting?state.GiftBoxPending:state.AuctionPending||state.AuctionMutationPending;
#if !MACCATALYST
        auctionView.SetBusy(pending);
#endif
        var message=collecting?state.GiftBoxStatus??(pending?"Waiting for Gift Box confirmation…":state.GiftClaimed is not null?"Collection confirmed.":"Choose a gift to collect.")
            :state.AuctionStatus??state.AuctionPurchaseStatus??(pending?"Loading listings…":"Choose a listing to review the whole-lot purchase.");
        
        if(ReferenceEquals(snapshot,marketSnapshot) && message==marketMessage)return;
        marketSnapshot=snapshot;marketMessage=message;auctionView.SetStatus(message);auctionReview.Hide();
        if(pending)
        {
#if MACCATALYST
            auctionView.SetRows([]);
#endif
            return;
        }
        if(snapshot is WorldAuctionSnapshot listings)
        {
            if(listings.Listings.Count==0 && state.AuctionPurchaseStatus is null && state.AuctionStatus is null)auctionView.SetStatus(marketItem==0?listings.IsRecent?"No recent auctions.":"No listings in this category.":"No listings for this item.");
            auctionView.SetRows(listings.Listings.Select(row=>ListingRow($"{ItemName(row.Item.ItemId)} ×{row.Amount}\n{row.Price:N0} Eons total · {row.Seller}",()=>ReviewPurchase(listings,row),row)).ToArray());
        }
        else if(snapshot is WorldGiftBox gifts)
        {
            if(gifts.Entries.Count==0)auctionView.SetStatus("Gift Box is empty.");
            auctionView.SetRows(gifts.Entries.Select(row=>new AuctionMarketRow($"{ItemName(row.Item.ItemId)} ×{row.Amount}\nCollect from Gift Box",(Action?)(()=>ReviewGift(gifts,row)),row.Item.ItemId)).ToArray());
#if !MACCATALYST
            if(gifts.Entries.FirstOrDefault() is {} nextGift)
                auctionView.SetCollectAction(()=>ReviewGift(gifts,nextGift));
#endif
        }
    }

    private bool MarketSnapshotMatches(WorldAuctionSnapshot snapshot,int id)
    {
        if(snapshot.RequestedItemId!=id)return false;
#if MACCATALYST
        if(id==0)return auctionView.SelectedCategory is {} type?!snapshot.IsRecent && snapshot.Category==type:snapshot.IsRecent;
#endif
        return true;
    }
    private static AuctionMarketRow ListingRow(string text,Action? action,WorldAuctionListing listing,bool showTime=true,bool sold=false)
        =>new(text,action,listing.Item.ItemId,
#if MACCATALYST
            showTime?listing.TimeRemaining():null
#else
            null
#endif
        ,Sold:sold);
    private string ItemName(int id)=>itemCatalog.Find(id)?.Name??$"Item {id}";
    private void ReviewPurchase(WorldAuctionSnapshot snapshot,WorldAuctionListing row)
    {
        auctionReview.Show("Buy listing",$"Buy {ItemName(row.Item.ItemId)} ×{row.Amount} from {row.Seller} for {row.Price:N0} Eons total? Collect the goods from Gift Box afterward.","Buy",()=>
        {var accepted=marketState?.RequestAuctionBuy(snapshot,row.Id,row.Price)==true;marketMessage=null;auctionView.SetStatus(accepted?"Waiting for purchase confirmation…":"Listing or balance changed. Search again before buying.");if(accepted)UpdateMarket();},()=>{});
        BringSubviewToFront(auctionReview);
    }
    private void ReviewGift(WorldGiftBox box,WorldGiftEntry row)
    {
        auctionReview.Show("Collect gift",$"Collect {ItemName(row.Item.ItemId)} ×{row.Amount} into your bag?","Collect",()=>
        {var accepted=marketState?.RequestGiftClaim(box,row.Item,row.Amount)==true;marketMessage=null;auctionView.SetStatus(accepted?"Waiting for collection confirmation…":"Gift Box changed or the action is unavailable. Refresh before collecting.");if(accepted)UpdateMarket();},()=>{});
        BringSubviewToFront(auctionReview);
    }
}

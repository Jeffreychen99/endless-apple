using Endless.Apple.Protocol;
using System.Globalization;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private void UpdateMarketSelling(RechargedWorldState state)
    {
#if !MACCATALYST
        AdvanceMarketBatch(state);
        auctionView.SetBusy(state.OwnAuctionsPending || state.AuctionSalePending || state.InventoryUnsupported);
#endif
        var selling=auctionView.Page==AuctionMarketPage.Sell;
        object? snapshot=selling?state.Inventory:state.OwnAuctions;
        var pending=state.OwnAuctionsPending || state.AuctionSalePending;
        var message=state.AuctionSaleStatus??(pending?"Loading your listings…":state.OwnAuctions is null?"Your listings are unavailable.":selling?"Choose an item, then enter its total lot price.":"Your current listings.");
        if(!pending && !selling && !state.InventoryUnsupported && state.AuctionSellerNotice is {} notice)message=message+" "+notice;
#if !MACCATALYST
        if(marketBatchActive)message=state.AuctionBatchCollectedCount>=marketBatchTotal?"Payments received; refreshing your listings…":$"Collecting sale {state.AuctionBatchCollectedCount+1} of {marketBatchTotal}…";
        else if(marketBatchNotice is {} batchNotice)message=batchNotice;
#endif
        if(ReferenceEquals(snapshot,marketSnapshot) && message==marketMessage)return;
        marketSnapshot=snapshot;marketMessage=message;auctionReview.Hide();auctionView.SetStatus(message);
        if(state.OwnAuctions is null || selling && (pending || state.InventoryUnsupported))
        {
            marketSelling=null;marketSellingInventory=null;
            auctionView.SetSaleItem(0);
#if MACCATALYST
            auctionView.SetRows([]);
#endif
            return;
        }
        if(!selling)
        {
            var own=state.OwnAuctions;
            var canAct=!pending && !state.InventoryUnsupported;
            auctionView.SetRows(own.Listings.OrderByDescending(row=>row.Seller.Length>0).Select(row=>ListingRow($"{ItemName(row.Item.ItemId)} ×{row.Amount}\n{row.Price:N0} Eons"+
                (row.Seller.Length>0?$" · Sold to {row.Seller}"+(canAct?" · Tap to collect":""):canAct?" · Tap to remove":" · Listed"),
                canAct?()=>ReviewSellerAction(state,own,row):null,
                row,showTime:row.Seller.Length==0,sold:row.Seller.Length>0)).ToArray());
#if !MACCATALYST
            if(canAct && own.Listings.Any(static row=>row.Seller.Length>0))
                auctionView.SetCollectAction(()=>ReviewAllProceeds(state,own));
#endif
            if(!pending && own.Listings.Count==0 && state.AuctionSaleStatus is null && state.AuctionSellerNotice is null)
                auctionView.SetStatus("You have no listings.");
            return;
        }
        marketSelling=null;marketSellingInventory=state.Inventory;
        auctionView.SetSaleItem(0);
        var inventory=state.Inventory;
        var entries=inventory?.Entries.Where(entry=>SaleLotSize(entry)>0).ToArray()??[];
        auctionView.SetRows(entries.Select(entry=>new AuctionMarketRow(
            $"{ItemName(entry.ItemId)} · {entry.Amount:N0} in bag\nList one lot of {SaleLotSize(entry)}",
            ()=>SelectSaleItem(inventory!,entry),entry.ItemId)).ToArray());
        if(entries.Length==0)auctionView.SetStatus("No complete lots available in your bag.");
    }

    private int SaleLotSize(InventoryEntry entry)
        =>entry.Descriptor is not null && entry.ItemId>1 && itemCatalog.Find(entry.ItemId) is {Cursed:false} item &&
            entry.Amount>=item.AuctionLotSize?item.AuctionLotSize:0;

    private void SelectSaleItem(WorldInventory inventory,InventoryEntry entry)
    {
        var lot=SaleLotSize(entry);
        if(lot<=0){auctionView.SetStatus("That item cannot be listed as a complete lot.");return;}
        marketSelling=entry;marketSellingInventory=inventory;
#if MACCATALYST
        auctionView.SetSaleItem(entry.ItemId);
#else
        auctionView.SetSaleItem(entry.ItemId,marketState is {} state?state.MaxAuctionSaleLots(entry):entry.Amount/lot);
#endif
#if MACCATALYST
        auctionView.SetStatus($"{ItemName(entry.ItemId)} ×{lot}. Enter the total lot price (minimum {WorldAuctionSale.MinimumPrice} Eons), then Review.");
#else
        auctionView.SetStatus($"{ItemName(entry.ItemId)} ×{lot}. Tap List item to enter the price.");
#endif
    }
    private void ReviewSellerAction(RechargedWorldState state,WorldAuctionSnapshot own,WorldAuctionListing row)
    {
#if !MACCATALYST
        marketBatchNotice=null;
#endif
        if(row.Seller.Length>0)
        {
            auctionReview.Show("Collect proceeds",$"Collect {row.Price:N0} Eons from the sale of {ItemName(row.Item.ItemId)} ×{row.Amount} to {row.Seller}?","Collect",()=>
            {
                var ok=state.RequestSaleProceeds(own,row);marketMessage=null;
                auctionView.SetStatus(ok?"Waiting for the proceeds receipt…":"Listing or balance changed. Refresh Yours before collecting.");
                if(ok)UpdateMarket();
            },()=>{});
            BringSubviewToFront(auctionReview);return;
        }
        auctionReview.Show("Delist item",$"Remove {ItemName(row.Item.ItemId)} ×{row.Amount} from sale for {row.Price:N0} Eons and return it to your inventory?","Delist",()=>
        {
            var ok=state.RequestDelist(own,row);marketMessage=null;
            auctionView.SetStatus(ok?"Waiting for the returned items…":"Listing or inventory changed. Refresh Yours before delisting.");
            if(ok)UpdateMarket();
        },()=>{});
        BringSubviewToFront(auctionReview);
    }
    private void ReviewSale(string text,int lots)
    {
        if(marketSelling is not {} entry || marketSellingInventory is not {} inventory || marketState?.OwnAuctions is not {} own)
        {auctionView.SetStatus("Choose an item to sell first.");return;}
        ReviewSale(inventory,own,entry,text,lots);
    }
    private void ReviewSale(WorldInventory inventory,WorldAuctionSnapshot own,InventoryEntry entry,string text,int lots=1)
    {
        if(entry.Descriptor is not {} descriptor)return;
        if(!int.TryParse(text,NumberStyles.None,CultureInfo.InvariantCulture,out var price) || price<WorldAuctionSale.MinimumPrice)
        {auctionView.SetStatus($"Enter a whole-number total price of at least {WorldAuctionSale.MinimumPrice} Eons.");return;}
        var lot=SaleLotSize(entry);
        if(lot<=0){auctionView.SetStatus("That item cannot be listed as a complete lot.");return;}
        var sale=new WorldAuctionSale(descriptor,lot,price);
        void SubmitSale()
        {
            #if MACCATALYST
            var accepted=marketState?.RequestAuctionSale(inventory,own,sale)==true;
#else
            var accepted=marketState?.RequestAuctionSaleBatch(inventory,own,sale,lots)==true;
#endif
            marketMessage=null;
            auctionView.SetStatus(accepted?"Submitting listing…":"Inventory or listings changed. Select the item again.");
            if(accepted)UpdateMarket();
        }
#if MACCATALYST
        auctionReview.Show("List item for sale",$"List {ItemName(entry.ItemId)} ×{sale.Amount} for {price:N0} Eons total? This transfers the lot out of your bag and makes it available to other players.","List",SubmitSale,()=>{});
        BringSubviewToFront(auctionReview);
#else
        // The price form's List item action is the explicit confirmation.
        SubmitSale();
#endif
    }
}

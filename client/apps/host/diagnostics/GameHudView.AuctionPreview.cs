using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
#if DEBUG
#if MACCATALYST
    internal void VerifyDesktopMarketPreview()=>auctionView.VerifyPreview(auctionView.Page.ToString().ToLowerInvariant());
    internal void ShowProceedsPreview()
    {
        OpenAuction();auctionView.Show(AuctionMarketPage.Own);
        var descriptor=ItemDescriptor.Parse([..EoWire.Number(268,2),1,1,1,1,1,1,1,1]);
        var row=new WorldAuctionListing(701,descriptor,20,125,0,"Adventurer");
        var own=new WorldAuctionSnapshot([row]);
        var offline=new RechargedWorldState(1);
        auctionView.SetStatus("Your current listings.");
        auctionView.SetRows([new AuctionMarketRow("Cotton ×20 · Sold to Adventurer",()=>ReviewSellerAction(offline,own,row),268)]);
        ReviewSellerAction(offline,own,row);
    }
#endif
    internal void ShowMarketOwnPreview()
    {
        OpenAuction();auctionView.Show(AuctionMarketPage.Own);
        var item=ItemDescriptor.Parse([..EoWire.Number(268,2),1,1,1,1,1,1,1,1]);
        var listed=new WorldAuctionListing(701,item,20,125,0,"");
        var sold=new WorldAuctionListing(702,item,20,150,0,"Adventurer");
        var own=new WorldAuctionSnapshot([listed,sold]);
        var state=new RechargedWorldState(1);
        auctionView.SetStatus("Tap a listing to remove it or collect its proceeds.");
        auctionView.SetRows([
            new("Cotton ×20 · 125 Eons · Tap to remove",()=>ReviewSellerAction(state,own,listed),268),
            new("Cotton ×20 · 150 Eons · Tap to collect",()=>ReviewSellerAction(state,own,sold),268)]);
#if !MACCATALYST
        auctionView.SetCollectAction(()=>ReviewAllProceeds(state,own));
#endif
    }
    internal void ShowMarketSellingPreview()
    {
        OpenAuction();auctionView.Show(AuctionMarketPage.Sell);
        var descriptor=ItemDescriptor.Parse([..EoWire.Number(268,2),1,1,1,1,1,1,1,1]);
        var entry=new InventoryEntry(268,40){Descriptor=descriptor};
        var inventory=new WorldInventory(1,100,[entry]);var own=new WorldAuctionSnapshot([]);
        auctionView.SetStatus("Preview · choose Cotton, enter the total price, then Review.");
        void Select()
        {
            SelectSaleItem(inventory,entry);
#if MACCATALYST
            auctionView.ReviewSale=text=>ReviewSale(inventory,own,entry,text);
#else
            auctionView.ReviewSale=(text,lots)=>auctionView.SetStatus($"Preview: {lots} lots at {text} Eons per lot.");
#endif
        }
        auctionView.SetRows([new("Cotton · 40 in bag",Select,268)]);
#if MACCATALYST
        if(Foundation.NSProcessInfo.ProcessInfo.Arguments.Contains("--auction-drop-proof"))
        {
            UpdateInventory(inventory);
            marketSellingInventory=inventory;
            Foundation.NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(350),_=>
            {
                VerifyDesktopInventoryReachability();
                DropOnDesktopTransfer(descriptor,auctionView.SaleDropCenter());
                if(!ReferenceEquals(marketSelling,entry) || !auctionView.SaleItemVisible || !auctionReview.Hidden)
                    throw new InvalidOperationException("Auction drop must select the exact lot without sending.");
                CaptureDesktopPreview("eo-auction-drop-offline");
                ReviewSale(inventory,own,entry,"125");
                if(auctionReview.Hidden)throw new InvalidOperationException("Price must open the listing review.");
                auctionReview.Hide();
                Console.WriteLine("PASS: desktop auction drop selects the owned lot and reviews the price.");
            });
        }
#endif
    }
    internal void ShowMarketPreview(bool gifts)
    {
        OpenAuction();
        if(gifts)
        {
            auctionView.Show(collecting:true);
            var gift=new WorldGiftEntry(ItemDescriptor.Parse([..EoWire.Number(268,2),1,1,1,1,1,1,1,1]),20,"AP",0);
            var box=new WorldGiftBox([gift]);
            auctionView.SetStatus("Preview Gift Box · choose a gift to review.");
            auctionView.SetRows([new("Cotton ×20 · Collect",()=>ReviewGift(box,gift),gift.Item.ItemId)]);
        }
        else
        {
            var row=new WorldAuctionListing(700,ItemDescriptor.Parse([..EoWire.Number(268,2),1,1,1,1,1,1,1,1]),20,125,1720,"Preview Seller");
            var snapshot=new WorldAuctionSnapshot([row]){RequestedItemId=268};
            auctionView.SetStatus("Preview listings · whole-lot purchase.");
            auctionView.SetRows([ListingRow("Cotton ×20\n125 Eons total · Preview Seller",()=>ReviewPurchase(snapshot,row),row)]);
        }
    }
#endif
}

using Endless.Apple.Protocol;

namespace Endless.Apple.Playtest;

public sealed partial class PlaytestController
{
    // Consent is bound to the exact descriptor, complete bag and seller baseline.
    internal static string? AuctionSaleKey(RechargedWorldState w,ItemDescriptor item)
        =>w.InventoryUnsupported || w.Inventory is null || w.OwnAuctions is null || w.OwnAuctionsPending || w.AuctionSalePending
            ?null:Key(new {w.CurrentMapId,w.SceneRevision,inventory=w.Inventory.Entries.Select(e=>new {e.Amount,identity=e.Descriptor?.ToArray()}),w.Inventory.Weight,w.Inventory.Capacity,own=w.OwnAuctions,identity=item.ToArray()});

    internal static bool TryRequestAuctionSale(RechargedWorldState w,PlaytestCommand c,bool allowCombat=false)
    {
        if(c.MapId!=w.CurrentMapId || c.Key is null || c.Target is not >1 || c.Index is not >=WorldAuctionSale.MinimumPrice
            || w.Inventory is not {} inventory || w.OwnAuctions is not {} own)return false;
        var matches=inventory.Entries.Where(e=>e.Descriptor is {} item && e.ItemId==c.Target && AuctionSaleKey(w,item)==c.Key).Take(2).ToArray();
        if(matches.Length!=1 || matches[0].Descriptor is not {} descriptor || w.AuctionLotSize?.Invoke(descriptor.ItemId) is not >0)return false;
        var amount=Math.Min(matches[0].Amount,w.AuctionLotSize!(descriptor.ItemId)!.Value);
        return w.RequestAuctionSale(inventory,own,new(descriptor,amount,c.Index.Value),allowCombat);
    }

    internal static string? AuctionListingKey(RechargedWorldState w,WorldAuctionListing row)
        =>AuctionSaleKey(w,row.Item) is {} key ? Key(new {key,row.Id}) : null;

    private static bool TryRequestAuctionDelist(RechargedWorldState w,PlaytestCommand c)
    {
        if(c.MapId!=w.CurrentMapId || c.Key is null || w.OwnAuctions is not {} own)return false;
        var row=own.Listings.SingleOrDefault(x=>x.Id==c.Target && x.Item.ItemId==c.Index
            && x.Seller.Length==0 && AuctionListingKey(w,x)==c.Key);
        return row is not null && w.RequestDelist(own,row);
    }

    internal static bool TryRequestAuctionCollect(RechargedWorldState w,PlaytestCommand c)
    {
        if(c.MapId!=w.CurrentMapId || c.Key is null || w.OwnAuctions is not {} own)return false;
        var row=own.Listings.SingleOrDefault(x=>x.Id==c.Target && x.Item.ItemId==c.Index
            && x.Seller.Length>0 && AuctionListingKey(w,x)==c.Key);
        return row is not null && w.RequestSaleProceeds(own,row);
    }

    internal static string? AuctionProceedsBatchKey(RechargedWorldState w)
    {
        if(w.OwnAuctionsPending || w.AuctionSalePending || w.OwnAuctions is not {} own)return null;
        var sold=own.Listings.Where(row=>row.Seller.Length>0).OrderBy(row=>row.Id).ToArray();
        if(sold.Length is <1 or >10)return null;
        return Key(new {w.CurrentMapId,w.SceneRevision,w.AuctionSaleNoticeRevision,sold});
    }

    internal static bool TryRequestAuctionCollectAll(RechargedWorldState w,PlaytestCommand c)
        => c.MapId==w.CurrentMapId && c.Key is {} key && key==AuctionProceedsBatchKey(w) &&
           w.OwnAuctions is {} own && c.Index==own.Listings.Count(row=>row.Seller.Length>0) &&
           w.RequestAllSaleProceeds(own);

    private object AuctionSellingObservation(RechargedWorldState w)=>new
    {
        proceedsBalance=w.InventoryUnsupported?null:w.BankCash,proceedsBatchKey=AuctionProceedsBatchKey(w),pending=w.OwnAuctionsPending,mutationPending=w.AuctionSalePending,status=w.AuctionSaleStatus,
        snapshot=w.OwnAuctions,created=w.AuctionCreated,inventoryUnsupported=w.InventoryUnsupported,replyCode=w.LastAuctionReplyCode,replyLength=w.LastAuctionReplyLength,replyMessage=w.LastAuctionReplyMessage,
        delist=w.OwnAuctions?.Listings.Where(row=>row.Seller.Length==0).Select(row=>new
        {
            row.Id,itemId=row.Item.ItemId,name=Name(row.Item.ItemId),row.Amount,row.Price,key=AuctionListingKey(w,row)
        }),
        collect=w.OwnAuctions?.Listings.Where(row=>row.Seller.Length>0).Select(row=>new
        {
            row.Id,itemId=row.Item.ItemId,name=Name(row.Item.ItemId),row.Amount,row.Price,key=AuctionListingKey(w,row)
        }),
        items=w.Inventory?.Entries.Where(e=>e.Descriptor is not null && e.ItemId>1).Select(e=>new
        {
            key=AuctionSaleKey(w,e.Descriptor!),stockId=Key(e.Descriptor!.ToArray()),id=e.ItemId,name=Name(e.ItemId),e.Amount,lot=items.Find(e.ItemId)?.AuctionLotSize
        })
    };
}

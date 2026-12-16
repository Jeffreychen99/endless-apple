using Endless.Apple.Protocol;

/// <summary>At most one cheap purchase and resale of that same confirmed stack; never retry a mutation.</summary>
internal sealed class ShopRoundTripProbe
{
    private ShopItem? offer;
    private ItemDescriptor? item;
    private long currencyBefore;
    private int amountBefore;
    private bool started,selling;
    public string Status {get;private set;}="Waiting for shop";
    public bool Completed {get;private set;}
    public bool Finished {get;private set;}
    public void Update(RechargedWorldState world)
    {
        if(Finished || world.ShopPending || world.Shop is not {} shop || world.Inventory is not {} inventory)return;
        if(world.InventoryUnsupported){Status="Inventory verification failed";Finished=true;return;}
        long Currency()=>inventory.Entries.Where(e=>e.ItemId==1).Sum(e=>(long)e.Amount);
        if(!started)
        {
            started=true;currencyBefore=Currency();
            offer=shop.Items.Where(x=>x.ItemId>1 && x.BuyPrice>0 && x.BuyPrice<=50 && x.SellPrice>0 && x.BuyPrice<=currencyBefore).OrderBy(x=>x.BuyPrice).FirstOrDefault();
            if(offer is null){Status="No eligible purchase within 50 currency units";Finished=true;return;}
            item=ItemDescriptor.Parse([..EoWire.Number(offer.ItemId,2),1,1,1,1,1,1,1,1]);
            amountBefore=inventory.Entries.FirstOrDefault(e=>e.Descriptor==item)?.Amount??0;
            Status=world.RequestShopTrade(true,item,1)?"Purchase submitted":"Purchase rejected locally";
            if(Status!="Purchase submitted")Finished=true;
            return;
        }
        if(offer is null || item is null)return;
        var amount=inventory.Entries.FirstOrDefault(e=>e.Descriptor==item)?.Amount??0;
        if(!selling && amount==amountBefore+1 && Currency()==currencyBefore-offer.BuyPrice)
        {
            selling=true;Status=world.RequestShopTrade(false,item,1)?"Confirmed purchase; resale submitted":"Resale rejected locally";
            if(Status!="Confirmed purchase; resale submitted")Finished=true;
        }
        else if(selling && amount==amountBefore && Currency()==currencyBefore-offer.BuyPrice+offer.SellPrice)
        {Completed=true;Finished=true;Status="Purchase and resale reconciled";}
    }
}

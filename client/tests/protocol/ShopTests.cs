using Endless.Apple.Protocol;
internal static class ShopTests
{
    public static int Run()
    {
        var count=0;
        void Check(bool ok,string message){if(!ok)throw new Exception(message);count++;}
        void Reject(Action action){try{action();throw new Exception("Accepted malformed shop data");}catch(InvalidDataException){count++;}}
        byte[] N(int n,int size)=>EoWire.Number(n,size);
        byte[] listing=[36,242,..N(52,2),1,.."Aeven shop"u8.ToArray(),255,..N(2,2),..N(50,3),..N(20,3),21,255];
        var shop=WorldShop.Parse(listing);
        Check(shop.SessionId==52 && shop.Name=="Aeven shop" && shop.Items.Single()==new ShopItem(2,50,20,20),"shop header and trade fields");
        byte[] recipe=[..N(3,2),1,1,..N(50,3),..N(0,3),..N(0,2),1,..N(2,2),..N(4,3),..Enumerable.Repeat((byte)1,15)];
        var crafted=WorldShop.Parse([..listing,..recipe]);
        Check(crafted.Recipes.Single().Ingredients.Single()==new ShopIngredient(2,4),"unterminated final recipe section matches live shop");
        Reject(()=>WorldShop.Parse([..listing,..recipe[..^1]]));
        Reject(()=>WorldShop.Parse([36,242,1,255,255]));
        Reject(()=>WorldShop.Parse([..listing[..^1],255,255,255]));
        ItemDescriptor Descriptor(int id,int variant=1)=>ItemDescriptor.Parse([..N(id,2),(byte)variant,1,1,1,1,1,1,1]);
        var gold=Descriptor(1);var item=Descriptor(2);var variant=Descriptor(2,2);
        var inventory=new WorldInventory(10,70,[new(1,1000){Descriptor=gold},new(2,4){Descriptor=item},new(2,9){Descriptor=variant}]);
        var selling=shop.SellableEntries(inventory);
        Check(selling.Count==2 && selling[0].Entry.Descriptor==item && selling[1].Entry.Descriptor==variant
            && selling.All(row=>row.Offer.SellPrice==20),"sale count and rows share exact owned variants and prices");
        Check(shop.SellableEntries(new(0,70,[new(3,5){Descriptor=Descriptor(3)},new(2,0){Descriptor=item},new(2,4)])).Count==0,
            "unaccepted, empty and identity-free stacks cannot inflate sale count");
        Check(shop.SellableEntries(null).Count==0 && (shop with {Items=[new(2,50,0,20)]}).SellableEntries(inventory).Count==0,
            "missing inventory and zero-price offers produce no sellable rows");
        Check(shop.SellOffer(3,_=>17) is {ItemId:3,SellPrice:17,BuyPrice:0},"published value enables general sale for an unlisted item");
        Check(shop.SellOffer(2,_=>99)?.SellPrice==20,"merchant price overrides published value");
        Check((shop with {Items=[new(2,50,0,20)]}).SellOffer(2,_=>99) is null,"explicit zero merchant price cannot fall back to published value");
        Check(shop.SellOffer(3,_=>0) is null && shop.SellOffer(3,_=>-1) is null && shop.SellOffer(3,_=>64009) is null && shop.SellOffer(1,_=>99) is null,"unknown, invalid or currency values do not authorize a sale");
        var generalBag=new WorldInventory(0,70,[new(3,5){Descriptor=Descriptor(3)},new(3,2){Descriptor=Descriptor(3,2)},new(3,0){Descriptor=Descriptor(3)},new(3,2)]);
        var generalRows=shop.SellableEntries(generalBag,_=>17);
        Check(generalRows.Count==2 && generalRows.All(row=>row.Offer.SellPrice==17) && generalRows[0].Entry.Descriptor!=generalRows[1].Entry.Descriptor,"general sale preserves exact variants and omits empty/identity-free stacks");
        byte[] bought=[34,242,..item.ToArray(),..N(2,4),..N(900,4),..N(12,2),..N(70,2)];
        var result=ShopTradeResult.Parse(bought).Apply(inventory);
        Check(result.Entries.Single(e=>e.Descriptor==item).Amount==6 && result.Entries.Single(e=>e.Descriptor==variant).Amount==9,"buy adds exact stack and preserves variants");
        Check(result.Entries.Single(e=>e.ItemId==1).Amount==900 && result.Weight==12,"buy uses absolute gold and weight");
        byte[] sold=[33,242,..variant.ToArray(),..N(2,4),..N(7,4),..N(40,4),..N(940,4),..N(10,2),..N(70,2)];
        result=ShopTradeResult.Parse(sold).Apply(result);
        Check(result.Entries.Single(e=>e.Descriptor==variant).Amount==7 && result.Entries.Single(e=>e.Descriptor==item).Amount==6,"sell sets exact variant remaining count");
        Check(result.Entries.Single(e=>e.ItemId==1).Amount==940,"sale does not add absolute gold as delta");
        Reject(()=>ShopTradeResult.Parse(bought[..^1]));
        Reject(()=>ShopTradeResult.Parse(sold[..^1]));
        Reject(()=>ShopTradeResult.Parse(bought).Apply(new(0,70,[])));
        Check(inventory.Entries.Single(e=>e.ItemId==1).Amount==1000,"failed mutation cannot change immutable snapshot");
        var state=new RechargedWorldState(1);
        state.Apply([241,226,..N(10,2),..N(70,2),..gold.ToArray(),..N(1000,4),..item.ToArray(),..N(4,4)]);
        Check(!state.Apply(listing) && state.Shop is null,"unsolicited shop cannot open modal");
        state.Apply(bought);
        Check(state.Inventory!.Entries.Single(e=>e.ItemId==2).Amount==6,"confirmed purchase applies after modal dismissed");
        var previous=state.Inventory;state.Apply(bought[..^1]);
        Check(ReferenceEquals(previous,state.Inventory) && state.InventoryUnsupported,"bad trade reply preserves balance and disables trading");
        var craftRecipe=crafted.Recipes.Single();
        Check(ShopCraftTransaction.CanAfford(craftRecipe,inventory),"recipe costs checked against owned ingredients and gold");
        Check(!ShopCraftTransaction.CanAfford(craftRecipe,new(0,70,[new(1,1000)])),"missing materials cannot craft");
        // Published Ice Quiver recipe: ample currency must not hide a material shortage.
        var quiver=new ShopRecipe(1191,0,0,200,0,0,0,[new(406,1),new(782,1)]);
        var quiverBag=new WorldInventory(0,70,[new(1,10000),new(406,1),new(782,1)]);
        Check(ShopCraftTransaction.CanAfford(quiver,quiverBag),"Ice Quiver affordable with exact ingredients and ample Eons");
        Check(!ShopCraftTransaction.CanAfford(quiver,quiverBag with {Entries=[new(1,10000),new(406,1)]}),"ample Eons cannot replace missing ice core");
        Check(!ShopCraftTransaction.CanAfford(quiver,quiverBag with {Entries=[new(1,10000),new(782,1)]}),"Ice Quiver still requires Soft Leather with ample Eons and an ice core");
        var craft=new ShopCraftTransaction(craftRecipe,inventory);
        byte[] ack=[16,242,..Descriptor(3).ToArray(),2,1,..N(777,4),..N(8,2)];
        Reject(()=>ShopCraftResult.Parse(ack[..^1]));
        Reject(()=>craft.Acknowledge(ShopCraftResult.Parse(ack) with {Item=item}));
        var after=inventory.SetAmount(new(item,0,8)).SetAmount(new(gold,950,8)).Add(Descriptor(3),1,8,70);
        Check(!craft.IsReconciled(after),"inventory updates alone are not a craft acknowledgement");
        craft.Acknowledge(ShopCraftResult.Parse(ack));
        Check(!craft.IsReconciled(inventory),"craft notice does not invent inventory deltas");
        Check(craft.IsReconciled(after),"craft requires both consumed materials and authoritative output");
        Reject(()=>craft.Acknowledge(ShopCraftResult.Parse(ack)));
        Check(!craft.IsReconciled(after.SetAmount(new(gold,1000,8))),"missing currency debit cannot release crafting");
        return count;
    }
}

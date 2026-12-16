using System.Text;

namespace Endless.Apple.Protocol;

public sealed record ShopItem(int ItemId,int BuyPrice,int SellPrice,int Limit);
public sealed record ShopIngredient(int ItemId,int Amount);
public sealed record ShopRecipe(int ItemId,int Kind,int Option,int Cost,int Value,int RequiredId,int RequiredAmount,IReadOnlyList<ShopIngredient> Ingredients);
public sealed record WorldShop(int SessionId,int Kind,string Name,IReadOnlyList<ShopItem> Items,IReadOnlyList<ShopRecipe> Recipes)
{
    // Official68127a..6812b9: published value first, explicit merchant row overrides it.
    public ShopItem? SellOffer(int itemId,Func<int,int>? generalSellPrice=null)=>
        ResolveSellOffer(itemId,Items.FirstOrDefault(item=>item.ItemId==itemId),generalSellPrice);
    private static ShopItem? ResolveSellOffer(int itemId,ShopItem? listed,Func<int,int>? generalSellPrice)
    {
        if(itemId<=1)return null;
        if(listed is not null)return listed.SellPrice>0?listed:null;
        var price=generalSellPrice?.Invoke(itemId)??0;
        return price is >0 and <=64008?new(itemId,0,price,0):null;
    }
    // Menu count and sale rows share exact owned stacks; keep variants separate.
    public IReadOnlyList<(InventoryEntry Entry,ShopItem Offer)> SellableEntries(WorldInventory? inventory,Func<int,int>? generalSellPrice=null)
    {
        if(inventory is null)return [];
        var offers=Items.ToDictionary(item=>item.ItemId);
        var rows=new List<(InventoryEntry,ShopItem)>();
        foreach(var entry in inventory.Entries)
            if(entry.Amount>0 && entry.Descriptor is not null
                && ResolveSellOffer(entry.ItemId,offers.GetValueOrDefault(entry.ItemId),generalSellPrice) is {} offer)rows.Add((entry,offer));
        return rows;
    }
    // Current official 0x542c72: three FF fields, unlike the classic shop schema.
    public static WorldShop Parse(ReadOnlySpan<byte> packet)
    {
        if(packet.Length<8 || packet[0]!=36 || packet[1]!=242)throw new InvalidDataException("Invalid shop reply.");
        var rest=packet[2..];var header=Take(ref rest);var trades=Take(ref rest);var crafts=rest;
        if(!crafts.IsEmpty && crafts[^1]==255)crafts=crafts[..^1];
        if(header.Length<3 || header.Length>131 || trades.Length%9!=0 || crafts.Length%33!=0
            || trades.Length/9>1024 || crafts.Length/33>1024)throw new InvalidDataException("Unsupported shop layout.");
        var name=Encoding.Latin1.GetString(header[3..]);
        if(name.Any(char.IsControl))throw new InvalidDataException("Invalid shop name.");
        var items=new List<ShopItem>();var recipes=new List<ShopRecipe>();
        for(var i=0;i<trades.Length;i+=9)
        {
            var row=trades.Slice(i,9);var id=N(row,0,2);
            if(id<=0 || items.Any(x=>x.ItemId==id))throw new InvalidDataException("Invalid shop item.");
            items.Add(new(id,N(row,2,3),N(row,5,3),N(row,8,1)));
        }
        for(var i=0;i<crafts.Length;i+=33)
        {
            var row=crafts.Slice(i,33);var ingredients=new List<ShopIngredient>();
            for(var j=13;j<33;j+=5)
            {
                var id=N(row,j,2);var amount=N(row,j+2,3);
                if(id>0 && amount>0)ingredients.Add(new(id,amount));
                else if(id!=0 || amount!=0)throw new InvalidDataException("Invalid shop ingredient.");
            }
            if(N(row,0,2)<=0)throw new InvalidDataException("Invalid recipe.");
            recipes.Add(new(N(row,0,2),N(row,2,1),N(row,3,1),N(row,4,3),N(row,7,3),N(row,10,2),N(row,12,1),ingredients.AsReadOnly()));
        }
        return new(N(header,0,2),N(header,2,1),name,items.AsReadOnly(),recipes.AsReadOnly());
    }
    private static int N(ReadOnlySpan<byte> bytes,int offset,int length)=>EoWire.Number(bytes.Slice(offset,length));
    private static ReadOnlySpan<byte> Take(ref ReadOnlySpan<byte> rest)
    {
        var end=rest.IndexOf((byte)255);
        if(end<0)throw new InvalidDataException("Unterminated shop field.");
        var value=rest[..end];rest=rest[(end+1)..];return value;
    }
}

/// <summary>Buy replies add the acquired stack; sell replies set its remaining count.</summary>
public sealed record ShopTradeResult(bool Buy,ItemDescriptor Item,int Amount,int Gold,int Weight,int Capacity)
{
    public static ShopTradeResult Parse(ReadOnlySpan<byte> packet)
    {
        var fields=ShopTradeLayout0458.Parse(packet);
        if(fields.Item.ItemId<=1 || (fields.Buy && fields.Amount<=0))throw new InvalidDataException("Invalid shop stack.");
        return new(fields.Buy,fields.Item,fields.Amount,fields.Gold,fields.Weight,fields.Capacity);
    }
    public WorldInventory Apply(WorldInventory inventory)
    {
        var gold=inventory.Entries.Where(e=>e.ItemId==1 && e.Descriptor is not null).ToArray();
        if(gold.Length!=1)throw new InvalidDataException("Missing gold identity.");
        var changed=Buy?inventory.Add(Item,Amount,Weight,Capacity):inventory.SetAmount(new(Item,Amount,Weight));
        changed=changed.SetAmount(new(gold[0].Descriptor!,Gold,Weight));
        return changed with {Capacity=Capacity};
    }
}

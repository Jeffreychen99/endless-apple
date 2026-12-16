namespace Endless.Apple.Protocol;

/// <summary>The craft acknowledgement is a notice, not an inventory delta.</summary>
public sealed record ShopCraftResult(ItemDescriptor Item,int Amount,int Effect,int Value,int Weight)
{
    public static ShopCraftResult Parse(ReadOnlySpan<byte> packet)
    {
        // Official 0x543a08..0x54418a. Inventory changes arrive independently.
        if(packet.Length!=20 || packet[0]!=16 || packet[1]!=242)
            throw new InvalidDataException("Invalid craft acknowledgement.");
        var item=ItemDescriptor.Parse(packet.Slice(2,10));
        var amount=EoWire.Number(packet.Slice(12,1));
        if(item.ItemId<=0 || amount<=0)throw new InvalidDataException("Invalid crafted item.");
        return new(item,amount,EoWire.Number(packet.Slice(13,1)),
            EoWire.Number(packet.Slice(14,4)),EoWire.Number(packet.Slice(18,2)));
    }
}

/// <summary>Verify server inventory updates against the confirmed recipe without inventing deltas.</summary>
public sealed class ShopCraftTransaction(ShopRecipe recipe,WorldInventory before)
{
    public ShopCraftResult? Result {get;private set;}
    public static long Count(WorldInventory inventory,int itemId) => inventory.Entries.Where(e=>e.ItemId==itemId).Sum(e=>(long)e.Amount);
    public static IReadOnlyDictionary<int,long> Costs(ShopRecipe recipe)
    {
        var costs=recipe.Ingredients.GroupBy(i=>i.ItemId).ToDictionary(g=>g.Key,g=>g.Sum(i=>(long)i.Amount));
        if(recipe.Cost>0)costs[1]=costs.GetValueOrDefault(1)+recipe.Cost;
        return costs;
    }
    public static bool CanAfford(ShopRecipe recipe,WorldInventory inventory) =>
        Costs(recipe).All(c=>Count(inventory,c.Key)>=c.Value);
    public void Acknowledge(ShopCraftResult result)
    {
        if(result.Item.ItemId!=recipe.ItemId || Result is not null)
            throw new InvalidDataException("Unmatched craft acknowledgement.");
        Result=result;
    }
    public bool IsReconciled(WorldInventory inventory)
    {
        if(Result is not {} result)return false;
        var expected=Costs(recipe).ToDictionary(c=>c.Key,c=>Count(before,c.Key)-c.Value);
        expected[recipe.ItemId]=expected.GetValueOrDefault(recipe.ItemId,Count(before,recipe.ItemId))+result.Amount;
        return expected.All(c=>Count(inventory,c.Key)==c.Value) && inventory.Weight==result.Weight;
    }
}

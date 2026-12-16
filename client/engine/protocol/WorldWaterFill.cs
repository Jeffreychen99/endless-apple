namespace Endless.Apple.Protocol;

/// <summary>Current water completion: one source item consumed and one result added.</summary>
public sealed record WorldWaterFill(ItemDescriptor Result,int SourceId,int Weight,int Effect,int Duration)
{
    public static WorldWaterFill Parse(ReadOnlySpan<byte> packet)
    {
        // Official522eb8..5231bb: descriptor at1/10; source14/2,
        // weight16/3, effect19/2 and presentation duration21/4 (one-based).
        // The desktop assigns result quantity1 and removes source quantity1.
        // Bytes11..13 are opaque, unused by this handler.
        if(packet.Length!=26 || packet[0]!=41 || packet[1]!=237)throw new InvalidDataException("Unsupported water outcome.");
        var result=ItemDescriptor.Parse(packet.Slice(2,10));
        var source=EoWire.Number(packet.Slice(15,2));
        if(result.ItemId<=0 || source<=0 || result.ItemId==source)throw new InvalidDataException("Invalid water item identities.");
        return new(result,source,EoWire.Number(packet.Slice(17,3)),EoWire.Number(packet.Slice(20,2)),EoWire.Number(packet.Slice(22,4)));
    }
    public WorldInventory Apply(WorldInventory inventory,ItemDescriptor source)
    {
        if(source.ItemId!=SourceId)throw new InvalidDataException("Water source item does not match the request.");
        var entry=inventory.Entries.SingleOrDefault(e=>e.Descriptor==source);
        if(entry is not {Amount:>0})throw new InvalidDataException("Water container is no longer owned.");
        return inventory.SetAmount(new(source,entry.Amount-1,Weight)).Add(Result,1,Weight,inventory.Capacity);
    }
}

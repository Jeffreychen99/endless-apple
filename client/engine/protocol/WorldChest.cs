namespace Endless.Apple.Protocol;

public sealed record ChestEntry(ItemDescriptor Descriptor,int Amount);

/// <summary>Current 0.4.58 chest family58, normalized to235.</summary>
public sealed record WorldChest(int X,int Y,IReadOnlyList<ChestEntry> Entries)
{
    public static WorldChest ParseOpen(ReadOnlySpan<byte> packet)
    {
        if(packet.Length<4 || packet[0]!=36 || packet[1]!=235)throw new InvalidDataException("Invalid chest opening.");
        var x=EoWire.Number(packet.Slice(2,1));var y=EoWire.Number(packet.Slice(3,1));
        if(x>249 || y>249)throw new InvalidDataException("Invalid chest coordinate.");
        return new(x,y,ReadEntries(packet[4..]));
    }
    internal static IReadOnlyList<ChestEntry> ReadEntries(ReadOnlySpan<byte> data)
    {
        if(data.Length%13!=0 || data.Length/13>1024)throw new InvalidDataException("Invalid chest contents.");
        var result=new List<ChestEntry>();var seen=new HashSet<ItemDescriptor>();
        for(var i=0;i<data.Length;i+=13)
        {
            var item=ItemDescriptor.Parse(data.Slice(i,10));var amount=EoWire.Number(data.Slice(i+10,3));
            if(item.ItemId<=0 || amount<=0 || !seen.Add(item))throw new InvalidDataException("Invalid chest stack.");
            result.Add(new(item,amount));
        }
        return result.AsReadOnly();
    }
}

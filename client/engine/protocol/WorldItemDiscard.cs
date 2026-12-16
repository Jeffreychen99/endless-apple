namespace Endless.Apple.Protocol;

/// <summary>Permanent item removal receipt; never a ground drop or predicted count.</summary>
public sealed record WorldItemDiscard(ItemDescriptor Item,int Amount,int Remaining,int Weight,int Capacity)
{
    public static WorldItemDiscard Parse(ReadOnlySpan<byte> packet)
    {
        // Official0458 51e79d: descriptor10, removed3, remaining4, weight2, capacity2.
        if(packet.Length!=23 || packet[0]!=45 || packet[1]!=100)
            throw new InvalidDataException("Unsupported discard receipt.");
        var item=ItemDescriptor.Parse(packet.Slice(2,10));
        var amount=EoWire.Number(packet.Slice(12,3));
        if(item.ItemId<=1 || amount<=0)throw new InvalidDataException("Invalid discard receipt.");
        return new(item,amount,EoWire.Number(packet.Slice(15,4)),EoWire.Number(packet.Slice(19,2)),EoWire.Number(packet.Slice(21,2)));
    }
}

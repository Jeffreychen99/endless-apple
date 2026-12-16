namespace Endless.Apple.Protocol;

/// <summary>Official 14/100 item award: descriptor, three-byte delta, weight and capacity.</summary>
public sealed record WorldItemAward(ItemDescriptor Descriptor,int Amount,int Weight,int Capacity)
{
    public static WorldItemAward Parse(ReadOnlySpan<byte> packet)
    {
        // Current51d0bd..51d6dd calls inventory Add (66bad8), including gold ID 1.
        if(packet.Length!=19 || packet[0]!=14 || packet[1]!=100)
            throw new InvalidDataException("Unsupported item award.");
        var descriptor=ItemDescriptor.Parse(packet.Slice(2,10));var amount=EoWire.Number(packet.Slice(12,3));
        if(descriptor.ItemId<=0 || amount<=0)throw new InvalidDataException("Invalid item award.");
        return new(descriptor,amount,EoWire.Number(packet.Slice(15,2)),EoWire.Number(packet.Slice(17,2)));
    }
}

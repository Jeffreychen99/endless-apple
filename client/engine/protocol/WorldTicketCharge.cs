namespace Endless.Apple.Protocol;

/// <summary>Authoritative ticket balance from item use or paid transport; never authorizes using a ticket.</summary>
public sealed record WorldTicketCharge(ItemDescriptor Item,int Remaining,int Weight)
{
    public static bool Matches(ReadOnlySpan<byte> packet)=>packet.Length>=2 && (packet[0]==3 && packet[1]==214 || packet.Length>=3 && packet[0]==2 && packet[1]==100 && packet[2]==44);
    public static WorldTicketCharge Parse(ReadOnlySpan<byte> packet)
    {
        // Current51efac..51f1c0 assigns the common remaining count and weight
        // independently of a selected inventory use. Type43 has no suffix in
        // the subsequent branches through5205c4. Its EO char is44.
        if(packet.Length!=19 || !Matches(packet))throw new InvalidDataException("Unsupported ticket charge.");
        // Official547b8b..547e1f: raw3/37 (domain3/214) has no type prefix:
        // descriptor10, absolute remaining4, carried weight2, feedback char1.
        // Live October27 recorded raw3/37 length19 on the accepted Tropica trip.
        var transport=packet[1]==214;
        var offset=transport?2:3;
        var item=ItemDescriptor.Parse(packet.Slice(offset,10));if(item.ItemId<=0)throw new InvalidDataException("Invalid ticket identity.");
        var remaining=EoWire.Number(packet.Slice(offset+10,4));
        var weight=EoWire.Number(packet.Slice(offset+14,2));
        if(transport)_=EoWire.Number(packet.Slice(18,1)); // Validate feedback without inventing presentation.
        return new(item,remaining,weight);
    }
}

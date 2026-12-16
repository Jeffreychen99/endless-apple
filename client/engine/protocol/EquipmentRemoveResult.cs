namespace Endless.Apple.Protocol;

/// <summary>Domain 27/227 (0.4.58 wire 24/52): confirmed return of one equipped item.</summary>
public sealed record EquipmentRemoveResult(int PlayerId,ItemDescriptor Item,int Mode,int SubLocation,int Weight)
{
    public static EquipmentRemoveResult Parse(ReadOnlySpan<byte> packet)
    {
        // 0.4.58 0x51976a..0x519c58: appearance prefix[23], descriptor[10],
        // mode[1], sublocation[1], weight[2]. The inventory addition is exactly one.
        if(packet.Length!=39 || packet[0]!=27 || packet[1]!=227)
            throw new InvalidDataException("Unsupported unequip confirmation.");
        var b=packet[2..];var item=ItemDescriptor.Parse(b.Slice(23,10));
        var mode=EoWire.Number(b.Slice(33,1));var sub=EoWire.Number(b.Slice(34,1));
        if(item.ItemId<=0 || mode>5 || sub>1)throw new InvalidDataException("Unsupported unequip fields.");
        return new(EoWire.Number(b[..2]),item,mode,sub,EoWire.Number(b.Slice(35,2)));
    }
}

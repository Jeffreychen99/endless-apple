namespace Endless.Apple.Protocol;

/// <summary>Current 22/227 equip and 15/227 swap confirmations. No predicted bag mutations.</summary>
public sealed record WeaponEquipResult(int PlayerId, ItemDescriptor Item, int Remaining, int Mode,
    int SubLocation, int Weight, ItemDescriptor? Returned)
{
    public static WeaponEquipResult Parse(ReadOnlySpan<byte> packet)
    {
        // 0x51972e: 23-byte appearance prefix; descriptor, amount[3], mode,
        // sublocation, weight[2]; swap additionally carries descriptor + three bytes.
        if(packet.Length<2 || packet[1]!=227 || packet[0] is not (15 or 22)
            || packet.Length!=(packet[0]==15?55:42))
            throw new InvalidDataException("Unsupported equipment confirmation.");
        var b=packet[2..];
        var item=ItemDescriptor.Parse(b.Slice(23,10));
        var returned=packet[0]==15?ItemDescriptor.Parse(b.Slice(40,10)):null;
        if(item.ItemId<=0 || returned?.ItemId==0)throw new InvalidDataException("Empty equipment confirmation.");
        return new(EoWire.Number(b[..2]),item,EoWire.Number(b.Slice(33,3)),
            EoWire.Number(b.Slice(36,1)),EoWire.Number(b.Slice(37,1)),EoWire.Number(b.Slice(38,2)),returned);
    }
}

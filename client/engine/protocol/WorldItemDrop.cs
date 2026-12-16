namespace Endless.Apple.Protocol;

/// <summary>Current own-drop reply: exact identity, dropped/remaining counts and ground placement.</summary>
public sealed record WorldItemDrop(ItemDescriptor Item,int Amount,int Remaining,int GroundId,int X,int Y,int Weight,int Capacity)
{
    public static WorldItemDrop Parse(ReadOnlySpan<byte> packet)
    {
        // 0.4.58 0x51ddce..0x51e717: wire37/13 (domain44/100).
        if(packet.Length!=28 || packet[0]!=44 || packet[1]!=100)throw new InvalidDataException("Unsupported own-drop reply.");
        var item=ItemDescriptor.Parse(packet.Slice(2,10));
        var amount=EoWire.Number(packet.Slice(12,4));var remaining=EoWire.Number(packet.Slice(16,4));
        var uid=EoWire.Number(packet.Slice(20,2));var x=EoWire.Number(packet.Slice(22,1));var y=EoWire.Number(packet.Slice(23,1));
        if(item.ItemId<=0 || amount<=0 || uid<=0 || x>249 || y>249)throw new InvalidDataException("Invalid own-drop result.");
        return new(item,amount,remaining,uid,x,y,EoWire.Number(packet.Slice(24,2)),EoWire.Number(packet.Slice(26,2)));
    }
}

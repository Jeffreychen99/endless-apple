namespace Endless.Apple.Protocol;

/// <summary>Current 42/100 success: descriptor, ground UID, added quantity, weight/capacity.</summary>
public sealed record WorldItemPickup(ItemDescriptor Descriptor,int GroundId,int Amount,int Weight,int Capacity)
{
    public static WorldItemPickup Parse(ReadOnlySpan<byte> packet)
    {
        // Official 0x51d126..0x51d786. Quantity is added, not the resulting stack total
        // (0x669300 merges by descriptor and adds the amount at +0x14).
        if(packet.Length!=21 || packet[0]!=42 || packet[1]!=100)
            throw new InvalidDataException("Unsupported pickup confirmation.");
        var descriptor=ItemDescriptor.Parse(packet.Slice(2,10));
        var id=EoWire.Number(packet.Slice(12,2));
        var amount=EoWire.Number(packet.Slice(14,3));
        if(descriptor.ItemId==0 || amount==0)throw new InvalidDataException("Invalid pickup confirmation.");
        return new(descriptor,id,amount,EoWire.Number(packet.Slice(17,2)),EoWire.Number(packet.Slice(19,2)));
    }
    public WorldInventory AddTo(WorldInventory inventory)
    {
        return inventory.Add(Descriptor,Amount,Weight,Capacity);
    }
}

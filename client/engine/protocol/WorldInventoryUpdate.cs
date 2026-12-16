namespace Endless.Apple.Protocol;

/// <summary>Current 30/100: absolute stack amount and carried weight, not a pickup delta.</summary>
public sealed record WorldInventoryUpdate(ItemDescriptor Descriptor,int Amount,int Weight)
{
    public static WorldInventoryUpdate Parse(ReadOnlySpan<byte> packet)
    {
        // Current51c4ab..51c6be reads descriptor[10], amount int, weight short.
        // 66c504 assigns the amount; zero removes ordinary items but retains gold.
        if(packet.Length!=18 || packet[0]!=30 || packet[1]!=100)
            throw new InvalidDataException("Unsupported inventory quantity update.");
        var descriptor=ItemDescriptor.Parse(packet.Slice(2,10));
        if(descriptor.ItemId<=0)throw new InvalidDataException("Empty inventory item identity.");
        return new(descriptor,EoWire.Number(packet.Slice(12,4)),EoWire.Number(packet.Slice(16,2)));
    }
}

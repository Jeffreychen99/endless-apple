namespace Endless.Apple.Protocol;

/// <summary>Official gathering reward (42/237); each confirmation awards one item.</summary>
public sealed record WorldHarvestReward(ItemDescriptor Descriptor,int ResourceId,int Weight,int Capacity)
{
    public static WorldHarvestReward Parse(ReadOnlySpan<byte> packet)
    {
        // 0x52273a..0x522c0b: descriptor[10], resource char, two weight shorts.
        if(packet.Length!=17 || packet[0]!=42 || packet[1]!=237)
            throw new InvalidDataException("Unsupported gathering reward.");
        var descriptor=ItemDescriptor.Parse(packet.Slice(2,10));
        if(descriptor.ItemId==0)throw new InvalidDataException("Empty gathering reward.");
        return new(descriptor,EoWire.Number(packet.Slice(12,1)),EoWire.Number(packet.Slice(13,2)),EoWire.Number(packet.Slice(15,2)));
    }
}

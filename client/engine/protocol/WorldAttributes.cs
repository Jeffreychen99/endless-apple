namespace Endless.Apple.Protocol;

/// <summary>Server-confirmed ordinary attributes; null at the owner means unavailable.</summary>
public sealed record WorldAttributes(int Strength,int Intelligence,int Wisdom,int Agility,int Constitution,int Charisma,
    int MinDamage,int MaxDamage,int Accuracy,int Evade,int Armor)
{
    // Welcome numeric block: derived values at39, base attributes at55 (zero-based).
    internal static WorldAttributes FromWelcome(ReadOnlySpan<byte> stats)
    {
        if(stats.Length!=94)throw new InvalidDataException("Unsupported initial attributes.");
        return Read(stats.Slice(55,12),stats.Slice(39,15));
    }
    internal static WorldAttributes Read(ReadOnlySpan<byte> attributes,ReadOnlySpan<byte> derived) => new(
        EoWire.Number(attributes[..2]),EoWire.Number(attributes.Slice(2,2)),EoWire.Number(attributes.Slice(4,2)),
        EoWire.Number(attributes.Slice(6,2)),EoWire.Number(attributes.Slice(8,2)),EoWire.Number(attributes.Slice(10,2)),
        EoWire.Number(derived[..3]),EoWire.Number(derived.Slice(3,3)),EoWire.Number(derived.Slice(6,3)),
        EoWire.Number(derived.Slice(9,3)),EoWire.Number(derived.Slice(12,3)));
}

public sealed record WorldAttributeUpdate(WorldAttributes Attributes,int Hp,int MaxHp,int Tp,int MaxTp)
{
    public static WorldAttributeUpdate Parse(ReadOnlySpan<byte> packet)
    {
        // Current wire62/52 -> domain242/227, 0x51a529..0x51adf8.
        // Six shorts, four vital triples, five derived triples, one presentation char.
        if(packet.Length!=42 || packet[0]!=242 || packet[1]!=227)
            throw new InvalidDataException("Unsupported attribute update.");
        var data=packet[2..];
        var attributes=WorldAttributes.Read(data[..12],data.Slice(24,15));
        _=EoWire.Number(data.Slice(39,1)); // Keep opaque; not inventory capacity.
        return new(attributes,EoWire.Number(data.Slice(12,3)),EoWire.Number(data.Slice(15,3)),
            EoWire.Number(data.Slice(18,3)),EoWire.Number(data.Slice(21,3)));
    }
}

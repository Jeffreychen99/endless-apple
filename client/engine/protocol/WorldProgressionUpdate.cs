namespace Endless.Apple.Protocol;

public sealed record WorldPointBalances(int StatPoints,int SkillPoints);

/// <summary>Current wire53/55. Zero vital limits mean unchanged in this variant.</summary>
public sealed record WorldPointUpdate(WorldPointBalances Points,int MaxHp,int MaxTp,int MaxStamina)
{
    public static WorldPointUpdate Parse(ReadOnlySpan<byte> packet)
    {
        // 0x50de99..0x50e19c: two shorts, two triples, one short.
        if(packet.Length!=14 || packet[0]!=100 || packet[1]!=232)
            throw new InvalidDataException("Unsupported point update.");
        return new(new(EoWire.Number(packet.Slice(2,2)),EoWire.Number(packet.Slice(4,2))),
            EoWire.Number(packet.Slice(6,3)),EoWire.Number(packet.Slice(9,3)),EoWire.Number(packet.Slice(12,2)));
    }
}

/// <summary>Current wire33/55: an absolute progression snapshot, not an EXP award.</summary>
public sealed record WorldProgressionUpdate(int Level,long Experience,WorldPointBalances Points,
    int MaxHp,int MaxTp,int MaxStamina,int Hp,int Tp,int Stamina,WorldAttributes Attributes)
{
    public static WorldProgressionUpdate Parse(ReadOnlySpan<byte> packet)
    {
        // 0x50e19d..0x50f253. Offsets below exclude the two opcode bytes.
        if(packet.Length!=63 || packet[0]!=38 || packet[1]!=232)
            throw new InvalidDataException("Unsupported progression update.");
        var data=packet[2..];
        // Two intervening shorts and three trailing presentation fields are
        // validated without assigning them speculative gameplay meanings.
        _=EoWire.Number(data.Slice(27,2));_=EoWire.Number(data.Slice(29,2));
        for(var i=58;i<61;i++)_=EoWire.Number(data.Slice(i,1));
        return new(EoWire.Number(data[..2]),WorldExperience.ReadTotal(data.Slice(2,5)),
            new(EoWire.Number(data.Slice(7,2)),EoWire.Number(data.Slice(9,2))),
            EoWire.Number(data.Slice(11,3)),EoWire.Number(data.Slice(14,3)),EoWire.Number(data.Slice(17,2)),
            EoWire.Number(data.Slice(19,3)),EoWire.Number(data.Slice(22,3)),EoWire.Number(data.Slice(25,2)),
            WorldAttributes.Read(data.Slice(31,12),data.Slice(43,15)));
    }
}

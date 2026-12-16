namespace Endless.Apple.Protocol;

/// <summary>Current raw2/80 (domain2/59): mode, opaque context, absolute current/maximum vital.</summary>
public sealed record WorldSkillVitals(int Kind,int Context,int Current,int Maximum)
{
    public static WorldSkillVitals Parse(ReadOnlySpan<byte> packet)
    {
        // Current525694..52592e:5b8a58/5b8c88 update the TP pair,
        //5b8b50/5b8cc8 the SP(stamina) pair. HP uses5b8960/5b8c48.
        if(packet.Length!=11 || packet[0]!=2 || packet[1]!=59)throw new InvalidDataException("Unsupported skill vital update.");
        var kind=EoWire.Number(packet.Slice(2,1));
        if(kind is not (0 or 1))throw new InvalidDataException("Unsupported skill vital mode.");
        return new(kind,EoWire.Number(packet.Slice(3,2)),EoWire.Number(packet.Slice(5,3)),EoWire.Number(packet.Slice(8,3)));
    }
}

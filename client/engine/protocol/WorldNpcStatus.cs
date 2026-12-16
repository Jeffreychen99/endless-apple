namespace Endless.Apple.Protocol;

/// <summary>Current raw22/45 changes one known NPC's mode without moving it.</summary>
public sealed record WorldNpcStatus(int NpcId,int Mode)
{
    public static WorldNpcStatus Parse(ReadOnlySpan<byte> packet)
    {
        // Current514916..514a42 reads instance short + mode char and calls6385ac.
        if(packet.Length!=5 || packet[0]!=25 || packet[1]!=220)throw new InvalidDataException("Unsupported NPC status.");
        return new(EoWire.Number(packet.Slice(2,2)),EoWire.Number(packet.Slice(4,1)));
    }
}

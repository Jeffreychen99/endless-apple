namespace Endless.Apple.Protocol;

/// <summary>Current raw41/45 supplies an attack pose, not a damage result.</summary>
public sealed record WorldNpcAttackMotion(int NpcId,int Direction)
{
    // Incoming-only internal ID: raw41 is absent from the older global table.
    // Keeping this distinct prevents colliding with another domain action.
    public const byte DomainAction=252;
    public static WorldNpcAttackMotion Parse(ReadOnlySpan<byte> packet)
    {
        // Current5142f1..51441b ->6385dc: NPC short, direction char.
        if(packet.Length!=5 || packet[0]!=DomainAction || packet[1]!=220)throw new InvalidDataException("Unsupported NPC attack motion.");
        var id=EoWire.Number(packet.Slice(2,2));var direction=EoWire.Number(packet.Slice(4,1));
        if(direction>3)throw new InvalidDataException("Invalid NPC attack direction.");return new(id,direction);
    }
}

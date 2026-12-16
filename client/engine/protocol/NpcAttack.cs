namespace Endless.Apple.Protocol;

/// <summary>Current 35/220 NPC attacks. Target kind 1 is a player, 2 another NPC.</summary>
public sealed record NpcAttack(int NpcId, int Direction, int TargetKind, int TargetId,
    int HealthPercent, bool Animate, int Damage, int Flags)
{
    public static IReadOnlyList<NpcAttack> Parse(ReadOnlySpan<byte> packet)
    {
        // Current 0x514a4e..0x5151dd: repeated 13-byte records, no delimiter.
        if (packet.Length < 15 || packet[0] != 35 || packet[1] != 220 || (packet.Length-2)%13 != 0
            || (packet.Length-2)/13 > 1024)
            throw new InvalidDataException("Invalid NPC attack batch.");
        var result = new List<NpcAttack>();
        for (var offset=2; offset<packet.Length; offset+=13)
        {
            var data = packet.Slice(offset,13);
            var id = EoWire.Number(data[..2]);
            var direction = EoWire.Number(data.Slice(2,1));
            var kind = EoWire.Number(data.Slice(3,1));
            var target = EoWire.Number(data.Slice(4,2));
            var health = EoWire.Number(data.Slice(6,1));
            var animate = EoWire.Number(data.Slice(7,1));
            var damage = EoWire.Number(data.Slice(8,4));
            var flags = EoWire.Number(data.Slice(12,1));
            // Current637c5c/637e5c compare the opaque NPC instance key directly,
            // including zero. Only player IDs require positive identity.
            // Current514f1a animates exactly value1; other encoded values still carry damage.
            // Current514c90/514fae accepts the full encoded health char.
            // NPC bar helper6382f8 clamps it; a value above100 is not a
            // reason to discard authoritative player/NPC damage in this batch.
            //514f1a..5150bb processes damage independently of facing.
            // Preserve the encoded visual operand; only mapped directions
            // may select mobile pose artwork.
            //514f5b/51503b branches only for kinds1/2; other valid kinds
            // skip target effects and continue the batch. They are not malformed
            // framing and cannot suppress a later known player's damage.
            if (kind==1 && target<=0 || damage < 0)
                throw new InvalidDataException($"Unsupported NPC attack fields: sourceValid={id>=0}, direction={direction}, kind={kind}, targetValid={kind==2 || target>0}, health={health}, animate={animate}.");
            result.Add(new(id,direction,kind,target,health,animate==1,damage,flags));
        }
        return result;
    }
}

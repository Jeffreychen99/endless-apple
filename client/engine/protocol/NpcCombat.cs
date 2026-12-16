namespace Endless.Apple.Protocol;

public sealed record NpcDamage(int NpcId, int HealthPercent, int Damage, int Flags, bool Killed);
public sealed record CombatHit(int Damage, long StartedMilliseconds, bool Critical, int? AttackerId = null)
{
    // NPC keys (including zero) are separate from player attacker IDs.
    [System.Text.Json.Serialization.JsonIgnore]
    public int? NpcSourceId {get;init;}
    public bool DisplayZero {get;init;}
    public bool KillingBlow {get;init;}
}

/// <summary>Current official 46/220 outcomes, adapted separately from the classic protocol.</summary>
public sealed record NpcCombat(int AttackerId, IReadOnlyList<NpcDamage> Outcomes)
{
    public static NpcCombat Parse(ReadOnlySpan<byte> packet)
    {
        // Current5138a0..513d30: attacker short, then nine-byte outcomes.
        //6382f8 clamps percent and637e84 starts death fading, matching opaque keys including zero.
        if (packet.Length < 4 || packet[0] != 46 || packet[1] != 220 || (packet.Length-4)%9 != 0)
            throw new InvalidDataException("Invalid NPC combat outcome batch.");
        if ((packet.Length-4)/9 > 1024) throw new InvalidDataException("Too many NPC combat outcomes.");
        var outcomes = new List<NpcDamage>();
        for (var offset=4; offset<packet.Length; offset+=9)
        {
            var id = EoWire.Number(packet.Slice(offset,2));
            var health = EoWire.Number(packet.Slice(offset+2,1));
            var damage = EoWire.Number(packet.Slice(offset+3,4));
            var flags = EoWire.Number(packet.Slice(offset+7,1));
            var killed = EoWire.Number(packet.Slice(offset+8,1));
            if (damage < 0)
                throw new InvalidDataException("Invalid NPC combat outcome.");
            outcomes.Add(new(id,Math.Clamp(health,0,100),damage,flags,killed>0));
        }
        return new(EoWire.Number(packet.Slice(2,2)),outcomes);
    }
}

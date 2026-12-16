namespace Endless.Apple.Protocol;

/// <summary>Current raw1/80 announces a player's skill preparation.</summary>
public sealed record WorldSkillChant(int PlayerId,int SkillId)
{
    public static WorldSkillChant Parse(ReadOnlySpan<byte> packet)
    {
        // Official525937..525aa6: actor short, ESF skill short.525a75
        // reads the skill's third string and passes it to player speech5b0f04.
        if(packet.Length!=6 || packet[0]!=1 || packet[1]!=59)throw new InvalidDataException("Unsupported skill chant.");
        var player=EoWire.Number(packet.Slice(2,2));var skill=EoWire.Number(packet.Slice(4,2));
        if(player==0 || skill==0)throw new InvalidDataException("Invalid skill chant identity.");
        return new(player,skill);
    }
}

namespace Endless.Apple.Protocol;

/// <summary>Current owned-skill roster; the second short is remaining seconds, not level.</summary>
public sealed record WorldSkill(int Id,int CooldownSeconds);
public sealed record WorldSkills(IReadOnlyList<WorldSkill> Entries,long ReceivedMilliseconds)
{
    public static WorldSkills Parse(ReadOnlySpan<byte> packet)
        =>Parse(packet,Environment.TickCount64);
    internal static WorldSkills Parse(ReadOnlySpan<byte> packet,long now)
    {
        if(packet.Length<2 || packet[0]!=241 || packet[1]!=103 || (packet.Length-2)%4!=0 || packet.Length>4098)
            throw new InvalidDataException("Unsupported skill roster.");
        var entries=new List<WorldSkill>();var ids=new HashSet<int>();
        var reader=new EoSpanReader(packet[2..]);
        while(reader.Remaining>0)
        {
            var id=reader.ReadNumber(2);
            var seconds=reader.ReadNumber(2);
            if(id==0 || !ids.Add(id))throw new InvalidDataException("Invalid skill identity.");
            entries.Add(new(id,seconds));
        }
        return new(entries.ToArray(),now);
    }
    public int RemainingMilliseconds(WorldSkill skill,long now)
        => (int)Math.Max(0,skill.CooldownSeconds*1000L-Math.Max(0,now-ReceivedMilliseconds));
    public int Remaining(WorldSkill skill,long now)=>(RemainingMilliseconds(skill,now)+999)/1000;
}

namespace Endless.Apple.Protocol;

public sealed record WorldPartyMember(int Key,int PlayerId,string Name)
{
    public bool IsLeader {get;init;}
    public int MapId {get;init;}
    public int Level {get;init;}
    public int HealthPercent {get;init;}
    public int ManaPercent {get;init;}
    internal bool SameIdentity(WorldPartyMember other)=>Key==other.Key && PlayerId==other.PlayerId &&
        Name==other.Name && IsLeader==other.IsLeader;
}
public sealed record WorldParty(IReadOnlyList<WorldPartyMember> Members)
{
    // Metadata deltas retain this token. Full membership receipts replace it,
    // preventing a stale confirmation from being reused after leave/rejoin.
    internal object ControlIdentity {get;init;}=new();
    internal bool SameMembers(WorldParty other)=>Members.Count==other.Members.Count &&
        Members.Zip(other.Members).All(pair=>pair.First.SameIdentity(pair.Second));
    internal static WorldPartyMember ReadMember(ReadOnlySpan<byte> data)
    {
        // Current5a3674 /52f642: numeric prefix11, followed by name.
        if(data.Length is <12 or >43)throw new InvalidDataException("Unsupported party member.");
        var key=EoWire.Number(data[..2]);var id=EoWire.Number(data.Slice(2,2));
        var packed=EoWire.Number(data.Slice(4,1));
        int map=EoWire.Number(data.Slice(5,2)),level=EoWire.Number(data.Slice(7,2));
        int health=EoWire.Number(data.Slice(9,1)),mana=EoWire.Number(data.Slice(10,1));
        if(id<=0)throw new InvalidDataException("Empty party identity.");
        // Current5a398e..5a39d4: low bit is leader, upper bits are separate metadata.
        return new(key,id,WorldChat.Text(data[11..],32)){IsLeader=(packed&1)!=0,MapId=map,Level=level,HealthPercent=health,ManaPercent=mana};
    }
    public static WorldParty Parse(ReadOnlySpan<byte> packet)
    {
        if(packet.Length<2 || packet[0] is not (16 or 241) || packet[1]!=225)throw new InvalidDataException("Unsupported party roster.");
        var rows=new List<WorldPartyMember>();var keys=new HashSet<int>();var players=new HashSet<int>();var rest=packet[2..];
        while(!rest.IsEmpty)
        {
            var end=rest.IndexOf((byte)255);if(end<0)end=rest.Length;
            if(end==0 && rest.Length==1)break;
            var member=ReadMember(rest[..end]);
            if(!keys.Add(member.Key) || !players.Add(member.PlayerId) || rows.Count==64)throw new InvalidDataException("Duplicate or oversized party roster.");
            rows.Add(member);rest=end==rest.Length?[]:rest[(end+1)..];
        }
        if(rows.Count(m=>m.IsLeader)>1)throw new InvalidDataException("Ambiguous party leader.");
        return new(rows.AsReadOnly());
    }
    internal static (int PlayerId,int Key,string Message) ReadChat(ReadOnlySpan<byte> packet)
    {
        if(packet.Length<8 || packet[0]!=36 || packet[1]!=200 || packet[6]!=255)throw new InvalidDataException("Unsupported party chat.");
        var id=EoWire.Number(packet.Slice(2,2));var key=EoWire.Number(packet.Slice(4,2));
        if(id<=0)throw new InvalidDataException("Empty party chat identity.");
        var text=packet[7..];if(!text.IsEmpty && text[^1]==255)text=text[..^1];
        return (id,key,WorldChat.Text(text));
    }
}

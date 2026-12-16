namespace Endless.Apple.Protocol;

public sealed record WorldSkillOffer(int SkillId,int RequiredQuest,int MinimumLevel,int ClassId,int Cost,
    IReadOnlyList<int> RequiredSkills,WorldAttributes MinimumAttributes);
public sealed record WorldSkillTrainer(int Context,IReadOnlyList<WorldSkillOffer> Offers)
{
    public string? Title {get;init;}
    public static WorldSkillTrainer Parse(ReadOnlySpan<byte> packet)
    {
        // 5298c8–529a18: context2 followed by the title, then a separate
        // FF-delimited field of 31-byte offers.
        if(packet.Length<5 || packet[0]!=36 || packet[1]!=103)throw new InvalidDataException("Unsupported trainer listing.");
        var rest=packet[2..];var end=rest.IndexOf((byte)255);
        if(end is <2 or >64)throw new InvalidDataException("Invalid trainer context.");
        var context=EoWire.Number(rest[..2]);
        var caption=rest[2..end];
        var title=caption.IsEmpty || caption.ContainsAnyInRange((byte)0,(byte)31) || caption.ContainsAnyInRange((byte)127,(byte)159)
            ?null:System.Text.Encoding.Latin1.GetString(caption);
        rest=rest[(end+1)..];end=rest.IndexOf((byte)255);
        if(end>=0){if(end!=rest.Length-1)throw new InvalidDataException("Unexpected trainer field.");rest=rest[..end];}
        if(rest.Length%31!=0 || rest.Length>31*1024)throw new InvalidDataException("Unsupported trainer offer layout.");
        ReadOnlySpan<byte> zeroDerived=[1,1,1,1,1,1,1,1,1,1,1,1,1,1,1];
        var offers=new List<WorldSkillOffer>();var ids=new HashSet<int>();
        while(!rest.IsEmpty)
        {
            var row=rest[..31];rest=rest[31..];
            var id=EoWire.Number(row[..2]);if(id==0 || !ids.Add(id))throw new InvalidDataException("Invalid offered skill.");
            var skills=new int[4];for(var i=0;i<4;i++)skills[i]=EoWire.Number(row.Slice(11+i*2,2));
            var attributes=WorldAttributes.Read(row.Slice(19,12),zeroDerived);
            offers.Add(new(id,EoWire.Number(row.Slice(2,2)),EoWire.Number(row.Slice(4,2)),EoWire.Number(row.Slice(6,1)),
                EoWire.Number(row.Slice(7,4)),skills,attributes));
        }
        return new(context,offers.ToArray()){Title=title};
    }
}
public sealed record WorldSkillLearned(int SkillId,int? Currency)
{
    public static WorldSkillLearned Parse(ReadOnlySpan<byte> packet)
    {
        // Official526c51..526f86: learned ID, optional absolute currency item1.
        if(packet.Length is not (4 or 8) || packet[0]!=20 || packet[1]!=103)throw new InvalidDataException("Unsupported skill-learning result.");
        var id=EoWire.Number(packet.Slice(2,2));if(id==0)throw new InvalidDataException("Empty learned skill.");
        return new(id,packet.Length==8?EoWire.Number(packet.Slice(4,4)):null);
    }
}

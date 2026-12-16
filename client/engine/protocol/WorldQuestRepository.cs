using System.Collections.ObjectModel;
namespace Endless.Apple.Protocol;

public readonly record struct QuestOfferGroups(int First,int Second);

/// <summary>Numeric quest repository with optional journal offer groups.</summary>
public sealed record WorldQuestRepository(IReadOnlyDictionary<int,int> Active,IReadOnlyList<int> Completed)
{
    public QuestOfferGroups? OfferGroups {get;init;}

    public static WorldQuestRepository Parse(ReadOnlySpan<byte> packet)
    {
        if(packet.Length<12 || packet[0] is not (241 or 244) || packet[1]!=57)throw new InvalidDataException("Unsupported quest repository.");
        var rest=packet[2..];
        // 6dafb8: raw 231/77 uses the fifth and sixth header chars as offer groups.
        for(var i=0;i<4;i++)Read(ref rest,1);
        var groups=new QuestOfferGroups(Read(ref rest,1),Read(ref rest,1));
        var count=Read(ref rest,2);if(count>200)throw new InvalidDataException("Too many active quests.");
        var active=new Dictionary<int,int>();
        for(var i=0;i<count;i++)
        {
            var id=Read(ref rest,2);var state=Read(ref rest,2);var requirement=Read(ref rest,1);
            if(id<=0 || !active.TryAdd(id,state))throw new InvalidDataException("Invalid active quest identity.");
            if(requirement>0){Read(ref rest,2);Read(ref rest,2);}
        }
        count=Read(ref rest,2);if(count>2048)throw new InvalidDataException("Too many completed quests.");
        var completed=new int[count];
        for(var i=0;i<count;i++){completed[i]=Read(ref rest,2);if(completed[i]<=0)throw new InvalidDataException("Invalid completed quest identity.");}
        if(!rest.IsEmpty)throw new InvalidDataException("Unexpected quest repository suffix.");
        return new(new ReadOnlyDictionary<int,int>(active),Array.AsReadOnly(completed))
            {OfferGroups=packet[0]==244?groups:null};
    }
    public WorldQuestRepository Update(WorldQuestUpdate update)
    {
        var active=Active.ToDictionary(p=>p.Key,p=>p.Value);var completed=Completed;
        if(update.Kind==QuestUpdateKind.State)
        {if(active.ContainsKey(update.QuestId))active[update.QuestId]=update.StateId!.Value;}
        else active.Remove(update.QuestId);
        if(update.Kind==QuestUpdateKind.Completed && completed.Count<2048)completed=Array.AsReadOnly(Completed.Append(update.QuestId).ToArray());
        return this with {Active=new ReadOnlyDictionary<int,int>(active),Completed=completed};
    }
    private static int Read(ref ReadOnlySpan<byte> rest,int width)
    {
        if(rest.Length<width)throw new InvalidDataException("Truncated quest repository.");
        var value=EoWire.Number(rest[..width]);rest=rest[width..];return value;
    }
}

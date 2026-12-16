namespace Endless.Apple.Protocol;

public enum QuestUpdateKind { State, Removed, Completed }

/// <summary>Current raw19/24/32 family78 journal events, independent of reward balances.</summary>
public sealed record WorldQuestUpdate(int QuestId,QuestUpdateKind Kind,int? StateId=null)
{
    public WorldQuestReward? Reward {get;init;}
    public static WorldQuestUpdate Parse(ReadOnlySpan<byte> packet)
    {
        // 58fbab updates the existing record's state through6d5b60.
        // 58feae removes through6d5b88;590155 additionally appends history
        // through6d595c. Their optional two ints feed a reward display only.
        if(packet.Length<4 || packet[1]!=57 || packet[0] is not (22 or 27 or 37))
            throw new InvalidDataException("Unsupported quest update.");
        var kind=packet[0] switch {22=>QuestUpdateKind.State,27=>QuestUpdateKind.Removed,_=>QuestUpdateKind.Completed};
        if(kind==QuestUpdateKind.State?packet.Length!=6:packet.Length is not (4 or 12))
            throw new InvalidDataException("Unsupported quest update variant.");
        var quest=EoWire.Number(packet.Slice(2,2));
        if(quest<=0)throw new InvalidDataException("Invalid quest update identity.");
        int? state=kind==QuestUpdateKind.State?EoWire.Number(packet.Slice(4,2)):null;
        if(packet.Length==12)
        {
            int xp=EoWire.Number(packet.Slice(4,4)),bonus=EoWire.Number(packet.Slice(8,4));
            if(xp>0 || bonus>0)return new(quest,kind,state){Reward=new(quest,xp,bonus)};
        }
        return new(quest,kind,state);
    }
}

public sealed record WorldQuestReward(int QuestId,int Experience,int Bonus);

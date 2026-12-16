namespace Endless.Apple.Protocol;

/// <summary>Official 21/231: absolute five-byte EXP, with a separate notification delta.</summary>
public sealed record WorldExperience(int Reason,long Total,int Award)
{
    public int? QuestId {get;init;}
    public string? Notification(Func<int,string?>? questName=null)
    {
        var name=QuestId is {} id?questName?.Invoke(id)??$"Quest {id}":null;
        if(Reason==3)return (name is null?"Quest completed":$"Quest completed: {name}")+(Award>0?$" · {Award:N0} EXP":"");
        if(Reason==2)return Award>0?$"Gained {Award:N0} EXP"+(name is null?" from a quest":$" from {name}"):(name is null?"Quest reward received":$"Quest reward: {name}");
        return Reason>0 && Award>0?$"Gained {Award:N0} EXP":null;
    }
    public static WorldExperience Parse(ReadOnlySpan<byte> packet)
    {
        // 0x510f4a..0x5111c3; 0x5b6be0 assigns total EXP, never adds the award.
        // Optional seven-byte notification context follows the twelve-byte core.
        if(packet.Length is not (14 or 21) || packet[0]!=21 || packet[1]!=231)
            throw new InvalidDataException("Unsupported experience update.");
        var reason=EoWire.Number(packet.Slice(2,1));
        var total=ReadTotal(packet.Slice(3,5));
        var award=EoWire.Number(packet.Slice(8,4));
        // The trailing core fields control the desktop notification, not the level.
        EoWire.Number(packet.Slice(12,1));EoWire.Number(packet.Slice(13,1));
        int? questId=null;
        if(packet.Length==21)
        {
            var context=EoWire.Number(packet.Slice(14,2));EoWire.Number(packet.Slice(16,3));EoWire.Number(packet.Slice(19,2));
            // Current511318 /51142a resolve this context through the explicit EQF quest ID.
            if(reason is 2 or 3 && context>0)questId=context;
        }
        return new(reason,total,award){QuestId=questId};
    }

    public static WorldExperience ParseInitial(ReadOnlySpan<byte> packet)
    {
        if(packet.Length!=7 || packet[0]!=2 || packet[1]!=232)
            throw new InvalidDataException("Unsupported initial experience update.");
        return new(0,ReadTotal(packet.Slice(2,5)),0);
    }
    internal static long ReadTotal(ReadOnlySpan<byte> digits)
    {
        long total=0,multiplier=1;var padded=false;
        foreach(var digit in digits)
        {
            if(digit==254){padded=true;multiplier*=253;continue;}
            if(digit is 0 or 255 || padded)throw new InvalidDataException("Invalid experience number.");
            total+=(digit-1)*multiplier;multiplier*=253;
        }
        return total;
    }
}

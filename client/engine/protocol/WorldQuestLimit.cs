namespace Endless.Apple.Protocol;

public enum QuestLimitKind { Daily,QuestDaily,Weekly,QuestWeekly,Overall,UnavailableToday }

/// <summary>Current39/78 refusals. No quest membership or reward is implied.</summary>
public sealed record WorldQuestLimit(QuestLimitKind Kind,int? QuestId=null)
{
    public int? DialogId=>Kind switch {QuestLimitKind.Daily=>183,QuestLimitKind.Weekly=>184,QuestLimitKind.Overall=>152,QuestLimitKind.UnavailableToday=>194,_=>null};
    public string Message(Func<int,string?>? dialogText=null,Func<int,string?>? questName=null,Func<int,int?>? repeatLimit=null)
    {
        if(DialogId is {} id && dialogText?.Invoke(id) is {Length:>0} text)return text;
        if(QuestId is {} quest)
        {
            var name=questName?.Invoke(quest);if(string.IsNullOrWhiteSpace(name))name=$"Quest {quest}";
            var period=Kind==QuestLimitKind.QuestDaily?"day":"week";
            var limit=repeatLimit?.Invoke(quest);
            return limit is {} count?$"{name}: repeat limit {count}x / {period}. Wait for the { (period=="day"?"daily":"weekly") } reset."
                :$"{name}: repeat limit reached. Wait for the {(period=="day"?"daily":"weekly")} reset.";
        }
        return Kind switch
        {
            QuestLimitKind.Daily=>"You cannot complete more daily quests today. Wait for the daily limit reset.",
            QuestLimitKind.Weekly=>"You cannot complete more weekly quests this week. Wait for the weekly limit reset.",
            QuestLimitKind.UnavailableToday=>"The selected quest is unavailable today. Please try again tomorrow.",
            _=>"You cannot complete any more quests today, please try again tomorrow."
        };
    }
    public static WorldQuestLimit Parse(ReadOnlySpan<byte> packet)
    {
        // Current59194f..591a66: raw26/78 mode2 shows EDS194. No quest ID
        // is supplied, so it cannot establish eligibility for a particular NPC.
        if(packet.Length==3 && packet[0]==31 && packet[1]==57 && EoWire.Number(packet.Slice(2,1))==2)
            return new(QuestLimitKind.UnavailableToday);
        // Current590a0c..5912a3: mode char; modes1/3 additionally read quest short.
        if(packet.Length<3 || packet[0]!=46 || packet[1]!=57)throw new InvalidDataException("Unsupported quest limit notice.");
        var mode=EoWire.Number(packet.Slice(2,1));
        if(mode>4 || packet.Length!=(mode is 1 or 3?5:3))throw new InvalidDataException("Unsupported quest limit variant.");
        int? quest=mode is 1 or 3?EoWire.Number(packet.Slice(3,2)):null;
        if(quest==0)throw new InvalidDataException("Invalid quest limit identity.");
        return new((QuestLimitKind)mode,quest);
    }
}

using System.Text;
using System.Text.Json.Serialization;
namespace Endless.Apple.Protocol;

/// <summary>Current raw20/78: quest short, presentation count short, style char, text.</summary>
public sealed record WorldQuestTaskNotice(int QuestId,int Count,int Style,[property:JsonIgnore]string Text)
{
    public bool Visible=>Count>0;
    public string Message(Func<int,string?>? questName=null)
    {
        var title=questName?.Invoke(QuestId);if(string.IsNullOrWhiteSpace(title))title=$"Quest {QuestId}";
        // Current784764..78489b: style0 appends the literal failed suffix;
        // style1 appends the same confirmed count on both sides of a slash.
        // Other styles have no established suffix. None proves a quest reward.
        var suffix=Style switch {0=>" (failed)",1=>$"   {Count}/{Count}",_=>""};
        return $"{title}\n{Text}{suffix}";
    }
    public WorldQuestTaskNotice ForCharacter(string? name,int? gender=null,string? className=null)=>this with {Text=WorldQuestText.ForCharacter(Text,name,gender,className)};
    public WorldQuestTaskNotice ForRequirements(WorldQuestEntry? requirement,Func<int,string?>? itemName,Func<int,string?>? npcName=null)=>
        requirement?.QuestId==QuestId?this with {Text=WorldQuestText.ForRequirements(Text,requirement.RequiredItemId,requirement.RequiredAmount,itemName,npcName)}:this;
    public override string ToString()=>$"Quest task notice {QuestId}, count {Count}, style {Style}";
    public static WorldQuestTaskNotice Parse(ReadOnlySpan<byte> packet)
    {
        // Current58fcf5..58fe9d removes exactly five numeric payload bytes,
        // expands syntax with this quest ID, then calls784448. Text is not FF-delimited.
        if(packet.Length is <8 or >1031 || packet[0]!=24 || packet[1]!=57)throw new InvalidDataException("Unsupported quest task notice.");
        var quest=EoWire.Number(packet.Slice(2,2));var count=EoWire.Number(packet.Slice(4,2));var style=EoWire.Number(packet.Slice(6,1));
        if(quest<=0)throw new InvalidDataException("Invalid quest task identity.");
        foreach(var b in packet[7..])if(b==255 || b<32 && b is not (9 or 10 or 13) || b is >=127 and <=159)throw new InvalidDataException("Invalid quest task text.");
        return new(quest,count,style,Encoding.Latin1.GetString(packet[7..]));
    }
}

using System.Text;

namespace Endless.Apple.Protocol;

public sealed record QuestTitle(int Id,string Title);
public sealed record QuestChoice(int Id,string Text);

/// <summary>Current 50/57 dialogue; tokens are supplied by the server and echoed unchanged.</summary>
public sealed record WorldQuestDialog(int NpcDefinitionId,int QuestId,int DialogId,int SessionId,int ContextId,
    IReadOnlyList<QuestTitle> Titles,IReadOnlyList<string> Pages,IReadOnlyList<QuestChoice> Choices)
{
    public WorldQuestDialog ForCharacter(string? name,int? gender=null,string? className=null)
    {
        if(string.IsNullOrWhiteSpace(name) && gender is not (0 or 1) && string.IsNullOrWhiteSpace(className))return this;
        string Expand(string text)=>WorldQuestText.ForCharacter(text,name,gender,className);
        return this with {Titles=Titles.Select(t=>t with {Title=Expand(t.Title)}).ToArray(),
            Pages=Pages.Select(Expand).ToArray(),Choices=Choices.Select(c=>c with {Text=Expand(c.Text)}).ToArray()};
    }
    public WorldQuestDialog ForRequirements(WorldQuestEntry? requirement,Func<int,string?>? itemName,Func<int,string?>? npcName=null)
    {
        if(requirement is null || requirement.QuestId!=QuestId || requirement.RequiredItemId<=0)return this;
        string Expand(string text)=>WorldQuestText.ForRequirements(text,requirement.RequiredItemId,requirement.RequiredAmount,itemName,npcName);
        return this with {Titles=Titles.Select(t=>t.Id==QuestId?t with {Title=Expand(t.Title)}:t).ToArray(),Pages=Pages.Select(Expand).ToArray(),Choices=Choices.Select(c=>c with {Text=Expand(c.Text)}).ToArray()};
    }
    public string Title(Func<int,string?> name)
    {
        var title=Titles.FirstOrDefault(t=>t.Id==QuestId)?.Title;
        return !string.IsNullOrWhiteSpace(title)?title:name(QuestId) ?? $"Quest {QuestId}";
    }
    public static WorldQuestDialog Parse(ReadOnlySpan<byte> packet)
    {
        // Official 0x58cf1c..0x58d8bd: FF header, counted title records,
        // then FF records prefixed by a short (1=text, 2=link + short ID).
        if(packet.Length<14 || packet[0]!=50 || packet[1]!=57)throw new InvalidDataException("Invalid quest dialogue.");
        var rest=packet[2..];
        var header=Take(ref rest);
        if(header.Length!=11)throw new InvalidDataException("Unsupported quest dialogue header.");
        var count=EoWire.Number(header[..1]);
        if(count>200)throw new InvalidDataException("Too many quest titles.");
        var fields=new int[5];
        for(var i=0;i<5;i++)fields[i]=EoWire.Number(header.Slice(1+i*2,2));
        var titles=new List<QuestTitle>();var pages=new List<string>();var choices=new List<QuestChoice>();
        for(var i=0;i<count;i++)
        {
            var entry=Take(ref rest,allowFinal:true);
            if(entry.Length<2)throw new InvalidDataException("Truncated quest title.");
            titles.Add(new(EoWire.Number(entry[..2]),Text(entry[2..])));
        }
        while(!rest.IsEmpty)
        {
            var entry=Take(ref rest,allowFinal:true);
            if(entry.Length==0 && rest.IsEmpty)break;
            if(entry.Length<2)throw new InvalidDataException("Truncated quest entry.");
            var kind=EoWire.Number(entry[..2]);
            if(kind==1)pages.Add(Text(entry[2..]));
            else if(kind==2 && entry.Length>=4)
            {
                var id=EoWire.Number(entry.Slice(2,2));
                if(id>252)throw new InvalidDataException("Quest choice exceeds one-byte range.");
                // Desktop 0x6d8138 appends each label and stores its reply ID by row.
                // Distinct labels may intentionally lead to the same server branch.
                choices.Add(new(id,Text(entry[4..])));
            }
            else throw new InvalidDataException("Unsupported quest entry.");
            if(pages.Count+choices.Count>100)throw new InvalidDataException("Too many dialogue entries.");
        }
        return new(fields[0],fields[1],fields[2],fields[3],fields[4],titles.AsReadOnly(),pages.AsReadOnly(),choices.AsReadOnly());
    }
    private static ReadOnlySpan<byte> Take(ref ReadOnlySpan<byte> rest,bool allowFinal=false)
    {
        var end=rest.IndexOf((byte)255);
        if(end<0)
        {
            if(!allowFinal)throw new InvalidDataException("Unterminated quest field.");
            var final=rest;rest=[];return final;
        }
        var value=rest[..end];rest=rest[(end+1)..];return value;
    }
    private static string Text(ReadOnlySpan<byte> bytes)
    {
        if(bytes.Length>8192)throw new InvalidDataException("Quest text too long.");
        var text=Encoding.Latin1.GetString(bytes);
        if(text.Any(c=>char.IsControl(c) && c is not '\n' and not '\r' and not '\t'))throw new InvalidDataException("Invalid quest text.");
        return text;
    }
}

using System.Text;

namespace Endless.Apple.Protocol;

public sealed record WorldQuestEntry(int QuestId,int StateId,string Text,int ProgressKind,int Current,int Target,
    int RequiredItemId,int RequiredAmount)
{
    public string DisplayText(Func<int,string> itemName,Func<int,string>? npcName=null,string? characterName=null,int? gender=null,string? className=null)
    {
        var text=WorldQuestText.ForCharacter(Text,characterName,gender,className);
        // Official41d3e5..41d95f resolves the active quest's item/NPC pair.
        return WorldQuestText.ForRequirements(text,RequiredItemId,RequiredAmount,itemName,npcName);
    }
}

/// <summary>Official 38/57 active journal page, decoded by 0x58e0fe and 0x6d3868.</summary>
public sealed record WorldQuestJournal(IReadOnlyList<WorldQuestEntry> Entries)
{
    // Use the server's active objective text, not ENF service type or guessed eligibility.
    public int? QuestForNpc(string? name)
    {
        if(string.IsNullOrWhiteSpace(name))return null;
        foreach(var entry in Entries)
        {
            var start=entry.Text.IndexOf(name,StringComparison.OrdinalIgnoreCase);
            if(start<0)continue;
            var end=start+name.Length;
            if((start==0 || !char.IsLetterOrDigit(entry.Text[start-1]))
                && (end==entry.Text.Length || !char.IsLetterOrDigit(entry.Text[end])))return entry.QuestId;
        }
        return null;
    }
    public static WorldQuestJournal Parse(ReadOnlySpan<byte> packet)
    {
        // Nine counters followed by two reserved bytes; the official handler removes
        // eleven bytes before parsing pairs of FF-delimited objective records.
        if(packet.Length<13 || packet[0]!=38 || packet[1]!=57 || EoWire.Number(packet.Slice(2,1))!=1)
            throw new InvalidDataException("Unsupported quest journal page.");
        var rest=packet[13..];var entries=new List<WorldQuestEntry>();
        while(!rest.IsEmpty)
        {
            var info=Take(ref rest);
            if(info.IsEmpty && rest.IsEmpty)break;
            var progress=Take(ref rest);
            if(info.Length<5 || progress.Length!=6)throw new InvalidDataException("Truncated quest journal entry.");
            var id=EoWire.Number(info[..2]);var state=EoWire.Number(info.Slice(2,2));
            var requirement=EoWire.Number(info.Slice(4,1));var offset=5;var item=0;var amount=0;
            if(requirement>0)
            {
                if(info.Length<9)throw new InvalidDataException("Truncated quest requirement.");
                item=EoWire.Number(info.Slice(5,2));amount=EoWire.Number(info.Slice(7,2));offset=9;
            }
            var text=Encoding.Latin1.GetString(info[offset..]);
            if(text.Length>8192 || text.Any(c=>char.IsControl(c) && c is not '\n' and not '\r' and not '\t'))
                throw new InvalidDataException("Invalid quest journal text.");
            entries.Add(new(id,state,text,EoWire.Number(progress[..2]),EoWire.Number(progress.Slice(2,2)),
                EoWire.Number(progress.Slice(4,2)),item,amount));
            if(entries.Count>200)throw new InvalidDataException("Too many quest entries.");
        }
        return new(entries.AsReadOnly());
    }
    private static ReadOnlySpan<byte> Take(ref ReadOnlySpan<byte> rest)
    {
        var end=rest.IndexOf((byte)255);
        // The official string splitter also permits a final unterminated record.
        if(end<0){var last=rest;rest=[];return last;}
        var value=rest[..end];rest=rest[(end+1)..];return value;
    }
}

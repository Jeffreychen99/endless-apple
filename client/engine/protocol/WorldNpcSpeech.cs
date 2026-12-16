namespace Endless.Apple.Protocol;

/// <summary>Current raw7/45 batches, raw42/45 single and raw45/78 quest NPC speech.</summary>
public sealed record WorldNpcSpeech(int NpcId,bool Log,[property:System.Text.Json.Serialization.JsonIgnore] string Message)
{
    public override string ToString()=>nameof(WorldNpcSpeech);
    public static IReadOnlyList<WorldNpcSpeech> Parse(ReadOnlySpan<byte> packet)
    {
        // Current58f038..58f197: UID short FF text, expanded with quest context−1;
        // 6386f4 receives log0. Its optional desktop type/preference log stays separate.
        if(packet.Length>=2 && packet[0]==53 && packet[1]==57)
        {
            if(packet.Length<5 || packet[4]!=255)throw new InvalidDataException("Unsupported quest NPC speech.");
            var id=EoWire.Number(packet.Slice(2,2));var text=packet[5..];
            if(!text.IsEmpty && text[^1]==255)text=text[..^1];
            return [new(id,false,text.Length==0?"":WorldChat.Text(text))];
        }
        // Official5151e3..515488. The text length counts bytes, not FF fields.
        if(packet.Length<2 || packet[0] is not (7 or 50) || packet[1]!=220)throw new InvalidDataException("Unsupported NPC speech.");
        // Official515801..5159ac: UID2, log char, raw text remainder.
        if(packet[0]==50)
        {
            if(packet.Length<5)throw new InvalidDataException("Truncated NPC speech.");
            var id=EoWire.Number(packet.Slice(2,2));var log=EoWire.Number(packet.Slice(4,1));
            return [new(id,log!=0,packet.Length==5?"":WorldChat.Text(packet[5..]))];
        }
        var result=new List<WorldNpcSpeech>();var rest=packet[2..];
        while(!rest.IsEmpty)
        {
            if(rest.Length<4 || result.Count==1024)throw new InvalidDataException("Truncated or oversized NPC speech.");
            var id=EoWire.Number(rest[..2]);var log=EoWire.Number(rest.Slice(2,1));var length=EoWire.Number(rest.Slice(3,1));rest=rest[4..];
            if(rest.Length<length)throw new InvalidDataException("Truncated NPC speech text.");
            var text=length==0?"":WorldChat.Text(rest[..length],252);rest=rest[length..];
            result.Add(new(id,log!=0,text));
        }
        return result.AsReadOnly();
    }
}

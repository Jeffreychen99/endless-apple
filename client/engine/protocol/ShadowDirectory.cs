namespace Endless.Apple.Protocol;

public enum ShadowList { Logs, Guides }
public sealed record ShadowEntry(int Id,string Text);
public sealed record ShadowRoster(ShadowList Kind,IReadOnlyList<ShadowEntry> Rows)
{
    internal static ShadowRoster Parse(ShadowList kind,ReadOnlySpan<byte> bytes)
    {
        int count=EoWire.Number(Field(ref bytes));
        if(count>500)throw new InvalidDataException("Too many guide entries.");
        var rows=new ShadowEntry[count];
        for(int i=0;i<count;i++)
        {
            var record=Field(ref bytes);
            if(record.Length!=5)throw new InvalidDataException("Invalid guide row.");
            if(kind==ShadowList.Guides)
            {
                int rank=EoWire.Number(record[..1]);
                int number=EoWire.Number(record.Slice(1,2));
                var name=Name(ref bytes);
                rows[i]=new(0,$"{name} · {(rank>1?"Guide":"Trial")} · {number}");
            }
            else
            {
                string name=Name(ref bytes),first=Name(ref bytes),second=Name(ref bytes);
                rows[i]=new(EoWire.Number(record[..2]),string.Join(" · ",new[]{name,first,second}.Where(s=>s.Length>0)));
            }
        }
        if(!bytes.IsEmpty)throw new InvalidDataException("Extra guide list fields.");
        return new(kind,Array.AsReadOnly(rows));
    }
    private static string Name(ref ReadOnlySpan<byte> bytes)
    {
        var field=Field(ref bytes);
        if(field.IsEmpty)return "";
        var name=WorldChat.Text(field,32);
        return char.ToUpperInvariant(name[0])+name[1..];
    }
    internal static ReadOnlySpan<byte> Field(ref ReadOnlySpan<byte> bytes)
    {
        var end=bytes.IndexOf((byte)255);
        if(end<0){var last=bytes;bytes=[];return last;}
        var value=bytes[..end];bytes=bytes[(end+1)..];return value;
    }
}

public sealed record ShadowLog(int Id,string Title,string Message,IReadOnlyList<string> Chat,IReadOnlyList<string> Global)
{
    internal static ShadowLog Parse(ReadOnlySpan<byte> bytes)
    {
        var header=ShadowRoster.Field(ref bytes);
        if(header.Length!=4)throw new InvalidDataException("Invalid guide log header.");
        int id=EoWire.Number(header[..2]),chat=EoWire.Number(header.Slice(2,1)),global=EoWire.Number(header.Slice(3,1));
        string Text(ref ReadOnlySpan<byte> data,int limit)
        {
            if(data.IsEmpty)throw new InvalidDataException("Incomplete guide log.");
            var value=ShadowRoster.Field(ref data);
            return value.IsEmpty?"":WorldChat.Text(value,limit);
        }
        string title=Text(ref bytes,100),name=Text(ref bytes,32),note=Text(ref bytes,2048);
        string[] Lines(int count,ref ReadOnlySpan<byte> data)
        {
            var result=new string[count];
            for(int i=0;i<count;i++)result[i]=$"{name}> {Text(ref data,512)}";
            return result;
        }
        var local=Lines(chat,ref bytes);
        var worldwide=Lines(global,ref bytes);
        return new(id,title,$"{note}> {name}",Array.AsReadOnly(local),Array.AsReadOnly(worldwide));
    }
}

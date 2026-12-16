using System.Text;
namespace Endless.Apple.Protocol;

public sealed record WorldBoardEntry(int Id,string Author,string Title);
public sealed record WorldBoard(int Context,int Permission,int Page,IReadOnlyList<WorldBoardEntry> Entries)
{
    public static WorldBoard Parse(ReadOnlySpan<byte> packet)
    {
        // Official54b260 removes context2/permission1 before6b4690 reads page1/count1.
        if(packet.Length<7 || packet[0]!=36 || packet[1]!=140)throw new InvalidDataException("Invalid notice board.");
        var count=EoWire.Number(packet.Slice(6,1));if(count>200)throw new InvalidDataException("Too many board entries.");
        var rest=packet[7..];var entries=new List<WorldBoardEntry>();var ids=new HashSet<int>();
        for(var i=0;i<count;i++)
        {
            var identity=Take(ref rest);if(identity.Length!=2)throw new InvalidDataException("Invalid board post identity.");
            var id=EoWire.Number(identity);var author=Text(Take(ref rest),32);var title=Text(Take(ref rest),200);
            if(id<=0 || !ids.Add(id))throw new InvalidDataException("Duplicate board post.");
            entries.Add(new(id,author,title));
        }
        if(!rest.IsEmpty)throw new InvalidDataException("Trailing board data.");
        return new(EoWire.Number(packet.Slice(2,2)),EoWire.Number(packet.Slice(4,1)),EoWire.Number(packet.Slice(5,1)),entries.AsReadOnly());
    }
    private static ReadOnlySpan<byte> Take(ref ReadOnlySpan<byte> rest)
    {var end=rest.IndexOf((byte)255);if(end<0)throw new InvalidDataException("Truncated board field.");var field=rest[..end];rest=rest[(end+1)..];return field;}
    internal static string Text(ReadOnlySpan<byte> bytes,int limit)
    {
        if(bytes.Length>limit)throw new InvalidDataException("Board text is too long.");
        var text=Encoding.Latin1.GetString(bytes);
        if(text.Any(c=>char.IsControl(c) && c is not ('\r' or '\n' or '\t')))throw new InvalidDataException("Invalid board text.");
        return text;
    }
}
public sealed record WorldBoardPost(int Id,string Text)
{
    public static WorldBoardPost Parse(ReadOnlySpan<byte> packet)
    {
        // Official54b48b ->6b4414: post short followed by body text.
        if(packet.Length<4 || packet[0]!=21 || packet[1]!=140)throw new InvalidDataException("Invalid board post.");
        return new(EoWire.Number(packet.Slice(2,2)),WorldBoard.Text(packet[4..],16000));
    }
}

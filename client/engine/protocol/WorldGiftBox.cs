using System.Text;

namespace Endless.Apple.Protocol;

public sealed record WorldGiftEntry(ItemDescriptor Item,int Amount,string Note,int OpaqueValue);
public sealed record WorldGiftBox(IReadOnlyList<WorldGiftEntry> Entries)
{
    public static WorldGiftBox Parse(ReadOnlySpan<byte> body)
    {
        var entries=new List<WorldGiftEntry>();var identities=new HashSet<ItemDescriptor>();
        while(!body.IsEmpty)
        {
            if(body.Length==1 && body[0]==255)break;
            if(body.Length<16 || entries.Count>=1024)throw new InvalidDataException("Unsupported Gift Box record.");
            var item=ItemDescriptor.Parse(body[..10]);var amount=EoWire.Number(body.Slice(10,3));
            var length=EoWire.Number(body.Slice(13,1));
            if(body.Length<16+length)throw new InvalidDataException("Truncated Gift Box note.");
            var note=Encoding.Latin1.GetString(body.Slice(14,length));var extra=EoWire.Number(body.Slice(14+length,2));
            if(item.ItemId<=0 || amount<=0 || note.Any(char.IsControl) || !identities.Add(item))throw new InvalidDataException("Invalid Gift Box entry.");
            entries.Add(new(item,amount,note,extra));body=body[(16+length)..];
        }
        return new(entries.AsReadOnly());
    }
}

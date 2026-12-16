using Endless.Apple.Protocol;

namespace Endless.Apple.World;

/// <summary>0.4.60+ ERF definitions are one-based. The map ordinal remains the packet ID.</summary>
internal sealed class ResourceCatalog
{
    private const int Size=7;
    private readonly byte[] records;
    internal ResourceCatalog(ReadOnlySpan<byte> data)
    {
        var rows=CurrentPubFormat.Records(data,"ERF"u8,61);
        if(rows.Length!=Size*EoWire.Number(data.Slice(7,2)))
            throw new InvalidDataException("Invalid resource publication length.");
        records=rows.ToArray();
    }

    internal static ResourceCatalog? Load(string root)
    {
        var path=Path.Combine(root,"data","pub","dat_res001.epf");
        return File.Exists(path)?new(File.ReadAllBytes(path)):null;
    }

    internal MapResource? Resolve(int reference,int id,int x,int y)
    {
        if(reference<=0 || reference>records.Length/Size)return null;
        var row=new EoSpanReader(records.AsSpan((reference-1)*Size,Size));
        row.Skip(2);
        // Normalize ERF wood and mineral kinds to the existing axe/pickaxe rules.
        var type=row.ReadNumber(1) switch {0=>0,1=>1,2=>5,3=>3,_=>-1};
        var capacity=row.ReadNumber(1);
        row.Skip(1);
        var item=row.ReadNumber(2);
        if(type<0 || item==0 || capacity==0)return null;
        return new(id,x,y,type){PublicationId=reference,Capacity=capacity,ItemId=item};
    }
}

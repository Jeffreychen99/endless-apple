namespace Endless.Apple.Protocol;

public enum ReferenceKind { Item=1,Npc=2,Shop=3 }
public sealed record ReferenceItem(int ItemId,int Value);
public sealed record ShopLocation(int Map,int X,int Y,string NpcName,string MapName);
public sealed record ReferenceResult(ReferenceKind Kind,int NpcId,string Shop,IReadOnlyList<ReferenceItem> Drops,
    IReadOnlyList<ReferenceItem> Shared,int Maps,int Spots,int Respawn,IReadOnlyList<ShopLocation> Locations,
    IReadOnlyList<ReferenceItem> Goods,IReadOnlyList<int> Crafts)
{
    private static string Label(ref EoSpanReader reader)
    {
        var label=reader.ReadLatin1(reader.ReadNumber(1));
        if(label.Any(char.IsControl))throw new InvalidDataException("Invalid lookup label.");
        return label;
    }
    private static ReferenceItem[] Items(ref EoSpanReader reader,int width,bool chance)
    {
        var rows=new ReferenceItem[reader.ReadNumber(1)];
        for(int i=0;i<rows.Length;i++)
        {
            int id=reader.ReadNumber(2),value=reader.ReadNumber(width);
            if(id<1 || (chance && value>10000))throw new InvalidDataException("Invalid lookup item.");
            rows[i]=new(id,value);
        }
        return rows;
    }
    internal static ReferenceResult Parse(ReadOnlySpan<byte> body,int npc)
    {
        var r=new EoSpanReader(body);
        var kind=(ReferenceKind)r.ReadNumber(1);
        ReferenceResult result;
        if(kind==ReferenceKind.Npc)
            result=new(kind,npc,"",Items(ref r,2,true),Items(ref r,2,true),r.ReadNumber(2),r.ReadNumber(2),r.ReadNumber(2),[],[],[]);
        else if(kind==ReferenceKind.Shop)
        {
            string shop=Label(ref r);var locations=new ShopLocation[r.ReadNumber(1)];
            for(int i=0;i<locations.Length;i++)
                locations[i]=new(r.ReadNumber(2),r.ReadNumber(1),r.ReadNumber(1),Label(ref r),Label(ref r));
            var goods=Items(ref r,3,false);var crafts=new int[r.ReadNumber(1)];
            for(int i=0;i<crafts.Length;i++)crafts[i]=r.ReadNumber(2);
            result=new(kind,0,shop,[],[],0,0,0,locations,goods,crafts);
        }
        else throw new InvalidDataException("Unexpected reference reply.");
        r.EnsureEnd();return result;
    }
}

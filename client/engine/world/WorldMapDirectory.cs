using Endless.Apple.Protocol;
namespace Endless.Apple.World;

// The map publication is an index. Reading a destination label does not require
// decoding an entire terrain map, and the index covers maps absent from disk.
public sealed class WorldMapDirectory
{
    private readonly Dictionary<int,string> names=[];
    public string? Name(int id)=>names.GetValueOrDefault(id);
    public static WorldMapDirectory Load(string root)
    {
        var directory=new WorldMapDirectory();
        foreach(var file in Directory.GetFiles(Path.Combine(root,"data","pub"),"dat_maps*.epf").Order(StringComparer.Ordinal))
        {
            var r=new EoSpanReader(CurrentPubFormat.Records(File.ReadAllBytes(file),"EMF"u8,56));
            while(r.Remaining>0)
            {
                string name=r.ReadLatin1(r.ReadNumber(1));int id=r.ReadNumber(2);
                r.Skip(2*r.ReadNumber(1));
                if(name.Length!=0)directory.names.TryAdd(id,name);
            }
        }
        return directory;
    }
}

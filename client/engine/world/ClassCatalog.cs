using Endless.Apple.Protocol;
namespace Endless.Apple.World;

public sealed class ClassCatalog
{
    private bool frozen;
    internal ClassCatalog Freeze(){frozen=true;return this;}
    private readonly List<string> names=[];
    private readonly List<int> parents=[];
    private readonly List<(int Training,int Knowledge)> progressCaps=[];
    public (int Training,int Knowledge)? ProgressCaps(int id)=>id>0 && id<=Count?progressCaps[id-1]:null;
    public int Count=>names.Count;
    public string? Find(int id)=>id>0 && id<=names.Count?names[id-1]:null;
    public bool Matches(int? actual,int required)
    {
        if(required==0)return true;
        // Official6d2968 walks the first ECF numeric byte (record+9).
        // Bound malformed/cyclic metadata rather than following it forever.
        for(var left=names.Count;left>0 && actual is >0 && actual<=names.Count;left--)
        {if(actual==required)return true;actual=parents[actual.Value-1];}
        return false;
    }
    public static ClassCatalog Load(string root)
    {
        var catalog=new ClassCatalog();
        foreach(var path in Directory.GetFiles(Path.Combine(root,"data","pub"),"dat_class*.epf").Order(StringComparer.Ordinal))
            catalog.Append(File.ReadAllBytes(path));
        return catalog;
    }
    public void Append(ReadOnlySpan<byte> data)
    {
        if(frozen)throw new InvalidOperationException("Shared asset catalogs are immutable.");
        // Current bundled ECF 0.4.58: length-prefixed name + 28-byte record.
        var records=CurrentPubFormat.Records(data,"ECF"u8,CurrentPubFormat.GameplayRevision(data));
        var parsed=new List<string>();var parsedParents=new List<int>();var caps=new List<(int,int)>();var reader=new EoSpanReader(records);
        while(reader.Remaining>0)
        {
            var length=reader.ReadNumber(1);
            if(length>50 || length+28>reader.Remaining)throw new InvalidDataException("Truncated class record.");
            parsed.Add(reader.ReadLatin1(length));
            var record=reader.ReadBytes(28);
            parsedParents.Add(EoWire.Number(record[..1]));
            caps.Add((EoWire.Number(record.Slice(12,2)),EoWire.Number(record.Slice(14,2))));
            if(names.Count+parsed.Count>252)throw new InvalidDataException("Too many classes.");
        }
        names.AddRange(parsed);parents.AddRange(parsedParents);progressCaps.AddRange(caps);
    }
}

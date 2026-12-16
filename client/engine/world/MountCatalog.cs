using Endless.Apple.Protocol;
namespace Endless.Apple.World;

public sealed record MountPlacement(int X,int Y,int RiderHeight);
/// <summary>Current EMM:13-byte envelope and three signed-offset chars per graphic.</summary>
public sealed class MountCatalog
{
    private readonly MountPlacement[] entries;
    private MountCatalog(MountPlacement[] entries)=>this.entries=entries;
    public MountPlacement? Find(int graphic)=>graphic>0 && graphic<=entries.Length?entries[graphic-1]:null;
    public static MountCatalog Load(string root)
    {
        var data=File.ReadAllBytes(Path.Combine(root,"data/meta/mdat_mounts001.epf"));
        var records=CurrentPubFormat.Records(data,"EMM"u8,6);var count=EoWire.Number(data.AsSpan(7,2));
        if(count>1024 || records.Length!=count*3)throw new InvalidDataException("Invalid mount metadata.");
        var rows=new MountPlacement[count];
        for(var i=0;i<count;i++)rows[i]=new(EoWire.Number(records.Slice(i*3,1))-120,EoWire.Number(records.Slice(i*3+1,1))-120,EoWire.Number(records.Slice(i*3+2,1))-120);
        return new(rows);
    }
}

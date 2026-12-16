using Endless.Apple.Protocol;
namespace Endless.Apple.World;

/// <summary>Original current EMN placement by graphic, not NPC definition.
/// Unlike classic JSON metadata, current records contain seven biased chars.</summary>
public sealed class NpcPlacementCatalog
{
    public readonly record struct Placement(int X,int Y,int AttackX,int AttackY);
    private readonly Placement[] entries;
    private NpcPlacementCatalog(Placement[] entries)=>this.entries=entries;
    public Placement Find(int graphic)=>graphic>0 && graphic<=entries.Length?entries[graphic-1]:new(0,16,0,0);
    public (int X,int Y) Offset(int graphic,int direction,bool attackContact=false)
    {
        var value=Find(graphic);var sign=direction is 2 or 3?-1:1;
        // Ground projection is the diamond center. Current6efa72..6efae9
        // uses the16px floor half-height minus original artwork's Y offset.
        return(sign*(value.X+(attackContact?value.AttackX:0)),16-value.Y+(attackContact?(direction is 1 or 2?1:-1)*value.AttackY:0));
    }
    public static NpcPlacementCatalog Load(string root)=>Parse(File.ReadAllBytes(Path.Combine(root,"data/meta/mdat_npcs001.epf")));
    internal static NpcPlacementCatalog Parse(ReadOnlySpan<byte> data)
    {
        var records=CurrentPubFormat.Records(data,"EMN"u8,6);var count=EoWire.Number(data.Slice(7,2));
        if(count is <1 or >1600 || records.Length!=count*7)throw new InvalidDataException("Invalid NPC placement metadata.");
        var entries=new Placement[count];
        for(var i=0;i<count;i++)
        {
            var row=records.Slice(i*7,7);
            // Validate the entire record, including fields not needed for body placement.
            for(var j=0;j<7;j++)if(row[j] is 0 or 255)throw new InvalidDataException("Invalid NPC placement coordinate.");
            entries[i]=new(EoWire.Number(row[..1])-120,EoWire.Number(row.Slice(1,1))-120,EoWire.Number(row.Slice(2,1))-120,EoWire.Number(row.Slice(3,1))-120);
        }
        return new(entries);
    }
}

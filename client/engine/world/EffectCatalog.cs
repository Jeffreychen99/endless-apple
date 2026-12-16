using Endless.Apple.Protocol;

namespace Endless.Apple.World;

public sealed record EffectFrame(int GraphicFrame,int X,int Y)
{
    // Preserve current EME operands without assigning unverified visual semantics.
    public int AuxiliaryA {get;init;}
    public int AuxiliaryB {get;init;}
    public int Mode {get;init;}
    public IReadOnlyList<int> ExtendedOperands {get;init;}=Array.Empty<int>();
}
public sealed record EffectLayer(int Mode,int Strength);
public sealed record EffectDefinition(int Graphic,int SheetFrames,int Repeats,bool Centered,int X,int Y,int Sound,
    IReadOnlyList<EffectLayer> Layers,IReadOnlyList<EffectFrame> Frames)
{
    public IReadOnlyList<int> AuxiliaryOperands {get;init;}=Array.Empty<int>();
    public long DurationMilliseconds=>(long)Frames.Count*Repeats*100;
    // Current main timer:5ms, effect update every20 ticks (40b4a5,6b2a02).
    public EffectFrame? FrameAt(long ageMilliseconds)
    {
        if(ageMilliseconds<0 || Frames.Count==0 || Repeats<=0)return null;
        var frame=ageMilliseconds/100;
        return frame<(long)Frames.Count*Repeats?Frames[(int)(frame%Frames.Count)]:null;
    }
}

/// <summary>Original current EME sheets/timeline; not classic hard-coded effect metadata.</summary>
public sealed class EffectCatalog
{
    private readonly IReadOnlyList<EffectDefinition> definitions;
    public static EffectCatalog Empty {get;}=new([]);
    private EffectCatalog(IReadOnlyList<EffectDefinition> definitions)=>this.definitions=definitions;
    public int Count=>definitions.Count;
    public EffectDefinition? Find(int id)=>id>=1 && id<=Count?definitions[id-1]:null;
    public static EffectCatalog Load(string root)
    {
        var path=Path.Combine(root,"data","meta","mdat_effects001.epf");
        if(!File.Exists(path))return Empty;
        if(new FileInfo(path).Length>1_048_576)throw new InvalidDataException("Effect metadata is too large.");
        return Parse(File.ReadAllBytes(path));
    }
    public static EffectCatalog Parse(ReadOnlySpan<byte> data)
    {
        // Current72b311..72b8c4:13-byte group header, then sequential IDs.
        if(data.Length is <13 or >1_048_576 || !data[..3].SequenceEqual("EME"u8) || data[10]!=5 || data[11]!=6)
            throw new InvalidDataException("Unsupported effect metadata.");
        var count=EoWire.Number(data.Slice(7,2));
        if(count is <1 or >1024)throw new InvalidDataException("Invalid effect count.");
        var rest=data[13..];var parsed=new List<EffectDefinition>(count);
        for(var id=1;id<=count;id++)
        {
            var graphic=Read(ref rest,2);var sheetFrames=Read(ref rest,1);var repeats=Read(ref rest,1);
            var centered=Read(ref rest,1)!=0;var x=Read(ref rest,2)-30000;var y=Read(ref rest,2)-30000;var sound=Read(ref rest,1);
            if(graphic<1 || sheetFrames<1)throw new InvalidDataException("Invalid effect sheet.");
            var layers=new EffectLayer[5];
            for(var layer=0;layer<5;layer++)layers[layer]=new(Read(ref rest,1),Read(ref rest,1));
            var auxiliary=ReadOperands(ref rest,8);
            var frameCount=Read(ref rest,1);var frames=new List<EffectFrame>();
            if(frameCount==0)for(var f=0;f<sheetFrames;f++)frames.Add(new(f,0,0));
            else for(var f=0;f<frameCount;f++)
            {
                var frame=Read(ref rest,2);var dx=Read(ref rest,2)-30000;var dy=Read(ref rest,2)-30000;
                var auxiliaryA=Read(ref rest,1);var auxiliaryB=Read(ref rest,1);var mode=Read(ref rest,1);
                var extended=mode>=2?ReadOperands(ref rest,6):Array.Empty<int>();
                if(frame>=sheetFrames)throw new InvalidDataException("Effect frame outside its sheet.");
                frames.Add(new(frame,dx,dy){AuxiliaryA=auxiliaryA,AuxiliaryB=auxiliaryB,Mode=mode,ExtendedOperands=extended});
            }
            parsed.Add(new(graphic,sheetFrames,repeats,centered,x,y,sound,Array.AsReadOnly(layers),frames.AsReadOnly()){AuxiliaryOperands=auxiliary});
        }
        if(!rest.IsEmpty)throw new InvalidDataException("Trailing effect metadata.");
        return new(parsed.AsReadOnly());
    }
    private static IReadOnlyList<int> ReadOperands(ref ReadOnlySpan<byte> rest,int count)
    {
        var values=new int[count];
        for(var field=0;field<count;field++)values[field]=Read(ref rest,1);
        return Array.AsReadOnly(values);
    }
    private static int Read(ref ReadOnlySpan<byte> rest,int width)
    {
        if(rest.Length<width)throw new InvalidDataException("Truncated effect metadata.");
        // The original table reader stops at FE. Keep this local to EME files;
        // network numeric validation remains strict.
        var value=0;var place=1;
        for(var i=0;i<width;i++)
        {var b=rest[i];if(b==254)break;if(b is 0 or 255)throw new InvalidDataException("Invalid effect number.");value+=(b-1)*place;place*=253;}
        rest=rest[width..];return value;
    }
}

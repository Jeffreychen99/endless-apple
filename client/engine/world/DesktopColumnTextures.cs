using System.Buffers.Binary;
namespace Endless.Apple.World;

/// <summary>Original static fog and moving column planes addressed by5c5a88.</summary>
internal sealed class DesktopColumnTextures
{
    internal readonly record struct Mask(int Width,int Height,ReadOnlyMemory<byte> Pixels);
    private readonly Dictionary<int,Mask> masks=[];
    private DesktopColumnTextures(){}
    internal static DesktopColumnTextures? Load(string? root)
    {
        if(root is null)return null;
        var path=Path.Combine(root,"data/meta/recharged-columns.bin");if(!File.Exists(path))return null;
        var bytes=File.ReadAllBytes(path);
        if(bytes.Length is <4 or >1024*1024 || !bytes.AsSpan(0,4).SequenceEqual("EOCM"u8))
            throw new InvalidDataException("Invalid official desktop column textures.");
        var result=new DesktopColumnTextures();var offset=4;
        while(offset<bytes.Length)
        {
            if(bytes.Length-offset<5)throw new InvalidDataException("Truncated desktop column header.");
            var kind=bytes[offset];var width=BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset+1));
            var height=BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset+3));offset+=5;
            if(kind is not (30 or 32 or 33 or 45 or 50 or 52 or 53) || width is 0 or >512 || height is 0 or >512 || width*height>bytes.Length-offset ||
                !result.masks.TryAdd(kind,new(width,height,bytes.AsMemory(offset,width*height))))
                throw new InvalidDataException("Invalid or duplicate desktop column texture.");
            offset+=width*height;
        }
        if(result.masks.Count!=7)throw new InvalidDataException("Missing official desktop column texture.");
        return result;
    }
    internal Mask For(int kind)=>masks[kind==51?50:kind];
    internal static bool Supports(int kind)=>kind is 30 or 32 or 33 or 45 or >=50 and <=53;
    internal static bool Scrolls(int kind)=>kind>=45;
    internal static (int Left,int Top) Origin(int kind,int width,int height)=>kind switch
    {
        30=>(-65,-156),
        32 or 33=>(-4-width/2,97-height),
        _=>(-4-width/2,-2-height)
    };
    internal static void Prepare(Mask mask,Span<byte> alpha,int kind,byte strength,int phase,double pulse,ref DesktopEffectRandom random)
    {
        var scrolling=Scrolls(kind);var source=mask.Pixels.Span;var multiplier=(float)(.01*strength);
        if(alpha.Length!=source.Length)throw new ArgumentException("Invalid desktop column plane.");
        for(var y=0;y<mask.Height;y++)
        {
            var row=y+phase;if(row>=mask.Height)row-=mask.Height;
            for(var x=0;x<mask.Width;x++)
            {
                var amount=(int)(source[row*mask.Width+x]*(double)multiplier);
                if(scrolling)
                {
                    if(y<20)amount=(int)(.05*y*amount);
                    if(random.Next()%5==0)amount=amount*3/5;
                }
                else
                {
                    if(random.Next()%10==0)amount=amount*8/9;
                    amount=(int)(amount-.05*pulse*amount);
                }
                alpha[y*mask.Width+x]=amount is >0 and <255?(byte)amount:(byte)0;
            }
        }
    }
}

internal sealed class DesktopColumnClock(ulong initialSeed,int kind=51):IDesktopEmitterState
{
    private int phase;
    private long? tick;
    internal DesktopColumnSplash? Splash {get;}=kind is 45 or 50?new(kind==50):null;
    public void Reset(){var random=new DesktopEffectRandom(initialSeed);phase=(int)(random.Next()%60);tick=null;Splash?.Reset();}
    internal int Advance(long now,int height)
    {
        var at=now/100;
        if(tick is {} previous && at<previous)Reset();
        if(tick!=at){phase=(phase+2)%height;tick=at;}
        return phase;
    }
}

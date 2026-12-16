namespace Endless.Apple.World;

/// <summary>Version-pinned original 828e28 texture and5bdf00 transpose.</summary>
internal sealed class DesktopNoiseTexture
{
    internal const int Width=240,Height=20,StorageHeight=40;
    private readonly byte[] values;
    private DesktopNoiseTexture(byte[] values)=>this.values=values;
    internal static DesktopNoiseTexture? Load(string? root)
    {
        var data=DesktopShaderData.Load(root,"recharged-shaders.bin","EONS"u8,Width,Height,StorageHeight);
        return data is null?null:new(data);
    }
    internal byte At(int x,int y,bool vertical)
    {
        // Preserve native single-subtraction row spill, but never read outside
        // the original bounded texture as the Windows pointer path can do.
        if(vertical && (uint)y>=Width)return 0;
        var index=vertical?x*Width+y:y*Width+x;
        return (uint)index<(uint)(values.Length-DesktopShaderData.HeaderLength)?values[DesktopShaderData.HeaderLength+index]:(byte)0;
    }
}

/// <summary>Independent60/61/62 record counters; viewport redraws never advance twice.</summary>
internal sealed class DesktopNoiseState(int kind,ulong initialSeed=0):IDesktopEmitterState
{
    private long? tick;
    private int phase,current,target;
    private ulong seed;
    public void Reset(){var random=new DesktopEffectRandom(initialSeed);phase=(int)(random.Next()%60);tick=null;current=target=0;seed=0;}
    internal void Prepare(DesktopNoiseTexture texture,Span<byte> alpha,int strength,long now,int speed,ref DesktopEffectRandom random)
    {
        var at=now/100;
        if(tick is {} previous && at<previous)Reset();
        if(tick!=at)
        {
            if(kind!=60)
            {
                if(current<target)current++;else if(current>target)current--;else target=(int)(random.Next()%70)+30;
            }
            phase+=kind==62?-speed:speed;
            if(phase>=DesktopNoiseTexture.Width)phase-=DesktopNoiseTexture.Width;
            if(phase<0)phase+=DesktopNoiseTexture.Width;
            seed=((ulong)random.Next()<<32)|random.Next();tick=at;
        }
        random=new DesktopEffectRandom(seed);
        DesktopNoisePlane.Prepare(texture,alpha,kind,strength,phase,current,ref random);
    }
}

internal static class DesktopNoisePlane
{
    internal static void Prepare(DesktopNoiseTexture texture,Span<byte> alpha,int kind,int strength,int phase,int current,ref DesktopEffectRandom random)
    {
        var vertical=kind!=60;var width=vertical?DesktopNoiseTexture.Height:DesktopNoiseTexture.Width;
        var height=vertical?DesktopNoiseTexture.Width:DesktopNoiseTexture.Height;
        var intensity=kind==60?unchecked((byte)strength):unchecked((byte)(int)(.01*current*strength));
        var multiplier=(float)(.01*intensity);
        if(alpha.Length!=width*height)throw new ArgumentException("Invalid native noise plane.");
        for(var y=0;y<height;y++)for(var x=0;x<width;x++)
        {
            var flow=(int)(random.Next()%20)+phase+(vertical?y:x);
            if(flow>=DesktopNoiseTexture.Width)flow-=DesktopNoiseTexture.Width;
            var sample=vertical?texture.At(x,flow,true):texture.At(flow,y,false);
            var amount=(int)(sample*(double)multiplier);
            var edge=vertical?y:x;
            if(edge<20)amount=(int)(.05*edge*amount);
            if(vertical && edge>220)amount=(int)(.05*(240-edge)*amount);
            alpha[y*width+x]=amount is >0 and <255?(byte)amount:(byte)0;
        }
    }
}

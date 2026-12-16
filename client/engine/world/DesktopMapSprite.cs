namespace Endless.Apple.World;

/// <summary>Atlas-backed 23/25 emitters, with the native painted-tick counters.</summary>
internal sealed class DesktopMapSprite(int kind,ulong initialSeed):IDesktopEmitterState
{
    internal readonly record struct Frame(int Phase,int Trails,int Opacity);
    private long? tick;
    private int phase,pause;
    private Frame? frame;
    internal static bool Supports(int kind)=>kind is 23 or 25;
    public void Reset()
    {
        var random=new DesktopEffectRandom(initialSeed);
        phase=(int)(random.Next()%60);pause=kind==23?(int)(random.Next()%200):1;
        tick=null;frame=null;
    }
    internal Frame? Prepare(byte strength,long now,ref DesktopEffectRandom random)
    {
        var at=now/100;
        if(tick is {} previous && at<previous)Reset();
        if(tick==at)return frame;
        tick=at;
        if(pause>0){pause--;return frame=null;}
        if(kind==23 && phase>200){phase=0;pause=70+(int)(random.Next()%100);}
        if(kind==25 && phase>160){phase=0;pause=1;}
        // Both original fades retain the float .02 multiplication until truncation.
        var opacity=(int)strength;
        if(phase<50)opacity=(int)(opacity*phase*(double).02f);
        if(kind==23)
        {
            if(phase>150)opacity=(int)(opacity*(200-phase)*(double).02f);
            frame=new(phase,0,unchecked((byte)opacity));phase+=10;
        }
        else
        {
            if(phase>100)opacity=(int)(opacity*(160-phase)*(double).02f);
            opacity=unchecked((byte)opacity);
            if(random.Next()%20==0)opacity>>=1;
            frame=new(phase,Math.Clamp((phase-120)/3,0,3),opacity);phase+=2;
        }
        return frame;
    }
    internal static void Draw(Raster target,Raster sheet,int kind,int left,int top,Frame frame,double scale)
    {
        if(frame.Opacity==0)return;
        if(kind==23)
        {
            // Original x87 value at5c33a4, rounded to binary64 for native math.
            var x=(int)(left-.6249999906867744*frame.Phase);
            RasterBlitter.Blit(target.Rgba,target.Width,target.Height,sheet,x,top+frame.Phase,73,114,0,38,
                opacity:frame.Opacity,scale:scale,effectBlend:4);
            return;
        }
        var sourceX=74+(frame.Trails/2)*45;var sourceY=38+(frame.Trails%2)*58;
        var y=top+frame.Phase+Math.Max(0,frame.Phase-100)*2;var opacity=frame.Opacity;
        for(var i=0;i<=frame.Trails && opacity>0;i++)
        {
            RasterBlitter.Blit(target.Rgba,target.Width,target.Height,sheet,left,y-i*10,43,57,sourceX,sourceY,
                opacity:opacity,scale:scale,effectBlend:4);
            opacity-=opacity>>2;
        }
    }
}

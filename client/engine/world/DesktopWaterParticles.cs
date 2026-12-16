using Endless.Apple.Protocol;
namespace Endless.Apple.World;

/// <summary>Five original 5c4ee8 splash slots, updated after the column shader.</summary>
internal sealed class DesktopColumnSplash(bool quick)
{
    private struct Drop {internal int X,Height,Cell,Offset,DrawCell;}
    private readonly Drop[] drops=new Drop[5];
    private int timer,interval,slot;
    private long? tick;
    internal void Reset(){Array.Clear(drops);timer=interval=slot=0;tick=null;}
    internal void Advance(int width,int height,long now,ref DesktopEffectRandom random)
    {
        var at=now/100;if(tick==at)return;if(tick is {} last && at<last)Reset();tick=at;
        if(++timer>=interval)
        {
            timer=0;interval=quick?4+(int)(random.Next()%7):5+(int)(random.Next()%12);
            var x=(int)(random.Next()%(uint)width);var cell=(int)(random.Next()%2);
            drops[slot]=new(){X=x<6 || x>12?20-x:x,Height=2,Cell=cell};slot=(slot+1)%drops.Length;
        }
        for(var i=0;i<drops.Length;i++)
        {
            ref var drop=ref drops[i];if(drop.Height==0)continue;
            drop.Height+=quick?4:3;
            if(drop.Height>(quick?50:height)){drop.Height=0;continue;}
            drop.Offset=quick?2-(int)(random.Next()%4):0;
            drop.DrawCell=drop.Cell+(quick?(random.Next()%2==0?3:2):0);
        }
    }
    internal void Draw(Raster target,Raster sheet,int left,int top,double scale)
    {
        foreach(var drop in drops)if(drop.Height!=0)
            RasterBlitter.Blit(target.Rgba,target.Width,target.Height,sheet,left+drop.X-6+drop.Offset,
                top+(quick?110:150)-drop.Height,7,9,drop.DrawCell*7,0,scale:scale,effectBlend:WorldEffectArtwork.NativeHalfBlend);
    }
}

/// <summary>Local55/59 rising drops and bubbles; distinct from screen-space weather.</summary>
internal sealed class DesktopWaterParticles(int kind):IDesktopEmitterState
{
    private struct Drop {internal int X,Height,Pop,Cap,Jitter;}
    private readonly Drop[] drops=new Drop[5];
    private int timer,interval,slot,burst;
    private long? tick;
    private bool Bubble=>kind==59;
    internal static bool Supports(int kind)=>kind is 55 or 59;
    public void Reset(){Array.Clear(drops);timer=interval=slot=burst=0;tick=null;}
    internal void Advance(long now,int x,int y,(int X,int Y)? listener,ICollection<WorldSoundCue>? sounds,ref DesktopEffectRandom random)
    {
        var at=now/100;if(tick==at)return;if(tick is {} last && at<last)Reset();tick=at;
        if(++timer>=interval)
        {
            timer=0;
            if(Bubble)
            {
                interval=60+(int)(random.Next()%180);burst=21;
                if(listener is {} p && Math.Abs((long)x-p.X)+Math.Abs((long)y-p.Y)<35)
                    Emit(116,(int)(random.Next()%14),x,y,listener,sounds);
            }
            else
            {
                interval=6+(int)(random.Next()%18);var position=random.Next()%4;
                Spawn(position<2?15:position==2?0:30,position<2?2:6+(int)(random.Next()%4),(int)(random.Next()%30));
                Emit(107,(int)(random.Next()%3),x,y,listener,sounds);
            }
        }
        if(Bubble && burst>0 && --burst%4==0 && random.Next()%3!=0)
            Spawn((int)(random.Next()%27),2+(int)(random.Next()%4),(int)(random.Next()%30));
        for(var i=0;i<drops.Length;i++)
        {
            ref var drop=ref drops[i];if(drop.Height==0)continue;
            drop.Height+=Bubble?4:2;
            if(drop.Pop==0){if(drop.Height>120-drop.Cap)drop.Pop=1;}
            else if(++drop.Pop>2)
            {
                drop.Height=0;
                if(!Bubble)Emit(108+(int)(random.Next()%2),(int)(random.Next()%3),x,y,listener,sounds);
            }
        }
        if(!Bubble)for(var i=0;i<drops.Length;i++)
        {
            ref var drop=ref drops[i];if(drop.Height!=0)drop.Jitter=random.Next()%5==0?1-(int)(random.Next()%3):0;
        }
    }
    private void Spawn(int x,int height,int cap)
    {drops[slot]=new(){X=x,Height=height,Cap=cap};slot=(slot+1)%drops.Length;}
    private static void Emit(int id,int pitch,int x,int y,(int X,int Y)? listener,ICollection<WorldSoundCue>? sounds)
    {
        if(sounds is null || listener is not {} player)return;
        var gain=WorldSoundCue.DistanceGain(x,y,player.X,player.Y);if(gain<=0)return;
        sounds.Add(new(id,gain){Bank=WorldSoundBank.Client,Frequency=pitch==0?0:22000+pitch*100});
    }
    internal void Draw(Raster target,Raster sheet,int left,int top,double scale)
    {
        foreach(var drop in drops)
        {
            if(drop.Height==0)continue;
            var cell=drop.Pop==0?drop.Height/40:drop.Pop+2;
            if(Bubble)
                RasterBlitter.Blit(target.Rgba,target.Width,target.Height,sheet,left+drop.X-30,top+110-drop.Height,
                    64,64,100,261+Math.Min(cell,2)*65,opacity:80-cell*10,scale:scale,effectBlend:5);
            else
                RasterBlitter.Blit(target.Rgba,target.Width,target.Height,sheet,left+drop.X-6+drop.Jitter,top+150-drop.Height,
                    18,18,106+cell*18,10,scale:scale,effectBlend:WorldEffectArtwork.NativeHalfBlend);
        }
    }
}

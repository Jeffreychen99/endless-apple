using Endless.Apple.Protocol;
namespace Endless.Apple.World;

/// <summary>World-anchored feedback from server outcomes; digits extracted from retained desktop sans_11px.</summary>
public static class CombatOverlay
{
    private static readonly int[][] Digits =
    [
        [0, 0, 0, 28, 34, 34, 34, 34, 34, 34, 34, 28, 0, 0, 0],
        [0, 0, 0, 8, 14, 8, 8, 8, 8, 8, 8, 8, 0, 0, 0],
        [0, 0, 0, 28, 34, 32, 32, 16, 8, 4, 2, 62, 0, 0, 0],
        [0, 0, 0, 28, 34, 32, 32, 24, 32, 32, 34, 28, 0, 0, 0],
        [0, 0, 0, 16, 24, 24, 20, 20, 18, 62, 16, 16, 0, 0, 0],
        [0, 0, 0, 62, 2, 2, 30, 34, 32, 32, 34, 28, 0, 0, 0],
        [0, 0, 0, 28, 34, 2, 2, 30, 34, 34, 34, 28, 0, 0, 0],
        [0, 0, 0, 62, 32, 16, 16, 8, 8, 4, 4, 4, 0, 0, 0],
        [0, 0, 0, 28, 34, 34, 34, 28, 34, 34, 34, 28, 0, 0, 0],
        [0, 0, 0, 28, 34, 34, 34, 60, 32, 32, 34, 28, 0, 0, 0],
    ];
    public static void Draw(Raster target,WorldNpc npc,int x,int top,long now,Raster? sprites=null)
    {
        if(npc.DeathOpacity(now)==0)return;
        Draw(target,npc.HealthPercent,npc.Hits,npc.DiedMilliseconds,x,top,now,sprites,npc.HealthBarUntilMilliseconds);
    }

    public static void Draw(Raster target,WorldActor actor,int x,int top,long now,Raster? sprites=null)
        => Draw(target,actor.HealthPercent,actor.Hits,null,x,top,now,sprites,actor.HealthBarUntilMilliseconds);

    private static void Draw(Raster target,int? healthPercent,IReadOnlyList<CombatHit> hits,long? diedMilliseconds,int x,int top,long now,Raster? sprites,long? healthBarUntil=null)
    {
        var showHealth=diedMilliseconds is null && (healthBarUntil is {} end?now<end:hits.Any(h=>now-h.StartedMilliseconds is >=0 and <4000));
        if(sprites is null && healthPercent is {} hp && showHealth)
        {
            Fill(target,x-21,top-9,42,6,40,27,16);
            Fill(target,x-20,top-8,40,4,145,117,66);
            Fill(target,x-19,top-7,38,2,62,36,28);
            Fill(target,x-19,top-7,38*Math.Clamp(hp,0,100)/100,2,200,52,38);
        }
        if(sprites is not null)
        {
            DrawOriginal(target,healthPercent,hits,showHealth,x,top,now,sprites);
            return;
        }
        var index=0;
        foreach(var hit in hits)
        {
            var age=now-hit.StartedMilliseconds;
            if(age<0 || age>=1200)continue;
            if(IsMiss(hit))
            {
                DrawMiss(target,x,top-24-(int)(age*20/1200)-index++*12);
                continue;
            }
            var text=hit.Damage.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var left=x-text.Length*6/2;
            var y=top-24-(int)(age*20/1200)-index++*12;
            foreach(var digit in text)
            {
                var rows=Digits[digit-'0'];
                for(int py=0;py<rows.Length;py++)for(int px=0;px<7;px++)
                    if((rows[py]&(1<<px))!=0) Fill(target,left+px-1,y+py-1,3,3,35,24,16);
                left+=6;
            }
            left=x-text.Length*6/2;
            foreach(var digit in text)
            {
                var rows=Digits[digit-'0'];
                for(int py=0;py<rows.Length;py++)for(int px=0;px<7;px++)
                    if((rows[py]&(1<<px))!=0) Fill(target,left+px,y+py,1,1,255,hit.Critical?180:240,hit.Critical?70:200);
                left+=6;
            }
        }
    }
    // Adapted from Ethan Moffat's HealthBarRenderer: gfx002/58,
    // 40x7 bar rows at y=28/35/42/49, 8x11 digits with nine-pixel advance.
    private static void DrawOriginal(Raster target,int? healthPercent,IReadOnlyList<CombatHit> hits,bool showHealth,int x,int top,long now,Raster sprites)
    {
        if(sprites.Width<162 || sprites.Height<56)return;
        if(healthPercent is {} hp && showHealth)
        {
            Copy(0,28,40,7,x-20,top-7);
            Copy(0,hp>=50?35:hp>=25?42:49,(int)Math.Round(Math.Clamp(hp,0,100)*.4),7,x-20,top-7);
        }
        var index=0;
        foreach(var hit in hits)
        {
            var age=now-hit.StartedMilliseconds;
            if(age<0 || age>=1200)continue;
            var y=top-21-(int)(age*4/1200)-index++*12;
            if(IsMiss(hit)){Copy(132,28,30,11,x-15,y);continue;}
            var text=hit.Damage.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var left=x-text.Length*9/2;
            foreach(var digit in text){Copy(40+(digit-'0')*9,28,8,11,left,y);left+=9;}
        }
        void Copy(int sx,int sy,int width,int height,int left,int topY)
        {
            for(var y=0;y<height;y++)for(var px=0;px<width;px++)
            {
                var dx=left+px;var dy=topY+y;
                if(dx<0 || dy<0 || dx>=target.Width || dy>=target.Height)continue;
                var source=((sy+y)*sprites.Width+sx+px)*4;
                if(sprites.Rgba[source+3]==0 || (sprites.Rgba[source]|sprites.Rgba[source+1]|sprites.Rgba[source+2])==0)continue;
                sprites.Rgba.AsSpan(source,4).CopyTo(target.Rgba.AsSpan((dy*target.Width+dx)*4,4));
            }
        }
    }
    // Current6f055f..6f05d5 selects MISS for an ordinary zero result.
    // Other result styles remain numeric; a critical zero is not relabeled.
    private static bool IsMiss(CombatHit hit)=>hit.Damage==0 && !hit.Critical && !hit.DisplayZero;
    private static readonly Lazy<Raster> missLabel=new(()=>
    {
        var font=DesktopPixelFont.Instance;
        var label=new Raster(font.Width("MISS"),font.LineHeight,new byte[font.Width("MISS")*font.LineHeight*4]);
        font.Draw(label,"MISS",0,0);return label;
    });
    private static void DrawMiss(Raster target,int center,int top)
    {
        var label=missLabel.Value;var left=center-label.Width/2;
        for(var y=0;y<label.Height;y++)for(var x=0;x<label.Width;x++)
            if(label.Rgba[(y*label.Width+x)*4+3]>0)Fill(target,left+x-1,top+y-1,3,3,35,24,16);
        for(var y=0;y<label.Height;y++)for(var x=0;x<label.Width;x++)
            if(label.Rgba[(y*label.Width+x)*4+3]>0)Fill(target,left+x,top+y,1,1,255,160,190);
    }
    private static void Fill(Raster target,int x,int y,int width,int height,int red,int green,int blue)
    {
        for(int yy=Math.Max(0,y);yy<Math.Min(target.Height,y+height);yy++)
            for(int xx=Math.Max(0,x);xx<Math.Min(target.Width,x+width);xx++)
            {var i=(yy*target.Width+xx)*4;target.Rgba[i]=(byte)red;target.Rgba[i+1]=(byte)green;target.Rgba[i+2]=(byte)blue;target.Rgba[i+3]=255;}
    }
}

using Endless.Apple.Protocol;

namespace Endless.Apple.World;

/// <summary>Current ambient field and two concentric entity-light ellipses.</summary>
internal static class ReferenceWorldLighting
{
    public static (int Bright,int Ambient) Range(WorldMap map,CutscenePresentation? scene)
    {
        if(map.LightMode==0)return (255,255);
        var range=scene?.LightRange??(map.BrightLight,map.AmbientLight);
        if(map.LightMode>=4 && scene?.LightRange is not null)
            return (Math.Clamp(range.Item1,0,250),Math.Clamp(range.Item2,0,250));
        if(map.LightMode>=4 && scene?.LightRange is null)
        {
            var phase=map.LightMode==5 && map.LightPhase==0?1:map.LightPhase;
            if(phase==0)return (255,255);
            if(phase is 1 or 3)return (range.Item1==0?225:255-(255-range.Item1)/2,
                range.Item2==0?190:255-(255-range.Item2)/2);
        }
        return (range.Item1==0?map.LightMode==1?225:180:Math.Clamp(range.Item1,0,250),
            range.Item2==0?map.LightMode==1?190:125:Math.Clamp(range.Item2,0,250));
    }

    public static void Apply(Raster image,WorldMap map,CutscenePresentation? scene,IReadOnlyList<(int X,int Y)> sources,double scale)
    {
        var (bright,ambient)=Range(map,scene);
        if(ambient==255)return;
        var pixels=image.Rgba;
        var length=checked(image.Width*image.Height);
        var field=System.Buffers.ArrayPool<byte>.Shared.Rent(length);
        try
        {
        field.AsSpan(0,length).Fill((byte)ambient);
        var strength=scene?.LightRange is not null?scene.Light:map.EntityLightPercent;
        var addition=(int)Math.Round((bright-ambient)*strength/100.0);
        var inner=Math.Clamp(ambient+addition,0,255);var outer=Math.Clamp(ambient+addition/2,0,255);
        // Original5ba168: outer radii100x50, inner ellipse76x32;
        // the outer half-strength field is shifted down seven pixels.
        foreach(var source in sources)
        {
            var cx=image.Width/2.0+(source.X-image.Width/2.0)*scale;
            var cy=image.Height/2.0+(source.Y-image.Height/2.0)*scale;
            var rx=100*scale;var ry=50*scale;
            for(var y=Math.Max(0,(int)Math.Floor(cy-ry));y<Math.Min(image.Height,(int)Math.Ceiling(cy+ry+7*scale));y++)
            for(var x=Math.Max(0,(int)Math.Floor(cx-rx));x<Math.Min(image.Width,(int)Math.Ceiling(cx+rx));x++)
            {
                var dx=(x-cx)/scale;var dy=(y-cy)/scale;
                var index=y*image.Width+x;
                if(dx*dx/(76*76)+dy*dy/(32*32)<=1)field[index]=(byte)Math.Max(field[index],inner);
                dy-=7;
                if(dx*dx/(100*100)+dy*dy/(50*50)<=1)field[index]=(byte)Math.Max(field[index],outer);
            }
        }
        for(var i=0;i<length;i++)
            if(field[i]<255)for(var channel=0;channel<3;channel++)pixels[i*4+channel]=(byte)(pixels[i*4+channel]*field[i]>>8);
        }
        finally{System.Buffers.ArrayPool<byte>.Shared.Return(field);}
    }
}

using System.Numerics;
using System.Runtime.InteropServices;
using Endless.Apple.Protocol;

namespace Endless.Apple.World;

/// <summary>Current ambient field and two concentric entity-light ellipses.</summary>
public static class WorldLighting
{
    public static (int Bright,int Ambient) Range(WorldMap map,CutscenePresentation? scene)
    {
        if(map.LightMode==0)return (255,255);
        var update=map.ServerLight;
        var range=scene?.LightRange??(update?.Bright??map.BrightLight,update?.Ambient??map.AmbientLight);
        if(map.LightMode>=4 && (scene?.LightRange is not null || update is {Ambient:not null,ApplyPhase:false}))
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

    public static void Apply(Raster image,WorldMap map,CutscenePresentation? scene,IReadOnlyList<(int X,int Y)> sources,double scale,(int Bright,int Ambient)? displayedRange=null)
    {
        ApplyCore(image,map,scene,sources,scale,displayedRange);
    }
    internal static void ApplyDesktop(Raster image,WorldMap map,CutscenePresentation? scene,
        IReadOnlyList<(int X,int Y)> sources,double scale,(int Bright,int Ambient) range,
        DesktopMapEffects effects,WorldCamera camera,int phase,long now,bool alternate,bool flicker=false)
        =>ApplyCore(image,map,scene,sources,scale,range,effects,camera,phase,now,alternate,flicker);
    private static void ApplyCore(Raster image,WorldMap map,CutscenePresentation? scene,
        IReadOnlyList<(int X,int Y)> sources,double scale,(int Bright,int Ambient)? displayedRange,
        DesktopMapEffects? effects=null,WorldCamera? camera=null,int phase=0,long now=0,bool alternate=false,bool flicker=false)
    {
        var (bright,ambient)=displayedRange??Range(map,scene);
        if(ambient==255)return;
        var pixels=image.Rgba;
        var length=checked(image.Width*image.Height);
        var field=System.Buffers.ArrayPool<byte>.Shared.Rent(length);
        try
        {
        field.AsSpan(0,length).Fill((byte)ambient);
        var strength=scene?.LightRange is not null?scene.Light:map.ServerLight?.EntityPercent??map.EntityLightPercent;
        var addition=(int)Math.Round((bright-ambient)*strength/100.0);
        var inner=Math.Clamp(ambient+addition,0,255);var outer=Math.Clamp(ambient+addition/2,0,255);
        // Original5ba168: outer radii100x50, inner ellipse76x32;
        // the outer half-strength field is shifted down seven pixels.
        foreach(var source in sources)
        {
            var cx=image.Width/2.0+(source.X-image.Width/2.0)*scale;
            var cy=image.Height/2.0+(source.Y-image.Height/2.0)*scale;
            var rx=100*scale;var ry=50*scale;
            var minX=Math.Max(0,(int)Math.Floor(cx-rx));var maxX=Math.Min(image.Width,(int)Math.Ceiling(cx+rx));
            for(var y=Math.Max(0,(int)Math.Floor(cy-ry));y<Math.Min(image.Height,(int)Math.Ceiling(cy+ry+7*scale));y++)
            {
                // Find each ellipse's contiguous row once. Boundary predicates
                // deliberately retain the original floating-point operation order.
                Row(y,76,32,0,inner);Row(y,100,50,7,outer);
            }
            void Row(int y,int radiusX,int radiusY,int shift,int value)
            {
                if(value<=ambient || minX>=maxX || !(scale>0))return;
                var dy=(y-cy)/scale-shift;var term=dy*dy/(radiusY*radiusY);
                if(term>1)return;
                var half=radiusX*scale*Math.Sqrt(1-term);
                var first=Math.Max(minX,(int)Math.Ceiling(cx-half));var last=Math.Min(maxX-1,(int)Math.Floor(cx+half));
                bool Inside(int x){var dx=(x-cx)/scale;return dx*dx/(radiusX*radiusX)+term<=1;}
                // sqrt is only an estimate: correct exact boundary inclusivity.
                while(first>minX && Inside(first-1))first--;
                while(first<maxX && !Inside(first))first++;
                while(last+1<maxX && Inside(last+1))last++;
                while(last>=first && !Inside(last))last--;
                if(first<=last)Raise(field.AsSpan(y*image.Width+first,last-first+1),(byte)value);
            }
        }
        if(effects is not null && camera is not null)
            effects.ApplyLights(field.AsSpan(0,length),image.Width,image.Height,map,camera,phase,bright,ambient,scale,now,alternate);
        if(flicker && BitConverter.IsLittleEndian)
        {
            var words=MemoryMarshal.Cast<byte,uint>(pixels.AsSpan(0,length*4));
            uint noise=unchecked((uint)(now/100)+1);
            for(int i=0;i<length;i++)
            {
                uint level=field[i];if(level==255)continue;
                noise=unchecked(noise*1664525u+1013904223u);
                words[i]=DesktopLightFlicker.Shade(words[i],level,(noise>>16)%5==0);
            }
        }
        else if(BitConverter.IsLittleEndian)
        {
            // Two independent16-bit lanes shade R/B together; G stays separate.
            // Each product fits its lane, and alpha is preserved exactly.
            var words=MemoryMarshal.Cast<byte,uint>(pixels.AsSpan(0,length*4));
            for(var i=0;i<length;i++)
            {
                uint level=field[i];if(level==255)continue;var pixel=words[i];
                words[i]=(pixel&0xff000000u)
                    |(((pixel&0x00ff00ffu)*level>>8)&0x00ff00ffu)
                    |(((pixel&0x0000ff00u)*level>>8)&0x0000ff00u);
            }
        }
        else for(var i=0;i<length;i++)
            if(field[i]<255)for(var channel=0;channel<3;channel++)pixels[i*4+channel]=(byte)(pixels[i*4+channel]*field[i]>>8);
        }
        finally{System.Buffers.ArrayPool<byte>.Shared.Return(field);}
    }
    internal static void Raise(Span<byte> row,byte value)
    {
        var i=0;
        if(Vector.IsHardwareAccelerated && row.Length>=Vector<byte>.Count)
        {
            var level=new Vector<byte>(value);
            for(;i<=row.Length-Vector<byte>.Count;i+=Vector<byte>.Count)
                Vector.Max(new Vector<byte>(row.Slice(i,Vector<byte>.Count)),level).CopyTo(row.Slice(i,Vector<byte>.Count));
        }
        for(;i<row.Length;i++)if(row[i]<value)row[i]=value;
    }

}

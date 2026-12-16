namespace Endless.Apple.World;

/// <summary>Original 5be878 map-emitter light mask; independent of entity lighting.</summary>
internal static class DesktopAmbientLightField
{
    private readonly record struct Run(int Y,int First,int Last,bool Inner);
    // Radius is a byte, clamped to250 before the alternating-frame increment.
    // Immutable masks are shared; the fixed252-entry table bounds their lifetime.
    private static readonly Run[]?[] masks=new Run[252][];
    private static readonly object gate=new();

    internal static void Apply(Span<byte> field,int width,int height,int x,int y,int radius,
        int strength,int bright,int ambient,bool alternate,double scale=1)
    {
        if(width<1 || height<1 || field.Length<checked(width*height))throw new ArgumentException("Invalid light field.");
        if((uint)radius>255 || (uint)strength>255 || (uint)bright>255 || (uint)ambient>255)
            throw new ArgumentOutOfRangeException(nameof(radius));
        if(!double.IsFinite(scale) || scale<=0)throw new ArgumentOutOfRangeException(nameof(scale));
        if(ambient==255)return;
        radius=Math.Min(radius,250)+(alternate?1:0);
        // The official multiplier is stored as a float before x87 multiplication
        // and truncation. Both resulting intensities wrap as unsigned bytes.
        var multiplier=(float)((bright-ambient)*.01);
        var addition=unchecked((byte)(int)(strength*(double)multiplier));
        var inner=unchecked((byte)(ambient+addition));
        var outer=unchecked((byte)(ambient+(addition>>1)));
        var runs=System.Threading.Volatile.Read(ref masks[radius]);
        if(runs is null)
        {
            lock(gate)
            {
                runs=masks[radius];
                if(runs is null){runs=Build(radius);System.Threading.Volatile.Write(ref masks[radius],runs);}
            }
        }
        if(scale!=1){ApplyScaled(field,width,height,x,y,runs,inner,outer,scale);return;}
        foreach(var run in runs)
        {
            var row=y+run.Y;
            // Original rejects the unshifted coordinate before applying+7.
            if(row<0 || row>=height)continue;
            if(!run.Inner)row+=7;
            if(row>=height)continue;
            var first=Math.Max(0,x+run.First);var last=Math.Min(width-1,x+run.Last);
            if(first<=last)WorldLighting.Raise(field.Slice(row*width+first,last-first+1),run.Inner?inner:outer);
        }
    }

    private static void ApplyScaled(Span<byte> field,int width,int height,int x,int y,Run[] runs,
        byte inner,byte outer,double scale)
    {
        // Project the original integer mask, including its18/24px inset and7px
        // outer shift. Scaling its radius alone changes the native geometry.
        var originX=width/2.0+(x-width/2.0)*scale;
        var originY=height/2.0+(y-height/2.0)*scale;
        foreach(var run in runs)
        {
            var shift=run.Inner?0:7;
            var firstY=Math.Max(0,(int)Math.Ceiling(originY+(run.Y+shift)*scale-.5));
            var lastY=Math.Min(height,(int)Math.Ceiling(originY+(run.Y+shift+1)*scale-.5));
            var firstX=Math.Max(0,(int)Math.Ceiling(originX+run.First*scale-.5));
            var lastX=Math.Min(width,(int)Math.Ceiling(originX+(run.Last+1)*scale-.5));
            if(firstX>=lastX || firstY>=lastY)continue;
            for(var row=firstY;row<lastY;row++)
            {
                // Native clipping tests the unshifted outer row first.
                var unshifted=row+.5-shift*scale;
                if(unshifted<0 || unshifted>=height)continue;
                WorldLighting.Raise(field.Slice(row*width+firstX,lastX-firstX),run.Inner?inner:outer);
            }
        }
    }

    private static Run[] Build(int radius)
    {
        var half=radius/2;var inset=half-18;var result=new List<Run>();
        for(var y=-half;y<=half;y++)
        {
            Add(false);Add(true);
            void Add(bool inner)
            {
                var start=int.MinValue;
                for(var x=-radius;x<=radius;x++)
                {
                    // Preserve signed32-bit overflow, including the original
                    // outer radius in the inner mask's vertical coefficient.
                    var inside=unchecked(x*x*half*half+y*y*radius*radius<=half*half*radius*radius)
                        && (!inner || unchecked(x*x*inset*inset+y*y*radius*radius<=inset*inset*(radius-24)*(radius-24)));
                    if(inside){if(start==int.MinValue)start=x;}
                    else if(start!=int.MinValue){result.Add(new(y,start,x-1,inner));start=int.MinValue;}
                }
                if(start!=int.MinValue)result.Add(new(y,start,radius,inner));
            }
        }
        return result.ToArray();
    }
}

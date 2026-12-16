namespace Endless.Apple.World;

/// <summary>Official5c2920/5c2d84 glow geometry. Separate from attached-skill emission.</summary>
internal sealed class DesktopGlowMask
{
    private const int Capacity=32;
    private static readonly object gate=new();
    private static readonly Dictionary<(int,int),DesktopGlowMask> cache=[];
    private static readonly Queue<(int,int)> order=[];
    internal int Diameter {get;}
    internal ReadOnlyMemory<byte> Alpha {get;}
    private DesktopGlowMask(int diameter,byte strength)
    {
        Diameter=diameter;var values=new byte[diameter*diameter];Alpha=values;
        var radius=diameter/2;if(radius==0)return;
        var intensity=(float)(strength*2.55);
        for(var y=0;y<diameter;y++)for(var x=0;x<diameter;x++)
        {
            // Original x87 helper stores distance to single precision, but
            // retains the subsequent ratio until the final truncation.
            var distance=(float)Math.Sqrt((x-radius)*(x-radius)+(y-radius)*(y-radius));
            if(distance<=radius)values[y*diameter+x]=unchecked((byte)(int)((radius-(double)distance)/radius*intensity));
        }
    }
    internal static DesktopGlowMask Get(int diameter,byte strength)
    {
        diameter=Math.Clamp(diameter,0,250);var key=(diameter,(int)strength);
        lock(gate)
        {
            if(cache.TryGetValue(key,out var found))return found;
            var created=new DesktopGlowMask(diameter,strength);
            if(cache.Count==Capacity)cache.Remove(order.Dequeue());
            cache.Add(key,created);order.Enqueue(key);return created;
        }
    }
    internal void Blend(Raster target,int left,int top,byte red,byte green,byte blue,double scale=1)
        =>BlendWithAlpha(target,left,top,red,green,blue,Alpha.Span,scale);
    internal void BlendWithAlpha(Raster target,int left,int top,byte red,byte green,byte blue,ReadOnlySpan<byte> alpha,double scale=1)
    {
        if(alpha.Length!=Diameter*Diameter)throw new ArgumentException("Invalid glow mask.");
        if(scale!=1){BlendScaled(target,left,top,red,green,blue,alpha,scale);return;}
        var firstX=Math.Max(0,-left);var lastX=Math.Min(Diameter,target.Width-left);
        var firstY=Math.Max(0,-top);var lastY=Math.Min(Diameter,target.Height-top);
        for(var y=firstY;y<lastY;y++)for(var x=firstX;x<lastX;x++)
        {
            var amount=alpha[y*Diameter+x];
            // Original5c234c excludes both endpoint values, including255.
            if(amount is 0 or 255)continue;
            var offset=((top+y)*target.Width+left+x)*4;
            target.Rgba[offset]=(byte)(target.Rgba[offset]+((red-target.Rgba[offset])*amount>>8));
            target.Rgba[offset+1]=(byte)(target.Rgba[offset+1]+((green-target.Rgba[offset+1])*amount>>8));
            target.Rgba[offset+2]=(byte)(target.Rgba[offset+2]+((blue-target.Rgba[offset+2])*amount>>8));
        }
    }
    private void BlendScaled(Raster target,int left,int top,byte red,byte green,byte blue,ReadOnlySpan<byte> alpha,double scale)
    {
        if(!double.IsFinite(scale) || scale<=0)throw new ArgumentOutOfRangeException(nameof(scale));
        var x0=target.Width/2.0+(left-target.Width/2.0)*scale;
        var y0=target.Height/2.0+(top-target.Height/2.0)*scale;
        var firstX=Math.Max(0,(int)Math.Floor(x0));var lastX=Math.Min(target.Width,(int)Math.Ceiling(x0+Diameter*scale));
        var firstY=Math.Max(0,(int)Math.Floor(y0));var lastY=Math.Min(target.Height,(int)Math.Ceiling(y0+Diameter*scale));
        for(var y=firstY;y<lastY;y++)
        {
            var sy=(int)Math.Floor((y+.5-y0)/scale);if((uint)sy>=(uint)Diameter)continue;
            for(var x=firstX;x<lastX;x++)
            {
                var sx=(int)Math.Floor((x+.5-x0)/scale);if((uint)sx>=(uint)Diameter)continue;
                var amount=alpha[sy*Diameter+sx];if(amount is 0 or 255)continue;
                var offset=(y*target.Width+x)*4;
                target.Rgba[offset]=(byte)(target.Rgba[offset]+((red-target.Rgba[offset])*amount>>8));
                target.Rgba[offset+1]=(byte)(target.Rgba[offset+1]+((green-target.Rgba[offset+1])*amount>>8));
                target.Rgba[offset+2]=(byte)(target.Rgba[offset+2]+((blue-target.Rgba[offset+2])*amount>>8));
            }
        }
    }

}

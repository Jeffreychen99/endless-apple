namespace Endless.Apple.World;

/// <summary>Nearest projected native alpha plane, using desktop endpoint/blend rules.</summary>
internal static class DesktopEffectPlane
{
    internal static bool Visible(Raster target,int left,int top,int width,int height,double scale)
    {
        var x=target.Width/2.0+(left-target.Width/2.0)*scale;
        var y=target.Height/2.0+(top-target.Height/2.0)*scale;
        return x<target.Width && y<target.Height && x+width*scale>0 && y+height*scale>0;
    }
    internal static void Blend(Raster target,int left,int top,int width,int height,ReadOnlySpan<byte> alpha,byte red,byte green,byte blue,double scale)
    {
        if(!double.IsFinite(scale) || scale<=0)throw new ArgumentOutOfRangeException(nameof(scale));
        var x0=target.Width/2.0+(left-target.Width/2.0)*scale;
        var y0=target.Height/2.0+(top-target.Height/2.0)*scale;
        var firstX=Math.Max(0,(int)Math.Floor(x0));var lastX=Math.Min(target.Width,(int)Math.Ceiling(x0+width*scale));
        var firstY=Math.Max(0,(int)Math.Floor(y0));var lastY=Math.Min(target.Height,(int)Math.Ceiling(y0+height*scale));
        for(var y=firstY;y<lastY;y++)
        {
            var sourceY=(int)Math.Floor((y+.5-y0)/scale);if((uint)sourceY>=(uint)height)continue;
            for(var x=firstX;x<lastX;x++)
            {
                var sourceX=(int)Math.Floor((x+.5-x0)/scale);if((uint)sourceX>=(uint)width)continue;
                var amount=alpha[sourceY*width+sourceX];if(amount is 0 or 255)continue;
                var at=(y*target.Width+x)*4;
                target.Rgba[at]=(byte)(target.Rgba[at]+((red-target.Rgba[at])*amount>>8));
                target.Rgba[at+1]=(byte)(target.Rgba[at+1]+((green-target.Rgba[at+1])*amount>>8));
                target.Rgba[at+2]=(byte)(target.Rgba[at+2]+((blue-target.Rgba[at+2])*amount>>8));
            }
        }
    }
}

using Endless.Apple.Protocol;

namespace Endless.Apple.World;

internal static partial class RasterBlitter
{
    // Per-sprite dispatch only. Keep sampling and blend arithmetic in the tight
    // loops rather than adding delegates/virtual calls or allocations per pixel.
    private static void BlitScaled(byte[] target,int width,int height,Raster sprite,int left,int top,
        int drawWidth,int drawHeight,int sourceX,int sourceY,bool flip,uint? colorKey,int opacity,
        WorldPicking? picking,int actorId,double scale,int effectBlend,ReadOnlySpan<uint> sourcePixels,
        Span<uint> targetPixels,uint rgbMask,uint alphaMask)
    {
        // Sample only destination pixels: even a large map stays within one bounded buffer.
        var x0=width/2.0+(left-width/2.0)*scale;var y0=height/2.0+(top-height/2.0)*scale;
        var visibleWidth=Math.Min(drawWidth,sprite.Width-sourceX);var visibleHeight=Math.Min(drawHeight,sprite.Height-sourceY);
        var firstX=Math.Max(0,(int)Math.Floor(x0));var lastX=Math.Min(width,(int)Math.Ceiling(x0+visibleWidth*scale));
        var firstY=Math.Max(0,(int)Math.Floor(y0));var lastY=Math.Min(height,(int)Math.Ceiling(y0+visibleHeight*scale));
        if(firstX>=lastX || firstY>=lastY)return;
        // Each column samples the same source X on every row. Compute that
        // division once per sprite column, preserving exact nearest-pixel rounding.
        var count=lastX-firstX;int[]? rented=null;
        Span<int> columns=count<=256?stackalloc int[count]:(rented=System.Buffers.ArrayPool<int>.Shared.Rent(count)).AsSpan(0,count);
        try
        {
            for(var column=0;column<count;column++)
            {
                var x=(int)Math.Floor((firstX+column+.5-x0)/scale);
                columns[column]=x<0 || x>=visibleWidth?-1:flip?drawWidth-1-x:x;
            }
            var plain=colorKey is null && picking is null && (effectBlend==1 || effectBlend==0 && opacity==255);
            for(var dy=firstY;dy<lastY;dy++)
            {
                var y=(int)Math.Floor((dy+.5-y0)/scale);if(y<0 || y>=visibleHeight)continue;
                var sourceRow=(y+sourceY)*sprite.Width+sourceX;var destRow=dy*width;
                // Terrain and ordinary scenery need neither blend nor picking.
                // Select that copy loop once per row instead of per pixel.
                if(plain)
                {
                    for(var column=0;column<count;column++)
                    {
                        var x=columns[column];if(x<0)continue;var pixel=sourcePixels[sourceRow+x];
                        if((pixel&alphaMask)!=0)targetPixels[destRow+firstX+column]=pixel;
                    }
                    continue;
                }
                for(var column=0;column<count;column++)
                {
                    var x=columns[column];if(x<0)continue;
                    var src=sourceRow+x;var pixel=sourcePixels[src];
                    if((pixel&alphaMask)==0 || colorKey is {} color && (pixel&rgbMask)==color)continue;
                    var dx=firstX+column;picking?.Set(dx,dy,actorId);var destination=destRow+dx;
                    if(effectBlend==1 || effectBlend==0 && opacity==255)targetPixels[destination]=pixel;
                    else if(effectBlend is >=2 and <=WorldEffectArtwork.NativeHalfBlend)for(var channel=0;channel<3;channel++)target[destination*4+channel]=WorldEffectArtwork.BlendChannel(sprite.Rgba[src*4+channel],target[destination*4+channel],effectBlend,opacity);
                    else for(var channel=0;channel<3;channel++)target[destination*4+channel]=(byte)((sprite.Rgba[src*4+channel]*opacity+target[destination*4+channel]*(255-opacity)+127)/255);
                }
            }
        }
        finally{if(rented is not null)System.Buffers.ArrayPool<int>.Shared.Return(rented);}
    }
}

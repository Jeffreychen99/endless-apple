using Endless.Apple.Protocol;
using System.Runtime.InteropServices;
namespace Endless.Apple.World;

/// <summary>Pixel sampling/blending shared by terrain, entities and portraits.</summary>
internal static partial class RasterBlitter
{
    internal static void Blit(byte[] target,int width,int height,Raster sprite,int left,int top,int drawWidth = 64,int drawHeight = 32,int sourceX = 0,int sourceY = 0,bool flip = false,int? colorKeyPixel = null,int opacity = 255,WorldPicking? picking = null,int actorId = 0,double scale=1,int effectBlend=0,int clipLeft=0,int clipTop=0,int clipRight=int.MaxValue,int clipBottom=int.MaxValue)
    {
        var sourcePixels=MemoryMarshal.Cast<byte,uint>(sprite.Rgba.AsSpan());
        var targetPixels=MemoryMarshal.Cast<byte,uint>(target.AsSpan());
        var rgbMask=BitConverter.IsLittleEndian?0x00ffffffu:0xffffff00u;
        var alphaMask=~rgbMask;
        uint? colorKey=colorKeyPixel is {} key && (uint)key<(uint)sourcePixels.Length?sourcePixels[key]&rgbMask:null;
        if(scale!=1)
        {
            BlitScaled(target,width,height,sprite,left,top,drawWidth,drawHeight,sourceX,sourceY,flip,colorKey,opacity,picking,actorId,scale,effectBlend,sourcePixels,targetPixels,rgbMask,alphaMask);
            return;
        }
        if (left >= width || top >= height || left+drawWidth <= 0 || top+drawHeight <= 0) return;
        // Terrain resources can contain animation frames horizontally; start with frame zero.
        var startX=Math.Max(0,Math.Max(0,clipLeft)-left);var endX=Math.Min(Math.Min(drawWidth,sprite.Width-sourceX),Math.Min(width,clipRight)-left);
        var startY=Math.Max(0,Math.Max(0,clipTop)-top);var endY=Math.Min(Math.Min(drawHeight,sprite.Height-sourceY),Math.Min(height,clipBottom)-top);
        for (var y = startY; y < endY; y++) for (var x = startX; x < endX; x++)
        {
            var dx = left+x; var dy = top+y;
            var src = (y+sourceY)*sprite.Width+sourceX+(flip ? drawWidth-1-x : x);var pixel=sourcePixels[src];
            if ((pixel&alphaMask)==0 || colorKey is {} color && (pixel&rgbMask)==color) continue;
            picking?.Set(dx,dy,actorId);
            var destination = dy*width+dx;
            if (effectBlend==1 || effectBlend==0 && opacity==255) targetPixels[destination]=pixel;
            else if(effectBlend is >=2 and <=WorldEffectArtwork.NativeHalfBlend)for(var channel=0;channel<3;channel++)target[destination*4+channel]=WorldEffectArtwork.BlendChannel(sprite.Rgba[src*4+channel],target[destination*4+channel],effectBlend,opacity);
            else
                for (var channel=0;channel<3;channel++)
                    target[destination*4+channel] = (byte)((sprite.Rgba[src*4+channel]*opacity+target[destination*4+channel]*(255-opacity)+127)/255);
        }
    }
}

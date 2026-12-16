using Endless.Apple.Protocol;
using System.Runtime.InteropServices;
namespace Endless.Apple.World;
using static RasterBlitter;
internal static class CharacterPortrait
{
    internal static Raster Render(WorldActor actor, WorldArtwork artwork,CharacterPose pose=CharacterPose.Standing,int frame=0)
    {
        const int width=100, height=110;
        var pixels=new byte[width*height*4];
        foreach (var layer in artwork.Poses.Get(actor,pose,frame))
        {
            var sprite = artwork.Archive(layer.Archive).OptionalBitmap(layer.Graphic);
            if (sprite == null) continue;
            var w=layer.Width ?? sprite.Width;
            var h=layer.Height ?? sprite.Height;
            var left=layer.Flip ? -layer.Left-w : layer.Left;
            Blit(pixels,width,height,sprite,width/2+left,30+layer.Top,w,h,
                layer.SourceX,layer.SourceY,layer.Flip,layer.Archive is 18 or 19 ? 32*sprite.Width+1 : null,layer.Opacity);
        }
        return new(width,height,pixels);
    }
}

using Endless.Apple.Protocol;
using static Endless.Apple.World.RasterBlitter;

namespace Endless.Apple.World;

internal static class ArenaBoundaryArtwork
{
    // 40db35..40dbdd: 64×32 cells, eight columns with one-pixel gutters.
    internal static void Draw(Raster target,Raster atlas,WorldCamera camera,IReadOnlyList<WorldArenaBoundary> tiles,WorldMap map,long now,double scale)
    {
        var tick=(int)(Math.Max(0,now)/100%20);
        int strength=tick<=9?140:140-5*tick;
        foreach(var tile in tiles)
        {
            if(tile.X>=map.Width || tile.Y>=map.Height)continue;
            var (x,y)=camera.Project(tile.X,tile.Y);
            var sx=1+tile.Graphic%8*65;var sy=1+tile.Graphic/8*33;
            if(sx+64>atlas.Width || sy+32>atlas.Height)continue;
            Blit(target.Rgba,target.Width,target.Height,atlas,x-32,y-16,64,32,sx,sy,
                colorKeyPixel:atlas.Width+1,opacity:strength,scale:scale,effectBlend:2);
        }
    }
}

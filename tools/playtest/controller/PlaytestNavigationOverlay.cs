using Endless.Apple.World;
namespace Endless.Apple.Playtest;

/// <summary>Read-only spectator markers, projected from the same scene as the frame.</summary>
public static class PlaytestNavigationOverlay
{
    public static void Draw(Raster image,WorldCamera camera,(int X,int Y)? destination)
    {
        if(destination is {} goal)Diamond(goal.X,goal.Y,244,194,73);
        void Diamond(int tx,int ty,byte r,byte g,byte b)
        {
            var (cx,cy)=camera.Project(tx,ty);
            for(var dx=-30;dx<=30;dx++)
            {
                var dy=(30-Math.Abs(dx))/2;
                for(var thickness=-1;thickness<=1;thickness++)
                {Pixel(cx+dx,cy-dy+thickness,r,g,b);Pixel(cx+dx,cy+dy+thickness,r,g,b);}
            }
        }
        void Pixel(int x,int y,byte r,byte g,byte b)
        {
            if(x<0 || y<0 || x>=image.Width || y>=image.Height)return;
            var offset=(y*image.Width+x)*4;
            image.Rgba[offset]=r;image.Rgba[offset+1]=g;image.Rgba[offset+2]=b;image.Rgba[offset+3]=255;
        }
    }
}

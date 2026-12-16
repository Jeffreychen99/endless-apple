namespace Endless.Apple.World;

/// <summary>A map-bounded inspection camera, detached from player movement until reset.</summary>
public sealed class CameraPan
{
    private double presentedX,presentedY;
    private int mapWidth,mapHeight;
    public (double X,double Y)? Center {get;private set;}
    public void Present(WorldCamera camera,int width,int height)
    {
        presentedX=camera.X;presentedY=camera.Y;mapWidth=width;mapHeight=height;
    }
    public void Drag(double renderedX,double renderedY)
    {
        if(!double.IsFinite(renderedX) || !double.IsFinite(renderedY) || mapWidth<1 || mapHeight<1)return;
        if(renderedX==0 && renderedY==0)return;
        var (x,y)=Center ?? (presentedX,presentedY);
        // Inverse 64×32 diamond projection. Every map tile remains reachable,
        // regardless of the player's position; genuine void outside the map stays visible.
        Center=(Math.Clamp(x-renderedX/64-renderedY/32,0,mapWidth-1),
            Math.Clamp(y+renderedX/64-renderedY/32,0,mapHeight-1));
    }
    public void Reset()=>Center=null;
    public void Retain(WorldCamera camera)
    {
        if(!double.IsFinite(camera.X) || !double.IsFinite(camera.Y) || mapWidth<1 || mapHeight<1)return;
        Center=(Math.Clamp(camera.X,0,mapWidth-1),Math.Clamp(camera.Y,0,mapHeight-1));
    }
}

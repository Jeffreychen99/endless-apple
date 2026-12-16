namespace Endless.Apple.World;

/// <summary>Conservative tile bounds for the existing64×32 projection and scaled floor sprites.</summary>
public readonly record struct TerrainWindow(int MinX,int MinY,int MaxX,int MaxY)
{
    public bool Empty=>MinX>MaxX || MinY>MaxY;
    public static TerrainWindow For(int mapWidth,int mapHeight,double centerX,double centerY,int width,int height,double scale)
    {
        if(mapWidth<=0 || mapHeight<=0)return new(0,0,-1,-1);
        if(!double.IsFinite(scale) || scale<=0 || !double.IsFinite(centerX) || !double.IsFinite(centerY))
            return new(0,0,mapWidth-1,mapHeight-1);
        // Invert the viewport corners using WorldView's dx/64 +dy/32 rule.
        // Two extra tiles cover the floor diamond and integer/nearest-pixel rounding.
        var reach=width/(128.0*scale)+height/(64.0*scale)+2;
        return new(
            (int)Math.Clamp(Math.Floor(centerX-reach),0,mapWidth),
            (int)Math.Clamp(Math.Floor(centerY-reach),0,mapHeight),
            (int)Math.Clamp(Math.Ceiling(centerX+reach),-1,mapWidth-1),
            (int)Math.Clamp(Math.Ceiling(centerY+reach),-1,mapHeight-1));
    }
}

namespace Endless.Apple.World;

/// <summary>A read-only scene view; scale affects drawing, never entity coordinates.</summary>
public sealed record WorldView(WorldCamera Camera,double Scale=1)
{
    public (double X,double Y) Project(double x,double y)=>Project(Camera,Scale,x,y);
    public static (double X,double Y) Project(WorldCamera camera,double scale,double x,double y)
        =>(camera.Width/2.0+((x-camera.X)-(y-camera.Y))*32*scale,
           camera.Height/2.0+((x-camera.X)+(y-camera.Y))*16*scale);
    public (double X,double Y) TileAt(double x,double y)=>TileAt(Camera,Scale,x,y);
    public static (double X,double Y) TileAt(WorldCamera camera,double scale,double x,double y)
    {
        var dx=(x-camera.Width/2.0)/scale;var dy=(y-camera.Height/2.0)/scale;
        return(camera.X+dx/64+dy/32,camera.Y-dx/64+dy/32);
    }
    public WorldView Pan(double dx,double dy)
        =>new(new WorldCamera(Camera.X-dx/(64*Scale)-dy/(32*Scale),Camera.Y+dx/(64*Scale)-dy/(32*Scale),Camera.Width,Camera.Height),Scale);
    public WorldView ZoomAt(double scale,double x,double y)
    {
        if(!double.IsFinite(scale) || scale<=0)throw new ArgumentOutOfRangeException(nameof(scale));
        var before=TileAt(x,y);var after=(this with {Scale=scale}).TileAt(x,y);
        return new(new WorldCamera(Camera.X+before.X-after.X,Camera.Y+before.Y-after.Y,Camera.Width,Camera.Height),scale);
    }
}

/// <summary>A bounded viewport centered on a world tile.</summary>
public sealed record WorldCamera
{
    public double X { get; }
    public double Y { get; }
    public int Width { get; }
    public int Height { get; }
    public (int X, int Y) Project(double x, double y)
        => ((int)(Width/2.0+((x-X)-(y-Y))*32), (int)(Height/2.0+((x-X)+(y-Y))*16));
    public (int X,int Y) TileAt(double screenX,double screenY)
    {
        var dx=(screenX-Width/2.0)/32;var dy=(screenY-Height/2.0)/16;
        return ((int)Math.Floor(X+(dx+dy)/2+.5),(int)Math.Floor(Y+(dy-dx)/2+.5));
    }

    public WorldCamera(double x, double y, int width = 640, int height = 480)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y) || width is < 1 or > 2048 || height is < 1 or > 1536)
            throw new ArgumentOutOfRangeException(nameof(width), "Invalid world viewport.");
        X = x; Y = y; Width = width; Height = height;
    }
}

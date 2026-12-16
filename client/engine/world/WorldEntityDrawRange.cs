namespace Endless.Apple.World;

/// <summary>Local presentation budget, independent of server visibility and gameplay state.</summary>
public readonly record struct WorldEntityDrawRange(double X,double Y,int Radius)
{
    public const int DefaultRadius=18;
    public bool ExtendsBeyond(WorldCamera camera,double scale)
    {
        var center=WorldView.Project(camera,scale,X,Y);
        var dx=Math.Max(Math.Abs(center.X),Math.Abs(camera.Width-center.X))/(32*scale*Math.Sqrt(2));
        var dy=Math.Max(Math.Abs(center.Y),Math.Abs(camera.Height-center.Y))/(16*scale*Math.Sqrt(2));
        return dx*dx+dy*dy>Radius*Radius;
    }
    public bool Contains(double x,double y){var dx=x-X;var dy=y-Y;return dx*dx+dy*dy<=Radius*Radius;}
}

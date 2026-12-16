namespace Endless.Apple.World;

/// <summary>Bounded unit-scale radial geometry shared by otherwise independent emissions.</summary>
internal sealed class RadialEmissionMask
{
    private const int Capacity=8;
    private static readonly object gate=new();
    private static readonly Dictionary<int,RadialEmissionMask> entries=[];
    private static readonly Queue<int> order=[];
    internal int Extent {get;}
    internal int Width=>Extent*2;
    internal double[] Values {get;}
    private RadialEmissionMask(int diameter)
    {
        var radius=diameter/2.0;Extent=(int)Math.Ceiling(radius);Values=new double[Width*Width];
        for(var y=-Extent;y<Extent;y++)for(var x=-Extent;x<Extent;x++)
            Values[(y+Extent)*Width+x+Extent]=Math.Max(0,1-Math.Sqrt((double)x*x+(double)y*y)/radius);
    }
    internal static RadialEmissionMask Get(int diameter)
    {
        lock(gate)
        {
            if(entries.TryGetValue(diameter,out var found))return found;
            var created=new RadialEmissionMask(diameter);
            if(entries.Count==Capacity)entries.Remove(order.Dequeue());
            entries.Add(diameter,created);order.Enqueue(diameter);return created;
        }
    }
}

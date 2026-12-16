namespace Endless.Apple.Playtest;

/// <summary>Per-approach soft costs. Live occupancy remains the caller's responsibility.</summary>
public sealed class PlaytestMiningRoute
{
    private (int X,int Y)[] threats=[];
    private readonly Dictionary<(int X,int Y),int> visits=new();
    public void Begin(IEnumerable<(int X,int Y)> positions){threats=positions.ToArray();visits.Clear();}
    public void Depart(int x,int y)=>visits[(x,y)]=Math.Min(8,visits.GetValueOrDefault((x,y))+1);
    public int Cost(int x,int y)=>threats.Sum(n=>Math.Max(0,7-Math.Abs(n.X-x)-Math.Abs(n.Y-y))*8)
        +visits.GetValueOrDefault((x,y))*8;

    public static int? NextDirection(int width,int height,int x,int y,int targetX,int targetY,
        Func<int,int,int,int,bool> canStep,Func<int,int,int> exposure,
        IReadOnlyList<(int X,int Y)> guards,out int filteredTiles)
    {
        var safety=new Dictionary<(int X,int Y),bool>();
        bool Walkable(int fx,int fy,int tx,int ty)
        {
            if(!canStep(fx,fy,tx,ty))return false;
            if(!safety.TryGetValue((tx,ty),out var safe))
            {
                var nearby=guards.Count(g=>Math.Abs(g.X-tx)+Math.Abs(g.Y-ty)<=8);
                safe=nearby==0 || PlaytestMiningEscape.HasRoom(width,height,tx,ty,nearby>=2?3:2,canStep);
                safety[(tx,ty)]=safe;
            }
            return safe;
        }
        // Plan through the same escape-capable tiles we will actually enter.
        // Filtering only the first step allows a plan to lead into a rejected
        // choke, reverse out, then choose the same unusable route again.
        var direction=PlaytestRoute.NextDirection(width,height,x,y,targetX,targetY,Walkable,exposure);
        filteredTiles=safety.Count(p=>!p.Value);
        return direction;
    }
}

using Endless.Apple.World;

namespace Endless.Apple.Playtest;

public static class PlaytestKiting
{
    public static int? BowRange(int weaponId) => weaponId switch { 1117 or 1124 => 2, 1123 => 3, _ => null };

    public static bool OtherThreatNear(int x,int y,IEnumerable<(int X,int Y)> threats,int radius=2)
        => threats.Any(n=>Math.Abs(n.X-x)+Math.Abs(n.Y-y)<=radius);
    private static int NearbyPressure(int x,int y,IEnumerable<(int X,int Y)> threats)
        => threats.Sum(n=>Math.Max(0,7-Math.Abs(n.X-x)-Math.Abs(n.Y-y)));

    public static bool CanFire(int dx,int dy,int range,bool kite)
        =>(dx==0 || dy==0) && Math.Abs(dx)+Math.Abs(dy)>=(kite?2:1)
            && Math.Abs(dx)+Math.Abs(dy)<=range;
    public static bool HasRoom(int x,int y,Func<int,int,int,int,bool> canStep)
        => new[]{(x,y+1),(x-1,y),(x,y-1),(x+1,y)}
            .Count(n=>canStep(x,y,n.Item1,n.Item2))>=2;
    // Reuse shared path search/collision. Never enter the target's melee ring;
    // an adjacent starting position may leave it toward a ranged attack tile.
    public static int? SeparationStep(int width,int height,int x,int y,int tx,int ty,
        IReadOnlyList<(int X,int Y)> others,Func<int,int,int,int,bool> canStep,
        Func<int,int,bool> canStay)
    {
        var threats=others.Append((X:tx,Y:ty)).ToArray();
        return Enumerable.Range(0,4)
            .Select(d=>new {Direction=d,X=x+(d==1?-1:d==3?1:0),Y=y+(d==2?-1:d==0?1:0)})
            .Where(n=>n.X>=0 && n.Y>=0 && n.X<width && n.Y<height
                && Math.Abs(n.X-tx)+Math.Abs(n.Y-ty)>=2
                && !OtherThreatNear(n.X,n.Y,others)
                && canStep(x,y,n.X,n.Y) && canStay(n.X,n.Y))
            .OrderBy(n=>NearbyPressure(n.X,n.Y,others))
            .ThenByDescending(n=>threats.Min(t=>Math.Abs(n.X-t.X)+Math.Abs(n.Y-t.Y)))
            .ThenByDescending(n=>threats.Sum(t=>Math.Min(8,Math.Abs(n.X-t.X)+Math.Abs(n.Y-t.Y))))
            .Select(n=>(int?)n.Direction).FirstOrDefault();
    }

    public static int? Direction(int width,int height,int x,int y,int tx,int ty,
        Func<int,int,int,int,bool> canStep)
        => Approach(width,height,x,y,tx,ty,canStep)?.Direction;

    public static WorldPathResult? Approach(int width,int height,int x,int y,int tx,int ty,
        Func<int,int,int,int,bool> canStep,int targetId=0,Func<int,int,bool>? canStay=null,int range=2,
        IReadOnlyList<(int X,int Y)>? nearbyThreats=null)
    {
        var goals=new[]{(targetId,tx-range,ty),(targetId,tx+range,ty),(targetId,tx,ty-range),(targetId,tx,ty+range)}
            .Where(g=>g.Item2>=0 && g.Item3>=0 && g.Item2<width && g.Item3<height
                && (canStay is null || canStay(g.Item2,g.Item3))).ToArray();
        bool Step(int fx,int fy,int nx,int ny)=>Math.Abs(nx-tx)+Math.Abs(ny-ty)>=2 && canStep(fx,fy,nx,ny);
        if(nearbyThreats is not {Count:>0} || goals.Length<2)
            return WorldPathfinder.NearestGoal(width,height,x,y,goals,Step);

        var pressure=goals.Select(g=>NearbyPressure(g.Item2,g.Item3,nearbyThreats)).ToArray();
        var quietest=pressure.Min();
        if(pressure.All(value=>value==quietest))
            return WorldPathfinder.NearestGoal(width,height,x,y,goals,Step);

        // Prefer a quieter firing tile for a short detour. The same search
        // returns the nearest safe tile if the quieter options are too far.
        const int quietGoal=1;
        var ranked=goals.Select((g,i)=>(pressure[i]==quietest?quietGoal:0,g.Item2,g.Item3));
        var routes=WorldPathfinder.NearestGoalRoutes(width,height,x,y,ranked,Step,quietGoal);
        var chosen=routes.Preferred is {} quiet && routes.Nearest is {} near && quiet.Steps<=near.Steps+2
            ?quiet:routes.Nearest;
        return chosen is {} route?route with {TargetId=targetId}:null;
    }
}

using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.Playtest;

/// <summary>Fastest terrain-legal guardian approach to melee, ignoring temporary blockers.</summary>
public static class PlaytestMiningThreats
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<WorldMap,Dictionary<(int X,int Y),IReadOnlyDictionary<(int X,int Y),WorldPathResult>>> cache=new();
    public const int SearchSteps=32;
    public const int MinimumStartSteps=2;
    // Keep the live melee ring out of approach routes while retaining stable
    // soft costs farther away. Bait may still enter aggro range two tiles out.
    public static bool ClearOfMelee(int x,int y,IReadOnlyList<(int X,int Y)> guards)
        =>guards.All(g=>Math.Abs(g.X-x)+Math.Abs(g.Y-y)>1);
    public static bool CanReplan(int hp,int maxHp,int reserve,int largestHit,bool damageQuiet)
        =>damageQuiet && !PlaytestGatherSafety.ShouldStop(hp,hp,maxHp,reserve,largestHit);
    // Forward version for scoring many destinations against a small moving pack.
    // Ignore temporary occupants. Each legal square threatens all four neighbors,
    // so reaching attack range does not require walking into the player.
    public static Func<int,int,int> AttackField(WorldMap map,WorldDoors doors,
        IReadOnlyList<(int X,int Y)> guards,int limit)
    {
        var field=WorldPathfinder.DistanceField(map.Width,map.Height,guards.ToArray(),
            (fx,fy,tx,ty)=>map.PortalAt(tx,ty) is null && map.CanStep(fx,fy,tx,ty,doors),
            maxSteps:limit-1,maxTiles:map.Width*map.Height);
        int Steps(int x,int y)=>field.TryGetValue((x,y),out var path)?path.Steps:limit;
        return (x,y)=>Steps(x,y)==0?0:Math.Min(Math.Min(Steps(x-1,y),Steps(x+1,y)),
            Math.Min(Steps(x,y-1),Steps(x,y+1)));
    }

    public static int? AttackSteps(WorldMap map,WorldDoors doors,int x,int y,IReadOnlyList<(int X,int Y)> guards)
    {
        if(guards.Count==0)return null;
        // Reverse traversal is essential for one-way terrain. The virtual first
        // edge seeds adjacent attack tiles without assuming an attack crosses a wall.
        var entries=cache.GetValue(map,static _=>new());
        IReadOnlyDictionary<(int X,int Y),WorldPathResult> field;
        lock(entries)
        {
        if(!entries.TryGetValue((x,y),out field!))
        {
        // All portal tiles are excluded, so door-open state cannot invalidate
        // this immutable-map field. Guardian positions are looked up afresh.
        field=WorldPathfinder.DistanceField(map.Width,map.Height,x,y,(fx,fy,tx,ty)=>
            map.PortalAt(tx,ty) is null && ((fx,fy)==(x,y)?map.CanWalk(tx,ty,doors):map.CanStep(tx,ty,fx,fy,doors)),
            maxSteps:SearchSteps+1,maxTiles:map.Width*map.Height);
        if(entries.Count>=64)entries.Clear();
        entries[(x,y)]=field;
        }
        }
        var minimum=SearchSteps+1;
        foreach(var guard in guards)
            if(field.TryGetValue((guard.X,guard.Y),out var path))minimum=Math.Min(minimum,Math.Max(0,path.Steps-1));
        // Search exhaustion is a lower bound, not proof that a guardian can never reach us.
        return minimum;
    }
}

using Endless.Apple.World;
using Endless.Apple.Protocol;

namespace Endless.Apple.Playtest;

public static class PlaytestRestSite
{
    public static bool ThreatsSeparated(WorldMap map,WorldDoors doors,int x,int y,IReadOnlyList<(int X,int Y)> threats)
        =>PlaytestMiningThreats.AttackSteps(map,doors,x,y,threats) is null or >=12;

    // A short escape seeks a five-tile gap. At three or four tiles it can
    // undo the previous step on a longer escape, repeatedly. Replan that route
    // with its existing three-tile clearance, keeping immediate escape closer in.
    public static bool CanContinueHuntRest(int x,int y,IReadOnlyList<(int X,int Y)> threats,MiningRestRoute? prior)
        =>prior is not null && HasRouteClearance(x,y,threats);

    public static bool HasRouteClearance(int x,int y,IReadOnlyList<(int X,int Y)> threats)
    {
        for(var i=0;i<threats.Count;i++)
        {
            var n=threats[i];
            if(Math.Abs(n.X-x)+Math.Abs(n.Y-y)<3)return false;
        }
        return true;
    }

    // Reserve two steps beyond the 12-step arrival check when planning. Keep
    // one step in hand while following the route so a moving pack cannot force
    // a new destination every time it moves. Never relax the actual sit check.
    public static MiningRestRoute? PlanHuntRest(WorldMap map,WorldDoors doors,int x,int y,
        IReadOnlyList<(int X,int Y)> threats,Func<int,int,int,int,bool> step,
        Func<int,int,bool> recentDamage,Func<int,int,int> exposure,MiningRestRoute? retained)
    {
        const int preferredGap=17;
        Func<int,int,int>? field=null;
        int Approach(int tx,int ty)
        {
            // Bound planning work in crowds. Manhattan distance minus the
            // final attack square is a conservative lower bound.
            if(threats.Count>8)return threats.Min(n=>Math.Abs(n.X-tx)+Math.Abs(n.Y-ty))-1;
            field??=PlaytestMiningThreats.AttackField(map,doors,threats,preferredGap);
            return field(tx,ty);
        }
        bool Clear(int tx,int ty)=>IsTerrain(map,tx,ty) && !recentDamage(tx,ty);
        return PlaytestMiningRecovery.Route(map.Width,map.Height,x,y,step,
            (tx,ty)=>Clear(tx,ty) && Approach(tx,ty)>=14,
            (tx,ty)=>Approach(tx,ty)>=preferredGap,retained,
            // One cached reverse lookup avoids building a new forward field
            // when the current destination still works.
            retainSafe:(tx,ty)=>Clear(tx,ty) && PlaytestMiningThreats.AttackSteps(map,doors,tx,ty,threats)>=13,
            exposure:exposure,preferredDetour:4);
    }

    // Stationary defense at an opted-in hold only. Do not use this shorter
    // distance when planning a retreat, walking or settling a safe stop.
    public static bool QuietHold(WorldMap map,WorldDoors doors,int x,int y,IEnumerable<WorldNpc> threats,
        Func<WorldNpc,bool> passive)
        =>IsTerrain(map,x,y) && HasSingleApproach(map,doors,x,y)
            && threats.All(n=>Math.Abs(x-n.X)+Math.Abs(y-n.Y)>=10 && passive(n));

    public static bool HasSingleApproach(WorldMap map,WorldDoors doors,int x,int y)
        =>new[]{(0,1),(-1,0),(0,-1),(1,0)}.Count(d=>map.CanStep(x,y,x+d.Item1,y+d.Item2,doors))==1;

    public static bool IsTerrain(WorldMap map,int x,int y)
        =>map.CanWalk(x,y) && map.TileTypes.GetValueOrDefault((x,y))==0
            && !PlaytestMapHazards.IsSpike(map,x,y)
            && !map.Portals.Any(p=>Math.Abs(p.X-x)+Math.Abs(p.Y-y)<=1);

    public static int? Departure(WorldMap map,int x,int y,Func<int,int,int,int,bool> canStep,Func<int,int,bool> safe)
        =>WorldPathfinder.DistanceField(map.Width,map.Height,x,y,canStep,maxSteps:8,maxTiles:256)
            .Where(p=>p.Value.Steps>0 && IsTerrain(map,p.Key.X,p.Key.Y) && safe(p.Key.X,p.Key.Y))
            .OrderBy(p=>p.Value.Steps).Select(p=>p.Value.Direction).FirstOrDefault();
}

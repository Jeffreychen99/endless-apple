using Endless.Apple.World;
using Endless.Apple.Protocol;
namespace Endless.Apple.Playtest;

public sealed record MiningRestRoute(int X,int Y,int Direction,int Steps);

/// <summary>Keep a live-verified rest destination instead of chasing shifting exposure.</summary>
public static class PlaytestMiningRecovery
{
    public static MiningRestRoute? Route(int width,int height,int x,int y,
        Func<int,int,int,int,bool> canStep,Func<int,int,bool> safe,Func<int,int,bool> preferred,
        MiningRestRoute? retained=null,Func<int,int,bool>? retainSafe=null,Func<int,int,int>? preference=null,
        Func<int,int,int>? exposure=null,int preferredDetour=12)
    {
        if(retained is {} goal && (goal.X,goal.Y)!=(x,y) && (retainSafe??safe)(goal.X,goal.Y)
            && WorldPathfinder.Route(width,height,x,y,goal.X,goal.Y,canStep,exposure) is {Direction:{} direction,Steps:<=64} known)
            return new(goal.X,goal.Y,direction,known.Steps);
        var field=WorldPathfinder.DistanceField(width,height,x,y,canStep,maxSteps:64,maxTiles:8192);
        var ordered=field.Where(p=>p.Value.Steps>0 && p.Value.Direction is not null).OrderBy(p=>p.Value.Steps);
        var nearest=ordered.FirstOrDefault(p=>safe(p.Key.X,p.Key.Y));
        if(nearest.Value.Direction is null)return null;
        // A nearby learned area takes priority over a barely-safe unmarked tile.
        // Bound extra travel to twelve steps; no unverified bitmap bit establishes safety.
        var learned=ordered.TakeWhile(p=>p.Value.Steps<=nearest.Value.Steps+Math.Clamp(preferredDetour,0,12))
            .Where(p=>preferred(p.Key.X,p.Key.Y) && safe(p.Key.X,p.Key.Y))
            .OrderBy(p=>p.Value.Steps-2*(preference?.Invoke(p.Key.X,p.Key.Y)??1)).FirstOrDefault();
        var chosen=learned.Value.Direction is not null?learned:nearest;
        var route=WorldPathfinder.Route(width,height,x,y,chosen.Key.X,chosen.Key.Y,canStep,exposure);
        return route is {Direction:{} first}?new(chosen.Key.X,chosen.Key.Y,first,route.Value.Steps):null;
    }

    public static bool CanPassClose(int hp,int maxHp,int largestHit)
        =>maxHp>0 && largestHit>0 && hp-largestHit>=Math.Ceiling(maxHp*.25);

    public static int? DirectEscape(int width,int height,int x,int y,IReadOnlyList<(int X,int Y)> threats,
        Func<int,int,int,int,bool> canStep,bool allowClosePass=false)
    {
        if(threats.Count==0 || threats.Min(g=>Math.Abs(g.X-x)+Math.Abs(g.Y-y))>4)return null;
        var separation=threats.Min(g=>Math.Abs(g.X-x)+Math.Abs(g.Y-y));
        int Gap(int tx,int ty)=>threats.Min(g=>Math.Abs(g.X-tx)+Math.Abs(g.Y-ty));
        bool Step(int fx,int fy,int tx,int ty)=>canStep(fx,fy,tx,ty)
            && Gap(tx,ty)>=(allowClosePass?1:Math.Max(2,separation));
        var exits=threats.Count(g=>Math.Abs(g.X-x)+Math.Abs(g.Y-y)<=8)>=2?3:2;
        // Shortest escape first. A healthy player may cross one adjacent square,
        // never an occupied square or a square adjacent to multiple attackers.
        var queue=new Queue<(int X,int Y,int First,int Steps,int Contact)>();
        var seen=new HashSet<(int,int,int)>{(x,y,0)};
        queue.Enqueue((x,y,-1,0,0));
        (int Direction,int Steps,int Contacts,int Clearance)? best=null;
        while(queue.TryDequeue(out var p) && seen.Count<=1024)
        {
            if(best is {} found && p.Steps>found.Steps)break;
            if(p.Steps>0 && Gap(p.X,p.Y)>=5
                && PlaytestMiningEscape.HasRoom(width,height,p.X,p.Y,exits,Step))
            {
                var clearance=threats.Min(g=>(g.X-p.X)*(g.X-p.X)+(g.Y-p.Y)*(g.Y-p.Y));
                if(best is null || p.Contact<best.Value.Contacts
                    || p.Contact==best.Value.Contacts && clearance>best.Value.Clearance)best=(p.First,p.Steps,p.Contact,clearance);
                continue;
            }
            if(p.Steps>=8)continue;
            for(var d=0;d<4;d++)
            {
                var nx=p.X+(d==1?-1:d==3?1:0);var ny=p.Y+(d==2?-1:d==0?1:0);
                if(nx<0 || ny<0 || nx>=width || ny>=height || !Step(p.X,p.Y,nx,ny))continue;
                var adjacent=threats.Count(g=>Math.Abs(g.X-nx)+Math.Abs(g.Y-ny)<=1);
                var contact=p.Contact+(adjacent>0?1:0);
                if(adjacent>1 || contact>1 || !seen.Add((nx,ny,contact)))continue;
                queue.Enqueue((nx,ny,p.First<0?d:p.First,p.Steps+1,contact));
            }
        }
        return best?.Direction;
    }

    public static int? EmergencyDirection(PlaytestRetreat retreat,WorldMap map,WorldDoors doors,int x,int y,
        Func<int,int,bool> occupied,IReadOnlyList<(int X,int Y)> threats)
        =>retreat.Direction(map,doors,x,y,occupied,(tx,ty)=>EscapeExposure(tx,ty,threats))
            ??retreat.Direction(map,doors,x,y,occupied,
                (tx,ty)=>threats.Sum(n=>Math.Max(0,13-Math.Abs(n.X-tx)-Math.Abs(n.Y-ty))*8));

    public static int EscapeExposure(int x,int y,IReadOnlyList<(int X,int Y)> threats)
    {
        var cost=0;
        foreach(var threat in threats)
        {
            var distance=Math.Abs(threat.X-x)+Math.Abs(threat.Y-y);
            // Immediate melee exposure must outweigh the broad distance gradient.
            // This remains a soft cost: a boxed-in miner can still take its only exit.
            cost+=Math.Max(0,13-distance)*8+(distance<=1?128:distance==2?32:0);
        }
        return cost;
    }

    public static bool CanResumeWork(int hp,int maxHp,int? resumeHp,int largestHit,int? attackSteps,
        bool damageQuiet,bool recoveryRequested,bool stopping)
        =>!recoveryRequested && !stopping && damageQuiet && maxHp>0 && resumeHp is {} required
            && required>Math.Ceiling(maxHp*.25) && required<=maxHp
            && hp>=Math.Max(required,Math.Ceiling(maxHp*.25)+Math.Max(0,largestHit)+1)
            && attackSteps is >=5;

    public static bool DepartAfterHarvest(int? remaining,int? attackSteps)
        =>remaining is <=0 && attackSteps is <=3;
}

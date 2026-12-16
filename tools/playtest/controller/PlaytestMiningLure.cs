using Endless.Apple.World;
namespace Endless.Apple.Playtest;

public sealed record MiningLurePoint(int X,int Y,int Steps,int NodeDistance,int GuardianDistance);

/// <summary>Read-only lure geometry. Ordinary shared walking owns every actual step.</summary>
public static class PlaytestMiningLure
{
    // Brief command-transport grace, never a requested pause. Pursuit is
    // observed while moving; there is no multi-second follow-wait exemption.
    public const int FollowHandoffMilliseconds=750;
    public static bool CanHandoff(int hp,int maxHp,int? reserve,int lastHit,long damageAgeMs)
        =>hp>0 && maxHp>0 && reserve is {} requested
            && hp>=RetreatThreatRules.ActiveHealthFloor(Math.Max(requested,(int)Math.Ceiling(maxHp*.25)),0,lastHit,damageAgeMs);
    public static long ArrivalIdleDeadline(long now,long existing)=>Math.Max(existing,now+750);

    public static bool UseDefensiveDraw(string stage,int? attackSteps)
        =>attackSteps is <=3 && (stage!="circle" || attackSteps==0);

    public static int? UrgentPursuer(int? preferred,IReadOnlyList<(int Id,int AttackSteps)> guards)
    {
        var close=guards.Where(g=>g.AttackSteps<=3).OrderBy(g=>g.AttackSteps).ThenBy(g=>g.Id!=preferred).ThenBy(g=>g.Id).ToArray();
        if(close.Length==0)return null;
        // Preserve a nearby focus unless a different guardian/imp is materially
        // closer to attacking us. The node blocker cannot hide a live pursuer.
        var pinned=close.FirstOrDefault(g=>g.Id==preferred);
        return preferred is {} id && close.Any(g=>g.Id==id) && pinned.AttackSteps<=close[0].AttackSteps+1?id:close[0].Id;
    }

    public static MiningLurePoint? Choose(int width,int height,int x,int y,int nx,int ny,string stage,
        IReadOnlyList<(int X,int Y)> guards,Func<int,int,int,int,bool> canStep,Func<int,int,bool> ordinary,Func<int,int,bool>? guardianCanReach=null,IReadOnlyList<(int X,int Y)>? surroundingGuards=null)
    {
        if(guards.Count==0)return null;
        int Distance(int a,int b,int c,int d)=>Math.Abs(a-c)+Math.Abs(b-d);
        int GuardDistance(int a,int b)=>guards.Min(g=>Distance(a,b,g.X,g.Y));
        bool EscapeRoom(int tx,int ty)
        {
            var nearby=(surroundingGuards??guards).Count(g=>Distance(tx,ty,g.X,g.Y)<=8);
            return PlaytestMiningEscape.HasRoom(width,height,tx,ty,nearby>=2?3:2,canStep);
        }
        var currentDistance=Distance(x,y,nx,ny);
        var field=WorldPathfinder.DistanceField(width,height,x,y,(fx,fy,tx,ty)=>canStep(fx,fy,tx,ty)
            && (stage!="circle" || GuardDistance(tx,ty)>=3)
            && (stage!="draw" || GuardDistance(tx,ty)>=Math.Min(3,GuardDistance(x,y))),maxSteps:stage=="approach"?64:stage is "draw" or "pace"?4:32,maxTiles:8192);
        var points=field.Where(p=>p.Value.Steps>0 && ordinary(p.Key.X,p.Key.Y))
            .Select(p=>new MiningLurePoint(p.Key.X,p.Key.Y,p.Value.Steps,Distance(p.Key.X,p.Key.Y,nx,ny),GuardDistance(p.Key.X,p.Key.Y)));
        points=stage switch {
            "approach"=>points.Where(p=>p.GuardianDistance is >=1 and <=2),
            "draw"=>points.Where(p=>p.Steps is >=1 and <=4 && p.NodeDistance>currentDistance && p.GuardianDistance is >=2 and <=6),
            "pace"=>points.Where(p=>p.Steps==1 && p.GuardianDistance is >=3 and <=5 && p.NodeDistance>=currentDistance-1),
            "circle"=>points.Where(p=>p.NodeDistance is >=4 and <=8 && p.GuardianDistance>=4),
            _=>Enumerable.Empty<MiningLurePoint>()};
        points=points.Where(p=>stage=="circle"?PlaytestKiting.HasRoom(p.X,p.Y,canStep):EscapeRoom(p.X,p.Y));
        points=points.Where(p=>stage=="circle" || guardianCanReach is null || guardianCanReach(p.X,p.Y));
        var chosen=(stage=="draw"?points.OrderByDescending(p=>p.GuardianDistance).ThenByDescending(p=>p.NodeDistance).ThenBy(p=>p.Steps)
            :stage=="pace"?points.OrderBy(p=>Math.Abs(p.GuardianDistance-4)).ThenByDescending(p=>p.NodeDistance)
            :points.OrderBy(p=>p.Steps+(stage=="circle"?p.NodeDistance*3:0)).ThenByDescending(p=>p.GuardianDistance))
            .ThenBy(p=>p.Y).ThenBy(p=>p.X).FirstOrDefault();
        if(chosen is null)return null;
        // Take one tile toward a short legal draw/return plan, observing the same guardian
        // between steps instead of committing to a distant waypoint.
        var direction=field[(chosen.X,chosen.Y)].Direction;
        if(direction is not {} d)return null;
        var tx=x+(d==1?-1:d==3?1:0);var ty=y+(d==2?-1:d==0?1:0);
        if(stage!="circle" && !EscapeRoom(tx,ty))return null;
        return new(tx,ty,1,Distance(tx,ty,nx,ny),GuardDistance(tx,ty));
    }
}
